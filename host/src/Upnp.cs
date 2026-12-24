using System.Net.NetworkInformation;
using System.Text.Json;

namespace PcLink;

/// <summary>
/// 설정 › 기능 · 권한 › 'UPnP 로 공유기 포트 자동 열기' (기본 꺼짐, HostConfig.UpnpEnabled).
///  - 켜면 공유기(UPnP IGD)에 DeckNow 포트(TCP Cfg.Port, 기본 48101)를 이 PC 로 열고, 기한 1시간 매핑을 20분마다 다시 연다 (없어졌으면 다시 추가).
///  - 끄거나 · DeckNow 를 끝내거나 · 제거할 때(DeckNow.exe --upnp-remove) 지운다. 강제 종료돼도 기한이 지나면 공유기가 닫고, 다음 시작 때 지운다.
///  - 연 매핑은 설정 폴더의 upnp.json 에 적어 두고, 지울 때는 DeckNow 가 이 PC 로 연 매핑만 지운다 (다른 기기 매핑은 건드리지 않음).
///  - 검색 포트(UDP 48100)는 LAN 브로드캐스트용이라 열지 않는다. 페어링(PIN)은 그대로 필요하고, 켜 둔 동안 인터넷에서 오는 페어링은 거절한다.
/// 잠금 화면 에이전트는 쓰지 않는다 (로그인한 사용자의 DeckNow 만).
/// </summary>
public static class Upnp
{
    public const string Desc = "TapDeck";
    /// <summary>매핑 기한 (초) — DeckNow 가 갑자기 꺼져도 이만큼 지나면 공유기가 스스로 닫는다</summary>
    public const int LeaseSeconds = 3600;
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(20);

    public sealed class State
    {
        public bool Busy { get; init; }
        /// <summary>null = 아직 확인 안 함</summary>
        public bool? RouterFound { get; init; }
        public string Router { get; init; }
        public string LocalIp { get; init; }
        public string ExternalIp { get; init; }
        /// <summary>지금 열려 있는 매핑 (예: "TCP 48101 → 192.168.0.10:48101")</summary>
        public List<string> Mapped { get; init; } = new();
        public DateTime? LastRefresh { get; init; }
        public string Error { get; init; }
        public bool Permanent { get; init; }
    }

    sealed class Record
    {
        public string Location { get; set; }
        public string LocalIp { get; set; }
        public List<int> Ports { get; set; } = new();
        /// <summary>DeckNow 가 이 PC 로 열 때 쓴 내부 주소들 (DHCP 로 바뀌어도 옛 매핑을 알아봄)</summary>
        public List<string> Clients { get; set; } = new();
        public DateTime Utc { get; set; }
    }

    static readonly object L = new();
    static readonly SemaphoreSlim Gate = new(1, 1);
    static State _st = new();
    static System.Threading.Timer _timer;
    static System.Threading.Timer _netDebounce;
    static volatile bool _stopped;

    public static event Action Changed;
    public static State Now { get { lock (L) return _st; } }
    public static bool Enabled => Program.Cfg?.UpnpEnabled == true;
    /// <summary>DeckNow 가 여는 포트들 (화면 · 입력 · API 가 모두 이 TCP 포트 하나)</summary>
    public static int[] Ports => new[] { Program.Cfg.Port };

    /// <summary>폰 · 태블릿에 알려 줄 공유기 바깥 주소 (켜 두고 실제로 열었고 공인 주소일 때만, 아니면 null)</summary>
    public static string ActiveExternalIp
    {
        get
        {
            var s = Now;
            return Enabled && s.Mapped.Count > 0 && !UpnpMapper.IsPrivate(s.ExternalIp) ? s.ExternalIp : null;
        }
    }

    static string RecordPath => Path.Combine(HostConfig.Dir, "upnp.json");
    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };
    static Record LoadRecord()
    {
        try { return File.Exists(RecordPath) ? JsonSerializer.Deserialize<Record>(File.ReadAllText(RecordPath), Opt) : null; }
        catch { return null; }
    }
    static void SaveRecord(Record r)
    {
        try { var tmp = RecordPath + ".tmp"; File.WriteAllText(tmp, JsonSerializer.Serialize(r, Opt)); File.Move(tmp, RecordPath, true); }
        catch (Exception ex) { Log.Write("UPnP 기록 저장 실패: " + ex.Message); }
    }

    static void Set(State s) { lock (L) _st = s; try { Changed?.Invoke(); } catch { } }
    static void SetBusy(bool busy)
    {
        lock (L) _st = new State
        {
            Busy = busy, RouterFound = _st.RouterFound, Router = _st.Router, LocalIp = _st.LocalIp, ExternalIp = _st.ExternalIp,
            Mapped = _st.Mapped, LastRefresh = _st.LastRefresh, Error = _st.Error, Permanent = _st.Permanent
        };
        try { Changed?.Invoke(); } catch { }
    }

    /// <summary>프로그램 시작 때 (잠금 화면 에이전트 제외): 켜 두었으면 열고, 꺼져 있는데 남은 매핑 기록이 있으면 지운다 (강제 종료 뒤)</summary>
    public static void Start()
    {
        _stopped = false;
        _timer ??= new System.Threading.Timer(_ => Tick(), null, 3000, (int)RefreshEvery.TotalMilliseconds);
        NetworkChange.NetworkAddressChanged += OnNetChanged;
    }

    static void OnNetChanged(object s, EventArgs e)
    {
        if (_stopped || !Enabled) return;
        // 주소가 바뀌면 (DHCP · 다른 Wi-Fi) 10초 뒤 다시 맞춘다
        _netDebounce?.Dispose();
        _netDebounce = new System.Threading.Timer(_ => { if (!_stopped && Enabled) Refresh(); }, null, 10_000, Timeout.Infinite);
    }

    static void Tick()
    {
        if (_stopped) return;
        try
        {
            if (Enabled) Refresh();
            else if (LoadRecord() != null) Remove();
        }
        catch (Exception ex) { Log.Write("UPnP 오류: " + ex.Message); }
    }

    /// <summary>설정에서 켜고 끄기 (바로 저장 · 뒤에서 열거나 지움)</summary>
    public static void SetEnabled(bool on)
    {
        Program.Cfg.UpnpEnabled = on; Program.Cfg.Save();
        Log.Write("UPnP 공유기 포트 열기 = " + (on ? "켬" : "끔"));
        Task.Run(() => { try { if (on) Refresh(); else Remove(); } catch (Exception ex) { Log.Write("UPnP 오류: " + ex.Message); } });
    }

    /// <summary>지금 열기 · 기한 늘리기 (켜져 있을 때). 꺼져 있으면 공유기 확인만 (읽기 전용)</summary>
    public static void Refresh()
    {
        if (!Enabled) { Probe(); return; }
        Gate.Wait();
        try
        {
            SetBusy(true);
            if (!Enabled || _stopped) { SetBusy(false); return; }
            var gw = UpnpDiscovery.Find();
            if (gw == null)
            {
                Set(new State { RouterFound = false, LastRefresh = DateTime.Now, Error = "공유기를 찾지 못했습니다 (공유기의 UPnP 가 꺼져 있거나 · 이 네트워크에 UPnP 공유기가 없음)" });
                Log.Write("UPnP: 공유기를 찾지 못함");
                return;
            }
            string ext = null, extErr = null;
            try { ext = gw.ExternalIp(); } catch (UpnpException ex) { extErr = ex.Message; }
            var rec = LoadRecord() ?? new Record();
            var clients = new HashSet<string>(rec.Clients);
            var errs = new List<string>();
            // 포트를 바꿨으면 예전 포트의 DeckNow 매핑은 닫는다
            var old = rec.Ports.Except(Ports).ToList();
            if (old.Count > 0) UpnpMapper.Remove(gw, old, Desc, clients, errs);
            // 열기 전에 적어 둔다 (열다가 강제 종료돼도 다음 시작 · 제거 때 지울 수 있게)
            clients.Add(gw.LocalIp);
            SaveRecord(new Record { Location = gw.Location, LocalIp = gw.LocalIp, Ports = Ports.ToList(), Clients = clients.TakeLast(8).ToList(), Utc = DateTime.UtcNow });
            var r = UpnpMapper.Ensure(gw, Ports, Desc, LeaseSeconds, clients);
            errs.AddRange(r.Errors);
            if (extErr != null) errs.Add("바깥 주소를 읽지 못했습니다: " + extErr);
            Set(new State
            {
                RouterFound = true, Router = gw.Name, LocalIp = gw.LocalIp, ExternalIp = ext, LastRefresh = DateTime.Now, Permanent = r.Permanent,
                Mapped = r.Mapped.Select(m => $"{m.Protocol} {m.ExternalPort} → {m.InternalClient}:{m.InternalPort}").ToList(),
                Error = errs.Count == 0 ? null : string.Join("\n", errs)
            });
            Log.Write($"UPnP: {gw.Name} · 바깥 주소 {ext ?? "?"} · 연 포트 {string.Join(", ", r.Mapped.Select(m => m.ExternalPort))}" + (r.Permanent ? " (기한 없음)" : $" (기한 {LeaseSeconds / 60}분)") + (errs.Count > 0 ? " · " + string.Join(" / ", errs) : ""));
        }
        catch (Exception ex)
        {
            Set(new State { RouterFound = Now.RouterFound, Router = Now.Router, LastRefresh = DateTime.Now, Error = ex.Message });
            Log.Write("UPnP 열기 오류: " + ex.Message);
        }
        finally { Gate.Release(); }
    }

    /// <summary>읽기 전용: 공유기 · 바깥 주소만 확인 (꺼져 있을 때 '확인' 버튼)</summary>
    public static void Probe()
    {
        Gate.Wait();
        try
        {
            SetBusy(true);
            var gw = UpnpDiscovery.Find();
            if (gw == null) { Set(new State { RouterFound = false, LastRefresh = DateTime.Now, Error = "공유기를 찾지 못했습니다 (공유기의 UPnP 가 꺼져 있거나 · 이 네트워크에 UPnP 공유기가 없음)" }); return; }
            string ext = null, err = null;
            try { ext = gw.ExternalIp(); } catch (UpnpException ex) { err = ex.Message; }
            Set(new State { RouterFound = true, Router = gw.Name, LocalIp = gw.LocalIp, ExternalIp = ext, LastRefresh = DateTime.Now, Error = err });
        }
        catch (Exception ex) { Set(new State { LastRefresh = DateTime.Now, Error = ex.Message }); }
        finally { Gate.Release(); }
    }

    /// <summary>DeckNow 가 연 매핑 지우기 (기록이 없으면 할 일 없음). 돌려주는 값: 지운 개수 (-1 = 공유기를 못 찾음 · 오류)</summary>
    public static int Remove()
    {
        Gate.Wait();
        try { return RemoveCore(true); }
        finally { Gate.Release(); }
    }

    static int RemoveCore(bool report)
    {
        var rec = LoadRecord();
        if (rec == null)
        {
            if (report) { var n0 = Now; Set(new State { RouterFound = n0.RouterFound, Router = n0.Router, LocalIp = n0.LocalIp, ExternalIp = n0.ExternalIp, LastRefresh = n0.LastRefresh }); }
            return 0;
        }
        if (report) SetBusy(true);
        try
        {
            var gw = (rec.Location != null ? UpnpDiscovery.FromLocation(rec.Location, rec.LocalIp) : null) ?? UpnpDiscovery.Find();
            if (gw == null)
            {
                string msg = $"공유기를 찾지 못해 매핑을 지우지 못했습니다 (기한 {LeaseSeconds / 60}분이 지나면 공유기가 스스로 닫고, 다음 시작 때 다시 지웁니다)";
                Log.Write("UPnP: " + msg);
                if (report) Set(new State { RouterFound = false, LastRefresh = DateTime.Now, Error = msg });
                return -1;
            }
            var errs = new List<string>();
            int n = UpnpMapper.Remove(gw, rec.Ports, Desc, rec.Clients, errs);
            if (errs.Count == 0) try { File.Delete(RecordPath); } catch { }
            Log.Write($"UPnP: 매핑 {n}개 지움 ({gw.Name})" + (errs.Count > 0 ? " · " + string.Join(" / ", errs) : ""));
            if (report)
            {
                string ext = null; try { ext = gw.ExternalIp(); } catch { }
                Set(new State { RouterFound = true, Router = gw.Name, LocalIp = gw.LocalIp, ExternalIp = ext, LastRefresh = DateTime.Now, Error = errs.Count == 0 ? null : string.Join("\n", errs) });
            }
            return errs.Count == 0 ? n : -1;
        }
        catch (Exception ex)
        {
            Log.Write("UPnP 지우기 오류: " + ex.Message);
            if (report) Set(new State { LastRefresh = DateTime.Now, Error = ex.Message });
            return -1;
        }
    }

    /// <summary>DeckNow 를 끝낼 때: 연 매핑을 지운다 (최대 6초 · 못 지우면 기한이 지나면 닫힘, 다음 시작 때 지움)</summary>
    public static void Stop()
    {
        if (_stopped) return;
        _stopped = true;
        NetworkChange.NetworkAddressChanged -= OnNetChanged;
        _timer?.Dispose(); _timer = null;
        _netDebounce?.Dispose();
        if (LoadRecord() == null) return;
        var t = Task.Run(() =>
        {
            if (!Gate.Wait(4000)) return;
            try { RemoveCore(false); } finally { Gate.Release(); }
        });
        if (!t.Wait(6000)) Log.Write("UPnP: 끝낼 때 매핑 지우기가 늦어 기다리지 않음 (기한이 지나면 공유기가 닫음)");
    }

    /// <summary>DeckNow.exe --upnp-remove (제거 프로그램이 부름): DeckNow 가 연 매핑을 지우고 끝</summary>
    public static int RemoveOnly()
    {
        try { return RemoveCore(false) >= 0 ? 0 : 1; }
        catch (Exception ex) { Log.Write("UPnP 지우기 오류: " + ex.Message); return 1; }
    }
}
