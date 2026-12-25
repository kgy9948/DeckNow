using System.Security.Cryptography;
using System.Text.Json;

namespace PcLink;

/// <summary>페어링된 기기</summary>
public sealed class PairedDevice
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string TokenHash { get; set; } = "";
    public DateTime Paired { get; set; }
    public DateTime LastSeen { get; set; }
}

/// <summary>%APPDATA%\PCLink\config.json</summary>
public sealed class HostConfig
{
    public string HostId { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string HostName { get; set; } = Environment.MachineName;
    public int Port { get; set; } = 48101;
    public int DiscoveryPort { get; set; } = 48100;
    public List<PairedDevice> Devices { get; set; } = new();
    /// <summary>전원 끄기/다시 시작을 원격으로 허용</summary>
    public bool AllowPowerOff { get; set; } = true;
    /// <summary>덱 버튼의 '명령 실행'(셸) 동작 허용</summary>
    public bool AllowCommands { get; set; } = false;
    public string FfmpegPath { get; set; } = "";
    public string ReplayLiteApiFile { get; set; } = "";
    public string MoonlightHostName { get; set; } = "";
    /// <summary>PC 창 테마 (ReNow 와 같은 12종 이름 · 자동 따라가기면 밝은 쪽/어두운 쪽 기준 이름)</summary>
    public string Theme { get; set; } = "심플 다크";
    /// <summary>창 글꼴: 시스템에 설치된 글꼴 이름 ("" = 테마 기본) · 서브 모니터 · 덱 편집에도</summary>
    public string FontFamily { get; set; } = "";
    /// <summary>창 글꼴 크기 (퍼센트, 80~150 · 100 = 테마 기본)</summary>
    public int FontSizePercent { get; set; } = 100;
    /// <summary>언어: auto(Windows 표시 언어) · ko · en</summary>
    public string Language { get; set; } = "auto";
    /// <summary>태블릿에서 받은 파일을 저장할 폴더 (비우면 문서\DeckNow\받은 파일)</summary>
    public string ReceiveDir { get; set; } = "";
    public string ObsUrl { get; set; } = "ws://127.0.0.1:4455";
    public string ObsPassword { get; set; } = "";
    /// <summary>기능별 허용 (없으면 기본값 = 켬)</summary>
    public Dictionary<string, bool> Features { get; set; } = new();
    /// <summary>설치하지 않고 쓰는 Now 앱의 위치 (켜져 있을 때 본 곳 · NowApps.cs)</summary>
    public Dictionary<string, string> NowAppPaths { get; set; } = new();
    /// <summary>화면 스트리밍 인코더 설정 (ReNow 와 같은 선택지)</summary>
    public StreamOptions Stream { get; set; } = new();
    /// <summary>성능 프리셋 (고효율 · 효율 · 균형 · 성능 · 고성능 · 최고 · 사용자 지정)</summary>
    public ResourceOptions Resources { get; set; } = new();
    /// <summary>Windows 시작 시: off · normal · admin(UAC 창) · task(관리자, UAC 없음)</summary>
    public string StartupMode { get; set; } = "off";
    /// <summary>Windows 시작 시 실행됐을 때: notify(최소화 · 백그라운드 알림) · quiet(최소화 · 알림 없음) · window(창 열기)</summary>
    public string StartupView { get; set; } = "notify";
    /// <summary>시스템(Windows) 밝은/어두운 테마를 따라 PC 창 테마를 바꿈</summary>
    public bool ThemeFollowSystem { get; set; } = true;
    /// <summary>DeckNow 를 끄면 가상 모니터도 끈다</summary>
    public bool VdOffOnExit { get; set; } = true;
    /// <summary>태블릿이 이 시간(분) 동안 안 쓰면 가상 모니터를 끈다 (0 = 안 끔)</summary>
    public int VdIdleOffMinutes { get; set; } = 15;
    /// <summary>처음 실행: 초기 설정을 마치기 전까지 true (예전 설정 파일엔 없음 = false)</summary>
    public bool SetupPending { get; set; } = false;
    /// <summary>서브 모니터 모드: PC 의 보조 모니터에 덱 · PC 상태 · 믹서 · 시계를 전체 화면으로 (태블릿 없이)</summary>
    public SubMonitorOptions SubMonitor { get; set; } = new();
    /// <summary>(예전 설정 · 쓰지 않음) 업데이트 확인 · GitHub 버튼은 늘 빌드에 넣은 저장소(UpdateCheck.Repo)</summary>
    public string GitHubRepo { get; set; } = "";
    /// <summary>시작할 때 GitHub 에서 새 버전 확인 (하루 한 번)</summary>
    public bool AutoUpdateCheck { get; set; } = true;
    /// <summary>업데이트한 뒤 다시 켜기</summary>
    [System.Text.Json.Serialization.JsonPropertyName("update.relaunch")] public bool Relaunch { get; set; } = true;
    /// <summary>앱을 켤 때 부팅 애니메이션 보기</summary>
    public bool BootAnim { get; set; } = true;
    /// <summary>폰 · 태블릿이 페어링(연결)하려고 할 때 PC 에 알림 (PIN 함께 표시)</summary>
    public bool NotifyPairing { get; set; } = true;
    /// <summary>이미 페어링한 기기가 한동안(10분) 없다가 다시 연결되면 알림</summary>
    public bool NotifyConnect { get; set; } = false;
    /// <summary>마이크 · 사운드보드 · 가상 케이블 'DeckNow' (VB-CABLE) · 음성 변조</summary>
    public VoiceOptions Voice { get; set; } = new();
    public DateTime LastUpdateCheckUtc { get; set; }
    /// <summary>실험실 켜기/끄기 ("lab.이름" → 켬). 없으면 꺼짐 (Labs.cs)</summary>
    public Dictionary<string, bool> Labs { get; set; } = new();
    /// <summary>실험실 '기기가 멀어지면 PC 잠금': 폰 · 태블릿 소식이 끊긴 뒤 잠글 때까지 초</summary>
    public int LabAutoLockSeconds { get; set; } = 90;
    public DateTime LabLastBackupUtc { get; set; }
    /// <summary>실험실 'PC 잠들지 않게': 화면 꺼짐도 막기</summary>
    public bool LabKeepDisplay { get; set; }
    /// <summary>UPnP 로 공유기 포트(TCP Port) 자동 열기 — 인터넷에서 연결 (기본 꺼짐, Upnp.cs)</summary>
    public bool UpnpEnabled { get; set; }

    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    public static string Dir
    {
        get
        {
            var d = BootAgent.ConfigDirOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PCLink" + Program.Profile);
            Directory.CreateDirectory(d);
            return d;
        }
    }
    static string FilePath => Path.Combine(Dir, "config.json");
    readonly object _lock = new();

    public static HostConfig Load()
    {
        var (c0, from) = SafeFile.Read(FilePath, s => JsonSerializer.Deserialize<HostConfig>(s, Opt) is { } x ? x.Whole() : null);
        if (c0 != null)
        {
            c0.Theme = PcLink.UI.Theme.Canon(c0.Theme);   // 예전 이름 (모던 → 심플)
            if (from == SafeFile.From.Ok) return c0;
            Log.Write("설정 파일을 읽지 못해 남겨 둔 사본을 씀 (" + from + ")");
            if (from == SafeFile.From.Backup) { Repaired = "설정 파일이 깨져 있어 따로 남겨 둔 설정을 썼습니다. 페어링한 기기는 그대로입니다."; c0.Save(); }
            return c0;
        }
        if (from != SafeFile.From.None)
        {
            Log.Write("설정 읽기 실패 (" + from + ")");
            Repaired = "설정 파일을 읽을 수 없어 처음 설정으로 시작합니다. 폰/태블릿을 다시 페어링해 주세요. 읽지 못한 파일은 설정 폴더에 남겨 두었습니다.";
        }
        var c = new HostConfig { SetupPending = true };
        if (from != SafeFile.From.Locked) c.Save();   // 다른 프로그램이 쥐고 있을 뿐이면 덮어쓰지 않는다
        return c;
    }

    /// <summary>설정 · 덱 파일이 깨져 되돌렸으면 창이 켜진 뒤 한 번 알려 줄 말</summary>
    public static string Repaired;

    /// <summary>파일에 null 로 적힌 칸을 기본값으로 (손으로 고친 파일)</summary>
    HostConfig Whole()
    {
        Devices ??= new(); Devices.RemoveAll(d => d?.TokenHash == null); Features ??= new(); NowAppPaths ??= new(); Labs ??= new(); Stream ??= new(); Resources ??= new(); SubMonitor ??= new(); Voice ??= new();
        if (Port is < 1 or > 65535) Port = 48101;
        if (DiscoveryPort is < 1 or > 65535) DiscoveryPort = 48100;
        return this;
    }

    public void Save()
    {
        lock (_lock)
        {
            string s = null;
            // 다른 스레드가 목록을 고치는 중이면 다시 (기기 · 기능 · 앱 위치)
            for (int i = 0; s == null; i++) try { lock (Devices) s = JsonSerializer.Serialize(this, Opt); } catch (InvalidOperationException) when (i < 20) { Thread.Sleep(5); }
            SafeFile.Write(FilePath, s);
        }
    }
}

/// <summary>PIN 페어링과 토큰 인증</summary>
public sealed class Auth
{
    readonly HostConfig _cfg;
    public string Pin { get; private set; } = "";
    public DateTime PinExpires { get; private set; }
    public event Action Changed;
    int _failures, _locks;
    DateTime _lockedUntil, _lastFail, _seenSaved = DateTime.Now;
    readonly object _pinLock = new();

    public Auth(HostConfig cfg) { _cfg = cfg; NewPin(); }

    public void NewPin()
    {
        Pin = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        PinExpires = DateTime.Now.AddMinutes(10);
        // 개발/자동 테스트 전용(--dev): 테스트 프로필 폴더에 PIN 기록
        if (Program.Dev) try { File.WriteAllText(Path.Combine(HostConfig.Dir, "dev-pin.txt"), Pin); } catch { }
        Changed?.Invoke();
    }

    static string Hash(string token) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));

    /// <summary>PC 앞의 사람이 '새 PIN' 을 누름: 잠긴 것도 푼다</summary>
    public void NewPinByUser() { lock (_pinLock) { _failures = _locks = 0; _lockedUntil = default; NewPin(); } }

    /// <summary>
    /// PIN 확인 후 새 토큰 발급. 다섯 번 틀리면 잠그고 PIN 을 바꾼다. 잠그는 시간은 1 · 2 · 4 … 30분으로 늘고, 하루 동안 틀린 적이 없거나 PC 에서 '새 PIN' 을 누르면 처음부터.
    /// 한꺼번에 보내도 하나씩 확인한다
    /// </summary>
    public (bool ok, string token, string error) Pair(string pin, string deviceName)
    {
        lock (_pinLock) return PairOne(pin, deviceName);
    }

    (bool ok, string token, string error) PairOne(string pin, string deviceName)
    {
        var now = DateTime.Now;
        if (now < _lockedUntil) return (false, null, $"PIN 이 여러 번 틀려 잠시 막았습니다. {Math.Max(1, (int)Math.Ceiling((_lockedUntil - now).TotalMinutes))}분 뒤에 하거나 PC 의 TapDeck 창에서 '새 PIN' 을 누르세요");
        if (now > PinExpires) { NewPin(); return (false, null, "PIN이 만료되었습니다. PC 화면의 새 PIN을 입력하세요"); }
        if (!CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(pin ?? ""), System.Text.Encoding.UTF8.GetBytes(Pin)))
        {
            if (now - _lastFail > TimeSpan.FromDays(1)) _failures = _locks = 0;
            _lastFail = now;
            if (++_failures >= 5) { _failures = 0; _lockedUntil = now.AddMinutes(Math.Min(30, 1 << Math.Min(_locks++, 5))); NewPin(); Log.Write("PIN 이 다섯 번 틀려 페어링을 잠시 막음"); }
            ConnectAlerts.PinWrong(deviceName);
            return (false, null, "PIN이 맞지 않습니다");
        }
        _failures = _locks = 0;
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var dev = new PairedDevice { Id = Guid.NewGuid().ToString("N")[..10], Name = ConnectAlerts.Clean(deviceName), TokenHash = Hash(token), Paired = DateTime.Now, LastSeen = DateTime.Now };
        lock (_cfg.Devices) _cfg.Devices.Add(dev);
        _cfg.Save();
        NewPin();   // PIN 은 한 번만 사용
        Log.Write($"페어링: {dev.Name}");
        ConnectAlerts.Paired(dev.Name);
        return (true, token, null);
    }

    public PairedDevice Check(string token)
    {
        if (string.IsNullOrEmpty(token)) return null;
        string h = Hash(token);
        lock (_cfg.Devices)
        {
            var d = _cfg.Devices.FirstOrDefault(x => CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(x.TokenHash), System.Text.Encoding.ASCII.GetBytes(h)));
            if (d != null)
            {
                if (DateTime.Now - d.LastSeen > ConnectAlerts.ReconnectGap) ConnectAlerts.Reconnected(d.Name);
                d.LastSeen = DateTime.Now;
                // '마지막 연결' 이 다시 켠 뒤에도 맞게 가끔 저장
                if (DateTime.Now - _seenSaved > TimeSpan.FromMinutes(30)) { _seenSaved = DateTime.Now; Task.Run(() => { try { _cfg.Save(); } catch { } }); }
            }
            return d;
        }
    }

    public void Unpair(string id)
    {
        lock (_cfg.Devices) _cfg.Devices.RemoveAll(d => d.Id == id);
        _cfg.Save();
        LiveCalls.Drop(id);   // 지금 붙어 있는 리모컨 · 화면 · 소리도 바로 끊는다
        Changed?.Invoke();
    }
}

public static class Log
{
    static readonly object L = new();
    public static readonly List<string> Recent = new();
    public static event Action<string> Line;
    public static string FilePath => Path.Combine(HostConfig.Dir, "host.log");
    public static void Write(string s)
    {
        string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {s}";
        lock (L)
        {
            Recent.Add(line); if (Recent.Count > 200) Recent.RemoveAt(0);
            try { File.AppendAllText(FilePath, line + Environment.NewLine); } catch { }
        }
        Line?.Invoke(line);
    }
}

public sealed class StreamOptions
{
    /// <summary>auto · h264_amf · h264_nvenc · h264_qsv · libx264</summary>
    public string Encoder { get; set; } = "auto";
    /// <summary>0 성능 우선 · 1 균형 · 2 품질 우선</summary>
    public int Preset { get; set; } = 0;
    /// <summary>cbr (일정, 끊김 적음) · vbr (가변, 정지 화면에서 아낌)</summary>
    public string Rate { get; set; } = "cbr";
    /// <summary>키프레임 간격 (초). 짧을수록 깨짐 회복·전환이 빠르고, 길수록 화질이 좋다</summary>
    public double KeySeconds { get; set; } = 1;
    public bool Cursor { get; set; } = true;
    /// <summary>태블릿이 요청할 수 있는 최대값 (PC 부하 제한)</summary>
    public int MaxKbps { get; set; } = 60000;
    public int MaxFps { get; set; } = 120;
    public int MaxWidth { get; set; } = 3840;
}

/// <summary>서브 모니터 모드 설정</summary>
public sealed class SubMonitorOptions
{
    /// <summary>모니터 장치 이름 (예: DISPLAY2) · 비우면 주 모니터가 아닌 첫 모니터</summary>
    public string Monitor { get; set; } = "";
    /// <summary>처음 보여 줄 화면: deck · stats · media · clock</summary>
    public string Page { get; set; } = "deck";
    /// <summary>덱 프리셋 ("" = PC 공용 기본 덱)</summary>
    public string DeckProfile { get; set; } = "";
    /// <summary>DeckNow 가 켜질 때 자동으로 열기 (고른 모니터가 연결되어 있을 때만)</summary>
    public bool AutoOpen { get; set; } = false;
    /// <summary>항상 위 (다른 창이 그 모니터를 덮지 못하게)</summary>
    public bool TopMost { get; set; } = true;
    /// <summary>페이지를 이 초마다 돌아가며 보여 주기 (0 = 끔)</summary>
    public int RotateSeconds { get; set; } = 0;
    /// <summary>위쪽 탭 순서 (비우면 기본 순서 · 빠진 화면은 뒤에)</summary>
    public List<string> Order { get; set; } = new();
    /// <summary>숨긴 화면 (위쪽 탭 · 돌아가며 보기에서 빠짐)</summary>
    public List<string> Hidden { get; set; } = new();
    /// <summary>덱 버튼 글자 글꼴 ("" = DeckNow 글꼴 따라가기)</summary>
    public string DeckFont { get; set; } = "";
    /// <summary>배치 방향: auto (모니터 모양) · landscape · portrait</summary>
    public string Layout { get; set; } = "auto";
    /// <summary>화면 돌리기 (시계 방향 0 · 90 · 180 · 270) — Windows 에서 돌리지 않은 세로 모니터용</summary>
    public int Rotate { get; set; } = 0;
    /// <summary>위쪽 탭 모양: both (늘 아이콘+글자) · hover (고른/올린 탭만 글자) · icon · text</summary>
    public string TabStyle { get; set; } = "both";
    /// <summary>글자 크기 (퍼센트, 80~140)</summary>
    public int TextScale { get; set; } = 100;
    /// <summary>시계 모양: theme · digital · analog · standby · flip · minimal</summary>
    public string ClockStyle { get; set; } = "theme";
    public bool ClockSeconds { get; set; } = true;
    public bool Clock24 { get; set; } = true;
    /// <summary>번인 방지 픽셀 이동: off · weak · normal · strong</summary>
    public string PixelShift { get; set; } = "normal";
    /// <summary>안 만지면 위쪽 탭 숨기기</summary>
    public bool HideTabs { get; set; } = false;
    /// <summary>안 만지고 이만큼(초, 5~20) 지나면 위쪽 탭 숨기기</summary>
    public int HideTabsSeconds { get; set; } = 20;
    /// <summary>탭이 숨는 동안 화면을 위까지 늘려 빈 자리를 채움 (숨긴 상태의 첫 누름은 탭만 다시 띄움)</summary>
    public bool HideTabsFill { get; set; } = false;
    /// <summary>안 만지면 이 분 뒤 어둡게 (0 = 끔)</summary>
    public int DimMinutes { get; set; } = 0;
    /// <summary>어둡게 할 때 남길 밝기 (퍼센트)</summary>
    public int DimLevel { get; set; } = 40;
    /// <summary>안 만지면 이 분 뒤 화면 보호기 (0 = 끔)</summary>
    public int SaverMinutes { get; set; } = 0;
    /// <summary>화면 보호기: clock · black · stars · aurora</summary>
    public string Saver { get; set; } = "clock";
    /// <summary>화면 갱신: smooth · normal · eco</summary>
    public string Refresh { get; set; } = "normal";
    /// <summary>전체 화면 게임 · 영상이 앞에 있으면 갱신을 줄임</summary>
    public bool GameSaver { get; set; } = true;
}

/// <summary>
/// 연결 알림: 폰 · 태블릿이 이 PC 와 페어링하려고 하면 (앱에서 PC 를 고르면) PIN 과 함께 PC 에 알림.
/// /api/pair/hello 는 누구나 부를 수 있으니 알림은 몇 초에 한 번으로 묶는다.
/// </summary>
public static class ConnectAlerts
{
    public static readonly TimeSpan ReconnectGap = TimeSpan.FromMinutes(10);
    static readonly object Gate = new();
    static DateTime _lastIntent = DateTime.MinValue, _lastWrong = DateTime.MinValue;
    static string _lastName = "";

    internal static string Clean(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) return "기기";
        name = new string(name.Where(c => !char.IsControl(c)).ToArray());
        return name.Length > 40 ? name[..40] + "…" : name;
    }

    static void OpenWindow() { try { EventWaitHandle.OpenExisting(Program.ShowEventName).Set(); } catch { } }

    /// <summary>앱에서 이 PC 를 골라 PIN 입력 창을 열었음</summary>
    public static void Intent(string device, string ip)
    {
        if (!Program.Cfg.NotifyPairing) return;
        string n = Clean(device);
        lock (Gate)
        {
            // 같은 기기는 20초에 한 번, 아무 기기나 4초에 한 번 (LAN 의 장난 요청으로 알림이 쏟아지지 않게)
            var now = DateTime.Now;
            if (now - _lastIntent < TimeSpan.FromSeconds(4) || (n == _lastName && now - _lastIntent < TimeSpan.FromSeconds(20))) return;
            _lastIntent = now; _lastName = n;
        }
        var a = Program.Auth;
        if (DateTime.Now > a.PinExpires) a.NewPin();
        Log.Write($"연결 시도: {n} ({ip})");
        Program.Notify($"📱 {n} 이(가) 연결하려고 합니다", $"PIN {a.Pin[..3]} {a.Pin[3..]} 을(를) 앱에 입력하세요 · 눌러서 TapDeck 창 열기", OpenWindow);
    }

    public static void PinWrong(string device)
    {
        if (!Program.Cfg.NotifyPairing) return;
        lock (Gate) { if (DateTime.Now - _lastWrong < TimeSpan.FromSeconds(4)) return; _lastWrong = DateTime.Now; }
        Program.Notify($"📱 {Clean(device)}: PIN 이 맞지 않습니다", "PC 의 TapDeck 창에 보이는 PIN 을 확인하세요 · 눌러서 열기", OpenWindow);
    }

    public static void Paired(string device)
    {
        if (!Program.Cfg.NotifyPairing) return;
        Program.Notify($"📱 {Clean(device)} 연결됨", "이 PC 와 페어링했습니다", OpenWindow);
    }

    public static void Reconnected(string device)
    {
        if (!Program.Cfg.NotifyConnect) return;
        Program.Notify($"📱 {Clean(device)} 연결됨", "페어링한 기기가 다시 연결되었습니다", OpenWindow);
    }
}
