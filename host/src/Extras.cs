using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows.Forms;

namespace PcLink;

/// <summary>
/// 클립보드 · 파일 주고받기 · Wake-on-LAN 정보 · 지금 재생 중 · 라이브 타일 값 · PC 알림 · 매크로 녹화.
/// </summary>
public static class Extras
{
    // ─────────────────────────────────────────────────────────────
    //  클립보드 (STA 스레드에서만 접근 가능)
    // ─────────────────────────────────────────────────────────────
    static T Sta<T>(Func<T> f)
    {
        T result = default; Exception err = null;
        var t = new Thread(() => { try { result = f(); } catch (Exception e) { err = e; } });
        t.IsBackground = true; t.SetApartmentState(ApartmentState.STA); t.Start();
        if (!t.Join(5000)) throw new InvalidOperationException("클립보드를 다른 프로그램이 쓰고 있어 기다리다 그만두었습니다. 다시 해 보세요");
        if (err != null) throw new InvalidOperationException("클립보드: " + err.Message);
        return result;
    }

    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    public static uint ClipSeq => GetClipboardSequenceNumber();
    /// <summary>태블릿이 마지막으로 넣은 값 (되돌려 보내지 않기 위해)</summary>
    static uint _ownSeq;

    /// <summary>PC 클립보드의 글 (없으면 빈 문자열)</summary>
    public static string ClipboardText() => Sta(() => Clipboard.ContainsText() ? Clipboard.GetText() : "");

    /// <summary>복사한 그림은 달라고 했을 때만(image) 보낸다. 아니면 그림이 있다는 것과 크기만</summary>
    public static object ClipboardGet(bool image = false) => Sta<object>(() =>
    {
        uint seq = GetClipboardSequenceNumber();
        if (Clipboard.ContainsText()) return new { seq, own = seq == _ownSeq, type = "text", text = Clipboard.GetText() };
        if (Clipboard.ContainsImage())
        {
            using var img = Clipboard.GetImage();
            if (!image) return new { seq, own = seq == _ownSeq, type = "image", width = img.Width, height = img.Height };
            using var ms = new MemoryStream();
            img.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            return new { seq, own = seq == _ownSeq, type = "image", width = img.Width, height = img.Height, png = Convert.ToBase64String(ms.ToArray()) };
        }
        if (Clipboard.ContainsFileDropList())
            return new { seq, own = seq == _ownSeq, type = "files", files = Clipboard.GetFileDropList().Cast<string>().Select(f => new { name = Path.GetFileName(f), path = f, size = File.Exists(f) ? new FileInfo(f).Length : 0 }).ToList() };
        return new { seq, own = seq == _ownSeq, type = "empty" };
    });

    public static uint ClipboardSet(JsonNode n) => Sta(() =>
    {
        string type = (string)n?["type"] ?? "text";
        if (type == "image")
        {
            var bytes = Convert.FromBase64String((string)n["png"] ?? "");
            using var ms = new MemoryStream(bytes);
            using var img = System.Drawing.Image.FromStream(ms);
            Clipboard.SetImage(img);
        }
        else if ((string)n?["text"] is { Length: > 0 } s) Clipboard.SetText(s); else Clipboard.Clear();
        return _ownSeq = GetClipboardSequenceNumber();
    });

    // ─────────────────────────────────────────────────────────────
    //  파일 주고받기
    //   태블릿 → PC : 받은 파일 폴더에 저장
    //   PC → 태블릿 : 보낼 파일 폴더에 넣은 파일을 태블릿이 내려받음
    // ─────────────────────────────────────────────────────────────
    /// <summary>문서\TapDeck. 옛 이름의 폴더(문서\DeckNow)를 쓰고 있었으면 그대로</summary>
    public static string Docs { get { if (Program.DevLocal) return Path.Combine(HostConfig.Dir, "docs"); string d = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), old = Path.Combine(d, "DeckNow"), now = Path.Combine(d, "TapDeck"); return Directory.Exists(old) && !Directory.Exists(now) ? old : now; } }
    public static string Inbox { get { var d = string.IsNullOrWhiteSpace(Program.Cfg.ReceiveDir) ? Path.Combine(Docs, "받은 파일") : Program.Cfg.ReceiveDir; Directory.CreateDirectory(d); return d; } }
    public static string Outbox { get { var d = Path.Combine(Docs, "보낼 파일"); Directory.CreateDirectory(d); return d; } }

    static string SafeName(string name)
    {
        name = Path.GetFileName(name ?? "file");
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        name = name.Trim().TrimEnd('.');
        if (name.Length > 180) { string x = Path.GetExtension(name); if (x.Length > 20) x = ""; name = name[..(180 - x.Length)].TrimEnd() + x; }   // Windows 의 이름 길이
        if (System.Text.RegularExpressions.Regex.IsMatch(name, @"^(con|prn|aux|nul|com\d|lpt\d)(\..*)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) name = "_" + name;
        return string.IsNullOrWhiteSpace(name) ? "file" : name;
    }

    static string Unique(string dir, string name)
    {
        string path = Path.Combine(dir, name);
        if (!File.Exists(path)) return path;
        string b = Path.GetFileNameWithoutExtension(name), e = Path.GetExtension(name);
        for (int i = 2; ; i++) { path = Path.Combine(dir, $"{b} ({i}){e}"); if (!File.Exists(path)) return path; }
    }

    /// <summary>본문을 그대로 파일로 저장 (큰 파일도 스트리밍)</summary>
    static readonly object _nameLock = new();
    /// <summary>쓰다 만 파일(.part) 치우기: 앱이 켜질 때 (받는 도중에 꺼졌던 것)</summary>
    public static void CleanParts() { try { foreach (var d in new[] { Inbox, Audio.SoundDir }) foreach (var f in Directory.GetFiles(d, "*.tapdeck.part")) File.Delete(f); } catch { } }

    public static async Task<object> Receive(Stream body, string name, string folder, long? expect = null)
    {
        string dir = folder == "sounds" ? Audio.SoundDir : Inbox;
        string safe = SafeName(name), path, tmp = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".tapdeck.part");
        long n;
        try
        {
            if (expect > 0) try { if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))).AvailableFreeSpace < expect) throw new IOException("PC 의 저장 공간이 모자랍니다"); } catch (ArgumentException) { }   // 네트워크 폴더는 알 수 없음
            await using (var f = File.Create(tmp)) { await body.CopyToAsync(f); n = f.Length; }
            lock (_nameLock) { path = Unique(dir, safe); File.Move(tmp, path); }   // 같은 이름을 한꺼번에 보내도 서로 덮지 않게
        }
        catch { try { File.Delete(tmp); } catch { } throw; }   // 끊기거나 자리가 모자라면 반쪽 파일을 남기지 않는다
        Log.Write($"파일 받음: {Path.GetFileName(path)} ({n / 1024} KB)");
        Program.Notify("파일을 받았습니다", Path.GetFileName(path), () => Process.Start("explorer.exe", $"/select,\"{path}\""));
        return new { ok = true, name = Path.GetFileName(path), size = n, path };
    }

    public static object ListFiles(string box)
    {
        string dir = box == "inbox" ? Inbox : Outbox;
        return Directory.EnumerateFiles(dir).Where(f => !f.EndsWith(".part")).Select(f => new FileInfo(f))
            .OrderByDescending(f => f.LastWriteTime)
            .Select(f => new { name = f.Name, size = f.Length, modified = new DateTimeOffset(f.LastWriteTime).ToUnixTimeMilliseconds() }).ToList();
    }

    public static string FilePath(string box, string name)
    {
        string dir = box == "inbox" ? Inbox : Outbox;
        string path = Path.Combine(dir, SafeName(name));
        if (!File.Exists(path)) throw new FileNotFoundException("파일이 없습니다: " + name);
        return path;
    }

    public static void Delete(string box, string name) => File.Delete(FilePath(box, name));

    public static void OpenFolder(string box) => Process.Start("explorer.exe", box == "outbox" ? Outbox : box == "sounds" ? Audio.SoundDir : Inbox);

    /// <summary>탐색기 '보내기' 메뉴에 DeckNow 바로가기 만들기 (파일을 보낼 파일 폴더로 복사)</summary>
    public static void InstallSendTo()
    {
        string sendTo = Environment.GetFolderPath(Environment.SpecialFolder.SendTo);
        string lnk = Path.Combine(sendTo, "TapDeck (폰·태블릿으로).lnk");
        string exe = Environment.ProcessPath;
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        dynamic shell = Activator.CreateInstance(shellType);
        var sc = shell.CreateShortcut(lnk);
        sc.TargetPath = exe; sc.Arguments = "--send"; sc.IconLocation = exe + ",0"; sc.Description = "폰 · 태블릿의 TapDeck 으로 보내기";
        sc.Save();
    }

    /// <summary>'보내기' 바로가기가 있으면 지금 exe 를 가리키게 다시 만든다 (이름 바뀐 뒤 · 예전 이름 바로가기는 지움)</summary>
    public static void RefreshSendTo()
    {
        try
        {
            string sendTo = Environment.GetFolderPath(Environment.SpecialFolder.SendTo);
            string lnk = Path.Combine(sendTo, "TapDeck (폰·태블릿으로).lnk");
            foreach (var old in new[] { "PC Link (태블릿으로).lnk", "PCLink (태블릿으로).lnk", "DeckNow (태블릿으로).lnk", "DeckNow (폰·태블릿으로).lnk" })
                if (File.Exists(Path.Combine(sendTo, old))) { File.Delete(Path.Combine(sendTo, old)); if (!File.Exists(lnk)) InstallSendTo(); }
            if (File.Exists(lnk)) InstallSendTo();
        }
        catch { }
    }

    /// <summary>--send 파일들 : 보낼 파일 폴더로 복사</summary>
    public static int SendToTablet(IEnumerable<string> files)
    {
        int n = 0;
        foreach (var f in files.Where(File.Exists)) try { File.Copy(f, Unique(Outbox, Path.GetFileName(f))); n++; } catch (Exception ex) { Log.Write("보내기 복사 실패: " + ex.Message); }
        return n;
    }

    // ─────────────────────────────────────────────────────────────
    //  Wake-on-LAN: 태블릿이 PC 의 MAC 을 저장해 두었다가 꺼진 PC 를 깨운다
    // ─────────────────────────────────────────────────────────────
    public static List<object> Macs() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.GigabitEthernet
                        && n.GetIPProperties().GatewayAddresses.Count > 0)
            .Select(n => (object)new
            {
                name = n.Name, wifi = n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211,
                mac = string.Join(":", n.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("X2"))),
                ip = n.GetIPProperties().UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)?.Address.ToString(),
                mask = n.GetIPProperties().UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)?.IPv4Mask?.ToString()
            }).ToList();

    // ─────────────────────────────────────────────────────────────
    //  지금 재생 중 (Windows 미디어 세션: Spotify · 유튜브 · 멜론 등)
    // ─────────────────────────────────────────────────────────────
    static Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager _mgr;
    static byte[] _art; static string _artKey; static int _artRev;
    static object _np; static DateTime _npAt;

    public static async Task<object> NowPlaying()
    {
        if (DevDry.On) return DevDry.NowPlaying();
        if (_np != null && (DateTime.UtcNow - _npAt).TotalMilliseconds < 700) return _np;
        try
        {
            _mgr ??= await Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var s = _mgr.GetCurrentSession();
            if (s == null) { _np = new { active = false }; _npAt = DateTime.UtcNow; return _np; }
            var p = await s.TryGetMediaPropertiesAsync();
            var info = s.GetPlaybackInfo();
            var tl = s.GetTimelineProperties();
            string key = p.Title + "|" + p.Artist + "|" + p.AlbumTitle;
            if (key != _artKey)
            {
                _artKey = key; _art = null;
                try
                {
                    if (p.Thumbnail != null)
                    {
                        using var st = await p.Thumbnail.OpenReadAsync();
                        using var ns = st.AsStreamForRead();
                        using var ms = new MemoryStream(); await ns.CopyToAsync(ms); _art = ms.ToArray();
                    }
                }
                catch { }
                _artRev++;
            }
            string app = s.SourceAppUserModelId ?? "";
            _np = new
            {
                active = true, title = p.Title, artist = p.Artist, album = p.AlbumTitle,
                app = app.Split('!')[0].Replace(".exe", "", StringComparison.OrdinalIgnoreCase),
                playing = info.PlaybackStatus == Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                positionSec = Math.Round(tl.Position.TotalSeconds), durationSec = Math.Round(tl.EndTime.TotalSeconds),
                art = _art != null, artRev = _artRev
            };
        }
        catch (Exception ex) { _np = new { active = false, error = ex.Message }; }
        _npAt = DateTime.UtcNow;
        return _np;
    }

    public static byte[] Art => _art;

    // ─────────────────────────────────────────────────────────────
    //  라이브 타일 값 (덱 버튼 위에 실시간 표시)
    // ─────────────────────────────────────────────────────────────
    public static async Task<object> Live()
    {
        var errors = new List<string>();
        JsonNode snap = null;
        try { snap = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(Program.Stats.Snapshot)); } catch (Exception ex) { errors.Add("stats: " + ex.Message); }
        int vol = -1; bool muted = false;
        try { (vol, muted) = SystemControl.GetVolume(); } catch (Exception ex) { errors.Add("volume: " + ex.Message); }
        object np = null;
        try { np = await NowPlaying(); } catch (Exception ex) { errors.Add("media: " + ex.Message); }
        float? F(string path)
        {
            try
            {
                JsonNode n = snap;
                foreach (var k in path.Split('.'))
                {
                    if (n == null) return null;
                    n = n is JsonArray a ? (int.TryParse(k, out int i) && i < a.Count ? a[i] : null) : n is JsonObject o ? o[k] : null;
                }
                return n is JsonValue v && v.TryGetValue(out double d) ? (float)d : null;
            }
            catch { return null; }
        }
        object obs = null;
        try { obs = Obs.Connected ? Obs.Status : null; } catch (Exception ex) { errors.Add("obs: " + ex.Message); }
        bool replay = false;
        try { replay = Program.Replay.Available; } catch { }
        return new
        {
            time = DateTimeOffset.Now.ToUnixTimeMilliseconds(),
            cpu = F("cpu.load"), cpuTemp = F("cpu.temp"), gpu = F("gpus.0.load"), gpuTemp = F("gpus.0.temp"),
            ram = F("ram.load"), down = F("net.downBps"), up = F("net.upBps"),
            volume = vol, muted, media = np,
            replay, obs,
            sounds = Audio.Listeners,
            errors = errors.Count > 0 ? errors : null
        };
    }

    // ─────────────────────────────────────────────────────────────
    //  PC 알림 미러링 (실험적): Windows 알림 데이터베이스를 복사해서 읽는다
    //  %LOCALAPPDATA%\Microsoft\Windows\Notifications\wpndatabase.db
    // ─────────────────────────────────────────────────────────────
    static long _lastNotifId = -1;
    static readonly List<object> _notifs = new();
    static DateTime _notifAt;
    static string _notifError;

    public static object Notifications(long since)
    {
        if ((DateTime.UtcNow - _notifAt).TotalSeconds >= 2) { _notifAt = DateTime.UtcNow; try { ReadNotifications(); _notifError = null; } catch (Exception ex) { _notifError = ex.Message; } }
        lock (_notifs) return new { error = _notifError, items = _notifs.Where(n => ((dynamic)n).id > since).ToList() };
    }

    static void ReadNotifications()
    {
        string src = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Notifications", "wpndatabase.db");
        if (!File.Exists(src)) throw new FileNotFoundException("Windows 알림 데이터베이스를 찾지 못했습니다");
        string tmp = Path.Combine(HostConfig.Dir, "wpn-copy");
        Directory.CreateDirectory(tmp);
        string db = Path.Combine(tmp, "wpn.db");
        foreach (var ext in new[] { "", "-wal", "-shm" })
        {
            string s = src + ext, d = db + ext;
            if (!File.Exists(s)) { if (File.Exists(d)) File.Delete(d); continue; }
            using var fi = new FileStream(s, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var fo = File.Create(d);
            fi.CopyTo(fo);
        }
        using var con = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={db}");
        con.Open();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "SELECT n.Id, n.ArrivalTime, n.Payload, h.PrimaryId FROM Notification n LEFT JOIN NotificationHandler h ON n.HandlerId = h.RecordId WHERE n.Type = 'toast' AND n.Id > $id ORDER BY n.Id";
        cmd.Parameters.AddWithValue("$id", _lastNotifId < 0 ? 0 : _lastNotifId);
        using var r = cmd.ExecuteReader();
        var fresh = new List<object>();
        while (r.Read())
        {
            long id = r.GetInt64(0);
            long ft = r.IsDBNull(1) ? 0 : r.GetInt64(1);
            string payload = r.IsDBNull(2) ? "" : (r.GetValue(2) is byte[] b ? System.Text.Encoding.UTF8.GetString(b) : r.GetValue(2).ToString());
            string app = r.IsDBNull(3) ? "" : r.GetString(3);
            var texts = System.Text.RegularExpressions.Regex.Matches(payload, @"<text[^>]*>(.*?)</text>", System.Text.RegularExpressions.RegexOptions.Singleline)
                .Select(m => System.Net.WebUtility.HtmlDecode(m.Groups[1].Value).Trim()).Where(t => t.Length > 0).ToList();
            if (texts.Count == 0) { _lastNotifId = Math.Max(_lastNotifId, id); continue; }
            string appName = app.Split('!').Last().Split('\\').Last().Replace(".exe", "");
            if (appName.Contains('_')) appName = appName.Split('_')[0];
            long ms = ft > 0 ? DateTimeOffset.FromFileTime(ft).ToUnixTimeMilliseconds() : DateTimeOffset.Now.ToUnixTimeMilliseconds();
            fresh.Add(new { id, app = appName, title = texts[0], body = string.Join("\n", texts.Skip(1)), time = ms });
            _lastNotifId = Math.Max(_lastNotifId, id);
        }
        r.Close(); con.Close(); Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(tmp, true); } catch { }   // 알림 내용이 임시 폴더에 남지 않게
        lock (_notifs)
        {
            // 처음 읽을 때는 최근 5개만 (오래된 알림이 쏟아지지 않게)
            if (_notifs.Count == 0 && fresh.Count > 5) fresh = fresh.Skip(fresh.Count - 5).ToList();
            _notifs.AddRange(fresh);
            if (_notifs.Count > 100) _notifs.RemoveRange(0, _notifs.Count - 100);
        }
    }

    // ─────────────────────────────────────────────────────────────
    //  매크로 녹화: PC 키보드 입력을 기록해서 덱 '매크로' 단계로 돌려준다
    // ─────────────────────────────────────────────────────────────
    delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookExW(int id, HookProc fn, IntPtr mod, uint tid);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandleW(string name);
    [StructLayout(LayoutKind.Sequential)] struct KBD { public uint vk, scan, flags, time; public IntPtr extra; }

    static IntPtr _hook; static HookProc _proc; static Thread _hookThread; static uint _hookTid;
    static readonly List<(long t, uint vk, bool down)> _rec = new();
    static readonly Stopwatch _recClock = new();
    public static bool Recording => _hook != IntPtr.Zero;
    [DllImport("user32.dll")] static extern bool PostThreadMessageW(uint tid, uint msg, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

    public static void RecordStart()
    {
        if (Recording) return;
        lock (_rec) _rec.Clear();
        _recClock.Restart();
        // 녹화하는 동안 PC 에서 치는 키가 모두 남으므로 PC 에도 알리고, 폰이 사라져도 끝나게 한다
        Program.Notify("매크로 녹화 중", "PC 에서 누르는 키를 모두 기록합니다. 비밀번호는 치지 마세요 · 이 알림을 누르면 멈추고 지웁니다", () => RecordCancel("PC 에서 멈춤"));
        (_recStop ??= new(_ => RecordCancel("5분이 지남"))).Change(TimeSpan.FromMinutes(5), Timeout.InfiniteTimeSpan);
        var ready = new ManualResetEventSlim();
        _hookThread = new Thread(() =>
        {
            _hookTid = GetCurrentThreadId();
            _proc = (code, w, l) =>
            {
                if (code >= 0)
                {
                    var k = Marshal.PtrToStructure<KBD>(l);
                    bool injected = (k.flags & 0x10) != 0;   // 우리가 보낸 입력은 기록하지 않음
                    if (!injected) lock (_rec) _rec.Add((_recClock.ElapsedMilliseconds, k.vk, (int)w is 0x100 or 0x104));
                }
                return CallNextHookEx(_hook, code, w, l);
            };
            _hook = SetWindowsHookExW(13, _proc, GetModuleHandleW(null), 0);   // WH_KEYBOARD_LL
            ready.Set();
            Application.Run();   // 훅은 메시지 루프가 있어야 동작
        }) { IsBackground = true };
        _hookThread.Start();
        ready.Wait(2000);
        Log.Write("매크로 녹화 시작");
    }

    static System.Threading.Timer _recStop;
    static void RecordCancel(string why) { if (!Recording) return; RecordStop(); lock (_rec) _rec.Clear(); Log.Write("매크로 녹화를 그만둠: " + why); }

    /// <summary>녹화 끝 → 덱 매크로 단계 [{type:key|text|delay}] 로 변환</summary>
    public static JsonArray RecordStop()
    {
        if (!Recording) return new JsonArray();
        UnhookWindowsHookEx(_hook); _hook = IntPtr.Zero;
        PostThreadMessageW(_hookTid, 0x12, IntPtr.Zero, IntPtr.Zero);   // WM_QUIT
        _recStop?.Change(Timeout.Infinite, Timeout.Infinite);
        List<(long t, uint vk, bool down)> ev; lock (_rec) { ev = _rec.ToList(); _rec.Clear(); }
        var steps = new JsonArray();
        long last = 0;
        var held = new HashSet<uint>();
        foreach (var e in ev)
        {
            long gap = e.t - last; last = e.t;
            if (gap > 120 && steps.Count > 0) steps.Add(new JsonObject { ["type"] = "delay", ["ms"] = (int)Math.Min(gap, 10000) });
            bool mod = e.vk is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5;
            string name = Input.Name((ushort)e.vk);
            if (mod || held.Count > 0)
            {
                if (e.down && !held.Add(e.vk)) continue;   // 자동 반복 무시
                if (!e.down) held.Remove(e.vk);
                steps.Add(new JsonObject { ["type"] = "key", ["key"] = name, ["state"] = e.down ? "down" : "up" });
            }
            else if (e.down) steps.Add(new JsonObject { ["type"] = "key", ["key"] = name });
        }
        foreach (var vk in held) steps.Add(new JsonObject { ["type"] = "key", ["key"] = Input.Name((ushort)vk), ["state"] = "up" });
        Log.Write($"매크로 녹화 끝: {steps.Count}단계");
        return steps;
    }
}
