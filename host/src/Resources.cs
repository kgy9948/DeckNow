using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PcLink;

/// <summary>
/// DeckNow 성능 프리셋 (ReNow · 태블릿 앱과 같은 7단계):
///  - eco2  고효율 : 항상 최소 (30fps · 720p급 · 6Mbps · 화면 2개 · 낮은 우선순위 · 효율 모드 · E 코어 · 메모리 반납)
///  - eco   효율   : 60fps · 1080p · 12Mbps · 화면 3개, 게임 우선
///  - balanced 균형: (예전 '자동') 평소엔 넉넉히, 게임(전체 화면) · CPU 과부하 때 새 화면을 낮추고, 아무도 안 쓰면 쉼
///  - perf  성능   : 제한 거의 없음 · 인코더 · GPU 우선순위 높음 · 1ms 타이머
///  - perf2 고성능 : + 태블릿이 쓰는 동안 전원 '고성능' · GPU 우선순위 매우 높음 · P 코어
///  - max   최고   : + 전원 '최고의 성능' · 인코더 우선순위 매우 높음 · 240fps · 150Mbps
///  - custom 사용자 지정
/// </summary>
public sealed class ResourceOptions
{
    /// <summary>eco2 · eco · balanced · perf · perf2 · max · custom (예전: auto · extreme · custom · off)</summary>
    public string Mode { get; set; } = "balanced";
    // ── 사용자 지정 (custom) ──
    public int MaxFps { get; set; } = 60;
    public int MaxKbps { get; set; } = 20000;
    public int MaxWidth { get; set; } = 1920;
    /// <summary>동시에 켤 수 있는 화면 스트림(FFmpeg) 개수</summary>
    public int MaxStreams { get; set; } = 4;
    /// <summary>PC 상태(센서) 갱신 간격 ms</summary>
    public int StatsMs { get; set; } = 1000;
    /// <summary>DeckNow 자신의 CPU 우선순위: idle · below · normal · above · high</summary>
    public string Priority { get; set; } = "normal";
    /// <summary>Windows 효율 모드 (EcoQoS)</summary>
    public bool Eco { get; set; } = false;
    /// <summary>쓰지 않을 때 메모리 반납</summary>
    public bool TrimMemory { get; set; } = true;
    /// <summary>(예전 앱 호환) 화면 인코더를 낮은 우선순위로 — EncPriority 가 2(보통)일 때만 봄</summary>
    public bool LowFfmpeg { get; set; } = false;
    /// <summary>아무도 안 볼 때 스트림을 몇 초 더 켜 둘지 (전환을 빠르게)</summary>
    public int LingerSeconds { get; set; } = 20;
    /// <summary>화면 인코더(FFmpeg) CPU 우선순위 0 가장 낮음 ~ 4 매우 높음</summary>
    public int EncPriority { get; set; } = 2;
    /// <summary>화면 인코더 GPU 스케줄링 우선순위 0 ~ 4</summary>
    public int GpuPriority { get; set; } = 2;
    /// <summary>태블릿이 쓰는 동안 전원 관리: keep · efficiency · balanced · high · ultimate</summary>
    public string Power { get; set; } = "keep";
    /// <summary>1ms 정밀 타이머 (태블릿이 쓰는 동안)</summary>
    public bool Timer { get; set; } = false;
    /// <summary>CPU 코어: auto · efficient · performance</summary>
    public string Cores { get; set; } = "auto";
}

public static class Resources
{
    public static readonly string[] Modes = { "eco2", "eco", "balanced", "perf", "perf2", "max", "custom" };

    public sealed record Effective(string Mode, string Level, string Reason, int MaxFps, int MaxKbps, int MaxWidth, int MaxStreams, int StatsMs,
        ProcessPriorityClass Priority, bool Eco, bool Trim, int EncPri, int LingerSeconds, bool PauseStatsWhenUnused,
        int GpuPri = 2, string Power = "keep", bool Timer = false, string Cores = "auto")
    {
        public bool LowFfmpeg => EncPri < 2;
    }

    static readonly Effective Eco2 = new("eco2", "고효율", "", 30, 6000, 1280, 2, 3000, ProcessPriorityClass.BelowNormal, true, true, 1, 3, true, 1, "keep", false, "efficient");
    static readonly Effective EcoE = new("eco", "효율", "", 60, 12000, 1920, 3, 2000, ProcessPriorityClass.BelowNormal, false, true, 1, 10, true, 1, "keep", false, "efficient");
    static readonly Effective Perf = new("perf", "성능", "", 144, 80000, 3840, 8, 1000, ProcessPriorityClass.Normal, false, false, 3, 30, true, 3, "keep", true, "auto");
    static readonly Effective Perf2 = new("perf2", "고성능", "", 240, 120000, 3840, 8, 1000, ProcessPriorityClass.AboveNormal, false, false, 3, 60, false, 4, "high", true, "performance");
    static readonly Effective Max = new("max", "최고", "", 240, 150000, 7680, 16, 500, ProcessPriorityClass.AboveNormal, false, false, 4, 120, false, 4, "ultimate", true, "performance");

    public static Effective Current { get; private set; } = Perf;
    public static event Action Changed;
    static System.Threading.Timer _timer;
    static (long idle, long kernel, long user) _lastCpu;
    static double _cpuAvg;
    static DateTime _trimmedAt = DateTime.MinValue;
    /// <summary>자동 '아낌'에서 '보통'으로 돌아가려면 이만큼 조용해야 한다 (게임 화면 전환·로딩 때 왔다 갔다 하지 않게)</summary>
    const int CalmSeconds = 30;
    static DateTime _busyUntil = DateTime.MinValue;
    static string _busyWhy = "";
    static string _powerNote;
    /// <summary>전원 관리 결과 메시지 (실패 · 대체 이유)</summary>
    public static string PowerNote => _powerNote;

    static ResourceOptions O => Program.Cfg.Resources ??= new ResourceOptions();

    /// <summary>예전 값(자동 · 극한 · 직접 설정 · 제한 없음)을 새 프리셋으로</summary>
    public static string Migrate(string mode) => mode switch
    {
        "auto" => "balanced",
        "extreme" => "eco2",
        "off" => "perf",
        _ => Array.IndexOf(Modes, mode) >= 0 ? mode : "balanced",
    };

    public static string Label(string mode) => Migrate(mode) switch
    {
        "eco2" => "고효율", "eco" => "효율", "perf" => "성능", "perf2" => "고성능", "max" => "최고", "custom" => "사용자 지정", _ => "균형",
    };

    public static string Desc(string mode) => Migrate(mode) switch
    {
        "eco2" => "전력 · 발열 최소: 화면 30fps · 720p · 6Mbps · 2개, 효율 모드 · 효율 코어",
        "eco" => "노트북 · 저사양 PC: 60fps · 1080p · 12Mbps · 3개, 게임 우선",
        "perf" => "넉넉하게: 144fps · 4K · 80Mbps, 인코더 · GPU 우선순위 높음, 1ms 타이머",
        "perf2" => "폰/태블릿이 쓰는 동안 전원 '고성능', GPU 우선순위 매우 높음, 성능 코어(P) 우선",
        "max" => "폰/태블릿이 쓰는 동안 전원 '최고의 성능', 240fps · 150Mbps, 인코더를 게임보다 우선",
        "custom" => "아래 값을 그대로 씁니다",
        _ => "권장: 평소엔 넉넉히, 게임 · 과부하 때 새 화면을 낮추고, 아무도 안 쓰면 효율 모드로 쉼",
    };

    public static void Start()
    {
        SystemTuning.PowerStateFile = Path.Combine(HostConfig.Dir, "power.restore");
        SystemTuning.RecoverPower();
        O.Mode = Migrate(O.Mode);
        Apply();
        _timer = new System.Threading.Timer(_ => { try { Apply(); } catch (Exception ex) { Log.Write("성능 프리셋 갱신 오류: " + ex.Message); } }, null, 5000, 5000);
    }

    public static void Stop()
    {
        _timer?.Dispose();
        try { SystemTuning.SetTimer(false); SystemTuning.RestorePower(); } catch { }
    }

    static readonly string[] PriKeys = { "idle", "below", "normal", "above", "high" };

    public static void Set(ResourceOptions o)
    {
        o.Mode = Migrate(o.Mode);
        o.MaxFps = Math.Clamp(o.MaxFps, 10, 240);
        o.MaxKbps = Math.Clamp(o.MaxKbps, 1000, 150000);
        o.MaxWidth = Math.Clamp(o.MaxWidth, 640, 7680);
        o.MaxStreams = Math.Clamp(o.MaxStreams, 1, 16);
        o.StatsMs = Math.Clamp(o.StatsMs, 500, 10000);
        o.Priority = Array.IndexOf(PriKeys, o.Priority) >= 0 ? o.Priority : "normal";
        o.LingerSeconds = Math.Clamp(o.LingerSeconds, 0, 120);
        // 예전 앱은 LowFfmpeg 만 보낸다
        if (o.EncPriority == 2 && o.LowFfmpeg) o.EncPriority = 1;
        o.EncPriority = Math.Clamp(o.EncPriority, 0, 4);
        o.GpuPriority = Math.Clamp(o.GpuPriority, 0, 4);
        o.Power = Array.IndexOf(SystemTuning.PowerModes, o.Power) >= 0 ? o.Power : "keep";
        o.Cores = Array.IndexOf(SystemTuning.CoreModes, o.Cores) >= 0 ? o.Cores : "auto";
        o.LowFfmpeg = o.EncPriority < 2;
        Program.Cfg.Resources = o; Program.Cfg.Save();
        Log.Write($"성능 프리셋: {Label(o.Mode)}");
        Apply(force: true);
        // 상한이 바뀌었으면 지금 켜진 스트림을 새 값으로 다시 열게 한다
        ScreenStream.StopAll("성능 프리셋 변경");
    }

    static Effective Compute()
    {
        var o = O;
        switch (Migrate(o.Mode))
        {
            case "eco2": return Eco2;
            case "eco": return EcoE;
            case "perf": return Perf;
            case "perf2": return Perf2;
            case "max": return Max;
            case "custom":
                return new Effective("custom", "사용자 지정", "", o.MaxFps, o.MaxKbps, o.MaxWidth, o.MaxStreams, o.StatsMs,
                    SystemTuning.CpuClass(Math.Max(0, Array.IndexOf(PriKeys, o.Priority))),
                    o.Eco, o.TrimMemory, o.EncPriority, o.LingerSeconds, true, o.GpuPriority, o.Power, o.Timer, o.Cores);
        }
        // ── 균형 (자동) ──
        bool used = Used;
        string game = FullscreenState();
        double cpu = _cpuAvg;
        if (game != null || cpu > 85) { _busyUntil = DateTime.UtcNow.AddSeconds(CalmSeconds); _busyWhy = game ?? $"CPU {cpu:0}%"; }
        if (DateTime.UtcNow < _busyUntil)
            // 게임 중: 새로 여는 화면만 상한을 낮춘다. 지금 보고 있는 화면은 끊지 않고, 보고 있는 동안엔 우선순위도 낮추지 않는다
            // (낮추면 게임에 밀려 캡처·전송이 멈춘 것처럼 보였다)
            return new Effective("balanced", "균형 · 아낌", _busyWhy, 60, 20000, 1920, 4, 2000,
                used ? ProcessPriorityClass.Normal : ProcessPriorityClass.BelowNormal, false, !used, used ? 2 : 1, 10, true);
        if (!used)
            return new Effective("balanced", "균형 · 쉬는 중", "폰/태블릿이 쓰지 않음", 120, 60000, 3840, 8, 2000, ProcessPriorityClass.Normal, true, true, 2, 20, true);
        return new Effective("balanced", "균형 · 보통", "", 144, 80000, 3840, 8, 1000, ProcessPriorityClass.Normal, false, false, 2, 20, true);
    }

    /// <summary>태블릿이 지금 쓰고 있는지 (화면 · 입력 · 최근 2분 안의 요청)</summary>
    static bool Used => ScreenStream.ActiveViewers > 0 || Program.InputClients > 0 || (DateTime.UtcNow - Program.LastActivity).TotalMinutes < 2;

    static void Apply(bool force = false)
    {
        SampleCpu();
        var e = Compute();
        var prev = Current;
        Current = e;
        using (var me = Process.GetCurrentProcess())
        {
            if (force || prev.Priority != e.Priority) try { me.PriorityClass = e.Priority; } catch { }
            if (force || prev.Eco != e.Eco) SystemTuning.SetEco(me.Handle, e.Eco);
            if (force || prev.Cores != e.Cores) SystemTuning.SetCores(me.Handle, e.Cores);
        }
        if (force || prev.StatsMs != e.StatsMs) Program.Stats?.SetInterval(e.StatsMs);
        ScreenStream.LingerSeconds = e.LingerSeconds;
        // 자동 단계가 바뀌어도 지금 보고 있는 화면은 끊지 않는다 (예전엔 게임을 켜면 모든 화면을 끊어 미니 모니터가 멈췄다).
        // 낮아진 상한은 새로 여는 화면부터 적용된다. 사용자가 방식을 직접 바꿀 때(Set)만 다시 연다.
        if (prev.EncPri != e.EncPri || prev.GpuPri != e.GpuPri || prev.Cores != e.Cores) ScreenStream.ReapplyEncoders();
        // 전원 관리 · 타이머: 태블릿이 쓰는 동안만
        bool used = Used;
        SystemTuning.SetTimer(e.Timer && used);
        string want = used ? e.Power : "keep";
        if (want != SystemTuning.PowerApplied)
        {
            _powerNote = SystemTuning.SetPower(want);
            Log.Write("전원 관리: " + (want == "keep" ? "원래대로" : SystemTuning.PowerNames[Array.IndexOf(SystemTuning.PowerModes, want)]) + (_powerNote != null ? " (" + _powerNote + ")" : ""));
        }
        if (e.Trim && (DateTime.UtcNow - _trimmedAt).TotalSeconds > 60 && ScreenStream.ActiveViewers == 0) { _trimmedAt = DateTime.UtcNow; SystemTuning.Trim(); }
        if (force || prev.Level != e.Level || prev.Reason != e.Reason)
        {
            if (!force && prev.Level != e.Level) Log.Write($"성능 프리셋: {e.Level}{(e.Reason.Length > 0 ? " (" + e.Reason + ")" : "")}");
            Changed?.Invoke();
        }
    }

    public static object Status()
    {
        var e = Current; var o = O;
        long ws = 0; try { using var p = Process.GetCurrentProcess(); ws = p.WorkingSet64; } catch { }
        return new
        {
            mode = Migrate(o.Mode), level = e.Level, reason = e.Reason,
            modes = Modes.Select(m => new { key = m, label = Label(m), desc = Desc(m) }),
            effective = new
            {
                maxFps = e.MaxFps, maxKbps = e.MaxKbps, maxWidth = e.MaxWidth, maxStreams = e.MaxStreams, statsMs = e.StatsMs, priority = e.Priority.ToString(),
                eco = e.Eco, trim = e.Trim, lowFfmpeg = e.LowFfmpeg, linger = e.LingerSeconds,
                encPriority = e.EncPri, gpuPriority = e.GpuPri, power = e.Power, timer = e.Timer, cores = e.Cores
            },
            custom = o,
            power = SystemTuning.PowerNow(), powerNote = _powerNote,
            memoryMB = Math.Round(ws / 1048576.0, 1), cpu = Math.Round(_cpuAvg, 0), streams = ScreenStream.ActiveViewers
        };
    }

    // ── 전체 화면 게임 / CPU ──

    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    /// <summary>전체 화면(D3D) 앱·프레젠테이션 중이면 이유 문자열</summary>
    static string FullscreenState()
    {
        try
        {
            if (SHQueryUserNotificationState(out int s) == 0)
            {
                if (s == 3) return "전체 화면 게임 실행 중";
                if (s == 2) return "전체 화면 앱 실행 중";
            }
        }
        catch { }
        return null;
    }

    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    static void SampleCpu()
    {
        if (!GetSystemTimes(out long i, out long k, out long u)) return;
        var last = _lastCpu; _lastCpu = (i, k, u);
        if (last.kernel == 0) return;
        long di = i - last.idle, total = (k - last.kernel) + (u - last.user);
        if (total <= 0) return;
        double load = 100.0 * (total - di) / total;
        _cpuAvg = _cpuAvg == 0 ? load : _cpuAvg * 0.5 + load * 0.5;
    }

    /// <summary>Windows 11 효율 모드(EcoQoS) 켜기/끄기. 실패해도 무시</summary>
    public static void SetEco(bool on, IntPtr? handle = null)
    {
        if (handle != null) { SystemTuning.SetEco(handle.Value, on); return; }
        using var me = Process.GetCurrentProcess();
        SystemTuning.SetEco(me.Handle, on);
    }

    /// <summary>새 화면 인코더 프로세스에 적용: CPU · GPU 우선순위, 코어</summary>
    public static void ApplyToEncoder(Process p)
    {
        if (p == null) return;
        var e = Current;
        try
        {
            SystemTuning.SetCpuPriority(p, e.EncPri);
            IntPtr h = p.Handle;
            SystemTuning.SetCores(h, e.Cores);
            int lvl = e.GpuPri;
            if (lvl == 2) return;
            // 프로세스가 GPU 장치를 만든 뒤에야 받아 준다 (바로 하면 STATUS_INVALID_PARAMETER) → 몇 초 동안 다시 시도
            _ = Task.Run(async () =>
            {
                for (int i = 0; i < 20; i++)
                {
                    try { if (p.HasExited) return; } catch { return; }
                    if (SystemTuning.SetGpuPriority(h, lvl)) return;
                    await Task.Delay(500);
                }
                Log.Write("화면 인코더 GPU 우선순위를 바꾸지 못했습니다");
            });
        }
        catch { }
    }
}
