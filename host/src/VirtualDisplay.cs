using System.Diagnostics;
using System.IO.Compression;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Xml.Linq;

namespace PcLink;

/// <summary>
/// 가상 모니터: Virtual Display Driver (MIT, github.com/VirtualDrivers/Virtual-Display-Driver, IddCx).
///  - 설치: 관리자 권한으로 자기 자신을 다시 실행(--vdd-install) → 고정 버전 zip 다운로드 → SHA-256 확인 → Root\MttVDD 장치 생성 + 드라이버 설치
///  - 개수: 드라이버의 명명된 파이프 \\.\pipe\MTTVirtualDisplayPipe 에 "SETDISPLAYCOUNT n" (관리자 불필요, 드라이버 재시작)
///  - 켜기/끄기·해상도: ChangeDisplaySettingsEx (관리자 불필요)
///  - 사용 가능한 해상도 목록은 C:\VirtualDisplayDriver\vdd_settings.xml (설치 때 현재 사용자에게 수정 권한을 줌)
/// </summary>
public static class VirtualDisplay
{
    public const string DriverVersion = "26.12.3";
    const string ZipUrl = "https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/download/26.12.3/VirtualDisplayDriver-x64.Driver.Only.zip";
    const string ZipSha256 = "9238068c6288e05445381e7bfb111d71e1a554d44f5f9293d5156d181c83c066";
    public const string HardwareId = @"Root\MttVDD";
    public const string ConfDir = @"C:\VirtualDisplayDriver";
    static string SettingsFile => Path.Combine(ConfDir, "vdd_settings.xml");
    static string PkgDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PCLink", "vdd", DriverVersion);
    const string PipeName = "MTTVirtualDisplayPipe";

    /// <summary>설치할 때 넣는 해상도 (태블릿 해상도는 추가할 때 자동으로 더해짐)</summary>
    static readonly (int w, int h)[] DefaultResolutions =
    {
        (1280, 720), (1280, 800), (1600, 900), (1920, 1080), (1920, 1200), (2000, 1200), (2560, 1440), (2560, 1600), (2880, 1800), (3840, 2160)
    };

    static readonly object _gate = new();
    static volatile string _busy;      // 진행 중인 작업 설명
    static volatile string _lastError;

    // ───────────────────────── 상태 ─────────────────────────

    public sealed record VDisplay(string name, bool attached, bool hasMonitor, int width, int height, int hz, int x, int y, int monitorIndex);

    public static object Status()
    {
        var dev = FindDevice();
        bool running = dev != null && Ping();
        var displays = dev != null ? List() : new List<VDisplay>();
        return new
        {
            supported = Environment.OSVersion.Version.Build >= 19041,
            installed = dev != null,
            problem = dev?.problem ?? 0,
            running,
            driverVersion = DriverVersion,
            count = ReadCount(),
            displays,
            resolutions = ReadResolutions().Select(r => new { width = r.w, height = r.h }),
            refreshRates = ReadRefreshRates(),
            busy = _busy,
            error = _lastError
        };
    }

    /// <summary>EnumDisplayDevices 에서 가상 드라이버 소스(\\.\DISPLAYn)만</summary>
    public static List<VDisplay> List()
    {
        var mons = ScreenStream.MonitorList();
        var list = new List<VDisplay>();
        var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
        for (uint i = 0; EnumDisplayDevicesW(null, i, ref dd, 0); i++, dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() })
        {
            if (!IsVdd(dd)) continue;
            bool attached = (dd.StateFlags & 1) != 0;
            var m = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            bool hasMon = EnumDisplayDevicesW(dd.DeviceName, 0, ref m, 0);
            int w = 0, h = 0, hz = 0, x = 0, y = 0;
            if (attached)
            {
                var dm = NewDevMode();
                if (EnumDisplaySettingsW(dd.DeviceName, ENUM_CURRENT_SETTINGS, ref dm)) { w = dm.dmPelsWidth; h = dm.dmPelsHeight; hz = dm.dmDisplayFrequency; x = dm.dmPositionX; y = dm.dmPositionY; }
            }
            int idx = mons.FindIndex(mm => string.Equals(mm.device, dd.DeviceName, StringComparison.OrdinalIgnoreCase));
            list.Add(new VDisplay(dd.DeviceName, attached, hasMon, w, h, hz, x, y, idx));
        }
        return list;
    }

    static bool IsVdd(DISPLAY_DEVICE dd) =>
        (dd.DeviceID ?? "").Contains("MttVDD", StringComparison.OrdinalIgnoreCase) ||
        (dd.DeviceString ?? "").Contains("Virtual Display Driver", StringComparison.OrdinalIgnoreCase);

    public static bool IsVirtual(string deviceName)
    {
        var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
        for (uint i = 0; EnumDisplayDevicesW(null, i, ref dd, 0); i++, dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() })
            if (string.Equals(dd.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase)) return IsVdd(dd);
        return false;
    }

    static bool Ping()
    {
        try
        {
            using var p = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut);
            p.Connect(400);
            var b = Encoding.Unicode.GetBytes("PING");
            p.Write(b, 0, b.Length);
            return true;
        }
        catch { return false; }
    }

    static void PipeCommand(string cmd)
    {
        using var p = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut);
        try { p.Connect(3000); }
        catch (TimeoutException) { throw new InvalidOperationException("가상 모니터 드라이버가 응답하지 않습니다 (장치 관리자에서 'Virtual Display Driver' 상태를 확인하세요)"); }
        var b = Encoding.Unicode.GetBytes(cmd);
        p.Write(b, 0, b.Length);
        p.Flush();
    }

    // ───────────────────────── 설정 파일 ─────────────────────────

    static XDocument LoadXml() => File.Exists(SettingsFile) ? XDocument.Load(SettingsFile) : null;

    static int ReadCount()
    {
        try { return int.TryParse(LoadXml()?.Root?.Element("monitors")?.Element("count")?.Value, out int c) ? c : 0; } catch { return 0; }
    }

    static List<(int w, int h)> ReadResolutions()
    {
        try
        {
            return LoadXml()?.Root?.Element("resolutions")?.Elements("resolution")
                .Select(r => (int.TryParse(r.Element("width")?.Value, out int w) ? w : 0, int.TryParse(r.Element("height")?.Value, out int h) ? h : 0))
                .Where(r => r.Item1 > 0 && r.Item2 > 0).Distinct().ToList() ?? new();
        }
        catch { return new(); }
    }

    static List<int> ReadRefreshRates()
    {
        try
        {
            return LoadXml()?.Root?.Element("global")?.Elements("g_refresh_rate").Select(e => int.TryParse(e.Value, out int v) ? v : 0).Where(v => v > 0).Distinct().OrderBy(v => v).ToList() ?? new();
        }
        catch { return new(); }
    }

    /// <summary>해상도/주사율이 목록에 없으면 추가. 바뀌었으면 true (드라이버 재시작 필요)</summary>
    static bool EnsureMode(int w, int h, int hz)
    {
        var doc = LoadXml() ?? throw new InvalidOperationException("드라이버 설정 파일이 없습니다: " + SettingsFile);
        bool changed = false;
        var res = doc.Root.Element("resolutions") ?? new XElement("resolutions");
        if (res.Parent == null) { doc.Root.Add(res); }
        if (!res.Elements("resolution").Any(r => r.Element("width")?.Value == w.ToString() && r.Element("height")?.Value == h.ToString()))
        {
            res.Add(new XElement("resolution", new XElement("width", w), new XElement("height", h), new XElement("refresh_rate", 60)));
            changed = true;
        }
        if (hz > 0)
        {
            var g = doc.Root.Element("global");
            if (g == null) { g = new XElement("global"); doc.Root.Add(g); }
            if (!g.Elements("g_refresh_rate").Any(e => e.Value == hz.ToString())) { g.Add(new XElement("g_refresh_rate", hz)); changed = true; }
        }
        if (changed)
        {
            try { doc.Save(SettingsFile); }
            catch (UnauthorizedAccessException) { throw new UnauthorizedAccessException("설정 파일을 고칠 권한이 없습니다. TapDeck 창에서 가상 모니터 드라이버를 다시 설치하세요."); }
        }
        return changed;
    }

    // ───────────────────────── 동작 ─────────────────────────

    /// <summary>가상 모니터 하나 켜기 (꺼진 것이 있으면 재사용, 없으면 개수를 늘림). 켜진 모니터 정보 반환</summary>
    public static async Task<VDisplay> Add(int w, int h, int hz)
    {
        Validate(w, h, hz);
        if (FindDevice() == null) throw new InvalidOperationException("가상 모니터 드라이버가 설치되어 있지 않습니다");
        lock (_gate) { if (_busy != null) throw new InvalidOperationException("다른 작업 중입니다: " + _busy); _busy = "가상 모니터 추가"; }
        try
        {
            _lastError = null;
            if (EnsureMode(w, h, hz))
            {
                Log.Write($"가상 모니터: 해상도 {w}x{h}@{hz} 추가 → 드라이버 다시 시작");
                PipeCommand("RELOAD_DRIVER");
                await WaitFor(() => Ping() && List().Count > 0, 15000);
            }
            var free = List().FirstOrDefault(d => !d.attached);
            if (free == null)
            {
                int count = Math.Max(ReadCount(), List().Count) + 1;
                if (count > 8) throw new InvalidOperationException("가상 모니터는 8개까지 만들 수 있습니다");
                Log.Write($"가상 모니터: 개수 {count - 1} → {count}");
                var before = List().Select(d => d.name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                PipeCommand("SETDISPLAYCOUNT " + count);
                await WaitFor(() => Ping() && List().Count >= count, 20000);
                free = List().FirstOrDefault(d => !before.Contains(d.name)) ?? List().FirstOrDefault(d => !d.attached) ?? List().LastOrDefault();
                if (free == null) throw new InvalidOperationException("드라이버가 새 모니터를 만들지 못했습니다");
                // Windows 가 새 모니터를 자동으로 확장해 붙였을 수 있음 → 아래에서 해상도만 맞춤
                await WaitFor(() => List().Any(d => d.name == free.name && d.hasMonitor), 5000);
            }
            Attach(free.name, w, h, hz, free.attached);
            await WaitFor(() => List().Any(d => d.name == free.name && d.attached), 4000);
            var now = List().FirstOrDefault(d => d.name == free.name) ?? free;
            Log.Write($"가상 모니터 켬: {now.name} {now.width}x{now.height}@{now.hz} (모니터 {now.monitorIndex + 1}번)");
            return now;
        }
        catch (Exception ex) { _lastError = ex.Message; throw; }
        finally { _busy = null; }
    }

    public static void Remove(string name)
    {
        var d = List().FirstOrDefault(x => string.Equals(x.name, name, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException("가상 모니터가 아닙니다: " + name);
        if (!d.attached) return;
        var dm = NewDevMode();
        dm.dmFields = DM_POSITION | DM_PELSWIDTH | DM_PELSHEIGHT;
        int r1 = ChangeDisplaySettingsExW(d.name, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY | CDS_NORESET, IntPtr.Zero);
        int r2 = ChangeDisplaySettingsExW(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
        if (r1 != 0 || r2 != 0) throw new InvalidOperationException($"모니터를 끄지 못했습니다 (코드 {r1}/{r2})");
        Log.Write("가상 모니터 끔: " + d.name);
    }

    /// <summary>
    /// 가상 모니터 완전히 끄기: 켜진 것을 모두 떼어 내고, 드라이버의 모니터 개수를 0 으로 (다시 켜면 1개부터 새로).
    /// 드라이버 자체는 남겨 두므로 다음에 '추가'하면 바로 다시 쓸 수 있다.
    /// </summary>
    public static int KillAll(string why, bool zeroCount = true)
    {
        int n = 0;
        try
        {
            if (FindDevice() == null) return 0;
            foreach (var d in List().Where(x => x.attached))
            {
                try { Remove(d.name); n++; } catch (Exception ex) { Log.Write($"가상 모니터 {d.name} 끄기 실패: {ex.Message}"); }
            }
            if (zeroCount && Ping() && (ReadCount() > 0 || List().Count > 0))
            {
                try { PipeCommand("SETDISPLAYCOUNT 0"); } catch (Exception ex) { Log.Write("가상 모니터 개수 0 으로 바꾸기 실패: " + ex.Message); }
                // 드라이버는 다시 시작하면서 모니터를 최소 1개 남기고, Windows 는 그 모니터를 확장으로 다시 붙인다.
                // → 드라이버가 돌아올 때까지 기다렸다가 다시 붙은 것을 또 떼어 낸다.
                DetachAfterRestart();
            }
            Log.Write($"가상 모니터 모두 끔 ({n}개, {why})");
        }
        catch (Exception ex) { Log.Write("가상 모니터 모두 끄기 오류: " + ex.Message); }
        return n;
    }

    static int DetachAfterRestart()
    {
        int n = 0;
        var sw = Stopwatch.StartNew();
        Thread.Sleep(1000);
        long backAt = -1;
        while (sw.ElapsedMilliseconds < 15000)
        {
            try
            {
                if (Ping() && List().Any(x => x.hasMonitor))
                {
                    if (backAt < 0) backAt = sw.ElapsedMilliseconds;
                    foreach (var d in List().Where(x => x.attached))
                    {
                        try { Remove(d.name); n++; Log.Write("드라이버가 다시 붙인 가상 모니터를 다시 끔: " + d.name); }
                        catch (Exception ex) { Log.Write($"가상 모니터 {d.name} 끄기 실패: {ex.Message}"); }
                    }
                    // Windows 가 늦게 붙이는 경우가 있어 돌아온 뒤 3초 더 지켜본다
                    if (sw.ElapsedMilliseconds - backAt > 3000) break;
                }
            }
            catch { }
            Thread.Sleep(400);
        }
        return n;
    }

    public static int AttachedCount() { try { return FindDevice() == null ? 0 : List().Count(x => x.attached); } catch { return 0; } }

    public static async Task<VDisplay> SetMode(string name, int w, int h, int hz)
    {
        Validate(w, h, hz);
        var d = List().FirstOrDefault(x => string.Equals(x.name, name, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException("가상 모니터가 아닙니다: " + name);
        if (EnsureMode(w, h, hz))
        {
            PipeCommand("RELOAD_DRIVER");
            await WaitFor(() => Ping() && List().Any(x => x.name == d.name && x.hasMonitor), 15000);
        }
        Attach(d.name, w, h, hz, List().FirstOrDefault(x => x.name == d.name)?.attached ?? false);
        return List().FirstOrDefault(x => x.name == d.name);
    }

    static void Validate(int w, int h, int hz)
    {
        if (w < 640 || h < 480 || w > 7680 || h > 4320) throw new ArgumentException($"해상도 범위를 벗어났습니다: {w}x{h}");
        if (hz != 0 && (hz < 24 || hz > 500)) throw new ArgumentException("주사율 범위를 벗어났습니다: " + hz);
    }

    /// <summary>바탕 화면에 붙이거나(오른쪽 끝) 해상도를 바꾼다</summary>
    static void Attach(string name, int w, int h, int hz, bool alreadyAttached)
    {
        var dm = NewDevMode();
        dm.dmPelsWidth = w; dm.dmPelsHeight = h;
        dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT;
        if (hz > 0) { dm.dmDisplayFrequency = hz; dm.dmFields |= DM_DISPLAYFREQUENCY; }
        if (!alreadyAttached)
        {
            // 실제 모니터들 오른쪽 끝, 주 모니터와 위쪽 맞춤
            var mons = ScreenStream.MonitorList().Where(m => !string.Equals(m.device, name, StringComparison.OrdinalIgnoreCase)).ToList();
            dm.dmPositionX = mons.Count > 0 ? mons.Max(m => m.rect.Right) : 0;
            dm.dmPositionY = 0;
            dm.dmFields |= DM_POSITION;
        }
        int r = ChangeDisplaySettingsExW(name, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY | CDS_NORESET, IntPtr.Zero);
        if (r != 0 && hz > 0)
        {   // 주사율이 안 맞으면 주사율 없이 다시
            dm.dmFields &= ~DM_DISPLAYFREQUENCY;
            r = ChangeDisplaySettingsExW(name, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY | CDS_NORESET, IntPtr.Zero);
        }
        int r2 = ChangeDisplaySettingsExW(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
        if (r != 0) throw new InvalidOperationException($"해상도 {w}x{h} 를 적용하지 못했습니다 (코드 {r})");
        if (r2 != 0) throw new InvalidOperationException($"화면 구성을 적용하지 못했습니다 (코드 {r2})");
    }

    /// <summary>가상 모니터를 주 모니터의 오른쪽/왼쪽/위/아래로 옮긴다 (보조 모니터 배치)</summary>
    public static void Place(string name, string pos)
    {
        if (!name.StartsWith(@"\\")) name = @"\\.\" + name.TrimStart('\\', '.');
        var mons = ScreenStream.MonitorList();
        var me = mons.FirstOrDefault(m => string.Equals(m.device, name, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException("가상 모니터를 찾지 못했습니다: " + name);
        var others = mons.Where(m => m != me).ToList();
        var p = (others.FirstOrDefault(m => m.primary) ?? others.FirstOrDefault())?.rect ?? Rectangle.Empty;
        int w = me.rect.Width, h = me.rect.Height;
        // 다른 모니터들과 겹치지 않게 가장자리 바깥으로
        int right = others.Count > 0 ? others.Max(m => m.rect.Right) : 0, left = others.Count > 0 ? others.Min(m => m.rect.Left) : 0;
        int top = others.Count > 0 ? others.Min(m => m.rect.Top) : 0, bottom = others.Count > 0 ? others.Max(m => m.rect.Bottom) : 0;
        (int x, int y) = pos switch
        {
            "left" => (left - w, p.Top + (p.Height - h) / 2),
            "above" => (p.Left + (p.Width - w) / 2, top - h),
            "below" => (p.Left + (p.Width - w) / 2, bottom),
            _ => (right, p.Top + (p.Height - h) / 2)
        };
        var dm = NewDevMode();
        dm.dmPositionX = x; dm.dmPositionY = y; dm.dmFields = DM_POSITION;
        int r = ChangeDisplaySettingsExW(name, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY | CDS_NORESET, IntPtr.Zero);
        int r2 = ChangeDisplaySettingsExW(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
        if (r != 0 || r2 != 0) throw new InvalidOperationException($"모니터 위치를 바꾸지 못했습니다 (코드 {r}/{r2})");
        Log.Write($"가상 모니터 {name} 위치: {pos} ({x},{y})");
    }

    static async Task WaitFor(Func<bool> cond, int ms)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            try { if (cond()) return; } catch { }
            await Task.Delay(300);
        }
    }

    // ───────────────────────── 설치 / 제거 (관리자 하위 프로세스) ─────────────────────────

    public static bool Busy => _busy != null;

    /// <summary>호스트(일반 권한)에서 호출: UAC 로 자기 자신을 관리자 권한으로 실행하고 끝날 때까지 기다림</summary>
    public static async Task<string> RunElevated(bool uninstall)
    {
        lock (_gate) { if (_busy != null) throw new InvalidOperationException("다른 작업 중입니다: " + _busy); _busy = uninstall ? "드라이버 제거 (PC에서 권한 확인 필요)" : "드라이버 설치 (PC에서 권한 확인 필요)"; }
        try
        {
            _lastError = null;
            string result = Path.Combine(Path.GetTempPath(), "pclink-vdd-" + Guid.NewGuid().ToString("N") + ".txt");
            string sid = WindowsIdentity.GetCurrent().User?.Value ?? "";
            var psi = new ProcessStartInfo(Environment.ProcessPath, $"{(uninstall ? "--vdd-uninstall" : "--vdd-install")} --sid {sid} --out \"{result}\"")
            { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
            Process p;
            try { p = Process.Start(psi); }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { throw new InvalidOperationException("PC에서 관리자 권한 요청이 취소되었습니다"); }
            Log.Write(uninstall ? "가상 모니터 드라이버 제거 시작" : "가상 모니터 드라이버 설치 시작 (" + DriverVersion + ")");
            using (p)
            {
                var done = p.WaitForExitAsync();
                if (await Task.WhenAny(done, Task.Delay(TimeSpan.FromMinutes(5))) != done) throw new TimeoutException("설치가 5분 안에 끝나지 않았습니다");
                string msg = File.Exists(result) ? File.ReadAllText(result).Trim() : "";
                try { File.Delete(result); } catch { }
                if (p.ExitCode != 0) throw new InvalidOperationException(msg.Length > 0 ? msg : "설치 실패 (코드 " + p.ExitCode + ")");
                Log.Write("가상 모니터: " + msg);
                return msg;
            }
        }
        catch (Exception ex) { _lastError = ex.Message; Log.Write("가상 모니터 드라이버: " + ex.Message); throw; }
        finally { _busy = null; }
    }

    /// <summary>관리자 하위 프로세스 진입점 (Program.Main 에서 뮤텍스보다 먼저 호출)</summary>
    public static int ElevatedMain(string[] args)
    {
        string Arg(string k) { int i = Array.IndexOf(args, k); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        string outFile = Arg("--out");
        void Report(string s) { try { if (outFile != null) File.WriteAllText(outFile, s); } catch { } }
        try
        {
            if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)) { Report("관리자 권한이 아닙니다"); return 2; }
            string msg = args.Contains("--vdd-uninstall") ? Uninstall(args.Contains("--purge")) : Install(Arg("--sid"));
            Report(msg);
            return 0;
        }
        catch (Exception ex) { Report(ex.Message); return 1; }
    }

    static string Install(string userSid)
    {
        // 1) 드라이버 패키지 (고정 버전 + 해시 확인)
        string inf = Path.Combine(PkgDir, "MttVDD.inf");
        {
            // 이미 있는 파일은 믿지 않는다 (ProgramData 에는 이 PC 의 누구나 미리 넣어 둘 수 있음): zip 의 해시를 확인하고, 관리자만 쓸 수 있는 폴더에 늘 새로 푼다
            static string HashOf(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
            string keep = Path.Combine(PkgDir, "pack.zip"); byte[] zip = null;
            try { if (File.Exists(keep)) zip = File.ReadAllBytes(keep); } catch { }
            if (zip == null || HashOf(zip) != ZipSha256)
                using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) })
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("TapDeck/" + Program.Version);
                    zip = http.GetByteArrayAsync(ZipUrl).GetAwaiter().GetResult();
                }
            if (HashOf(zip) != ZipSha256) throw new InvalidOperationException("내려받은 드라이버 파일이 예상과 다릅니다 (SHA-256 불일치). 설치를 중단했습니다.");
            if (Directory.Exists(PkgDir)) Directory.Delete(PkgDir, true);
            string home = Path.GetDirectoryName(Path.GetDirectoryName(PkgDir));   // ProgramData\PCLink
            foreach (var d in new[] { home, Path.GetDirectoryName(PkgDir), PkgDir }) BootAgent.SecureDir(d);
            File.WriteAllBytes(keep, zip);
            using var za = new ZipArchive(new MemoryStream(zip));
            foreach (var e in za.Entries)
            {
                if (string.IsNullOrEmpty(e.Name)) continue;
                string dest = Path.Combine(PkgDir, e.Name);   // 폴더 구조 무시 (경로 조작 방지)
                e.ExtractToFile(dest, true);
            }
            if (!File.Exists(inf)) throw new InvalidOperationException("패키지에 MttVDD.inf 가 없습니다");
        }

        // 2) 설정 폴더 + 해상도 목록 + 권한 (현재 사용자·드라이버 서비스 계정만 수정 가능)
        Directory.CreateDirectory(ConfDir);
        if (!File.Exists(SettingsFile))
        {
            var doc = XDocument.Load(Path.Combine(PkgDir, "vdd_settings.xml"));
            doc.Root.Element("monitors")?.Element("count")?.SetValue(1);
            var res = doc.Root.Element("resolutions");
            if (res == null) { res = new XElement("resolutions"); doc.Root.Add(res); }
            foreach (var (w, h) in DefaultResolutions)
                if (!res.Elements("resolution").Any(r => r.Element("width")?.Value == w.ToString() && r.Element("height")?.Value == h.ToString()))
                    res.Add(new XElement("resolution", new XElement("width", w), new XElement("height", h), new XElement("refresh_rate", 60)));
            doc.Save(SettingsFile);
        }
        var di = new DirectoryInfo(ConfDir);
        var sec = di.GetAccessControl();
        var inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalServiceSid, null), FileSystemRights.Modify, inherit, PropagationFlags.None, AccessControlType.Allow));
        if (!string.IsNullOrEmpty(userSid)) sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(userSid), FileSystemRights.Modify, inherit, PropagationFlags.None, AccessControlType.Allow));
        di.SetAccessControl(sec);

        // 3) 장치 만들기 (없을 때만) + 드라이버 설치
        bool created = false;
        if (FindDevice() == null)
        {
            var g = GUID_DEVCLASS_DISPLAY;
            IntPtr set = SetupDiCreateDeviceInfoList(ref g, IntPtr.Zero);
            if (set == INVALID_HANDLE) throw new InvalidOperationException("SetupDiCreateDeviceInfoList 실패: " + Marshal.GetLastWin32Error());
            try
            {
                var d = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
                if (!SetupDiCreateDeviceInfoW(set, "Display", ref g, null, IntPtr.Zero, DICD_GENERATE_ID, ref d)) throw new InvalidOperationException("장치 정보 생성 실패: " + Marshal.GetLastWin32Error());
                byte[] hw = Encoding.Unicode.GetBytes(HardwareId + "\0\0");
                if (!SetupDiSetDeviceRegistryPropertyW(set, ref d, SPDRP_HARDWAREID, hw, (uint)hw.Length)) throw new InvalidOperationException("하드웨어 ID 설정 실패: " + Marshal.GetLastWin32Error());
                if (!SetupDiCallClassInstaller(DIF_REGISTERDEVICE, set, ref d)) throw new InvalidOperationException("장치 등록 실패: " + Marshal.GetLastWin32Error());
                created = true;
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
        }
        if (!UpdateDriverForPlugAndPlayDevicesW(IntPtr.Zero, HardwareId, inf, INSTALLFLAG_FORCE, out bool reboot))
        {
            int err = Marshal.GetLastWin32Error();
            if (created) RemoveDevice();
            throw new InvalidOperationException(err switch
            {
                unchecked((int)0x800B0109) or unchecked((int)0xE000024B) => "드라이버 게시자를 신뢰하지 않아 설치가 취소되었습니다 (Windows 보안 창에서 '설치'를 눌러야 합니다)",
                unchecked((int)0x800704C7) => "설치가 취소되었습니다",
                _ => "드라이버 설치 실패 (0x" + err.ToString("X8") + ")"
            });
        }
        return $"가상 모니터 드라이버 {DriverVersion} 설치 완료" + (reboot ? " (재부팅 필요)" : "");
    }

    /// <summary>장치 · 드라이버 패키지 제거. purge(제거 프로그램의 '전부 삭제'): 받은 드라이버 파일(ProgramData\PCLink) · 해상도 설정 폴더까지</summary>
    static string Uninstall(bool purge = false)
    {
        bool removed = RemoveDevice();
        string inf = Path.Combine(PkgDir, "MttVDD.inf");
        bool pkg = File.Exists(inf) && DiUninstallDriverW(IntPtr.Zero, inf, 0, out _);
        string msg = (removed ? "가상 모니터 장치 제거됨" : "제거할 장치 없음") + (pkg ? " · 드라이버 패키지 삭제됨" : "");
        if (purge)
        {
            string data = Path.GetDirectoryName(Path.GetDirectoryName(PkgDir));   // ProgramData\PCLink
            try { if (Directory.Exists(data)) Directory.Delete(data, true); } catch (Exception ex) { msg += " · " + data + " 삭제 실패: " + ex.Message; }
            // 해상도 설정 폴더: 다른 VDD 장치가 남아 있지 않을 때만 (따로 설치한 VDD 가 쓸 수 있음)
            try { if (FindDevice() == null && Directory.Exists(ConfDir)) Directory.Delete(ConfDir, true); } catch (Exception ex) { msg += " · " + ConfDir + " 삭제 실패: " + ex.Message; }
        }
        return msg;
    }

    static bool RemoveDevice()
    {
        var g = GUID_DEVCLASS_DISPLAY;
        IntPtr set = SetupDiGetClassDevsW(ref g, null, IntPtr.Zero, 0);   // 없는 장치(유령)까지
        if (set == INVALID_HANDLE) return false;
        bool any = false;
        try
        {
            var d = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
            for (uint i = 0; SetupDiEnumDeviceInfo(set, i, ref d); i++)
            {
                if (HasHardwareId(set, ref d) && DiUninstallDevice(IntPtr.Zero, set, ref d, 0, out _)) any = true;
                d = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return any;
    }

    public sealed record DeviceInfo(string instanceId, uint status, uint problem);

    /// <summary>설치된(현재 있는) Root\MttVDD 장치</summary>
    public static DeviceInfo FindDevice()
    {
        var g = GUID_DEVCLASS_DISPLAY;
        IntPtr set = SetupDiGetClassDevsW(ref g, null, IntPtr.Zero, DIGCF_PRESENT);
        if (set == INVALID_HANDLE) return null;
        try
        {
            var d = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
            for (uint i = 0; SetupDiEnumDeviceInfo(set, i, ref d); i++)
            {
                if (HasHardwareId(set, ref d))
                {
                    var sb = new StringBuilder(512);
                    SetupDiGetDeviceInstanceIdW(set, ref d, sb, sb.Capacity, out _);
                    CM_Get_DevNode_Status(out uint st, out uint prob, d.DevInst, 0);
                    return new DeviceInfo(sb.ToString(), st, prob);
                }
                d = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return null;
    }

    static bool HasHardwareId(IntPtr set, ref SP_DEVINFO_DATA d)
    {
        var buf = new byte[2048];
        if (!SetupDiGetDeviceRegistryPropertyW(set, ref d, SPDRP_HARDWAREID, out _, buf, (uint)buf.Length, out uint req)) return false;
        var ids = Encoding.Unicode.GetString(buf, 0, (int)Math.Min(req, (uint)buf.Length)).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        return ids.Any(x => string.Equals(x, HardwareId, StringComparison.OrdinalIgnoreCase));
    }

    // ───────────────── PC 모니터 해상도·주사율 (태블릿에서 바꾸기) ─────────────────
    //  바꾼 뒤 15초 안에 '유지'를 안 누르면 원래대로 되돌린다 (Windows 디스플레이 설정과 같은 안전장치).

    static readonly object _modeLock = new();
    static System.Threading.Timer _revert;
    static (string dev, int w, int h, int hz)? _prev;
    public static DateTime? RevertAt { get; private set; }

    static string DevOf(int monitor)
    {
        var list = ScreenStream.MonitorList();
        if (monitor < 0 || monitor >= list.Count) throw new ArgumentException("모니터 번호가 잘못되었습니다: " + monitor);
        return list[monitor].device;
    }

    /// <summary>모니터가 지원하는 해상도·주사율 목록과 지금 값</summary>
    public static object Modes(int monitor)
    {
        var dev = DevOf(monitor);
        var cur = NewDevMode();
        EnumDisplaySettingsW(dev, ENUM_CURRENT_SETTINGS, ref cur);
        var set = new SortedSet<(int w, int h, int hz)>(Comparer<(int w, int h, int hz)>.Create((a, b) => a.w != b.w ? b.w - a.w : a.h != b.h ? b.h - a.h : b.hz - a.hz));
        for (int i = 0; ; i++)
        {
            var dm = NewDevMode();
            if (!EnumDisplaySettingsW(dev, i, ref dm)) break;
            if (dm.dmBitsPerPel != 32 || dm.dmPelsWidth < 640) continue;
            set.Add((dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency));
        }
        bool isVirtual = List().Any(v => v.attached && string.Equals(v.name, dev, StringComparison.OrdinalIgnoreCase));
        return new
        {
            monitor, name = dev.TrimStart('\\', '.'), @virtual = isVirtual,
            current = new { width = cur.dmPelsWidth, height = cur.dmPelsHeight, hz = cur.dmDisplayFrequency },
            modes = set.Select(m => new { width = m.w, height = m.h, hz = m.hz }),
            pending = _prev != null && string.Equals(_prev.Value.dev, dev, StringComparison.OrdinalIgnoreCase) ? RevertAt : null
        };
    }

    static int Apply(string dev, int w, int h, int hz, uint flags)
    {
        var dm = NewDevMode();
        dm.dmPelsWidth = w; dm.dmPelsHeight = h; dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT;
        if (hz > 0) { dm.dmDisplayFrequency = hz; dm.dmFields |= DM_DISPLAYFREQUENCY; }
        return ChangeDisplaySettingsExW(dev, ref dm, IntPtr.Zero, flags, IntPtr.Zero);
    }

    /// <summary>해상도 바꾸기 (임시). keepSeconds 안에 KeepMode() 를 부르지 않으면 되돌림</summary>
    public static object SetMonitorMode(int monitor, int w, int h, int hz, int keepSeconds = 15)
    {
        var dev = DevOf(monitor);
        lock (_modeLock)
        {
            var cur = NewDevMode();
            EnumDisplaySettingsW(dev, ENUM_CURRENT_SETTINGS, ref cur);
            // 아직 확인 안 한 변경이 있으면 그 이전 값을 그대로 되돌릴 기준으로
            if (_prev == null || !string.Equals(_prev.Value.dev, dev, StringComparison.OrdinalIgnoreCase))
            {
                if (_prev != null) KeepModeLocked();
                _prev = (dev, cur.dmPelsWidth, cur.dmPelsHeight, cur.dmDisplayFrequency);
            }
            int r = Apply(dev, w, h, hz, 0);
            if (r != 0) { if (_prev?.w == cur.dmPelsWidth && _prev?.h == cur.dmPelsHeight && _prev?.hz == cur.dmDisplayFrequency) { _prev = null; RevertAt = null; } throw new InvalidOperationException($"{w}×{h} {hz}Hz 를 적용하지 못했습니다 (코드 {r}). 이 모니터가 지원하지 않는 값일 수 있습니다."); }
            RevertAt = DateTime.UtcNow.AddSeconds(Math.Clamp(keepSeconds, 5, 60));
            _revert?.Dispose();
            _revert = new System.Threading.Timer(_ => RevertMode("시간 안에 확인하지 않음"), null, Math.Clamp(keepSeconds, 5, 60) * 1000, System.Threading.Timeout.Infinite);
            Log.Write($"모니터 {monitor + 1} 해상도 {w}×{h} {hz}Hz 시험 적용 ({keepSeconds}초 안에 확인 없으면 되돌림)");
            return new { ok = true, revertIn = Math.Clamp(keepSeconds, 5, 60) };
        }
    }

    /// <summary>바꾼 해상도를 유지 (레지스트리에 저장)</summary>
    public static void KeepMode() { lock (_modeLock) KeepModeLocked(); }
    static void KeepModeLocked()
    {
        _revert?.Dispose(); _revert = null; RevertAt = null;
        if (_prev == null) return;
        var dev = _prev.Value.dev; _prev = null;
        var cur = NewDevMode();
        EnumDisplaySettingsW(dev, ENUM_CURRENT_SETTINGS, ref cur);
        Apply(dev, cur.dmPelsWidth, cur.dmPelsHeight, cur.dmDisplayFrequency, CDS_UPDATEREGISTRY);
        Log.Write($"{dev} 해상도 유지: {cur.dmPelsWidth}×{cur.dmPelsHeight} {cur.dmDisplayFrequency}Hz");
    }

    public static void RevertMode(string why)
    {
        lock (_modeLock)
        {
            _revert?.Dispose(); _revert = null; RevertAt = null;
            if (_prev is not { } p) return;
            _prev = null;
            int r = Apply(p.dev, p.w, p.h, p.hz, 0);
            Log.Write($"{p.dev} 해상도 되돌림 → {p.w}×{p.h} {p.hz}Hz ({why}){(r != 0 ? $" 실패 코드 {r}" : "")}");
        }
    }

    // ───────────────────────── Win32 ─────────────────────────

    static DEVMODE NewDevMode() => new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>(), dmDeviceName = "", dmFormName = "" };

    const int ENUM_CURRENT_SETTINGS = -1;
    const int DM_POSITION = 0x20, DM_PELSWIDTH = 0x80000, DM_PELSHEIGHT = 0x100000, DM_DISPLAYFREQUENCY = 0x400000;
    const uint CDS_UPDATEREGISTRY = 0x1, CDS_NORESET = 0x10000000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields;
        public int dmPositionX, dmPositionY;
        public int dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevicesW(string device, uint devNum, ref DISPLAY_DEVICE dd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string device, int mode, ref DEVMODE dm);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsExW(string device, ref DEVMODE dm, IntPtr hwnd, uint flags, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsExW(string device, IntPtr dm, IntPtr hwnd, uint flags, IntPtr lParam);

    static Guid GUID_DEVCLASS_DISPLAY = new("4d36e968-e325-11ce-bfc1-08002be10318");
    static readonly IntPtr INVALID_HANDLE = new(-1);
    const uint DIGCF_PRESENT = 0x2, SPDRP_HARDWAREID = 0x1, DICD_GENERATE_ID = 0x1, DIF_REGISTERDEVICE = 0x19, INSTALLFLAG_FORCE = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    struct SP_DEVINFO_DATA { public uint cbSize; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved; }

    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevsW(ref Guid g, string enumerator, IntPtr hwnd, uint flags);
    [DllImport("setupapi.dll", SetLastError = true)] static extern IntPtr SetupDiCreateDeviceInfoList(ref Guid g, IntPtr hwnd);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint idx, ref SP_DEVINFO_DATA d);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceRegistryPropertyW(IntPtr set, ref SP_DEVINFO_DATA d, uint prop, out uint regType, byte[] buf, uint size, out uint req);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetupDiSetDeviceRegistryPropertyW(IntPtr set, ref SP_DEVINFO_DATA d, uint prop, byte[] buf, uint size);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInstanceIdW(IntPtr set, ref SP_DEVINFO_DATA d, StringBuilder id, int size, out int req);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetupDiCreateDeviceInfoW(IntPtr set, string name, ref Guid g, string desc, IntPtr hwnd, uint flags, ref SP_DEVINFO_DATA d);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiCallClassInstaller(uint fn, IntPtr set, ref SP_DEVINFO_DATA d);
    [DllImport("newdev.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool UpdateDriverForPlugAndPlayDevicesW(IntPtr hwnd, string hwid, string inf, uint flags, out bool reboot);
    [DllImport("newdev.dll", SetLastError = true)] static extern bool DiUninstallDevice(IntPtr hwnd, IntPtr set, ref SP_DEVINFO_DATA d, uint flags, out bool reboot);
    [DllImport("newdev.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool DiUninstallDriverW(IntPtr hwnd, string inf, uint flags, out bool reboot);
    [DllImport("cfgmgr32.dll")] static extern int CM_Get_DevNode_Status(out uint status, out uint problem, uint devInst, uint flags);
}
