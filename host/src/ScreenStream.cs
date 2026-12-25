using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Net.WebSockets;
using System.Windows.Forms;

namespace PcLink;

/// <summary>
/// 화면 스트리밍: FFmpeg(gfxcapture → 하드웨어 H.264, 초저지연) → Annex-B 를 액세스 유닛(AUD 기준) 단위로 잘라
/// WebSocket 바이너리 메시지 하나에 프레임 하나씩 보낸다. 안드로이드 쪽은 MediaCodec 으로 바로 디코딩.
/// </summary>
public sealed class ScreenStream
{
    readonly HostConfig _cfg;
    public ScreenStream(HostConfig cfg) { _cfg = cfg; }

    public string Ffmpeg
    {
        get
        {
            // SYSTEM 으로 도는 동안(로그인 전)은 관리자만 쓸 수 있는 폴더의 것만
            if (BootAgent.IsAgent)
                return new[] { AppContext.BaseDirectory }.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')).Select(d => { try { return Path.GetFullPath(Path.Combine(d.Trim(), "ffmpeg.exe")); } catch { return ""; } })
                    .FirstOrDefault(p => new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.Windows }.Any(f => p.StartsWith(Environment.GetFolderPath(f) + "\\", StringComparison.OrdinalIgnoreCase)) && File.Exists(p));
            if (!string.IsNullOrEmpty(_cfg.FfmpegPath) && File.Exists(_cfg.FfmpegPath)) return _cfg.FfmpegPath;
            foreach (var dir in new[] { AppContext.BaseDirectory, Path.Combine(AppContext.BaseDirectory, "ffmpeg") }
                     .Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')))
            {
                try { var p = Path.Combine(dir.Trim(), "ffmpeg.exe"); if (File.Exists(p)) return p; } catch { }
            }
            var scoop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "scoop", "apps", "ffmpeg-shared", "current", "bin", "ffmpeg.exe");
            if (File.Exists(scoop)) return scoop;
            scoop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "scoop", "apps", "ffmpeg", "current", "bin", "ffmpeg.exe");
            if (File.Exists(scoop)) return scoop;
            // ReNow 가 자동으로 받아 둔 ffmpeg (%LOCALAPPDATA%\ReNow\ffmpeg) — 새 PC 에서도 ReNow 하나만 받으면 화면 스트리밍이 된다
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach (var brand in new[] { "TapDeck", "DeckNow", "Rewynd", "ReNow", "ReplayLite" })
            {
                var p = Path.Combine(local, brand, "ffmpeg", "ffmpeg.exe");
                if (File.Exists(p)) return p;
            }
            return null;
        }
    }

    public static readonly (string id, string name, bool hw)[] EncoderInfo =
    {
        ("h264_amf", "AMD (AMF) 하드웨어", true), ("h264_nvenc", "NVIDIA (NVENC) 하드웨어", true),
        ("h264_qsv", "Intel (Quick Sync) 하드웨어", true), ("libx264", "CPU (x264, 소프트웨어)", false)
    };
    List<string> _available;
    /// <summary>FFmpeg 를 새로 받은 뒤 인코더를 다시 시험하게</summary>
    public void ResetEncoders() { lock (this) _available = null; }
    /// <summary>이 PC 에서 실제로 돌아가는 H.264 인코더 (한 번씩 시험해 본 결과, 하드웨어 먼저)</summary>
    public List<string> Available
    {
        get
        {
            if (_available != null) return _available;
            lock (this)
            {
                if (_available != null) return _available;
                var list = new List<string>();
                var ff = Ffmpeg;
                if (ff != null)
                {
                    foreach (var enc in new[] { "h264_amf", "h264_nvenc", "h264_qsv" })
                    {
                        try
                        {
                            var psi = new ProcessStartInfo(ff, $"-hide_banner -loglevel error -f lavfi -i color=black:s=640x360:r=30 -frames:v 3 -c:v {enc} -f null -")
                            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
                            using var p = Process.Start(psi);
                            p.StandardError.ReadToEnd();
                            if (p.WaitForExit(8000) && p.ExitCode == 0) list.Add(enc);
                        }
                        catch { }
                    }
                    list.Add("libx264");
                }
                return _available = list;
            }
        }
    }

    /// <summary>지금 쓰는 인코더: 설정에서 고른 것 (이 PC 에서 되면), 아니면 자동 (하드웨어 먼저)</summary>
    public string Encoder
    {
        get
        {
            var av = Available;
            if (av.Count == 0) return "none";
            var want = _cfg.Stream?.Encoder ?? "auto";
            return want != "auto" && av.Contains(want) ? want : av[0];
        }
    }

    public object Options() => new
    {
        options = _cfg.Stream, active = Encoder, ffmpeg = Ffmpeg != null,
        encoders = EncoderInfo.Select(e => new { e.id, e.name, e.hw, available = Available.Contains(e.id) }),
        presets = new[] { "성능 우선 (가장 가벼움·지연 최소)", "균형", "품질 우선" },
        hubs = _hubs.Count, viewers = ActiveViewers
    };

    /// <summary>설정을 바꾸면 돌고 있는 스트림을 모두 다시 시작 (태블릿은 2초 뒤 자동으로 다시 연결)</summary>
    public void SetOptions(StreamOptions o)
    {
        o.Encoder = string.IsNullOrWhiteSpace(o.Encoder) ? "auto" : o.Encoder;
        if (o.Encoder != "auto" && EncoderInfo.All(e => e.id != o.Encoder)) throw new ArgumentException("알 수 없는 인코더: " + o.Encoder);
        o.Preset = Math.Clamp(o.Preset, 0, 2);
        o.Rate = o.Rate == "vbr" ? "vbr" : "cbr";
        o.KeySeconds = Math.Clamp(o.KeySeconds, 0.25, 10);
        o.MaxKbps = Math.Clamp(o.MaxKbps, 1000, 150000);
        o.MaxFps = Math.Clamp(o.MaxFps, 15, 240);
        o.MaxWidth = Math.Clamp(o.MaxWidth, 640, 7680);
        _cfg.Stream = o; _cfg.Save();
        Log.Write($"스트리밍 설정: {o.Encoder} → {Encoder}, 프리셋 {o.Preset}, {o.Rate}, 키프레임 {o.KeySeconds}초, 최대 {o.MaxWidth}px/{o.MaxFps}fps/{o.MaxKbps}kbps");
        StopAll("스트리밍 설정 바뀜");
    }

    public static void StopAll(string why)
    {
        foreach (var h in _hubs.Values) h.Stop(why);
    }

    public sealed record Mon(string device, Rectangle rect, bool primary);

    /// <summary>
    /// 지금 연결된 모니터 (EnumDisplayMonitors 순서 = FFmpeg gfxcapture 의 monitor_idx 순서).
    /// Screen.AllScreens 는 캐시되어 가상 모니터를 켜고 끈 뒤에 늦게 바뀌므로 매번 새로 읽는다.
    /// </summary>
    public static List<Mon> MonitorList()
    {
        var list = new List<Mon>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr hdc, ref RECT r, IntPtr d) =>
        {
            var mi = new MONITORINFOEX { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfoW(h, ref mi))
                list.Add(new Mon(mi.szDevice, Rectangle.FromLTRB(mi.rcMonitor.L, mi.rcMonitor.T, mi.rcMonitor.R, mi.rcMonitor.B), (mi.dwFlags & 1) != 0));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static Rectangle MonitorRect(int idx)
    {
        var s = MonitorList();
        if (s.Count == 0) return Screen.PrimaryScreen.Bounds;
        return (idx >= 0 && idx < s.Count ? s[idx] : s.FirstOrDefault(m => m.primary) ?? s[0]).rect;
    }

    public static object Monitors()
    {
        var virt = new HashSet<string>(VirtualDisplay.List().Where(v => v.attached).Select(v => v.name), StringComparer.OrdinalIgnoreCase);
        return MonitorList().Select((s, i) => (object)new
        {
            index = i, name = s.device.TrimStart('\\', '.'), primary = s.primary, @virtual = virt.Contains(s.device),
            width = s.rect.Width, height = s.rect.Height, x = s.rect.X, y = s.rect.Y
        }).ToList();
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct RECT { public int L, T, R, B; }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    struct MONITORINFOEX
    {
        public int cbSize; public RECT rcMonitor; public RECT rcWork; public int dwFlags;
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, ref RECT r, IntPtr data);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc cb, IntPtr data);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr hMon, ref MONITORINFOEX mi);

    public static int ActiveViewers => _hubs.Values.Sum(h => h.ViewerCount);

    // ─────────────────────────────────────────────────────────────
    //  스트림 허브: 같은 (대상·크기·fps·비트레이트) 를 보는 사람끼리 FFmpeg 하나를 나눠 쓴다.
    //  마지막 키프레임부터의 프레임(GOP)을 들고 있다가 새로 붙는 사람에게 먼저 보내 → 바로 화면이 뜬다.
    //  아무도 안 보면 잠깐(기본 20초) 더 켜 두어, 모니터를 오가며 바꿀 때 FFmpeg 를 다시 켜지 않는다.
    // ─────────────────────────────────────────────────────────────
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Hub> _hubs = new();
    static readonly System.Threading.Timer _reaper = new(_ => Reap(), null, 2000, 2000);

    /// <summary>멈춰 있는(프레임이 안 나오는) 모니터 스트림 목록: 화면 깨우기용 (Nudger)</summary>
    public static List<Rectangle> StalledMonitors()
    {
        var now = DateTime.UtcNow;
        return _hubs.Values.Where(h => h.Alive && !h.T.IsWindow && (now - h.LastFrameAt).TotalMilliseconds > 80).Select(h => h.Rect).Distinct().ToList();
    }
    public static int LingerSeconds = 20;

    static void Reap()
    {
        foreach (var h in _hubs.Values)
        {
            if (h.ViewerCount == 0 && DateTime.UtcNow > h.KeepUntil) { if (_hubs.TryRemove(h.Key, out _)) h.Stop("대기 시간 지남"); }
            // 보는 사람이 있는데 모니터 캡처가 8초 넘게 멈췄다 (전체 화면 게임·해상도 변경 등) → 끊어서 태블릿이 새로 연결하게
            else if (h.ViewerCount > 0 && h.Stalled(8)) h.Stop("프레임이 8초 넘게 멈춤 → 다시 연결");
        }
    }

    /// <summary>켜져 있는 인코더에 성능 프리셋을 다시 적용 (우선순위 · GPU 우선순위 · 코어가 바뀔 때)</summary>
    public static void ReapplyEncoders()
    {
        foreach (var h in _hubs.Values) h.Reapply();
    }

    public sealed record Target(int Monitor, long Hwnd)
    {
        public bool IsWindow => Hwnd != 0;
        public Rectangle Rect => IsWindow ? WindowRect(Hwnd) : MonitorRect(Monitor);
        public string Key => IsWindow ? $"w{Hwnd}" : $"m{Monitor}";
        public string Source => IsWindow ? $"hwnd={Hwnd}" : $"monitor_idx={Monitor}";
    }

    (int w, int h, int fps, int kbps) Fit(Rectangle rect, int w, int h, int fps, int kbps)
    {
        if (rect.Width <= 0 || rect.Height <= 0) rect = new Rectangle(0, 0, 1920, 1080);
        if (w <= 0 && h <= 0) { w = 1280; }
        if (h <= 0) h = (int)Math.Round(w * rect.Height / (double)rect.Width);
        if (w <= 0) w = (int)Math.Round(h * rect.Width / (double)rect.Height);
        // 원본보다 크게 늘리지 않는다 (앱은 '최대 너비'만 보내고, 작은 모니터는 원본 크기로)
        if (w > rect.Width || h > rect.Height) { double k = Math.Min(rect.Width / (double)w, rect.Height / (double)h); w = (int)Math.Round(w * k); h = (int)Math.Round(h * k); }
        var o = _cfg.Stream ?? new StreamOptions();
        var r = Resources.Current;
        int capW = Math.Min(o.MaxWidth, r.MaxWidth), capF = Math.Min(o.MaxFps, r.MaxFps), capK = Math.Min(o.MaxKbps, r.MaxKbps);
        if (w > capW) { h = (int)Math.Round(h * capW / (double)w); w = capW; }
        // 하드웨어 인코더는 16 의 배수 크기에서 가장 안정적 (일부 드라이버는 홀수·애매한 높이에서 아래쪽이 깨짐)
        w = Math.Clamp(w & ~7, 320, 7680); h = Math.Clamp(h & ~7, 180, 4320);
        return (w, h, Math.Clamp(fps, 10, Math.Max(10, capF)), Math.Clamp(kbps, 500, Math.Max(500, capK)));
    }

    Hub GetHub(Target t, int w, int h, int fps, int kbps, bool create = true)
    {
        var rect = t.Rect;
        (w, h, fps, kbps) = Fit(rect, w, h, fps, kbps);
        string key = $"{t.Key}|{w}x{h}|{fps}|{kbps}";
        if (_hubs.TryGetValue(key, out var hub) && hub.Alive)
        {
            if (!hub.Stalled(3)) return hub;
            hub.Stop("프레임이 3초 넘게 멈춤 → 캡처를 새로 시작");
        }
        if (!create) return null;
        lock (_hubs)
        {
            if (_hubs.TryGetValue(key, out hub) && hub.Alive && !hub.Stalled(3)) return hub;
            // 리소스 제한: 동시에 켜는 인코더 개수. 아무도 안 보는(미리 켜 둔) 것부터 끈다
            int max = Resources.Current.MaxStreams;
            foreach (var idle in _hubs.Values.Where(x => x.ViewerCount == 0).OrderBy(x => x.KeepUntil).ToList())
            {
                if (_hubs.Values.Count(x => x.Alive) < max) break;
                if (_hubs.TryRemove(idle.Key, out _)) idle.Stop("리소스 제한 (동시 화면 수)");
            }
            if (_hubs.Values.Count(x => x.Alive) >= max)
                throw new InvalidOperationException($"리소스 제한({Resources.Current.Level}): 화면은 동시에 {max}개까지 볼 수 있습니다");
            hub = new Hub(this, key, t, rect, w, h, fps, kbps);
            _hubs[key] = hub;
            hub.Start();
            return hub;
        }
    }

    /// <summary>모니터 화면을 열 때 모든 모니터를 미리 켜 둔다 (전환이 즉시 되도록)</summary>
    public int Prewarm(int w, int fps, int kbps, int seconds)
    {
        if (Ffmpeg == null) return 0;
        int n = 0;
        for (int i = 0; i < MonitorList().Count && _hubs.Values.Count(x => x.Alive) < Resources.Current.MaxStreams; i++)
        {
            var hub = GetHub(new Target(i, 0), w, 0, fps, kbps);
            hub.KeepUntil = DateTime.UtcNow.AddSeconds(Math.Clamp(seconds, 5, 120)); n++;
        }
        return n;
    }

    /// <summary>지금 켜진 스트림 중 상한을 넘는 것이 있는지 (자동 제한이 낮아졌을 때 다시 열기용)</summary>
    public static bool ExceedsCaps(int maxW, int maxFps, int maxKbps, int maxStreams) =>
        _hubs.Values.Count(h => h.Alive) > maxStreams || _hubs.Values.Any(h => h.Alive && (h.W > maxW || h.Fps > maxFps || h.Kbps > maxKbps));

    public static object HubStatus() => _hubs.Values.Select(h => new { h.Key, viewers = h.ViewerCount, h.Frames, alive = h.Alive }).ToList();

    /// <summary>WebSocket 하나 = 보는 사람 하나. 허브에 붙어서 프레임을 받는다</summary>
    public async Task Serve(WebSocket ws, int monitor, long hwnd, int w, int h, int fps, int kbps, CancellationToken ct)
    {
        if (Ffmpeg == null) { await ws.CloseAsync(WebSocketCloseStatus.InternalServerError, "ffmpeg not found", ct); return; }
        var t = new Target(monitor, hwnd);
        var hub = GetHub(t, w, h, fps, kbps);
        var viewer = new Viewer();
        var rect = hub.Rect;
        await ws.SendAsync(System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new
        {
            type = "info", width = hub.W, height = hub.H, fps = hub.Fps, kbps = hub.Kbps, encoder = Encoder, monitor, hwnd,
            screen = new { rect.X, rect.Y, rect.Width, rect.Height }, warm = hub.Frames > 0
        })), WebSocketMessageType.Text, true, ct);
        hub.Join(viewer);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var recv = Task.Run(async () =>
        {
            var buf = new byte[1024];
            try { while (ws.State == WebSocketState.Open) { var r = await ws.ReceiveAsync(buf, cts.Token); if (r.MessageType == WebSocketMessageType.Close) break; } }
            catch { }
            cts.Cancel();
        });
        long sent = 0;
        try
        {
            await foreach (var au in viewer.Queue.Reader.ReadAllAsync(cts.Token))
            {
                await ws.SendAsync(au, WebSocketMessageType.Binary, true, cts.Token);
                sent++;
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        catch (Exception ex) { Log.Write("화면 스트림 오류: " + ex.Message); }
        finally
        {
            hub.Leave(viewer);
            Log.Write($"화면 보기 끝: {hub.Key} ({sent}프레임 보냄, 남은 시청 {hub.ViewerCount})");
            try { if (ws.State == WebSocketState.Open) await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, hub.Alive ? "bye" : "stream ended", CancellationToken.None); } catch { }
        }
    }

    sealed class Viewer
    {
        // 밀리면(네트워크가 느리면) 중간 프레임 하나만 버리면 그 뒤가 모두 깨지므로,
        // 쌓인 것을 다 버리고 다음 키프레임부터 다시 보낸다 (GOP = 키프레임 간격)
        public readonly System.Threading.Channels.Channel<byte[]> Queue = System.Threading.Channels.Channel.CreateBounded<byte[]>(
            new System.Threading.Channels.BoundedChannelOptions(90) { FullMode = System.Threading.Channels.BoundedChannelFullMode.Wait, SingleReader = true });
        bool _needKey;
        public long Skipped;
        public void RequireKey() => _needKey = true;
        public void Offer(byte[] au, bool key)
        {
            if (_needKey) { if (!key) { Skipped++; return; } _needKey = false; }
            if (!Queue.Writer.TryWrite(au))
            {
                while (Queue.Reader.TryRead(out _)) Skipped++;
                if (key) Queue.Writer.TryWrite(au); else { _needKey = true; Skipped++; }
            }
        }
    }

    sealed class Hub
    {
        readonly ScreenStream _s;
        public readonly string Key; public readonly Target T; public readonly Rectangle Rect;
        public readonly int W, H, Fps, Kbps;
        public DateTime KeepUntil = DateTime.UtcNow.AddSeconds(LingerSeconds);
        public long Frames;
        public bool Alive = true;
        public DateTime LastFrameAt = DateTime.UtcNow;
        readonly List<Viewer> _viewers = new();
        readonly List<byte[]> _gop = new();
        Process _p;
        public int ViewerCount { get { lock (_viewers) return _viewers.Count; } }
        /// <summary>모니터 캡처가 sec 초 넘게 프레임을 못 냈는지 (창 보기는 창이 안 바뀌면 원래 멈춰 있으므로 제외)</summary>
        public bool Stalled(int sec) => Alive && !T.IsWindow && Frames > 0 && (DateTime.UtcNow - LastFrameAt).TotalSeconds > sec;
        public void Reapply()
        {
            try { if (_p != null && !_p.HasExited) Resources.ApplyToEncoder(_p); } catch { }
        }

        public Hub(ScreenStream s, string key, Target t, Rectangle rect, int w, int h, int fps, int kbps)
        { _s = s; Key = key; T = t; Rect = rect; W = w; H = h; Fps = fps; Kbps = kbps; }

        public void Start()
        {
            var psi = new ProcessStartInfo(_s.Ffmpeg, _s.Args(T.Source, W, H, Fps, Kbps)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            Log.Write($"화면 스트림 시작: {Key} ({_s.Encoder})");
            _p = Process.Start(psi);
            Resources.ApplyToEncoder(_p);
            var errTask = _p.StandardError.ReadToEndAsync();
            _ = Task.Run(async () =>
            {
                var stdout = _p.StandardOutput.BaseStream;
                var acc = new MemoryStream(1 << 20);
                var buf = new byte[1 << 16];
                try
                {
                    Task<int> read = null;
                    while (Alive)
                    {
                        read ??= stdout.ReadAsync(buf).AsTask();
                        // 모니터는 Nudger 가 화면을 계속 살짝 바꿔 주므로 시간으로 자르지 않는다 (잘린 프레임 = 화면 깨짐).
                        // 창 하나 보기만 오래(120ms) 멈췄을 때 남은 프레임을 내보낸다.
                        if (T.IsWindow && acc.Length > 0 && await Task.WhenAny(read, Task.Delay(120)) != read)
                        {
                            var pend = acc.GetBuffer(); int plen = (int)acc.Length;
                            if (HasSlice(pend, 0, plen)) Publish(pend.AsSpan(0, plen).ToArray());
                            acc.SetLength(0);
                            continue;
                        }
                        int n = await read; read = null;
                        if (n <= 0) break;
                        acc.Write(buf, 0, n);
                        var data = acc.GetBuffer(); int len = (int)acc.Length;
                        int start = 0;
                        while (true)
                        {
                            int next = FindAud(data, start + 4, len);
                            if (next < 0) break;
                            if (HasSlice(data, start, next)) Publish(data.AsSpan(start, next - start).ToArray());
                            start = next;
                        }
                        if (start > 0) { int rest = len - start; Buffer.BlockCopy(data, start, data, 0, rest); acc.SetLength(rest); }
                        if (acc.Length > 8 << 20) acc.SetLength(0);
                    }
                }
                catch (Exception ex) { Log.Write("화면 스트림 읽기 오류: " + ex.Message); }
                string err = ""; try { err = await errTask; } catch { }
                Log.Write($"화면 스트림 종료: {Key} ({Frames}프레임)" + (string.IsNullOrWhiteSpace(err) ? "" : " : " + err.Trim().Split('\n').Last()));
                Stop(null);
            });
        }

        void Publish(byte[] au)
        {
            Frames++; LastFrameAt = DateTime.UtcNow;
            lock (_viewers)
            {
                bool key = IsKey(au);
                if (key) _gop.Clear();
                if (_gop.Count < 400) _gop.Add(au);
                foreach (var v in _viewers) v.Offer(au, key);
            }
        }

        public void Join(Viewer v)
        {
            lock (_viewers)
            {
                // 마지막 키프레임부터 한꺼번에. 키프레임으로 시작하지 않거나 너무 길면 다음 키프레임부터 받게 한다
                if (_gop.Count > 0 && _gop.Count <= 80 && IsKey(_gop[0])) foreach (var au in _gop) v.Offer(au, IsKey(au));
                else v.RequireKey();
                _viewers.Add(v);
            }
            if (!Alive) v.Queue.Writer.TryComplete();
        }

        public void Leave(Viewer v)
        {
            lock (_viewers) { _viewers.Remove(v); if (_viewers.Count == 0) KeepUntil = DateTime.UtcNow.AddSeconds(Math.Max(LingerSeconds, (KeepUntil - DateTime.UtcNow).TotalSeconds)); }
        }

        public void Stop(string why)
        {
            if (!Alive && why != null) return;
            Alive = false;
            _hubs.TryRemove(new KeyValuePair<string, Hub>(Key, this));
            try { if (_p != null && !_p.HasExited) _p.Kill(); } catch { }
            lock (_viewers) foreach (var v in _viewers) v.Queue.Writer.TryComplete();
            if (why != null) Log.Write($"화면 스트림 정리: {Key} ({why})");
        }

        static bool IsKey(byte[] d)
        {
            for (int i = 0; i + 3 < d.Length; i++)
                if (d[i] == 0 && d[i + 1] == 0 && d[i + 2] == 1)
                {
                    int t = d[i + 3] & 0x1F;
                    if (t == 5 || t == 7) return true;
                    if (t == 1) return false;
                }
            return false;
        }
    }

    // ── 창 하나만 보기 ──
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    public static Rectangle WindowRect(long hwnd)
    {
        if (!IsWindow((IntPtr)hwnd) || !GetWindowRect((IntPtr)hwnd, out var r)) return Rectangle.Empty;
        return Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
    }

    delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, System.Text.StringBuilder s, int n);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr h, int i);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int cmd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);

    /// <summary>화면에 보이는 앱 창 목록 (작업 표시줄에 나오는 것과 비슷하게)</summary>
    public static List<object> Windows()
    {
        var list = new List<object>();
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero) return true;              // GW_OWNER
            if ((GetWindowLongW(h, -20) & 0x80) != 0) return true;                                 // WS_EX_TOOLWINDOW
            if (DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return true; // DWMWA_CLOAKED
            var sb = new System.Text.StringBuilder(256); GetWindowTextW(h, sb, 256);
            if (sb.Length == 0) return true;
            GetWindowRect(h, out var r);
            if (r.R - r.L < 120 || r.B - r.T < 80) return true;
            string exe = ""; try { GetWindowThreadProcessId(h, out uint pid); exe = Process.GetProcessById((int)pid).ProcessName; } catch { }
            if (exe is "TextInputHost" or "ApplicationFrameHost" && sb.ToString() is "Microsoft Text Input Application") return true;
            list.Add(new { hwnd = (long)h, title = sb.ToString(), exe, width = r.R - r.L, height = r.B - r.T, minimized = IsIconic(h) });
            return true;
        }, IntPtr.Zero);
        return list;
    }

    string Args(string source, int w, int h, int fps, int kbps)
    {
        string enc = Encoder;
        var o = _cfg.Stream ?? new StreamOptions();
        int g = Math.Max(1, (int)Math.Round(fps * o.KeySeconds));   // 키프레임 간격 → 새로 붙는 사람이 기다리는 시간·깨짐 회복 시간
        int pr = Math.Clamp(o.Preset, 0, 2);
        bool vbr = o.Rate == "vbr";
        int max = vbr ? kbps * 3 / 2 : kbps;
        string rate = $"-b:v {kbps}k -maxrate {max}k -bufsize {Math.Max(kbps / 2, max / 2)}k";
        string encArgs = enc switch
        {
            "h264_amf" => $"-c:v h264_amf -usage {(pr == 0 ? "ultralowlatency" : "lowlatency")} -quality {new[] { "speed", "balanced", "quality" }[pr]} -latency 1 -rc {(vbr ? "vbr_peak" : "cbr")} {rate} -bf 0 -g {g} -async_depth 1 -aud 1 -header_spacing {g} -forced_idr 1",
            "h264_nvenc" => $"-c:v h264_nvenc -preset {new[] { "p1", "p3", "p5" }[pr]} -tune {(pr == 0 ? "ull" : "ll")} -zerolatency 1 -rc {(vbr ? "vbr" : "cbr")} {rate} -bf 0 -g {g} -forced-idr 1 -bsf:v h264_metadata=aud=insert",
            "h264_qsv" => $"-c:v h264_qsv -preset {new[] { "veryfast", "medium", "slower" }[pr]} -low_delay_brc 1 {rate} -bf 0 -g {g} -bsf:v h264_metadata=aud=insert",
            _ => $"-c:v libx264 -preset {new[] { "ultrafast", "superfast", "veryfast" }[pr]} -tune zerolatency {rate} -bf 0 -g {g} -pix_fmt yuv420p -bsf:v h264_metadata=aud=insert"
        };
        string fmt = enc == "libx264" ? "format=yuv420p" : "format=nv12";
        // AMF 는 -g 만으로는 첫 IDR 하나만 내보낸다 → 중간에 붙거나 프레임을 버린 시청자가 키프레임을 영원히 기다려 화면이 멈췄다.
        // 시간 기준으로 키프레임을 강제한다 (모든 인코더 공통, gfxcapture 는 화면이 안 바뀌면 프레임이 띄엄띄엄이라 시간 기준이 맞다)
        string ks = o.KeySeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        encArgs += $" -force_key_frames \"expr:gte(t,n_forced*{ks})\"";
        return $"-hide_banner -nostdin -loglevel error -filter_complex \"gfxcapture={source}:capture_cursor={(o.Cursor ? 1 : 0)}:max_framerate={fps}:width={w}:height={h}:resize_mode=scale_aspect,hwdownload,format=bgra,{fmt}[v]\" " +
               $"-map \"[v]\" {encArgs} -flush_packets 1 -f h264 pipe:1";
    }

    /// <summary>start 이후 첫 AUD NAL 의 시작 코드 위치</summary>
    static int FindAud(byte[] d, int from, int len)
    {
        for (int i = Math.Max(0, from); i + 4 < len; i++)
        {
            if (d[i] == 0 && d[i + 1] == 0)
            {
                if (d[i + 2] == 1 && (d[i + 3] & 0x1F) == 9) return i > 0 && d[i - 1] == 0 ? i - 1 : i;
                if (d[i + 2] == 0 && d[i + 3] == 1 && (d[i + 4] & 0x1F) == 9) return i;
            }
        }
        return -1;
    }

    /// <summary>AUD 만 있는 빈 유닛은 보내지 않는다</summary>
    static bool HasSlice(byte[] d, int s, int e)
    {
        for (int i = s; i + 3 < e; i++)
            if (d[i] == 0 && d[i + 1] == 0 && d[i + 2] == 1)
            {
                int t = d[i + 3] & 0x1F;
                if (t is 1 or 5 or 7 or 8) return true;
            }
        return false;
    }

    /// <summary>JPEG 스냅샷 (하드웨어 인코더가 없거나 미리보기용)</summary>
    public static byte[] Jpeg(int monitor, int width, int quality)
    {
        var r = MonitorRect(monitor);
        using var full = new Bitmap(r.Width, r.Height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(full)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
        int w = width > 0 ? Math.Min(width, r.Width) : r.Width, h = (int)Math.Round(w * r.Height / (double)r.Width);
        using var small = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(small)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear; g.DrawImage(full, 0, 0, w, h); }
        var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using var ep = new EncoderParameters(1);
        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)Math.Clamp(quality, 20, 95));
        using var ms = new MemoryStream();
        small.Save(ms, codec, ep);
        return ms.ToArray();
    }
}
