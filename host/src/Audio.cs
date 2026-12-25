using System.Diagnostics;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace PcLink;

/// <summary>
/// 앱별 볼륨 믹서 · 출력 장치 바꾸기 · PC 소리를 태블릿으로(루프백) · 사운드보드.
/// </summary>
public static class Audio
{
    static readonly object _lock = new();
    static MMDeviceEnumerator _en;
    static MMDeviceEnumerator En => _en ??= new MMDeviceEnumerator();

    static MMDevice DefaultOut() => En.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);

    sealed record Sess(AudioSessionControl s, string key, string name, int pid, bool system);

    /// <summary>지금 소리 세션들을 앱(실행 파일) 단위로 묶는다</summary>
    static List<Sess> Sessions(MMDevice dev)
    {
        var list = new List<Sess>();
        var sm = dev.AudioSessionManager;
        sm.RefreshSessions();
        var ss = sm.Sessions;
        for (int i = 0; i < ss.Count; i++)
        {
            var s = ss[i];
            try
            {
                if (s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateExpired) continue;
                int pid = (int)s.GetProcessID;
                if (s.IsSystemSoundsSession) { list.Add(new Sess(s, "system", "시스템 소리", 0, true)); continue; }
                string exe = "", name = s.DisplayName;
                try
                {
                    using var p = Process.GetProcessById(pid);
                    exe = p.ProcessName;
                    if (string.IsNullOrWhiteSpace(name) || name.StartsWith("@")) name = Describe(p);
                }
                catch { }
                if (string.IsNullOrWhiteSpace(name)) name = exe.Length > 0 ? exe : "앱 " + pid;
                list.Add(new Sess(s, exe.Length > 0 ? exe.ToLowerInvariant() : "pid" + pid, name, pid, false));
            }
            catch { }
        }
        return list;
    }

    static readonly Dictionary<string, string> _desc = new();
    static string Describe(Process p)
    {
        lock (_desc)
        {
            if (_desc.TryGetValue(p.ProcessName, out var d)) return d;
            try { d = p.MainModule?.FileVersionInfo.FileDescription; } catch { }
            if (string.IsNullOrWhiteSpace(d)) d = p.ProcessName;
            return _desc[p.ProcessName] = d;
        }
    }

    // 장치·세션 목록은 만들기가 느려서(장치가 많으면 1초 이상) 캐시해 두고, 음량·레벨만 매번 읽는다
    sealed class Snap
    {
        public MMDevice Dev; public List<MMDevice> Outs = new(), Mics = new(); public string DefIn;
        public List<Sess> Sess = new(); public DateTime DevAt, SessAt;
    }
    static Snap _snap;
    static int _devBusy;
    static Snap BuildDevices()
    {
        var n = new Snap { Dev = DefaultOut(), DevAt = DateTime.UtcNow };
        n.Outs = En.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active).ToList();
        n.Mics = En.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active).ToList();
        try { n.DefIn = En.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications).ID; } catch { }
        foreach (var d in n.Outs.Concat(n.Mics)) NameOf(d);
        return n;
    }
    static void Adopt(Snap n)
    {
        if (_snap != null && _snap.Dev.ID == n.Dev.ID) { n.Sess = _snap.Sess; n.SessAt = _snap.SessAt; }
        _snap = n;
    }
    /// <summary>캐시된 장치·세션. 장치 목록은 처음만 바로 만들고, 이후엔 뒤에서 새로 만들어 바꿔 끼운다 (느려도 멈추지 않게). _lock 안에서 부른다</summary>
    static Snap Cur(bool sessionsNow = false)
    {
        var now = DateTime.UtcNow;
        if (_snap == null) Adopt(BuildDevices());
        else if ((now - _snap.DevAt).TotalSeconds > 5 && Interlocked.CompareExchange(ref _devBusy, 1, 0) == 0)
        {
            _snap.DevAt = now;
            _ = Task.Run(() =>
            {
                try { var n = BuildDevices(); lock (_lock) Adopt(n); }
                catch (Exception e) { Log.Write("오디오 장치 목록: " + e.Message); }
                finally { _devBusy = 0; }
            });
        }
        if (sessionsNow || (now - _snap.SessAt).TotalMilliseconds > 700) { _snap.Sess = Sessions(_snap.Dev); _snap.SessAt = now; }
        return _snap;
    }
    static readonly Dictionary<string, string> _names = new();
    static string NameOf(MMDevice d) { lock (_names) { if (!_names.TryGetValue(d.ID, out var n)) _names[d.ID] = n = d.FriendlyName; return n; } }

    public static object Mixer()
    {
        lock (_lock)
        {
            var c = Cur();
            var dev = c.Dev;
            var apps = c.Sess.GroupBy(x => x.key).Select(g =>
            {
                var f = g.First();
                float vol = 0, peak = 0; bool mute = true;
                foreach (var x in g)
                {
                    try { vol = Math.Max(vol, x.s.SimpleAudioVolume.Volume); mute &= x.s.SimpleAudioVolume.Mute; peak = Math.Max(peak, x.s.AudioMeterInformation.MasterPeakValue); } catch { }
                }
                bool active = g.Any(x => { try { return x.s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive; } catch { return false; } });
                return new { id = f.key, name = f.name, pid = f.pid, system = f.system, volume = (int)Math.Round(vol * 100), muted = mute, peak = Math.Round(peak, 3), active };
            }).OrderByDescending(a => a.active).ThenBy(a => a.system).ThenBy(a => a.name).ToList();
            var devices = c.Outs.Select(d => new { id = d.ID, name = NameOf(d), @default = d.ID == dev.ID }).ToList();
            return new
            {
                device = NameOf(dev),
                master = new { volume = (int)Math.Round(dev.AudioEndpointVolume.MasterVolumeLevelScalar * 100), muted = dev.AudioEndpointVolume.Mute, peak = Math.Round(dev.AudioMeterInformation.MasterPeakValue, 3) },
                apps, devices,
                mics = c.Mics.Select(d =>
                {
                    float pk = 0; try { pk = d.AudioMeterInformation.MasterPeakValue; } catch { }
                    return new { id = d.ID, name = NameOf(d), @default = d.ID == c.DefIn, muted = d.AudioEndpointVolume.Mute, volume = (int)Math.Round(d.AudioEndpointVolume.MasterVolumeLevelScalar * 100), peak = Math.Round(pk, 3) };
                }).ToList()
            };
        }
    }

    /// <summary>레벨 미터만 (가벼움, 초당 30번 보내기용): m = 전체, a = 앱 id → 레벨, i = 마이크 id → 레벨</summary>
    public static object Levels()
    {
        lock (_lock)
        {
            var c = _snap ?? Cur();
            var a = new Dictionary<string, double>();
            foreach (var x in c.Sess)
            {
                float p = 0; try { p = x.s.AudioMeterInformation.MasterPeakValue; } catch { }
                a[x.key] = Math.Max(a.GetValueOrDefault(x.key), Math.Round(p, 3));
            }
            var i = new Dictionary<string, double>();
            foreach (var d in c.Mics) { try { i[d.ID] = Math.Round(d.AudioMeterInformation.MasterPeakValue, 3); } catch { } }
            double m = 0; try { m = Math.Round(c.Dev.AudioMeterInformation.MasterPeakValue, 3); } catch { }
            return new { type = "lv", m, a, i };
        }
    }

    /// <summary>/ws/mixer: 전체 상태 4번/초 + 레벨 30번/초. 태블릿 믹서가 끊김 없이 움직이도록</summary>
    public static async Task ServeMixer(WebSocket ws, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _ = Task.Run(async () =>
        {
            var b = new byte[256];
            try { while (ws.State == WebSocketState.Open) { var r = await ws.ReceiveAsync(b, cts.Token); if (r.MessageType == WebSocketMessageType.Close) break; } } catch { }
            cts.Cancel();
        });
        var opt = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        async Task Send(object o) => await ws.SendAsync(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(o, opt), WebSocketMessageType.Text, true, cts.Token);
        try
        {
            long tick = 0;
            var sw = Stopwatch.StartNew();
            while (!cts.IsCancellationRequested && ws.State == WebSocketState.Open)
            {
                if (tick % 8 == 0) await Send(new { type = "full", mix = await Task.Run(Mixer) });
                else await Send(Levels());
                tick++;
                long next = tick * 33;
                long wait = next - sw.ElapsedMilliseconds;
                if (wait > 0) await Task.Delay((int)wait, cts.Token); else if (wait < -500) { tick = sw.ElapsedMilliseconds / 33; }
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        catch (Exception e) { Log.Write("믹서 보내기 멈춤: " + e.Message); }
        finally { try { if (ws.State == WebSocketState.Open) await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None); } catch { } }
    }

    /// <summary>앱 볼륨: id = 실행 파일 이름(소문자) 또는 "system". delta 는 지금 값에 더하기</summary>
    public static int SetApp(string id, int? volume, int? delta, bool? mute)
    {
        lock (_lock)
        {
            id = (id ?? "").ToLowerInvariant().Replace(".exe", "");
            var list = Cur().Sess.Where(x => x.key == id).ToList();
            if (list.Count == 0) list = Cur(true).Sess.Where(x => x.key == id).ToList();
            int result = -1;
            foreach (var x in list)
            {
                try
                {
                    var v = x.s.SimpleAudioVolume;
                    if (volume.HasValue || delta.HasValue)
                    {
                        float nv = volume.HasValue ? volume.Value / 100f : v.Volume + delta.Value / 100f;
                        v.Volume = Math.Clamp(nv, 0f, 1f);
                    }
                    if (mute.HasValue) v.Mute = mute.Value;
                    result = (int)Math.Round(v.Volume * 100);
                }
                catch { }
            }
            if (result < 0) throw new ArgumentException("소리를 내는 앱을 찾지 못했습니다: " + id);
            return result;
        }
    }

    /// <summary>앱 음소거를 뒤집고 지금 상태를 돌려줌 (소리를 내는 앱이 아니면 오류)</summary>
    public static bool ToggleApp(string id)
    {
        lock (_lock)
        {
            id = id.ToLowerInvariant();
            var s = Cur().Sess.FirstOrDefault(x => x.key == id) ?? Cur(true).Sess.FirstOrDefault(x => x.key == id);
            bool mute = s == null || !s.s.SimpleAudioVolume.Mute;
            SetApp(id, null, null, mute);
            return mute;
        }
    }

    public static void SetMic(string id, int? volume, bool? mute)
    {
        lock (_lock)
        {
            var c = Cur();
            var d = string.IsNullOrEmpty(id) ? c.Mics.FirstOrDefault(x => x.ID == c.DefIn) ?? En.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications)
                                             : c.Mics.FirstOrDefault(x => x.ID == id) ?? En.GetDevice(id);
            if (volume.HasValue) d.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(volume.Value / 100f, 0, 1);
            if (mute.HasValue) d.AudioEndpointVolume.Mute = mute.Value;
        }
    }

    /// <summary>기본 출력(또는 입력) 장치 바꾸기. id 대신 이름 일부로도 찾는다</summary>
    public static string SetDefault(string idOrName, bool capture = false)
    {
        var flow = capture ? DataFlow.Capture : DataFlow.Render;
        var all = En.EnumerateAudioEndPoints(flow, DeviceState.Active).ToList();
        var d = all.FirstOrDefault(x => x.ID == idOrName) ?? all.FirstOrDefault(x => x.FriendlyName.Contains(idOrName ?? "", StringComparison.OrdinalIgnoreCase));
        if (idOrName == "next")
        {
            var cur = capture ? En.GetDefaultAudioEndpoint(flow, Role.Communications) : DefaultOut();
            int i = all.FindIndex(x => x.ID == cur.ID);
            d = all[(i + 1) % all.Count];
        }
        if (d == null) throw new ArgumentException("장치를 찾지 못했습니다: " + idOrName);
        SetDefaultId(d.ID, Role.Console, Role.Multimedia, Role.Communications);
        return d.FriendlyName;
    }

    /// <summary>기본 장치 지정 (역할별: Console · Multimedia · Communications)</summary>
    public static void SetDefaultId(string id, params Role[] roles)
    {
        var pc = (IPolicyConfig)new CPolicyConfigClient();
        foreach (var r in roles) Marshal.ThrowExceptionForHR(pc.SetDefaultEndpoint(id, (int)r));
        lock (_lock) _snap = null;
    }

    /// <summary>끝점 이름 바꾸기 (Windows 소리 설정의 '이름 바꾸기'와 같은 값 · PKEY_Device_DeviceDesc).
    /// IMMDevice 속성 저장소를 쓰기로 열어 바꾸고 Commit → 레지스트리에 남아 다른 앱(Discord 등)에도 보임. 관리자 권한 필요 없음.
    /// (IPolicyConfig.SetPropertyValue 는 성공을 돌려주지만 이 프로세스 안에서만 바뀌고 저장되지 않음)</summary>
    public static void SetEndpointName(string id, string name)
    {
        var dev = En.GetDevice(id);
        dev.GetPropertyInformation(NAudio.CoreAudioApi.Interfaces.StorageAccessMode.ReadWrite);
        var key = new PropertyKey(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 2);
        var pv = new NAudio.CoreAudioApi.Interfaces.PropVariant { vt = 31 };   // VT_LPWSTR
        IntPtr str = Marshal.StringToCoTaskMemUni(name);
        try
        {
            pv.pointerValue = str;
            dev.Properties.SetValue(key, pv);
            dev.Properties.Commit();
        }
        catch (Exception ex) { throw new InvalidOperationException("장치 이름 바꾸기 실패: " + ex.Message); }
        finally { Marshal.FreeCoTaskMem(str); }
        ForgetNames();
    }

    /// <summary>캐시한 장치 이름 버리기 (이름을 바꾼 뒤)</summary>
    public static void ForgetNames() { lock (_names) _names.Clear(); lock (_lock) _snap = null; }

    // 기본 장치 설정은 Windows 의 공개되지 않은 COM 인터페이스 (Windows 7 이후 계속 같음)
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr f);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int def, IntPtr f);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr a, IntPtr b);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, int def, IntPtr a, IntPtr b);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr p);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr m);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr m);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int fxStore, IntPtr k, IntPtr v);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int fxStore, IntPtr k, IntPtr v);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, int visible);
    }
    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class CPolicyConfigClient { }

    /// <summary>앱 아이콘 (PNG)</summary>
    public static byte[] Icon(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            var path = p.MainModule?.FileName;
            if (path == null) return null;
            using var ic = System.Drawing.Icon.ExtractAssociatedIcon(path);
            using var bmp = ic.ToBitmap();
            using var ms = new MemoryStream();
            bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            return ms.ToArray();
        }
        catch { return null; }
    }

    // ─────────────────────────────────────────────────────────────
    //  PC 소리 → 태블릿 (WASAPI 루프백, 16비트 PCM)
    // ─────────────────────────────────────────────────────────────
    static WasapiLoopbackCapture _cap; static string _capId; static System.Threading.Timer _capWatch;
    static readonly List<System.Threading.Channels.Channel<byte[]>> _listeners = new();
    static WaveFormat _fmt;
    public static int Listeners { get { lock (_listeners) return _listeners.Count; } }

    /// <summary>태블릿 스피커 모드면 DeckNow 케이블(=Windows 기본 재생 장치로 둔 것)을, 아니면 지금 기본 출력을 루프백</summary>
    static void StartCapture()
    {
        string cable = VoiceMix.SpeakerMode ? VoiceMix.CableRenderId : null;
        var dev = cable != null ? En.GetDevice(cable) : DefaultOut();
        _cap = new WasapiLoopbackCapture(dev); _capId = dev.ID; var me = _cap;
        _fmt = _cap.WaveFormat;
        _cap.DataAvailable += (_, e) =>
        {
            if (e.BytesRecorded <= 0) return;
            byte[] pcm = ToPcm16(e.Buffer, e.BytesRecorded, _fmt);
            lock (_listeners) foreach (var l in _listeners) l.Writer.TryWrite(pcm);
        };
        // 장치가 빠지거나 꺼지면 멈춘다: 잠시 뒤 지금 기본 장치로 다시
        _cap.RecordingStopped += (_, e) => { if (e.Exception != null) { Log.Write("소리 캡처 멈춤: " + e.Exception.Message); lock (_listeners) if (_cap == me) _capId = ""; } };
        _cap.StartRecording();
        _capWatch ??= new(_ => WatchCapture()); _capWatch.Change(2000, 2000);
        Log.Write($"PC 소리 보내기 시작 ({_fmt.SampleRate} Hz, {_fmt.Channels}ch{(cable != null ? ", DeckNow 케이블" : "")})");
    }

    /// <summary>듣는 동안 2초마다: Windows 의 기본 출력 장치가 바뀌었거나 캡처가 끊겼으면 새 장치로 (아니면 폰은 조용해진 채로 남는다)</summary>
    static void WatchCapture()
    {
        try
        {
            string want;
            lock (_listeners) { if (_listeners.Count == 0) { _capWatch.Change(Timeout.Infinite, Timeout.Infinite); return; } }
            using (var en = new MMDeviceEnumerator())
                want = VoiceMix.SpeakerMode && VoiceMix.CableRenderId is { } c ? c : en.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia) ? en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).ID : null;
            bool change; lock (_listeners) change = want != null && _listeners.Count > 0 && want != _capId;
            if (change) { Log.Write("PC 소리: 출력 장치가 바뀌어 다시 이음"); RestartCapture(); }
        }
        catch (Exception ex) { Log.Write("소리 장치 확인: " + ex.Message); }
    }

    /// <summary>소리 원본이 바뀜 (태블릿 스피커 모드 켬/끔): 듣는 중이면 캡처만 바꿔 끼운다. 형식이 바뀌면 태블릿이 다시 연결</summary>
    public static void RestartCapture()
    {
        lock (_listeners)
        {
            if (_cap == null && _listeners.Count == 0) return;
            var old = _fmt; var was = _cap; _cap = null;
            try { was?.StopRecording(); was?.Dispose(); } catch { }
            try { StartCapture(); } catch (Exception e) { Log.Write("소리 캡처 다시 시작: " + e.Message); return; }
            if (old != null && (old.SampleRate != _fmt.SampleRate || old.Channels != _fmt.Channels))
                foreach (var l in _listeners) l.Writer.TryComplete();   // 태블릿이 새 형식으로 다시 연결
        }
    }

    static byte[] ToPcm16(byte[] buf, int n, WaveFormat f)
    {
        if (f.Encoding == WaveFormatEncoding.IeeeFloat || (f.Encoding == WaveFormatEncoding.Extensible && f.BitsPerSample == 32))
        {
            int samples = n / 4;
            var o = new byte[samples * 2];
            for (int i = 0; i < samples; i++)
            {
                float v = BitConverter.ToSingle(buf, i * 4);
                short s = (short)Math.Clamp((int)(v * 32767f), short.MinValue, short.MaxValue);
                o[i * 2] = (byte)s; o[i * 2 + 1] = (byte)(s >> 8);
            }
            return o;
        }
        if (f.BitsPerSample == 16) return buf.AsSpan(0, n).ToArray();
        if (f.BitsPerSample == 24)
        {
            int samples = n / 3; var o = new byte[samples * 2];
            for (int i = 0; i < samples; i++) { o[i * 2] = buf[i * 3 + 1]; o[i * 2 + 1] = buf[i * 3 + 2]; }
            return o;
        }
        return Array.Empty<byte>();
    }

    public static async Task ServeAudio(WebSocket ws, CancellationToken ct)
    {
        var ch = System.Threading.Channels.Channel.CreateBounded<byte[]>(new System.Threading.Channels.BoundedChannelOptions(50) { FullMode = System.Threading.Channels.BoundedChannelFullMode.DropOldest });
        lock (_listeners)
        {
            if (_cap == null) StartCapture();
            _listeners.Add(ch);
        }
        try
        {
            await ws.SendAsync(System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new { type = "info", rate = _fmt.SampleRate, channels = _fmt.Channels, bits = 16 })), WebSocketMessageType.Text, true, ct);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _ = Task.Run(async () =>
            {
                var b = new byte[256];
                try { while (ws.State == WebSocketState.Open) { var r = await ws.ReceiveAsync(b, cts.Token); if (r.MessageType == WebSocketMessageType.Close) break; } } catch { }
                cts.Cancel();
            });
            await foreach (var pcm in ch.Reader.ReadAllAsync(cts.Token))
                if (pcm.Length > 0) await ws.SendAsync(pcm, WebSocketMessageType.Binary, true, cts.Token);
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        finally
        {
            lock (_listeners)
            {
                _listeners.Remove(ch);
                if (_listeners.Count == 0 && _cap != null) { try { _cap.StopRecording(); _cap.Dispose(); } catch { } _cap = null; Log.Write("PC 소리 보내기 끝"); }
            }
            try { if (ws.State == WebSocketState.Open) await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None); } catch { }
        }
    }

    // ─────────────────────────────────────────────────────────────
    //  사운드보드: 문서\DeckNow\사운드 폴더의 소리 파일을 PC 에서 재생
    // ─────────────────────────────────────────────────────────────
    public static string SoundDir { get { var d = Path.Combine(Extras.Docs, "사운드"); Directory.CreateDirectory(d); return d; } }
    static readonly string[] SoundExt = { ".mp3", ".wav", ".ogg", ".m4a", ".aac", ".wma", ".flac" };
    static readonly List<(IWavePlayer o, AudioFileReader r)> _playing = new();

    public static List<object> Sounds() => DevDry.On ? DevDry.FakeSounds() :
        Directory.EnumerateFiles(SoundDir).Where(f => SoundExt.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .Select(f => (object)new { name = Path.GetFileName(f), size = new FileInfo(f).Length }).OrderBy(x => ((dynamic)x).name).ToList();

    public static string Play(string name, int volume = 100, string device = null)
    {
        string path = Path.IsPathRooted(name) ? name : Path.Combine(SoundDir, Path.GetFileName(name));
        if (DevDry.Skip("sound " + name)) return Path.GetFileNameWithoutExtension(path);
        if (!File.Exists(path)) throw new FileNotFoundException("소리 파일이 없습니다: " + name);
        var r = new AudioFileReader(path) { Volume = Math.Clamp(volume / 100f, 0f, 1f) };
        // DeckNow 마이크(가상 케이블)가 켜져 있으면: 케이블 + 같이 듣기 장치로 섞는다
        if (VoiceMix.TryPlay(r, device)) return Path.GetFileNameWithoutExtension(path);
        IWavePlayer o;
        if (!string.IsNullOrEmpty(device))
        {
            var d = En.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active).FirstOrDefault(x => x.ID == device || x.FriendlyName.Contains(device, StringComparison.OrdinalIgnoreCase));
            o = d != null ? new WasapiOut(d, AudioClientShareMode.Shared, true, 60) : new WaveOutEvent();
        }
        else o = new WaveOutEvent();
        try { o.Init(r); } catch { o.Dispose(); r.Dispose(); throw; }   // 파일을 붙잡고 있지 않게
        o.PlaybackStopped += (_, _) => { lock (_playing) _playing.RemoveAll(x => x.o == o); try { o.Dispose(); r.Dispose(); } catch { } };
        lock (_playing) _playing.Add((o, r));
        o.Play();
        return Path.GetFileNameWithoutExtension(path);
    }

    public static int StopAll()
    {
        if (DevDry.Skip("sound stop")) return 0;
        List<(IWavePlayer o, AudioFileReader r)> l;
        lock (_playing) l = _playing.ToList();
        foreach (var x in l) try { x.o.Stop(); } catch { }
        return l.Count + VoiceMix.StopBoard();
    }
}
