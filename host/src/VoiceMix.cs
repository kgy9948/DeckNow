using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace PcLink;

/// <summary>마이크 입력 하나 (여러 개 고를 수 있음)</summary>
public sealed class VoiceInput
{
    public string Id { get; set; } = "";
    /// <summary>0~200 (%)</summary>
    public int Gain { get; set; } = 100;
    public bool Muted { get; set; }
}

/// <summary>Config: 마이크 · 사운드보드 · 가상 케이블 (DeckNow)</summary>
public sealed class VoiceOptions
{
    /// <summary>off · mic (Discord 마이크: 내 마이크 + 사운드보드 → 케이블) · speaker (태블릿을 PC 스피커로: 기본 재생 장치 = 케이블)</summary>
    public string Mode { get; set; } = "off";
    public List<VoiceInput> Inputs { get; set; } = new();
    /// <summary>같이 들을 출력 장치들 (mic: 사운드보드 · speaker: PC 소리)</summary>
    public List<string> Monitors { get; set; } = new();
    /// <summary>mic 모드에서 내 목소리도 듣기 (고른 '같이 듣기' 장치로만 · Windows 기본 재생 장치로는 보내지 않음 = 방송 · 녹화 울림 방지)</summary>
    public bool MonitorSelf { get; set; }
    /// <summary>mic 모드: 사운드보드를 지금 쓰는 출력 장치(Windows 기본 재생 장치)로도. 기본 장치를 바꾸면 따라감</summary>
    public bool MonitorDefault { get; set; } = true;
    /// <summary>사운드보드를 DeckNow 마이크로 보내기</summary>
    public bool BoardToCable { get; set; } = true;
    /// <summary>케이블로 보내는 사운드보드 음량 0~200 · 마이크 전체 0~200</summary>
    public int BoardVolume { get; set; } = 100;
    public int MicVolume { get; set; } = 100;
    /// <summary>mic 모드: Windows 기본 녹음 장치를 DeckNow 로 (마이크를 고를 수 없는 앱용)</summary>
    public bool DefaultRecording { get; set; }
    /// <summary>음성 변조: off(기본) · 프리셋 키 · custom</summary>
    public string Fx { get; set; } = "off";
    public VoiceFxParams Custom { get; set; } = new();
    /// <summary>케이블 이름을 DeckNow 로 바꿔 둠 (설치 직후 자동)</summary>
    public bool Renamed { get; set; }
    // 되돌릴 Windows 기본 장치 (DeckNow 가 바꾸기 전 값 · 비면 바꾼 적 없음)
    public string SavedPlayback { get; set; } = "";
    public string SavedPlaybackComm { get; set; } = "";
    public string SavedRecording { get; set; } = "";
    public string SavedRecordingComm { get; set; } = "";
}

/// <summary>
/// 가상 오디오 케이블 'DeckNow' (VB-CABLE, VB-Audio 의 기부형 드라이버) 와 마이크 믹서.
///  - 설치: vb-audio.com 공식 zip 을 받아 SHA-256 확인 → 수정 없이 풀고 VB-Audio 의 설치 창을 띄운다 (사용자가 'Install Driver').
///    VB-CABLE 라이선스: 다른 프로그램의 설치 절차에 몰래 넣는 것은 금지 → 늘 VB 의 창으로.
///  - 이름: Windows 의 '이름 바꾸기'(소리 설정과 같은 IPolicyConfig) 로 끝점 이름을 DeckNow 로. 관리자 불필요 · 되돌리기 가능
///  - mic 모드: 고른 마이크들(+음성 변조) + 사운드보드 → 케이블 입력(재생 쪽) → 케이블 출력(녹음 쪽, 이름 DeckNow) = Discord 마이크
///  - speaker 모드: Windows 기본 재생 장치를 케이블로 → PC 소리가 케이블에 모임 → 태블릿 (/ws/audio) + 고른 출력 장치
///    (케이블이 하나라 두 모드는 동시에 못 씀: 같이 쓰면 PC 소리가 전부 마이크로 들어감)
/// </summary>
public static class VoiceMix
{
    // ───────────────────────── VB-CABLE 패키지 (고정 버전 + 해시) ─────────────────────────
    public const string CableVersion = "45";
    const string ZipUrl = "https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack45.zip";
    const string ZipSha256 = "b950e39f01af1d04ea623c8f6d8eb9b6ea5c477c637295fabf20631c85116bfb";
    public const string CableSite = "https://vb-audio.com/Cable/";
    /// <summary>VB-CABLE 장치(어댑터) 이름 — 끝점 이름을 바꿔도 그대로</summary>
    const string CableAdapter = "VB-Audio Virtual Cable";
    public const string CaptureName = "TapDeck";
    public const string RenderName = "TapDeck Speaker";
    /// <summary>내 사용자 폴더에 (ProgramData 는 이 PC 의 다른 사용자도 쓸 수 있어, 미리 넣어 둔 파일이 관리자 권한으로 켜질 수 있다)</summary>
    static string PkgDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TapDeck", "vbcable", CableVersion);

    static VoiceOptions O => Program.Cfg.Voice ??= new VoiceOptions();
    static readonly object _gate = new();
    static volatile string _busy, _lastError, _engineError;
    static MMDeviceEnumerator _en;
    static MMDeviceEnumerator En => _en ??= new MMDeviceEnumerator();

    // ───────────────────────── 장치 찾기 ─────────────────────────

    // 장치 이름 캐시. NAudio 의 FriendlyName · DeviceFriendlyName 은 읽을 때마다 속성을 전부 훑어 장치 하나에 ~45ms 라,
    // 장치 16개면 상태 한 번에 몇 초 → PC 창이 멈췄다. 장치 ID 로 기억하고 Windows 가 장치가 바뀌었다고 알리면 비운다
    sealed record DevInfo(string Name, string Adapter);
    static readonly Dictionary<string, DevInfo> _info = new();
    static DevNotify _notify;
    static MMDeviceEnumerator _notifyEn;
    static DevInfo Info(MMDevice d)
    {
        string id; try { id = d.ID; } catch { return new DevInfo("", ""); }
        lock (_info) if (_info.TryGetValue(id, out var x)) return x;
        WatchDevices();
        string n, a;
        try { n = d.FriendlyName; } catch { n = id; }
        try { a = d.DeviceFriendlyName; } catch { a = ""; }
        var v = new DevInfo(n ?? id, a ?? "");
        lock (_info) _info[id] = v;
        return v;
    }
    /// <summary>캐시한 장치 이름 버리기 (설치 · 이름 바꾸기 · 장치 변경)</summary>
    public static void ForgetDevices() { lock (_info) _info.Clear(); }
    static void WatchDevices()
    {
        if (_notify != null) return;
        _notify = new DevNotify();
        // 알림은 COM 스레드에서 옴 → MTA 스레드에서 만든 열거자에 등록 (UI 스레드(STA)가 바쁠 때 막히지 않게)
        Task.Run(() =>
        {
            try { _notifyEn = new MMDeviceEnumerator(); _notifyEn.RegisterEndpointNotificationCallback(_notify); }
            catch (Exception ex) { Log.Write("장치 변경 알림 등록: " + ex.Message); }
        });
    }
    sealed class DevNotify : NAudio.CoreAudioApi.Interfaces.IMMNotificationClient
    {
        public void OnDeviceStateChanged(string deviceId, DeviceState newState) => ForgetDevices();
        public void OnDeviceAdded(string pwstrDeviceId) => ForgetDevices();
        public void OnDeviceRemoved(string deviceId) => ForgetDevices();
        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId) { if (flow == DataFlow.Render && role == Role.Multimedia) DefaultPlaybackChanged(defaultDeviceId); }
        public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { if (pwstrDeviceId != null) lock (_info) _info.Remove(pwstrDeviceId); }
    }

    // '지금 쓰는 출력 장치로도 듣기': 기본 재생 장치가 바뀌면 (헤드셋 ↔ 스피커) 0.5초 뒤 엔진을 다시 만들어 따라감
    static string _monDefaultId;
    static System.Threading.Timer _followTimer;
    static void DefaultPlaybackChanged(string id)
    {
        if (O.Mode != "mic" || !O.MonitorDefault || !Running || id == _monDefaultId) return;
        _followTimer ??= new System.Threading.Timer(_ =>
        {
            try
            {
                string now = DefaultId(DataFlow.Render, Role.Multimedia);
                if (O.Mode == "mic" && O.MonitorDefault && now != _monDefaultId) { Log.Write("기본 재생 장치가 바뀌어 사운드보드 듣기 장치를 따라감"); Restart(); }
            }
            catch (Exception ex) { Log.Write("기본 장치 따라가기: " + ex.Message); }
        });
        _followTimer.Change(500, Timeout.Infinite);
    }

    static bool IsCable(MMDevice d) => Info(d).Adapter.Contains(CableAdapter, StringComparison.OrdinalIgnoreCase);
    // VB-CABLE 4.5 는 재생 끝점이 둘: 'CABLE Input' (2채널) 과 'CABLE In 16ch'. 16ch 가 아닌 쪽을 씀
    static bool Is16ch(MMDevice d) => Info(d).Name.Contains("16ch", StringComparison.OrdinalIgnoreCase);
    static MMDevice CableRender() { try { return En.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active).Where(IsCable).OrderBy(d => Is16ch(d) ? 1 : 0).FirstOrDefault(); } catch { return null; } }
    static MMDevice CableCapture() { try { return En.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active).FirstOrDefault(IsCable); } catch { return null; } }
    public static bool CableInstalled => CableRender() != null && CableCapture() != null;
    /// <summary>태블릿 스피커 모드 (케이블이 있을 때만)</summary>
    public static bool SpeakerMode => O.Mode == "speaker" && CableRender() != null;
    /// <summary>케이블 재생 쪽 id (태블릿 스피커 모드에서 /ws/audio 가 이 장치를 루프백)</summary>
    public static string CableRenderId => CableRender()?.ID;
    public static bool IsCableId(string id) => !string.IsNullOrEmpty(id) && (id == CableRender()?.ID || id == CableCapture()?.ID);

    static string DefaultId(DataFlow f, Role r) { try { return En.GetDefaultAudioEndpoint(f, r).ID; } catch { return null; } }
    static string Name(MMDevice d) => Info(d).Name;

    // ───────────────────────── 상태 ─────────────────────────

    public static object Status()
    {
        var r = CableRender(); var c = CableCapture();
        var mics = SafeList(DataFlow.Capture).Where(d => !IsCable(d)).ToList();
        var outs = SafeList(DataFlow.Render).Where(d => !IsCable(d)).ToList();
        string defPlay = DefaultId(DataFlow.Render, Role.Multimedia), defRec = DefaultId(DataFlow.Capture, Role.Console), defRecComm = DefaultId(DataFlow.Capture, Role.Communications);
        string defMic = mics.FirstOrDefault(m => m.ID == defRecComm)?.ID ?? mics.FirstOrDefault(m => m.ID == defRec)?.ID;
        var lv = Levels();
        return new
        {
            busy = _busy,
            error = _lastError,
            engineError = _engineError,
            running = Running,
            cable = new
            {
                installed = r != null && c != null,
                renamed = c != null && (Name(c).StartsWith(CaptureName, StringComparison.OrdinalIgnoreCase) || Name(c).StartsWith(Program.OldName, StringComparison.OrdinalIgnoreCase)),
                captureName = c != null ? Name(c) : null,
                renderName = r != null ? Name(r) : null,
                captureId = c?.ID, renderId = r?.ID,
                version = CableVersion, site = CableSite,
            },
            mode = O.Mode,
            inputs = O.Inputs.Select(i => new { id = i.Id, gain = i.Gain, muted = i.Muted, level = lv.TryGetValue(i.Id, out var l) ? Math.Round(l, 3) : 0 }),
            monitors = O.Monitors,
            monitorSelf = O.MonitorSelf, monitorDefault = O.MonitorDefault, boardToCable = O.BoardToCable, boardVolume = O.BoardVolume, micVolume = O.MicVolume,
            defaultRecording = O.DefaultRecording,
            level = Math.Round(lv.GetValueOrDefault("out"), 3),
            fx = O.Fx, custom = O.Custom, fxParams = FxOf(O.Fx), presets = Presets.Select(p => new { key = p.key, name = p.name }),
            mics = mics.Select(d => new { id = d.ID, name = Name(d), @default = d.ID == defMic }),
            outputs = outs.Select(d => new { id = d.ID, name = Name(d), @default = d.ID == defPlay }),
            defaults = new
            {
                playback = NameOfId(defPlay), recording = NameOfId(defRecComm ?? defRec),
                playbackIsCable = r != null && defPlay == r.ID,
                recordingIsCable = c != null && (defRec == c.ID || defRecComm == c.ID),
                saved = O.SavedPlayback.Length > 0 || O.SavedRecording.Length > 0,
            },
            // 지금 상황에서 사용자에게 알릴 것 (모드와 기본 장치가 맞지 않음)
            warnings = Warnings(r, c, defPlay, defRec, defRecComm),
        };
    }

    static List<string> Warnings(MMDevice r, MMDevice c, string defPlay, string defRec, string defRecComm)
    {
        var w = new List<string>();
        if (r == null || c == null) return w;
        bool playCable = defPlay == r.ID, recCable = defRec == c.ID || defRecComm == c.ID;
        if (O.Mode != "speaker" && playCable) w.Add("Windows 기본 재생 장치가 TapDeck 케이블입니다. PC 소리가 스피커 대신 TapDeck 마이크로 들어갑니다. '기본 장치 되돌리기'를 누르세요.");
        if (O.Mode == "speaker" && recCable) w.Add("폰/태블릿 스피커 모드인데 기본 녹음 장치가 TapDeck 입니다. 기본 마이크를 쓰는 앱에 PC 소리가 그대로 들어갑니다.");
        if (O.Mode == "mic" && O.Inputs.Count == 0) w.Add("마이크를 하나도 고르지 않았습니다. 지금은 사운드보드 소리만 TapDeck 마이크로 들어갑니다.");
        return w;
    }

    static List<MMDevice> SafeList(DataFlow f) { try { return En.EnumerateAudioEndPoints(f, DeviceState.Active).ToList(); } catch { return new(); } }
    static string NameOfId(string id) { if (id == null) return null; try { return Name(En.GetDevice(id)); } catch { return null; } }

    // ───────────────────────── 설정 바꾸기 (PC 창 · 태블릿 공통) ─────────────────────────

    /// <summary>JSON 일부만 와도 됨: mode, inputs[{id,gain,muted}], monitors[], monitorSelf, boardToCable, boardVolume, micVolume, defaultRecording, fx, custom{}</summary>
    public static object Apply(System.Text.Json.Nodes.JsonNode n)
    {
        if (n == null) return Status();
        var o = O;
        string mode0 = o.Mode;
        if (n["inputs"] is System.Text.Json.Nodes.JsonArray ia)
            o.Inputs = ia.Where(x => x != null).Select(x => new VoiceInput { Id = (string)x["id"] ?? "", Gain = Math.Clamp((int?)x["gain"] ?? 100, 0, 200), Muted = (bool?)x["muted"] ?? false })
                .Where(x => x.Id.Length > 0 && !IsCableId(x.Id)).GroupBy(x => x.Id).Select(g => g.First()).ToList();
        if (n["monitors"] is System.Text.Json.Nodes.JsonArray ma) o.Monitors = ma.Select(x => (string)x).Where(x => !string.IsNullOrEmpty(x) && !IsCableId(x)).Distinct().ToList();
        if (n["monitorSelf"] != null) o.MonitorSelf = (bool)n["monitorSelf"];
        if (n["monitorDefault"] != null) o.MonitorDefault = (bool)n["monitorDefault"];
        if (n["boardToCable"] != null) o.BoardToCable = (bool)n["boardToCable"];
        if (n["boardVolume"] != null) o.BoardVolume = Math.Clamp((int)n["boardVolume"], 0, 200);
        if (n["micVolume"] != null) o.MicVolume = Math.Clamp((int)n["micVolume"], 0, 200);
        if (n["fx"] != null) { string fx = (string)n["fx"]; o.Fx = fx == "custom" || fx == "off" || Presets.Any(p => p.key == fx) ? fx : "off"; }
        if (n["custom"] is System.Text.Json.Nodes.JsonObject co)
        {
            var c = o.Custom ??= new VoiceFxParams();
            int I(string k, int cur, int lo, int hi) => co[k] != null ? Math.Clamp((int)co[k], lo, hi) : cur;
            c.Pitch = I("pitch", c.Pitch, -12, 12); c.Robot = I("robot", c.Robot, 0, 100); c.RobotHz = I("robotHz", c.RobotHz, 20, 600);
            c.Echo = I("echo", c.Echo, 0, 100); c.EchoMs = I("echoMs", c.EchoMs, 60, 900); c.EchoFeedback = I("echoFeedback", c.EchoFeedback, 0, 90);
            c.Reverb = I("reverb", c.Reverb, 0, 100); c.Drive = I("drive", c.Drive, 0, 100);
            c.LowCut = I("lowCut", c.LowCut, 0, 2000); c.HighCut = I("highCut", c.HighCut, 0, 16000); c.Gain = I("gain", c.Gain, 0, 200);
        }
        if (n["mode"] != null)
        {
            string m = (string)n["mode"];
            if (m is not ("off" or "mic" or "speaker")) throw new ArgumentException("알 수 없는 모드: " + m);
            o.Mode = m;
        }
        bool defRec0 = o.DefaultRecording;
        if (n["defaultRecording"] != null) o.DefaultRecording = (bool)n["defaultRecording"];
        Program.Cfg.Save();
        // 기본 장치는 모드가 바뀌었거나 '기본 녹음 장치' 를 바꿨을 때만 건드린다
        if (mode0 != o.Mode || defRec0 != o.DefaultRecording) ApplyDefaults(mode0);
        // 음성 변조 · 음량은 엔진을 다시 만들지 않고 바로
        bool structural = n["inputs"] != null || n["monitors"] != null || n["monitorSelf"] != null || n["monitorDefault"] != null || n["mode"] != null;
        if (structural) Restart(); else Retune();
        if (mode0 != o.Mode) Changed?.Invoke();
        return Status();
    }

    /// <summary>슬라이더처럼 자주 바뀌는 값: 바로 적용하고 저장은 잠시 뒤 한 번 (PC 창 · 태블릿)</summary>
    public static void Tune(Action<VoiceOptions> change)
    {
        change(O);
        Retune();
        _saveTimer ??= new System.Threading.Timer(_ => { try { Program.Cfg.Save(); } catch { } });
        _saveTimer.Change(800, Timeout.Infinite);
    }
    static System.Threading.Timer _saveTimer;

    /// <summary>시험 소리 (440 Hz 0.8초) 를 사운드보드 길로: 케이블 + 같이 듣기. mic 모드에서만</summary>
    public static bool TestTone()
    {
        var b = _board;
        if (!Running || O.Mode != "mic" || b == null) return false;
        var g = new SignalGenerator(Rate, 2) { Frequency = 440, Gain = 0.25, Type = SignalGeneratorType.Sin };
        b.AddMixerInput(g.Take(TimeSpan.FromMilliseconds(800)));
        return true;
    }

    /// <summary>모드 · 설정이 바뀜 (PC 창 · 태블릿 스피커 소스 다시 잡기)</summary>
    public static event Action Changed;

    // ───────────────────────── Windows 기본 장치 ─────────────────────────

    static void SetDefault(string id, params Role[] roles)
    {
        if (string.IsNullOrEmpty(id)) return;
        try { En.GetDevice(id); } catch { return; }   // 빠진 장치
        Audio.SetDefaultId(id, roles);
    }

    /// <summary>모드에 맞게 기본 재생/녹음 장치를 바꾸거나 되돌린다. 바꾸기 전 값은 저장해 두고 끝날 때 되돌림</summary>
    static void ApplyDefaults(string oldMode)
    {
        var r = CableRender(); var c = CableCapture();
        if (r == null || c == null) return;
        var o = O;
        try
        {
            // 1) 재생: speaker 모드만 케이블로
            string play = DefaultId(DataFlow.Render, Role.Multimedia);
            if (o.Mode == "speaker")
            {
                if (play != r.ID)
                {
                    o.SavedPlayback = play ?? ""; o.SavedPlaybackComm = DefaultId(DataFlow.Render, Role.Communications) ?? "";
                    SetDefault(r.ID, Role.Console, Role.Multimedia, Role.Communications);
                    Log.Write("폰/태블릿 스피커: Windows 기본 재생 장치 → TapDeck 케이블");
                }
            }
            else RestorePlayback(r);

            // 2) 녹음: mic 모드 + '기본 녹음 장치로' 일 때만 케이블. speaker 모드에서 케이블이 기본이면 다른 앱에 PC 소리가 들어가므로 되돌림
            string rec = DefaultId(DataFlow.Capture, Role.Console), recComm = DefaultId(DataFlow.Capture, Role.Communications);
            bool wantRec = o.Mode == "mic" && o.DefaultRecording;
            if (wantRec)
            {
                if (rec != c.ID || recComm != c.ID)
                {
                    if (rec != c.ID) o.SavedRecording = rec ?? "";
                    if (recComm != c.ID) o.SavedRecordingComm = recComm ?? "";
                    SetDefault(c.ID, Role.Console, Role.Multimedia, Role.Communications);
                    Log.Write("TapDeck 마이크: Windows 기본 녹음 장치 → TapDeck");
                }
            }
            else RestoreRecording(c);
        }
        catch (Exception ex) { _lastError = "기본 장치 바꾸기: " + ex.Message; Log.Write(_lastError); }
        Program.Cfg.Save();
    }

    static void RestorePlayback(MMDevice r)
    {
        var o = O;
        string play = DefaultId(DataFlow.Render, Role.Multimedia);
        if (play == r.ID)
        {
            // 저장한 값 → 없으면 케이블이 아닌 첫 출력 장치
            string back = o.SavedPlayback;
            try { if (string.IsNullOrEmpty(back) || IsCableId(back)) back = SafeList(DataFlow.Render).FirstOrDefault(d => !IsCable(d))?.ID; En.GetDevice(back); }
            catch { back = SafeList(DataFlow.Render).FirstOrDefault(d => !IsCable(d))?.ID; }
            if (back != null)
            {
                SetDefault(back, Role.Console, Role.Multimedia);
                SetDefault(string.IsNullOrEmpty(o.SavedPlaybackComm) || IsCableId(o.SavedPlaybackComm) ? back : o.SavedPlaybackComm, Role.Communications);
                Log.Write("Windows 기본 재생 장치 되돌림: " + NameOfId(back));
            }
        }
        o.SavedPlayback = o.SavedPlaybackComm = "";
    }

    static void RestoreRecording(MMDevice c)
    {
        var o = O;
        string rec = DefaultId(DataFlow.Capture, Role.Console), recComm = DefaultId(DataFlow.Capture, Role.Communications);
        if (rec == c.ID || recComm == c.ID)
        {
            string first = SafeList(DataFlow.Capture).FirstOrDefault(d => !IsCable(d))?.ID;
            string Pick(string saved) { try { if (!string.IsNullOrEmpty(saved) && !IsCableId(saved)) { En.GetDevice(saved); return saved; } } catch { } return O.Inputs.FirstOrDefault()?.Id ?? first; }
            if (rec == c.ID) SetDefault(Pick(o.SavedRecording), Role.Console, Role.Multimedia);
            if (recComm == c.ID) SetDefault(Pick(o.SavedRecordingComm.Length > 0 ? o.SavedRecordingComm : o.SavedRecording), Role.Communications);
            Log.Write("Windows 기본 녹음 장치 되돌림");
        }
        o.SavedRecording = o.SavedRecordingComm = "";
    }

    /// <summary>'기본 장치 되돌리기' 버튼: DeckNow 가 바꾼 기본 장치를 원래대로 (모드는 그대로 두되 speaker 면 mic 로)</summary>
    public static object RestoreDefaults()
    {
        var r = CableRender(); var c = CableCapture();
        if (r != null && c != null)
        {
            if (O.Mode == "speaker") O.Mode = "off";
            O.DefaultRecording = false;
            RestorePlayback(r); RestoreRecording(c);
            Program.Cfg.Save();
            Restart(); Changed?.Invoke();
        }
        return Status();
    }

    // ───────────────────────── 설치 · 이름 · 제거 ─────────────────────────

    public static bool Busy => _busy != null;

    /// <summary>공식 zip 을 받아 확인하고 VB-Audio 의 설치 창을 띄움. 끝나면 이름을 DeckNow 로 · mic 모드 켜기.
    /// 설치 창에서 사용자가 'Install Driver' 를 눌러야 해서 길게(최대 10분) 기다린다</summary>
    public static async Task<string> Install()
    {
        lock (_gate) { if (_busy != null) throw new InvalidOperationException("다른 작업 중입니다: " + _busy); _busy = "VB-CABLE 받는 중"; }
        try
        {
            _lastError = null;
            if (CableInstalled) { _busy = "이름 바꾸는 중"; return AfterInstall(null); }
            string setup = await EnsurePackage();
            // VB-CABLE 설치 프로그램은 케이블을 Windows 기본 재생 · 녹음 장치로 바꿔 버림 → 지금 기본 장치를 기억했다가 되돌림
            var before = SnapDefaults();
            _busy = "VB-CABLE 설치 창에서 'Install Driver' 를 눌러 주세요";
            Log.Write("VB-CABLE 설치 창 열기: " + setup);
            var psi = new ProcessStartInfo(setup) { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(setup) };
            Process p;
            try { p = Process.Start(psi); }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { throw new InvalidOperationException("PC에서 관리자 권한 요청이 취소되었습니다"); }
            var p0 = p;
            {
                var done = p.WaitForExitAsync();
                // 설치 창이 떠 있는 동안에도 장치가 생기면 바로 진행 (창은 사용자가 닫음)
                var sw = Stopwatch.StartNew();
                while (!done.IsCompleted && sw.Elapsed < TimeSpan.FromMinutes(10))
                {
                    await Task.WhenAny(done, Task.Delay(1500));
                    if (CableInstalled) break;
                }
            }
            // 장치가 늦게 나타날 수 있음
            for (int i = 0; i < 20 && !CableInstalled; i++) await Task.Delay(1000);
            if (!CableInstalled) throw new InvalidOperationException("VB-CABLE 장치가 아직 보이지 않습니다. 설치 창에서 'Install Driver' 를 눌렀는지 확인하고, 그래도 없으면 PC 를 다시 시작한 뒤 '이름을 TapDeck 으로' 를 누르세요.");
            _busy = "이름 바꾸는 중";
            UndoCableDefaults(before);
            string msg = AfterInstall(before);
            _ = GuardDefaults(before, p0);
            return msg;
        }
        catch (Exception ex) { _lastError = ex.Message; Log.Write("가상 케이블 설치: " + ex.Message); throw; }
        finally { _busy = null; }
    }

    /// <summary>Windows 기본 장치 (재생 · 녹음 × 역할 3개)</summary>
    static Dictionary<(DataFlow, Role), string> SnapDefaults()
    {
        var d = new Dictionary<(DataFlow, Role), string>();
        foreach (var f in new[] { DataFlow.Render, DataFlow.Capture })
            foreach (var r in new[] { Role.Console, Role.Multimedia, Role.Communications }) d[(f, r)] = DefaultId(f, r);
        return d;
    }

    static bool IsCableIdAny(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        try { return IsCable(En.GetDevice(id)); } catch { return false; }
    }

    /// <summary>설치 프로그램이 케이블로 바꾼 기본 장치를 설치 전 값으로 (speaker 모드 · '기본 녹음 장치로' 를 켠 경우는 그대로)</summary>
    static bool UndoCableDefaults(Dictionary<(DataFlow, Role), string> before)
    {
        if (before == null) return false;
        bool changed = false;
        foreach (var ((f, r), was) in before)
        {
            if (f == DataFlow.Render && O.Mode == "speaker") continue;
            if (f == DataFlow.Capture && O.DefaultRecording) continue;
            string now = DefaultId(f, r);
            if (now == null || now == was || !IsCableIdAny(now)) continue;
            string back = was;
            if (string.IsNullOrEmpty(back) || IsCableIdAny(back)) back = SafeList(f).FirstOrDefault(d => !IsCable(d))?.ID;
            if (back == null) continue;
            try { Audio.SetDefaultId(back, r); changed = true; } catch (Exception ex) { Log.Write("기본 장치 되돌리기: " + ex.Message); }
        }
        if (changed) Log.Write("VB-CABLE 설치가 바꾼 Windows 기본 장치를 되돌림");
        return changed;
    }

    /// <summary>설치 창이 닫힐 때까지 (최대 3분) 기본 장치가 다시 케이블로 바뀌면 되돌림</summary>
    static async Task GuardDefaults(Dictionary<(DataFlow, Role), string> before, Process p)
    {
        try
        {
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed < TimeSpan.FromMinutes(3))
            {
                bool exited; try { exited = p.HasExited; } catch { exited = true; }
                await Task.Delay(1500);
                if (UndoCableDefaults(before)) { Restart(); Changed?.Invoke(); }
                if (exited) break;
            }
        }
        catch (Exception ex) { Log.Write("기본 장치 지키기: " + ex.Message); }
        finally { try { p.Dispose(); } catch { } }
    }

    static string AfterInstall(Dictionary<(DataFlow, Role), string> before)
    {
        string msg = Rename(false);
        if (O.Mode == "off")
        {
            O.Mode = "mic";
            // 마이크 · 같이 들을 스피커 = 설치 전 기본 장치 (설치 뒤에는 케이블이 기본일 수 있음)
            string Pick(DataFlow f, Role r)
            {
                string id = before != null && before.TryGetValue((f, r), out var b) ? b : DefaultId(f, r);
                if (string.IsNullOrEmpty(id) || IsCableIdAny(id)) id = DefaultId(f, r);
                if (string.IsNullOrEmpty(id) || IsCableIdAny(id)) id = SafeList(f).FirstOrDefault(d => !IsCable(d))?.ID;
                return id;
            }
            if (O.Inputs.Count == 0)
            {
                string def = Pick(DataFlow.Capture, Role.Communications);
                if (def != null) O.Inputs.Add(new VoiceInput { Id = def });
            }
            // 사운드보드를 나도 듣는 것은 '지금 쓰는 출력 장치로도 듣기' (기본 켜짐 · 기본 장치를 따라감)
            Program.Cfg.Save();
            Restart(); Changed?.Invoke();
        }
        Log.Write("가상 케이블 준비됨: " + msg);
        return "가상 케이블 'TapDeck' 준비됨 · " + msg;
    }

    /// <summary>공식 zip → SHA-256 확인 → 내 사용자 폴더에 그대로 풀기. VBCABLE_Setup_x64.exe 경로</summary>
    static async Task<string> EnsurePackage()
    {
        string setup = Path.Combine(PkgDir, Environment.Is64BitOperatingSystem ? "VBCABLE_Setup_x64.exe" : "VBCABLE_Setup.exe");
        // 풀어 둔 파일은 믿지 않는다: 받아 둔 zip 의 해시를 확인하고 켤 때마다 새로 푼다
        string keep = Path.Combine(PkgDir, "pack.zip"); byte[] zip = null;
        static string HashOf(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
        try { if (File.Exists(keep)) zip = File.ReadAllBytes(keep); } catch { }
        if (zip == null || HashOf(zip) != ZipSha256)
            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("TapDeck/" + Program.Version);
                zip = await http.GetByteArrayAsync(ZipUrl);
            }
        if (HashOf(zip) != ZipSha256) throw new InvalidOperationException("내려받은 VB-CABLE 파일이 예상과 다릅니다 (SHA-256 불일치). 설치를 중단했습니다. vb-audio.com 에서 직접 받아 설치할 수도 있습니다.");
        try { if (Directory.Exists(PkgDir)) Directory.Delete(PkgDir, true); } catch { }
        Directory.CreateDirectory(PkgDir); File.WriteAllBytes(keep, zip);
        using var za = new ZipArchive(new MemoryStream(zip));
        foreach (var e in za.Entries)
        {
            if (string.IsNullOrEmpty(e.Name)) continue;
            e.ExtractToFile(Path.Combine(PkgDir, e.Name), true);   // 폴더 구조 무시 (경로 조작 방지)
        }
        if (!File.Exists(setup)) throw new InvalidOperationException("VB-CABLE 패키지에 설치 파일이 없습니다");
        return setup;
    }

    /// <summary>VB-CABLE 제거: VB-Audio 의 설치 창을 띄움 ('Remove Driver'). 그 전에 기본 장치를 되돌리고 엔진을 멈춤</summary>
    public static async Task<string> Uninstall()
    {
        lock (_gate) { if (_busy != null) throw new InvalidOperationException("다른 작업 중입니다: " + _busy); _busy = "VB-CABLE 제거 준비"; }
        try
        {
            _lastError = null;
            var r = CableRender(); var c = CableCapture();
            if (r != null && c != null) { O.DefaultRecording = false; if (O.Mode == "speaker") O.Mode = "off"; RestorePlayback(r); RestoreRecording(c); }
            O.Mode = "off"; O.Renamed = false; Program.Cfg.Save();
            Stop(); Changed?.Invoke();
            string setup = await EnsurePackage();
            _busy = "VB-CABLE 창에서 'Remove Driver' 를 눌러 주세요";
            Process p;
            try { p = Process.Start(new ProcessStartInfo(setup) { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(setup) }); }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { throw new InvalidOperationException("PC에서 관리자 권한 요청이 취소되었습니다"); }
            using (p) await Task.WhenAny(p.WaitForExitAsync(), Task.Delay(TimeSpan.FromMinutes(10)));
            return CableInstalled ? "VB-CABLE 이 아직 있습니다 (제거하지 않았거나 다시 시작이 필요)" : "VB-CABLE 제거됨 (완전히 지우려면 PC 를 다시 시작하세요)";
        }
        catch (Exception ex) { _lastError = ex.Message; throw; }
        finally { _busy = null; }
    }

    /// <summary>옛 이름(DeckNow)으로 바꿔 둔 가상 마이크를 새 이름으로. 장치는 그대로라 Discord 등에서 다시 고를 필요 없음</summary>
    public static void NewName()
    {
        try { if (O.Renamed && CableCapture() is { } c && Name(c).StartsWith(Program.OldName, StringComparison.OrdinalIgnoreCase)) Log.Write("가상 마이크 " + Rename(false)); }
        catch (Exception ex) { Log.Write("가상 마이크 이름: " + ex.Message); }
    }

    /// <summary>케이블 끝점 이름: DeckNow / DeckNow Speaker (restore = VB 원래 이름 CABLE Output / CABLE Input)</summary>
    public static string Rename(bool restore)
    {
        var r = CableRender(); var c = CableCapture();
        if (r == null || c == null) throw new InvalidOperationException("VB-CABLE 이 설치되어 있지 않습니다");
        Audio.SetEndpointName(c.ID, restore ? "CABLE Output" : CaptureName);
        Audio.SetEndpointName(r.ID, restore ? "CABLE Input" : RenderName);
        O.Renamed = !restore; Program.Cfg.Save();
        Audio.ForgetNames(); ForgetDevices();
        return restore ? "이름을 원래대로 (CABLE Output · CABLE Input)" : $"이름: {CaptureName} (마이크) · {RenderName} (스피커)";
    }

    // ───────────────────────── 엔진 ─────────────────────────

    const int Rate = 48000;
    static readonly WaveFormat Fmt = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);

    sealed class Input
    {
        public string Id; public WasapiCapture Cap; public BufferedWaveProvider Buf; public ISampleProvider Chain; public Meter Meter; public float Gain = 1; public bool Muted;
    }
    sealed class Output
    {
        public string Id; public WasapiOut Out; public BufferedWaveProvider Buf;
    }

    static readonly List<Input> _ins = new();
    static readonly List<Output> _mons = new();
    static WasapiOut _cableOut;
    static MixingSampleProvider _voice, _board;
    static Tap _tap;
    static WasapiLoopbackCapture _spkCap;   // speaker 모드: 케이블 → 같이 들을 장치
    static VoiceFx _fx;
    static Meter _outMeter;
    static System.Threading.Timer _watch;
    public static bool Running { get; private set; }

    /// <summary>시작할 때 (Program): 저장된 모드로 엔진 · 기본 장치</summary>
    public static void Start()
    {
        // 장치 이름을 처음 읽는 데 1~2초 걸려서 (장치 수에 따라) 창이 뜨는 것을 막지 않게 뒤에서. 이때 이름 캐시도 채워진다
        Task.Run(() =>
        {
            try
            {
                if (O.Mode != "off" && CableInstalled) ApplyDefaults("off");
                Restart();
                Status();
            }
            catch (Exception ex) { Log.Write("마이크 믹서 시작: " + ex.Message); }
        });
        // 장치가 빠졌다 다시 꽂히거나 오류로 멈추면 다시 만든다
        _watch ??= new System.Threading.Timer(_ => Watchdog(), null, 5000, 5000);
    }

    /// <summary>끝낼 때: 엔진 멈춤 + DeckNow 가 바꾼 기본 재생 장치를 되돌림 (DeckNow 가 꺼져 있는 동안 PC 소리가 사라지지 않게).
    /// 기본 녹음 장치(DeckNow 마이크)는 그대로 — 다음에 켜면 다시 이어짐</summary>
    public static void Shutdown()
    {
        _watch?.Dispose(); _watch = null;
        Stop();
        try
        {
            var r = CableRender();
            if (r != null && O.Mode == "speaker") { RestorePlayback(r); Program.Cfg.Save(); }
        }
        catch { }
    }

    static int _restartPending;
    static DateTime _lastAuto;
    static void Watchdog()
    {
        if (_busy != null) return;
        bool want = O.Mode != "off" && CableInstalled;
        bool broken = _engineError != null || want != Running;
        if (!broken) return;
        // 계속 실패하는 장치면 20초에 한 번만 다시 시도 (기록이 넘치지 않게)
        if (_engineError != null && (DateTime.UtcNow - _lastAuto).TotalSeconds < 20) return;
        _lastAuto = DateTime.UtcNow;
        if (Interlocked.Exchange(ref _restartPending, 1) == 1) return;
        try { Restart(); } finally { _restartPending = 0; }
    }

    public static void Restart()
    {
        lock (_gate)
        {
            StopLocked();
            _engineError = null;
            if (O.Mode == "off") return;
            var r = CableRender();
            if (r == null || CableCapture() == null) return;
            try
            {
                if (O.Mode == "mic") BuildMic(r);
                else BuildSpeaker(r);
                Running = true;
            }
            catch (Exception ex)
            {
                _engineError = ex.Message;
                Log.Write("마이크 믹서: " + ex.Message);
                StopLocked();
                _engineError = ex.Message;
            }
        }
    }

    public static void Stop() { lock (_gate) StopLocked(); }

    static void StopLocked()
    {
        Running = false;
        foreach (var i in _ins) { try { i.Cap.StopRecording(); } catch { } try { i.Cap.Dispose(); } catch { } }
        _ins.Clear();
        try { _cableOut?.Stop(); _cableOut?.Dispose(); } catch { }
        _cableOut = null;
        try { _spkCap?.StopRecording(); _spkCap?.Dispose(); } catch { }
        _spkCap = null;
        foreach (var m in _mons) { try { m.Out.Stop(); m.Out.Dispose(); } catch { } }
        _mons.Clear();
        _voice = _board = null; _tap = null; _outMeter = null;
        DisposeBoard();
    }

    static Output AddMonitor(string id, WaveFormat fmt)
    {
        MMDevice d;
        try { d = En.GetDevice(id); if (d.State != DeviceState.Active) return null; } catch { return null; }
        var buf = new BufferedWaveProvider(fmt) { BufferDuration = TimeSpan.FromMilliseconds(500), DiscardOnBufferOverflow = true, ReadFully = true };
        var o = new WasapiOut(d, AudioClientShareMode.Shared, true, 40);
        o.Init(buf);
        o.PlaybackStopped += (s, e) => { if (e.Exception != null) _engineError = "출력 장치 멈춤: " + e.Exception.Message; };
        o.Play();
        var m = new Output { Id = id, Out = o, Buf = buf };
        _mons.Add(m);
        return m;
    }

    static void BuildMic(MMDevice cableRender)
    {
        _voice = new MixingSampleProvider(Fmt) { ReadFully = true };
        _board = new MixingSampleProvider(Fmt) { ReadFully = true };
        _fx = new VoiceFx(Rate);
        _fx.Set(FxOf(O.Fx));
        foreach (var vi in O.Inputs)
        {
            MMDevice d;
            try { d = En.GetDevice(vi.Id); if (d.State != DeviceState.Active) continue; } catch { continue; }
            var cap = new WasapiCapture(d, true, 20);
            var cf = Std(cap.WaveFormat);
            var buf = new BufferedWaveProvider(cf) { BufferDuration = TimeSpan.FromMilliseconds(400), DiscardOnBufferOverflow = true, ReadFully = true };
            int maxBytes = cf.AverageBytesPerSecond / 1000 * 120;   // 120ms 이상 쌓이면 버린다 (장치 시계 차이로 지연이 늘지 않게)
            cap.DataAvailable += (s, e) =>
            {
                if (buf.BufferedBytes > maxBytes) buf.ClearBuffer();
                buf.AddSamples(e.Buffer, 0, e.BytesRecorded);
            };
            var input = new Input { Id = vi.Id, Cap = cap, Buf = buf, Gain = vi.Gain / 100f, Muted = vi.Muted };
            cap.RecordingStopped += (s, e) => { if (e.Exception != null) _engineError = "마이크 멈춤: " + e.Exception.Message; };
            ISampleProvider sp = buf.ToSampleProvider();
            sp = ToStereo(sp);
            if (sp.WaveFormat.SampleRate != Rate) sp = new WdlResamplingSampleProvider(sp, Rate);
            input.Meter = new Meter(sp, () => input.Muted ? 0 : input.Gain);
            input.Chain = input.Meter;
            _ins.Add(input);
            _voice.AddMixerInput(input.Chain);
            cap.StartRecording();
        }
        // 마이크들 → 음성 변조 → 케이블 (사운드보드는 Tap 에서 더함)
        var fxOut = new FxProvider(_voice, _fx);
        var monIds = O.Monitors.ToList();
        _monDefaultId = DefaultId(DataFlow.Render, Role.Multimedia);
        if (O.MonitorDefault && _monDefaultId != null && !IsCableIdAny(_monDefaultId) && !monIds.Contains(_monDefaultId)) monIds.Add(_monDefaultId);
        foreach (var id in monIds) AddMonitor(id, Fmt);
        // '내 목소리도 듣기'는 Windows 기본 재생 장치로는 보내지 않는다: OBS 데스크톱 오디오 · Discord 화면 공유가 그 장치를 녹음해
        // 마이크로 한 번, 스피커로 한 번 = 목소리가 두 번(울려) 들리기 때문. 사운드보드는 그대로 보냄
        var voiceTo = monIds.Select(id => id != _monDefaultId).ToArray();
        _tap = new Tap(fxOut, _board, _mons.Select(m => m.Buf).ToArray(), voiceTo);
        Retune();
        _outMeter = new Meter(_tap, () => 1f);
        _cableOut = new WasapiOut(cableRender, AudioClientShareMode.Shared, true, 30);
        _cableOut.Init(_outMeter);
        _cableOut.PlaybackStopped += (s, e) => { if (e.Exception != null) _engineError = "케이블 출력 멈춤: " + e.Exception.Message; };
        _cableOut.Play();
        Log.Write($"TapDeck 마이크: 마이크 {_ins.Count}개 · 같이 듣기 {_mons.Count}개 · 변조 {O.Fx}");
    }

    static void BuildSpeaker(MMDevice cableRender)
    {
        if (O.Monitors.Count == 0) { Log.Write("폰/태블릿 스피커 모드 (PC 에서 같이 듣기 없음)"); return; }
        _spkCap = new WasapiLoopbackCapture(cableRender);
        var f = Std(_spkCap.WaveFormat);
        foreach (var id in O.Monitors) AddMonitor(id, f);
        int maxBytes = f.AverageBytesPerSecond / 1000 * 150;
        _spkCap.DataAvailable += (s, e) =>
        {
            foreach (var m in _mons) { if (m.Buf.BufferedBytes > maxBytes) m.Buf.ClearBuffer(); m.Buf.AddSamples(e.Buffer, 0, e.BytesRecorded); }
        };
        _spkCap.RecordingStopped += (s, e) => { if (e.Exception != null) _engineError = "케이블 캡처 멈춤: " + e.Exception.Message; };
        _spkCap.StartRecording();
        Log.Write($"폰/태블릿 스피커 모드 · PC 에서 같이 듣기 {_mons.Count}개");
    }

    /// <summary>음량 · 음소거 · 변조만 바뀜: 엔진을 다시 만들지 않는다</summary>
    static void Retune()
    {
        lock (_gate)
        {
            foreach (var i in _ins)
            {
                var vi = O.Inputs.FirstOrDefault(x => x.Id == i.Id);
                if (vi != null) { i.Gain = vi.Gain / 100f; i.Muted = vi.Muted; }
            }
            _fx?.Set(FxOf(O.Fx));
            if (_tap != null)
            {
                _tap.VoiceGain = O.MicVolume / 100f;
                _tap.BoardGain = O.BoardToCable ? O.BoardVolume / 100f : 0f;
                _tap.MonitorVoice = O.MonitorSelf;
            }
        }
    }

    /// <summary>WAVEFORMATEXTENSIBLE → 같은 바이트의 보통 형식 (NAudio 변환기가 알아보게)</summary>
    static WaveFormat Std(WaveFormat f) => f is WaveFormatExtensible x ? x.ToStandardWaveFormat() : f;

    static ISampleProvider ToStereo(ISampleProvider sp) => sp.WaveFormat.Channels switch
    {
        1 => new MonoToStereoSampleProvider(sp),
        2 => sp,
        _ => new FirstTwo(sp),
    };

    /// <summary>레벨 (0~1): 입력 id → 레벨 · "out" = 케이블로 나가는 소리</summary>
    public static Dictionary<string, double> Levels()
    {
        var d = new Dictionary<string, double>();
        lock (_gate)
        {
            foreach (var i in _ins) d[i.Id] = i.Meter?.Take() ?? 0;
            if (_outMeter != null && Running) d["out"] = _outMeter.Take();
        }
        return d;
    }

    // ───────────────────────── 사운드보드 ─────────────────────────

    static readonly List<AudioFileReader> _boardSounds = new();

    /// <summary>Audio.Play 가 부름: mic 모드면 사운드보드를 케이블(+같이 듣기)로 섞는다. 처리했으면 true</summary>
    public static bool TryPlay(AudioFileReader r, string device)
    {
        if (!Running || O.Mode != "mic" || _board == null) return false;
        bool wantCable = string.IsNullOrEmpty(device) || device.Equals("decknow", StringComparison.OrdinalIgnoreCase) || IsCableId(device)
            || device.Equals("tapdeck", StringComparison.OrdinalIgnoreCase) || device.Contains(CaptureName, StringComparison.OrdinalIgnoreCase) || device.Contains(Program.OldName, StringComparison.OrdinalIgnoreCase) || device.Contains("CABLE", StringComparison.OrdinalIgnoreCase);
        if (!wantCable) return false;
        ISampleProvider sp = new DisposeAtEnd(r);
        sp = ToStereo(sp);
        if (sp.WaveFormat.SampleRate != Rate) sp = new WdlResamplingSampleProvider(sp, Rate);
        lock (_boardSounds) _boardSounds.Add(r);
        _board.AddMixerInput(sp);
        return true;
    }

    public static int StopBoard()
    {
        var b = _board; if (b == null) return 0;
        int n = b.MixerInputs.Count();
        b.RemoveAllMixerInputs();
        DisposeBoard();
        return n;
    }

    static void DisposeBoard()
    {
        AudioFileReader[] l;
        lock (_boardSounds) { l = _boardSounds.ToArray(); _boardSounds.Clear(); }
        foreach (var r in l) try { r.Dispose(); } catch { }
    }

    /// <summary>파일이 끝나면 닫는다 (믹서는 끝난 입력을 스스로 뺀다)</summary>
    sealed class DisposeAtEnd : ISampleProvider
    {
        readonly AudioFileReader _r; bool _done;
        public DisposeAtEnd(AudioFileReader r) { _r = r; }
        public WaveFormat WaveFormat => _r.WaveFormat;
        public int Read(float[] buf, int off, int count)
        {
            if (_done) return 0;
            int n;
            try { n = _r.Read(buf, off, count); } catch { n = 0; }
            if (n < count) { _done = true; lock (_boardSounds) _boardSounds.Remove(_r); try { _r.Dispose(); } catch { } }
            return n;
        }
    }

    // ───────────────────────── 음성 변조 프리셋 ─────────────────────────

    public static readonly (string key, string name, VoiceFxParams p)[] Presets =
    {
        ("high", "높은 목소리 (다람쥐)", new VoiceFxParams { Pitch = 7 }),
        ("low", "낮은 목소리", new VoiceFxParams { Pitch = -5, LowCut = 60 }),
        ("monster", "괴물", new VoiceFxParams { Pitch = -9, Drive = 30, Reverb = 25, Gain = 110 }),
        ("robot", "로봇", new VoiceFxParams { Robot = 100, RobotHz = 60, Reverb = 10 }),
        ("alien", "외계인", new VoiceFxParams { Pitch = 4, Robot = 55, RobotHz = 420, Echo = 15, EchoMs = 120, EchoFeedback = 30 }),
        ("radio", "무전기", new VoiceFxParams { LowCut = 500, HighCut = 2800, Drive = 45, Gain = 120 }),
        ("phone", "전화", new VoiceFxParams { LowCut = 300, HighCut = 3400, Drive = 10, Gain = 115 }),
        ("cave", "동굴", new VoiceFxParams { Reverb = 70, Echo = 25, EchoMs = 260, EchoFeedback = 30 }),
        ("echo", "메아리", new VoiceFxParams { Echo = 45, EchoMs = 380, EchoFeedback = 45 }),
    };

    public static VoiceFxParams FxOf(string key) =>
        key == "custom" ? (O.Custom ?? new VoiceFxParams()) : Presets.FirstOrDefault(p => p.key == key).p ?? new VoiceFxParams();

    // ───────────────────────── 오디오 블록 ─────────────────────────

    /// <summary>레벨 측정 + 게인 (0~2)</summary>
    sealed class Meter : ISampleProvider
    {
        readonly ISampleProvider _src; readonly Func<float> _gain; float _peak;
        public Meter(ISampleProvider src, Func<float> gain) { _src = src; _gain = gain; }
        public WaveFormat WaveFormat => _src.WaveFormat;
        public int Read(float[] buf, int off, int count)
        {
            int n = _src.Read(buf, off, count);
            float g = _gain(), pk = 0;
            for (int i = off; i < off + n; i++) { float v = buf[i] * g; buf[i] = v; float a = Math.Abs(v); if (a > pk) pk = a; }
            if (pk > _peak) _peak = pk;
            return n;
        }
        /// <summary>마지막으로 읽은 뒤의 최고 레벨 (읽으면 줄어듦)</summary>
        public double Take() { float p = _peak; _peak *= 0.5f; return Math.Min(1, p); }
    }

    /// <summary>채널이 3개 이상인 마이크(배열 마이크): 앞 두 채널만</summary>
    sealed class FirstTwo : ISampleProvider
    {
        readonly ISampleProvider _s; readonly int _ch; float[] _tmp = Array.Empty<float>();
        public FirstTwo(ISampleProvider s) { _s = s; _ch = s.WaveFormat.Channels; WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(s.WaveFormat.SampleRate, 2); }
        public WaveFormat WaveFormat { get; }
        public int Read(float[] buf, int off, int count)
        {
            int frames = count / 2;
            if (_tmp.Length < frames * _ch) _tmp = new float[frames * _ch];
            int n = _s.Read(_tmp, 0, frames * _ch) / _ch;
            for (int i = 0; i < n; i++) { buf[off + i * 2] = _tmp[i * _ch]; buf[off + i * 2 + 1] = _tmp[i * _ch + 1]; }
            return n * 2;
        }
    }

    sealed class FxProvider : ISampleProvider
    {
        readonly ISampleProvider _s; readonly VoiceFx _fx;
        public FxProvider(ISampleProvider s, VoiceFx fx) { _s = s; _fx = fx; }
        public WaveFormat WaveFormat => _s.WaveFormat;
        public int Read(float[] buf, int off, int count) { int n = _s.Read(buf, off, count); _fx.Process(buf, off, n); return n; }
    }

    /// <summary>케이블로 나가는 소리 = 목소리 × VoiceGain + 사운드보드 × BoardGain. 같이 듣기 장치에는 사운드보드(+목소리) 를 복사.
    /// 시계는 케이블 출력이 당겨 가는 속도 하나 → 같이 듣기는 버퍼로 맞춘다</summary>
    sealed class Tap : ISampleProvider
    {
        readonly ISampleProvider _voice, _board; readonly BufferedWaveProvider[] _mon; readonly bool[] _voiceTo;
        float[] _b = Array.Empty<float>(), _m = Array.Empty<float>(), _mv = Array.Empty<float>(); byte[] _bytes = Array.Empty<byte>(), _bytesV = Array.Empty<byte>();
        public volatile float VoiceGain = 1, BoardGain = 1; public volatile bool MonitorVoice;
        /// <summary>voiceTo[i]: 같이 듣기 장치 i 에 내 목소리도 보내도 되는지 (기본 재생 장치는 false)</summary>
        public Tap(ISampleProvider voice, ISampleProvider board, BufferedWaveProvider[] mon, bool[] voiceTo) { _voice = voice; _board = board; _mon = mon; _voiceTo = voiceTo; }
        public WaveFormat WaveFormat => Fmt;
        public int Read(float[] buf, int off, int count)
        {
            _voice.Read(buf, off, count);
            if (_b.Length < count) { _b = new float[count]; _m = new float[count]; _mv = new float[count]; }
            _board.Read(_b, 0, count);
            float vg = VoiceGain, bg = BoardGain;
            bool self = MonitorVoice;
            for (int i = 0; i < count; i++)
            {
                float v = buf[off + i], b = _b[i];
                _m[i] = b;
                _mv[i] = self ? v + b : b;
                buf[off + i] = Math.Clamp(v * vg + b * bg, -1f, 1f);
            }
            if (_mon.Length > 0)
            {
                int nb = count * 4;
                if (_bytes.Length < nb) { _bytes = new byte[nb]; _bytesV = new byte[nb]; }
                Buffer.BlockCopy(_m, 0, _bytes, 0, nb);
                Buffer.BlockCopy(_mv, 0, _bytesV, 0, nb);
                for (int k = 0; k < _mon.Length; k++)
                {
                    var m = _mon[k];
                    if (m.BufferedDuration.TotalMilliseconds > 150) m.ClearBuffer();
                    m.AddSamples(k < _voiceTo.Length && _voiceTo[k] ? _bytesV : _bytes, 0, nb);
                }
            }
            return count;
        }
    }
}
