using System.IO.Compression;

namespace PcLink;

/// <summary>
/// 실험실 (PC). 설정 키는 "lab.이름" (HostConfig.Labs). 모두 기본 꺼짐 · 꺼져 있으면 아무 것도 하지 않는다.
///   lab.autoLock   — 폰 · 태블릿의 소식이 일정 시간 끊기면 PC 를 잠근다 (자리를 뜰 때 · Windows '동적 잠금'과 비슷)
///   lab.autoBackup — 덱(기본 덱 + 프리셋)을 하루 한 번 backups 폴더에 zip 으로 (최근 7개)
///   ── 시스템 튜닝 (켤 때 경고 · 원래 값 백업 · 끄면 정확히 되돌림, LabSystem.cs) ──
///   lab.keepAwake  — 폰 · 태블릿이 쓰는 동안 PC 잠자기(와 화면 꺼짐) 막기 (전원 요청 · DeckNow 가 끝나면 사라짐)
///   lab.wifiPower  — 전원 계획 › 무선 어댑터 › 절전 모드를 '최대 성능' 으로 (DeckNow 가 켜져 있는 동안만 · 끝나면 원래 값)
///   lab.wlanStream — 화면을 보거나 조작하는 동안 Wi-Fi 백그라운드 검색 끄기 + 스트리밍 모드 (핸들을 닫으면 Windows 가 원래대로)
/// </summary>
public static class Labs
{
    public const string AutoLock = "lab.autoLock", AutoBackup = "lab.autoBackup";
    public const string KeepAwake = "lab.keepAwake", WifiPower = "lab.wifiPower", WlanStream = "lab.wlanStream";
    static System.Threading.Timer _timer;
    static bool _armed;          // 켠 뒤 기기 활동을 한 번이라도 봤음 → 끊기면 잠금
    static DateTime _lockedFor;  // 이 활동 시각 뒤로 이미 잠갔음 (한 번만)
    static DateTime _since = DateTime.UtcNow;   // 이 뒤의 기기 활동만 센다 (켜자마자 · 시작하자마자 잠그지 않게)

    public static bool On(string key) { lock (Program.Cfg) return Program.Cfg.Labs.TryGetValue(key, out bool v) && v; }

    public static void Set(string key, bool on)
    {
        lock (Program.Cfg) { if (on) Program.Cfg.Labs[key] = true; else Program.Cfg.Labs.Remove(key); }
        Program.Cfg.Save();
        if (key == AutoLock) { _armed = false; _lockedFor = default; _since = DateTime.UtcNow; }
        Log.Write($"실험실 {key} = {(on ? "켬" : "끔")}");
        if (!on) Undo(key);
    }

    /// <summary>시스템 튜닝 켜기: 바로 적용해 보고, 안 되면 끈 채로 이유를 돌려준다</summary>
    public static string Enable(string key)
    {
        if (key == WifiPower)
        {
            string err = ApplyWifiPower();
            if (err != null) return err;
        }
        Set(key, true);
        if (key == WlanStream) _wlanRetry = default;
        try { Tick(); } catch { }
        return null;
    }

    /// <summary>끈 실험 기능이 바꿔 둔 것을 바로 원래대로</summary>
    static void Undo(string key)
    {
        try
        {
            if (key == KeepAwake) LabSystem.KeepAwake(false, false, null);
            else if (key == WlanStream) LabSystem.WlanStreaming(false);
            else if (key == WifiPower) LabSystem.RestoreAll();
        }
        catch (Exception ex) { Log.Write("실험실 되돌리기 오류: " + ex.Message); }
    }

    /// <summary>지금 쓰는 전원 계획의 무선 어댑터 절전을 '최대 성능'(AC · DC 0)으로. 원래 값은 labs-restore.json 에</summary>
    static string ApplyWifiPower()
    {
        try
        {
            var scheme = LabSystem.ActiveScheme();
            if (scheme == Guid.Empty) return "지금 전원 계획을 읽지 못했습니다";
            var t = new LabSystem.WifiPowerTweak(scheme);
            if (t.Read() == null) return "이 PC 의 전원 계획에는 무선 어댑터 설정이 없습니다";
            LabSystem.Apply(t, "0,0", "전원 계획 › 무선 어댑터 설정 › 절전 모드");
            return null;
        }
        catch (Exception ex) { LabSystem.RestoreAll(); return ex.Message; }
    }

    /// <summary>실험실 › 모두 되돌리기: 실험 기능을 모두 끄고 바꾼 시스템 값을 원래대로. 돌려주는 값: 원래 값으로 되돌린 항목 수</summary>
    public static int RevertAll()
    {
        string[] keys;
        lock (Program.Cfg) keys = Program.Cfg.Labs.Keys.ToArray();
        foreach (var k in keys) Set(k, false);
        Program.Cfg.LabKeepDisplay = false; Program.Cfg.Save();
        LabSystem.KeepAwake(false, false, null);
        LabSystem.WlanStreaming(false);
        int n = LabSystem.RestoreAll();
        Log.Write($"실험실 모두 되돌리기: 기능 {keys.Length}개 끔 · 시스템 값 {n}개 되돌림");
        return n;
    }

    /// <summary>DeckNow 를 끝낼 때: 프로세스가 끝나면 사라지는 것도 먼저 풀고, 오래 남는 값은 원래대로 (다음 시작 때 다시 적용)</summary>
    public static void Stop()
    {
        _timer?.Dispose(); _timer = null;
        try { LabSystem.KeepAwake(false, false, null); LabSystem.WlanStreaming(false); LabSystem.RestoreAll(); }
        catch (Exception ex) { Log.Write("실험실 정리 오류: " + ex.Message); }
    }

    /// <summary>DeckNow.exe --labs-restore (제거 프로그램이 부름): 남은 시스템 값을 원래대로 하고 끝</summary>
    public static int RestoreOnly()
    {
        LabSystem.StoreFile = Path.Combine(HostConfig.Dir, "labs-restore.json");
        LabSystem.Log = s => Log.Write(s);
        return LabSystem.RestoreAll() >= 0 ? 0 : 1;
    }

    public static string BackupDir => Path.Combine(HostConfig.Dir, "backups");

    /// <summary>프로그램 시작 때 한 번 (잠금 화면 에이전트는 부르지 않음)</summary>
    public static void Start()
    {
        LabSystem.StoreFile = Path.Combine(HostConfig.Dir, "labs-restore.json");
        LabSystem.Log = s => Log.Write(s);
        // 지난번에 되돌리지 못하고 끝났으면 (강제 종료 · 정전) 먼저 원래 값으로, 켜 둔 것은 다시 적용
        try { LabSystem.RestoreAll(); } catch (Exception ex) { Log.Write("실험실 복구 오류: " + ex.Message); }
        if (On(WifiPower)) { string err = ApplyWifiPower(); if (err != null) Log.Write("실험실 무선 어댑터 절전 끄기 실패: " + err); }
        _timer ??= new System.Threading.Timer(_ => Tick(), null, 15_000, 5_000);
    }

    static DateTime _wlanRetry;
    /// <summary>Wi-Fi 스트리밍 모드를 켜지 못한 이유 (화면 표시용)</summary>
    public static string WlanNote { get; private set; }

    static int _backupCheck;
    static void Tick()
    {
        try
        {
            if (On(AutoLock)) LockTick(); else _armed = false;
            if (On(AutoBackup) && ++_backupCheck % 120 == 1) BackupIfDue();   // 10분마다 확인
            bool viewing = ScreenStream.ActiveViewers > 0 || Program.InputClients > 0;
            bool used = viewing || (DateTime.UtcNow - Program.LastActivity).TotalMinutes < 2;
            if (On(KeepAwake)) LabSystem.KeepAwake(used, used && Program.Cfg.LabKeepDisplay, "DeckNow: 폰 · 태블릿이 쓰는 중 (실험실)");
            else if (LabSystem.KeepingAwake) LabSystem.KeepAwake(false, false, null);
            if (On(WlanStream) && viewing)
            {
                if (!LabSystem.WlanStreamingOn && DateTime.UtcNow >= _wlanRetry)
                {
                    WlanNote = LabSystem.WlanStreaming(true);
                    if (WlanNote != null) _wlanRetry = DateTime.UtcNow.AddMinutes(5);
                }
            }
            else if (LabSystem.WlanStreamingOn) LabSystem.WlanStreaming(false);
        }
        catch (Exception ex) { Log.Write("실험실 오류: " + ex.Message); }
    }

    static void LockTick()
    {
        var last = Program.LastActivity;
        if (ScreenStream.ActiveViewers > 0 || Program.InputClients > 0) last = DateTime.UtcNow;
        int limit = Math.Clamp(Program.Cfg.LabAutoLockSeconds, 20, 3600);
        double gap = (DateTime.UtcNow - last).TotalSeconds;
        if (gap < limit) { if (gap < 15 && last > _since) _armed = true; return; }
        if (!_armed || _lockedFor == last) return;
        _lockedFor = last; _armed = false;
        Log.Write($"실험실 자동 잠금: 폰 · 태블릿 소식이 {gap:0}초 없음 → PC 잠금");
        SystemControl.Power("lock", Program.Cfg);
    }

    /// <summary>마지막 백업이 하루보다 오래됐으면 지금 백업</summary>
    static void BackupIfDue()
    {
        if ((DateTime.UtcNow - Program.Cfg.LabLastBackupUtc).TotalHours < 24) return;
        BackupNow();
    }

    /// <summary>deck.json + decks\*.json 을 backups\deck-날짜.zip 으로. 돌려주는 값: zip 경로</summary>
    public static string BackupNow()
    {
        Directory.CreateDirectory(BackupDir);
        string zip = Path.Combine(BackupDir, $"deck-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            string main = Path.Combine(HostConfig.Dir, "deck.json");
            if (File.Exists(main)) z.CreateEntryFromFile(main, "deck.json");
            string decks = Path.Combine(HostConfig.Dir, "decks");
            if (Directory.Exists(decks))
                foreach (var f in Directory.GetFiles(decks, "*.json")) z.CreateEntryFromFile(f, "decks/" + Path.GetFileName(f));
        }
        Program.Cfg.LabLastBackupUtc = DateTime.UtcNow; Program.Cfg.Save();
        foreach (var old in Directory.GetFiles(BackupDir, "deck-*.zip").OrderByDescending(f => f).Skip(7))
            try { File.Delete(old); } catch { }
        Log.Write("실험실 덱 백업: " + zip);
        return zip;
    }
}
