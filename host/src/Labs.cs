using System.IO.Compression;

namespace PcLink;

/// <summary>
/// 실험실 (PC). 설정 키는 "lab.이름" (HostConfig.Labs). 모두 기본 꺼짐 · 꺼져 있으면 아무 것도 하지 않는다.
///   lab.autoLock   — 폰 · 태블릿의 소식이 일정 시간 끊기면 PC 를 잠근다 (자리를 뜰 때 · Windows '동적 잠금'과 비슷)
///   lab.autoBackup — 덱(기본 덱 + 프리셋)을 하루 한 번 backups 폴더에 zip 으로 (최근 7개)
/// </summary>
public static class Labs
{
    public const string AutoLock = "lab.autoLock", AutoBackup = "lab.autoBackup";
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
    }

    public static string BackupDir => Path.Combine(HostConfig.Dir, "backups");

    /// <summary>프로그램 시작 때 한 번 (잠금 화면 에이전트는 부르지 않음)</summary>
    public static void Start() => _timer ??= new System.Threading.Timer(_ => Tick(), null, 15_000, 5_000);

    static int _backupCheck;
    static void Tick()
    {
        try
        {
            if (On(AutoLock)) LockTick(); else _armed = false;
            if (On(AutoBackup) && ++_backupCheck % 120 == 1) BackupIfDue();   // 10분마다 확인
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
