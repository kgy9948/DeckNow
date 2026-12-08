using System.Diagnostics;
using System.Net.NetworkInformation;
using LibreHardwareMonitor.Hardware;

namespace PcLink;

/// <summary>CPU · GPU · RAM · 온도 · 네트워크 · 디스크 (1초마다 갱신)</summary>
public sealed class Telemetry : IDisposable
{
    readonly Computer _pc = new() { IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = true, IsStorageEnabled = true, IsMotherboardEnabled = true, IsControllerEnabled = false, IsNetworkEnabled = false };
    readonly System.Threading.Timer _timer;
    readonly object _lock = new();
    object _snapshot = new { ready = false };
    readonly Dictionary<string, (long rx, long tx)> _lastNet = new();
    readonly Stopwatch _netClock = Stopwatch.StartNew();
    double _lastNetT;
    readonly Dictionary<int, TimeSpan> _lastCpu = new();
    double _lastProcT;
    List<object> _topProcs = new();
    int _tick;
    public bool Admin { get; } = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);

    public Telemetry()
    {
        try { _pc.Open(); }
        catch (Exception ex) { Log.Write("하드웨어 센서 열기 실패: " + ex.Message); }
        _timer = new System.Threading.Timer(_ => Tick(), null, 500, 1000);
    }

    int _interval = 1000;
    long _lastRead = Environment.TickCount64, _lastUpdate;
    readonly object _updLock = new();
    /// <summary>센서 갱신 간격 (리소스 제한)</summary>
    public void SetInterval(int ms) { _interval = Math.Clamp(ms, 500, 10000); try { _timer.Change(_interval, _interval); } catch { } }
    /// <summary>아무도 안 읽으면(15초) 센서를 쉬게 함 (리소스 제한이 '제한 없음'이 아닐 때)</summary>
    void Tick()
    {
        if (Resources.Current.PauseStatsWhenUnused && Environment.TickCount64 - _lastRead > 15000) return;
        Update();
    }

    public object Snapshot
    {
        get
        {
            _lastRead = Environment.TickCount64;
            // 쉬고 있다가 처음 읽으면 바로 한 번 갱신
            if (Environment.TickCount64 - _lastUpdate > Math.Max(3000, _interval * 3)) Update();
            lock (_lock) return _snapshot;
        }
    }

    static float? Val(IHardware h, SensorType t, params string[] names)
    {
        foreach (var n in names)
        {
            var s = h.Sensors.FirstOrDefault(x => x.SensorType == t && x.Name.Equals(n, StringComparison.OrdinalIgnoreCase) && x.Value.HasValue);
            if (s != null) return s.Value;
        }
        return null;
    }
    static float? First(IHardware h, SensorType t) => h.Sensors.FirstOrDefault(x => x.SensorType == t && x.Value.HasValue)?.Value;
    static float? R(float? v, int d = 1) => v.HasValue ? (float)Math.Round(v.Value, d) : null;

    void Update()
    {
        if (!Monitor.TryEnter(_updLock)) return;
        try { UpdateCore(); _lastUpdate = Environment.TickCount64; }
        finally { Monitor.Exit(_updLock); }
    }

    void UpdateCore()
    {
        try
        {
            object cpu = null; var gpus = new List<object>(); object ram = null; var disks = new List<object>(); float? board = null;
            foreach (var h in _pc.Hardware)
            {
                try { h.Update(); foreach (var sh in h.SubHardware) sh.Update(); } catch { continue; }
                switch (h.HardwareType)
                {
                    case HardwareType.Cpu:
                    {
                        var cores = h.Sensors.Where(s => s.SensorType == SensorType.Load && s.Name.StartsWith("CPU Core #") && s.Value.HasValue)
                                             .OrderBy(s => s.Index).Select(s => (object)R(s.Value, 0)).ToList();
                        float? clock = h.Sensors.Where(s => s.SensorType == SensorType.Clock && s.Name.StartsWith("CPU Core #") && s.Value.HasValue).Select(s => s.Value).DefaultIfEmpty(null).Max();
                        cpu = new
                        {
                            name = h.Name,
                            load = R(Val(h, SensorType.Load, "CPU Total")),
                            temp = R(Val(h, SensorType.Temperature, "CPU Package", "Core (Tctl/Tdie)", "Core Max", "Core Average") ?? First(h, SensorType.Temperature)),
                            clockMhz = R(clock, 0),
                            powerW = R(Val(h, SensorType.Power, "CPU Package", "Package")),
                            cores
                        };
                        break;
                    }
                    case HardwareType.GpuAmd:
                    case HardwareType.GpuNvidia:
                    case HardwareType.GpuIntel:
                    {
                        float? memUsed = Val(h, SensorType.SmallData, "GPU Memory Used", "D3D Dedicated Memory Used");
                        float? memTotal = Val(h, SensorType.SmallData, "GPU Memory Total", "D3D Dedicated Memory Total");
                        gpus.Add(new
                        {
                            name = h.Name,
                            load = R(Val(h, SensorType.Load, "GPU Core", "D3D 3D")),
                            temp = R(Val(h, SensorType.Temperature, "GPU Core", "GPU Hot Spot") ?? First(h, SensorType.Temperature)),
                            hotspot = R(Val(h, SensorType.Temperature, "GPU Hot Spot")),
                            clockMhz = R(Val(h, SensorType.Clock, "GPU Core"), 0),
                            memClockMhz = R(Val(h, SensorType.Clock, "GPU Memory"), 0),
                            powerW = R(Val(h, SensorType.Power, "GPU Package", "GPU Power", "GPU Core")),
                            fanRpm = R(First(h, SensorType.Fan), 0),
                            memUsedMB = R(memUsed, 0),
                            memTotalMB = R(memTotal, 0),
                            encoderLoad = R(Val(h, SensorType.Load, "D3D Video Encode", "GPU Video Engine"))
                        });
                        break;
                    }
                    case HardwareType.Memory:
                        if (h.Name.Contains("Virtual", StringComparison.OrdinalIgnoreCase)) break;
                        float? used = Val(h, SensorType.Data, "Memory Used"), avail = Val(h, SensorType.Data, "Memory Available");
                        ram = new { load = R(Val(h, SensorType.Load, "Memory")), usedGB = R(used), totalGB = R(used + avail) };
                        break;
                    case HardwareType.Storage:
                        disks.Add(new
                        {
                            name = h.Name,
                            temp = R(First(h, SensorType.Temperature), 0),
                            activity = R(Val(h, SensorType.Load, "Total Activity"), 0),
                            readBps = R(Val(h, SensorType.Throughput, "Read Rate"), 0),
                            writeBps = R(Val(h, SensorType.Throughput, "Write Rate"), 0)
                        });
                        break;
                    case HardwareType.Motherboard:
                        foreach (var sh in h.SubHardware)
                            board ??= sh.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Temperature && s.Value is > 0)?.Value;
                        break;
                }
            }

            var volumes = DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Fixed)
                .Select(d => (object)new { name = d.Name.TrimEnd('\\'), label = d.VolumeLabel, totalGB = Math.Round(d.TotalSize / 1073741824.0, 1), freeGB = Math.Round(d.AvailableFreeSpace / 1073741824.0, 1) }).ToList();

            // 네트워크 속도
            double now = _netClock.Elapsed.TotalSeconds, dt = Math.Max(0.2, now - _lastNetT);
            long rxSum = 0, txSum = 0; var ifaces = new List<object>();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var st = ni.GetIPStatistics();
                long rx = st.BytesReceived, tx = st.BytesSent;
                if (_lastNet.TryGetValue(ni.Id, out var prev) && _lastNetT > 0)
                {
                    long drx = Math.Max(0, rx - prev.rx), dtx = Math.Max(0, tx - prev.tx);
                    rxSum += drx; txSum += dtx;
                    if (ni.GetIPProperties().GatewayAddresses.Count > 0)
                        ifaces.Add(new { name = ni.Name, downBps = (long)(drx / dt), upBps = (long)(dtx / dt), speedMbps = ni.Speed / 1_000_000 });
                }
                _lastNet[ni.Id] = (rx, tx);
            }
            _lastNetT = now;

            if (_tick++ % 3 == 0) _topProcs = TopProcesses();

            var snap = new
            {
                ready = true,
                time = DateTimeOffset.Now.ToUnixTimeMilliseconds(),
                host = Environment.MachineName,
                uptimeSec = Environment.TickCount64 / 1000,
                admin = Admin,
                note = Admin ? null : "관리자 권한이 아니면 CPU 온도 등 일부 센서가 비어 있을 수 있습니다.",
                cpu,
                gpus,
                ram,
                boardTemp = R(board),
                net = new { downBps = (long)(rxSum / dt), upBps = (long)(txSum / dt), interfaces = ifaces },
                disks,
                volumes,
                top = _topProcs
            };
            lock (_lock) _snapshot = snap;
        }
        catch (Exception ex) { Log.Write("센서 갱신 오류: " + ex.Message); }
    }

    List<object> TopProcesses()
    {
        double now = _netClock.Elapsed.TotalSeconds, dt = now - _lastProcT;
        _lastProcT = now;
        var seen = new HashSet<int>();
        var list = new List<(string name, double cpu, long mem)>();
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                seen.Add(p.Id);
                var t = p.TotalProcessorTime;
                if (_lastCpu.TryGetValue(p.Id, out var prev) && dt > 0)
                    list.Add((p.ProcessName, (t - prev).TotalSeconds / dt / Environment.ProcessorCount * 100, p.WorkingSet64));
                _lastCpu[p.Id] = t;
            }
            catch { }
            finally { p.Dispose(); }
        }
        foreach (var id in _lastCpu.Keys.Where(k => !seen.Contains(k)).ToList()) _lastCpu.Remove(id);
        return list.GroupBy(x => x.name).Select(g => (name: g.Key, cpu: g.Sum(x => x.cpu), mem: g.Sum(x => x.mem)))
                   .OrderByDescending(x => x.cpu).Take(8)
                   .Select(x => (object)new { name = x.name, cpu = Math.Round(x.cpu, 1), memMB = x.mem / 1048576 }).ToList();
    }

    public void Dispose()
    {
        _timer.Dispose();
        try { _pc.Close(); } catch { }
    }
}
