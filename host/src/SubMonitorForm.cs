using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using PcLink.UI;
using WinScreen = System.Windows.Forms.Screen;

namespace PcLink;

/// <summary>
/// 서브 모니터 모드: 태블릿 없이 PC 의 보조 모니터를 전체 화면으로 써서 덱 버튼 · PC 상태 · 미디어/볼륨 믹서 · 시계/알림/ReNow 를 보여 준다.
/// - 눌러도 포커스를 가져가지 않는다 (WS_EX_NOACTIVATE) → 덱의 단축키 · 글자 입력이 게임/앞 창으로 그대로 간다.
/// - 작업 표시줄 · Alt+Tab 에 나오지 않는다. 오른쪽 위 ✕ · 트레이 메뉴 · DeckNow 창 '서브 모니터' 에서 닫는다.
/// - 고른 모니터가 빠지면 (케이블 뽑힘) 주 모니터를 덮지 않도록 스스로 닫는다.
/// 전부 직접 그린다 (마우스/터치 모두 같은 클릭).
/// </summary>
public sealed partial class SubMonitorForm : Form
{
    // ─────────────────────────────────────────────
    //  열기 · 닫기 (어디서나)
    // ─────────────────────────────────────────────
    public static SubMonitorForm Current { get; private set; }
    public static bool IsOpen => Current != null && !Current.IsDisposed;
    /// <summary>열림/닫힘이 바뀜 (DeckNow 창 · 트레이 메뉴 글자 갱신)</summary>
    public static event Action StateChanged;
    /// <summary>⚙ 버튼: DeckNow 창 열기</summary>
    public static Action OpenSettings;

    public static readonly string[] PageKeys = { "deck", "stats", "media", "clock", "clocknotif", "clockdeck", "renow" };
    public static readonly string[] PageNames = { "덱", "PC 상태", "미디어 · 믹서", "시계", "시계 · 알림", "시계 · 알림 · 덱", "Rewynd" };
    static readonly string[] PageGlyphs = { "", "", "", "", "", "", "" };
    public static string PageName(string key) => PageNames[Math.Max(0, Array.IndexOf(PageKeys, key))];
    /// <summary>탭 글자가 좁을 때 쓰는 짧은 이름</summary>
    static readonly string[] PageShorts = { "덱", "PC", "미디어", "시계", "시계+알림", "시계+덱", "Rewynd" };
    static string PageShort(string key) => PageShorts[Math.Max(0, Array.IndexOf(PageKeys, key))];
    static string PageGlyph(string key) => PageGlyphs[Math.Max(0, Array.IndexOf(PageKeys, key))];

    /// <summary>화면 순서 (설정 순서 + 빠진 화면은 기본 순서로 뒤에)</summary>
    public static List<string> Ordered(SubMonitorOptions o)
        => (o?.Order ?? new List<string>()).Where(k => PageKeys.Contains(k)).Concat(PageKeys).Distinct().ToList();

    /// <summary>위쪽 탭에 보이는 화면 (순서대로) · 하나도 없으면 덱</summary>
    public static List<string> VisiblePages(SubMonitorOptions o)
    {
        var v = Ordered(o).Where(k => o?.Hidden == null || !o.Hidden.Contains(k)).ToList();
        return v.Count > 0 ? v : new List<string> { "deck" };
    }

    public static string Open(string page = null)
    {
        var o = Program.Cfg.SubMonitor ??= new SubMonitorOptions();
        var scr = Target(o);
        if (IsOpen) { Current.Place(scr); if (page != null) Current.Go(page); return null; }
        var f = new SubMonitorForm(scr.Bounds, page ?? o.Page, false);
        Current = f;
        f.FormClosed += (s, e) => { if (Current == f) Current = null; StateChanged?.Invoke(); };
        f.Show();
        Log.Write($"서브 모니터 열기: {Describe(scr)}");
        StateChanged?.Invoke();
        return Describe(scr);
    }

    public static void CloseIt() { if (IsOpen) Current.Close(); }
    public static void Toggle() { if (IsOpen) CloseIt(); else Open(); }

    /// <summary>설정이 바뀜 (모니터 · 항상 위 · 덱 프리셋) → 열려 있으면 바로 반영</summary>
    public static void ApplyOptions()
    {
        if (!IsOpen) return;
        var o = Program.Cfg.SubMonitor;
        Current.TopMost = o.TopMost;
        Current.Place(Target(o));
        Current._deckRev = -1;
        Current.ResetFonts();
        // 지금 화면을 숨겼으면 보이는 첫 화면으로
        var vis = VisiblePages(o);
        if (!vis.Contains(Current._page)) Current.Go(vis[0]);
        Current.Invalidate();
    }

    /// <summary>고른 모니터 (없으면 주 모니터가 아닌 첫 모니터, 그것도 없으면 주 모니터)</summary>
    public static WinScreen Target(SubMonitorOptions o)
    {
        var all = WinScreen.AllScreens;
        return all.FirstOrDefault(s => !string.IsNullOrEmpty(o?.Monitor) && s.DeviceName == o.Monitor)
            ?? all.FirstOrDefault(s => !s.Primary) ?? WinScreen.PrimaryScreen;
    }

    /// <summary>고른 모니터가 지금 연결되어 있고 주 모니터가 아님 (자동으로 열어도 되는지)</summary>
    public static bool TargetIsSecondary(SubMonitorOptions o)
    {
        var all = WinScreen.AllScreens;
        if (!string.IsNullOrEmpty(o?.Monitor)) return all.Any(s => s.DeviceName == o.Monitor && !s.Primary);
        return all.Any(s => !s.Primary);
    }

    public static string Describe(WinScreen s)
    {
        int i = Array.IndexOf(WinScreen.AllScreens, s) + 1;
        return $"{I18n.T("모니터")} {i} · {s.Bounds.Width}×{s.Bounds.Height}" + (s.Primary ? " · " + I18n.T("주 모니터") : "") + " (" + s.DeviceName.TrimStart('\\', '.') + ")";
    }

    // ─────────────────────────────────────────────
    //  창
    // ─────────────────────────────────────────────
    const int WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80, WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;
    readonly bool _shot;
    readonly System.Windows.Forms.Timer _tick = new() { Interval = 250 };
    string _page;
    int _tickN;
    DateTime _lastTouch = DateTime.Now;

    public SubMonitorForm(Rectangle bounds, string page, bool shot)
    {
        _shot = shot;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        Text = Program.AppName + " " + I18n.T("서브 모니터");
        Bounds = bounds;
        BackColor = T.Cur.Window;
        TopMost = !shot && (Program.Cfg.SubMonitor?.TopMost ?? true);
        var vis = VisiblePages(Program.Cfg.SubMonitor);
        _page = shot && PageKeys.Contains(page) ? page : vis.Contains(page) ? page : vis[0];
        _tick.Tick += (s, e) => OnTick();
        if (!shot)
        {
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplays;
            DeckStore.Changed += OnDeckChanged;
        }
        RefreshData(true);
        _tick.Start();
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW; return cp; }
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_MOUSEACTIVATE) { m.Result = (IntPtr)MA_NOACTIVATE; return; }
        base.WndProc(ref m);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        foreach (var p in _pieces.Values) p.im?.Dispose(); _pieces.Clear();
        _tick.Stop(); _tick.Dispose();
        if (!_shot)
        {
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplays;
            DeckStore.Changed -= OnDeckChanged;
            Log.Write("서브 모니터 닫기");
        }
        foreach (var f in _fonts.Values) f.Dispose();
        _fonts.Clear();
        _rotBuf?.Dispose(); _rotBuf = null;
        base.OnFormClosed(e);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        // PerMonitorV2: 배율이 다른 모니터로 옮기면 Windows 가 크기를 바꿀 수 있다 → 모니터 크기에 다시 맞춤
        if (!_shot) Place(Target(Program.Cfg.SubMonitor));
    }
    protected override void OnDpiChanged(DpiChangedEventArgs e) { base.OnDpiChanged(e); if (!_shot) BeginInvoke(new Action(() => Place(Target(Program.Cfg.SubMonitor)))); }

    void Place(WinScreen s) { if (Bounds != s.Bounds) Bounds = s.Bounds; }

    void OnDisplays(object sender, EventArgs e)
    {
        try
        {
            BeginInvoke(new Action(() =>
            {
                var o = Program.Cfg.SubMonitor;
                // 고른 모니터가 빠졌으면 (주 모니터만 남음) 닫는다 — 주 화면을 덮어 버리지 않게
                if (!TargetIsSecondary(o) && !string.IsNullOrEmpty(o.Monitor)) { Program.Notifier?.Invoke(Program.AppName, "서브 모니터: 모니터 연결이 끊겨 닫았습니다", null); Close(); return; }
                Place(Target(o));
            }));
        }
        catch { }
    }

    void OnDeckChanged() { try { BeginInvoke(new Action(() => { _deckRev = -1; Invalidate(); })); } catch { } }

    public void Go(string page)
    {
        if (!PageKeys.Contains(page) || page == _page) return;
        // 숨긴 화면은 열지 않는다 (개발용 스크린샷은 전부)
        if (!_shot && !VisiblePages(Program.Cfg.SubMonitor).Contains(page)) return;
        _page = page; _press = null;
        RefreshData(true);
        Invalidate();
    }

    // ─────────────────────────────────────────────
    //  데이터 (모두 백그라운드에서 읽고, 화면은 마지막 값을 그린다)
    // ─────────────────────────────────────────────
    JsonNode _stats, _mixer, _np, _renow;
    List<JsonNode> _clips;
    int _histN;
    List<JsonNode> _notifs = new();
    string _notifErr;
    Image _art; int _artRev = -1;
    readonly Dictionary<string, List<float>> _hist = new();
    readonly Dictionary<int, Image> _icons = new();
    readonly HashSet<int> _iconLoading = new();
    int _busyStats, _busyMix, _busyNp, _busyRn, _busyNotif, _busyVals;
    static readonly JsonSerializerOptions JOpt = new();

    DateTime _lastRotate = DateTime.Now;

    void OnTick()
    {
        _tickN++;
        UpdateLook();
        // 화면 보호기: 데이터는 읽지 않고 그림만
        if (_saverNow != null) { if (_saverNow != "black" || Every(10)) Invalidate(); return; }
        RefreshData(false);
        // 돌아가며 보여 주기: 이 시간 동안 아무도 안 누르면 다음 화면
        int rot = Program.Cfg.SubMonitor?.RotateSeconds ?? 0;
        if (rot > 0 && _press == null && (DateTime.Now - (_lastTouch > _lastRotate ? _lastTouch : _lastRotate)).TotalSeconds >= rot)
        {
            _lastRotate = DateTime.Now;
            var vis = VisiblePages(Program.Cfg.SubMonitor);
            int i = vis.IndexOf(_page);
            if (vis.Count > 1) Go(vis[(i + 1) % vis.Count]);
        }
        // 미디어 화면은 소리 막대 때문에 자주 · 부드럽게면 시계도 · 나머지는 1초마다
        bool anim = (_page == "media" && _level != Level.Game) || (_level == Level.Smooth && IsClockPage);
        if (anim || _toastUntil > DateTime.Now || Every(1)) Invalidate();
    }

    bool HasNotifs => _page == "clocknotif" || _page == "clockdeck";
    bool HasDeck => _page == "deck" || _page == "clockdeck";

    void RefreshData(bool force)
    {
        bool sec = force || Every(Slow);
        if (sec) RefreshDeck();
        // PC 상태: 그래프 기록 때문에 늘 1초마다 (시계 화면 아래 요약에도 씀)
        if (sec && Interlocked.Exchange(ref _busyStats, 1) == 0)
            Task.Run(() =>
            {
                try
                {
                    var n = JsonSerializer.SerializeToNode(Program.Stats?.Snapshot, JOpt);
                    if (n != null)
                    {
                        lock (_hist)
                        {
                            var g0 = (n["gpus"] as JsonArray)?.FirstOrDefault();
                            Push("cpu", (float?)n["cpu"]?["load"]);
                            Push("gpu", (float?)g0?["load"]);
                            Push("ram", (float?)n["ram"]?["load"]);
                            Push("vram", (float?)g0?["memUsedMB"] is float mu && (float?)g0?["memTotalMB"] is float mt && mt > 0 ? mu / mt * 100 : null);
                            Push("down", (float?)(long?)n["net"]?["downBps"]);
                            Push("up", (float?)(long?)n["net"]?["upBps"]);
                            // 코어별 기록 (옛 작업 관리자 · 우분투 모양)
                            if (n["cpu"]?["cores"] is JsonArray ca)
                                for (int i = 0; i < ca.Count; i++) Push("c" + i, (float?)ca[i]);
                            _histN++;
                        }
                        _stats = n;
                    }
                }
                catch { }
                finally { Interlocked.Exchange(ref _busyStats, 0); }
            });
        if ((_page == "media" || force) && Interlocked.Exchange(ref _busyMix, 1) == 0)
            Task.Run(() =>
            {
                try { _mixer = JsonSerializer.SerializeToNode(Audio.Mixer(), JOpt); LoadIcons(); }
                catch { }
                finally { Interlocked.Exchange(ref _busyMix, 0); }
            });
        if (sec && (_page == "media" || force) && Interlocked.Exchange(ref _busyNp, 1) == 0)
            Task.Run(async () =>
            {
                try
                {
                    var n = JsonSerializer.SerializeToNode(await Extras.NowPlaying(), JOpt);
                    int rev = (int?)n?["artRev"] ?? -1;
                    if (rev != _artRev) { _artRev = rev; var b = Extras.Art; Image im = null; if (b != null) try { using var ms = new MemoryStream(b); im = new Bitmap(ms); } catch { } var old = _art; _art = im; old?.Dispose(); }
                    _np = n;
                }
                catch { }
                finally { Interlocked.Exchange(ref _busyNp, 0); }
            });
        if ((force || Every((_page == "renow" ? 1 : 2) * Slow)) && Interlocked.Exchange(ref _busyRn, 1) == 0)
            Task.Run(async () =>
            {
                try
                {
                    var (code, body) = await Program.Replay.Call("GET", "/api/status");
                    _renow = code < 300 ? JsonNode.Parse(body) : null;
                    // ReNow 화면: 최근 클립 (10초마다)
                    if (_renow != null && _page == "renow" && (force || (DateTime.Now - _clipsAt).TotalSeconds >= 10 * Slow || _clips == null))
                    {
                        _clipsAt = DateTime.Now;
                        var (c2, b2) = await Program.Replay.Call("GET", "/api/clips?limit=12");
                        _clips = c2 < 300 ? (JsonNode.Parse(b2) as JsonArray)?.Where(x => x != null).ToList() : null;
                    }
                }
                catch { _renow = null; }
                finally { Interlocked.Exchange(ref _busyRn, 0); }
            });
        if ((HasNotifs && (force || Every(3 * Slow))) && Interlocked.Exchange(ref _busyNotif, 1) == 0)
            Task.Run(() =>
            {
                try
                {
                    var n = JsonSerializer.SerializeToNode(Extras.Notifications(0), JOpt);
                    _notifErr = (string)n?["error"];
                    _notifs = (n?["items"] as JsonArray)?.Where(x => x != null).Reverse().Take(12).ToList() ?? new();
                }
                catch (Exception ex) { _notifErr = ex.Message; }
                finally { Interlocked.Exchange(ref _busyNotif, 0); }
            });
        // 덱 슬라이더: 지금 PC 값 (2초마다)
        if (HasDeck && (force || Every(2 * Slow)) && _sliders.Count > 0 && Interlocked.Exchange(ref _busyVals, 1) == 0)
        {
            var ids = _sliders.ToList(); var deck = CurDeck();
            Task.Run(async () =>
            {
                try { foreach (var id in ids) { var v = await deck.Value(id); if (v != null) lock (_sliderVals) _sliderVals[id] = v.Value; } }
                catch { }
                finally { Interlocked.Exchange(ref _busyVals, 0); }
            });
        }
    }

    // ── 버튼의 실제 상태 · 화면 조각 · 상황 (덱 화면을 볼 때만) ──
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, StateWatch.St> _live = new();
    readonly Dictionary<string, (Image im, string hash, DateTime at, string err)> _pieces = new();   // 화면 스레드에서만
    DeckRules.Hit _rule; int _busyLive, _busyPiece;

    /// <summary>지금 페이지의 버튼들만 확인</summary>
    void RefreshDeck()
    {
        if (!HasDeck) return;
        var doc = DeckDoc(); var pages = doc?["pages"] as JsonArray; if (pages == null || pages.Count == 0) return;
        if ((bool?)doc["rulesOn"] == true || (bool?)doc["autoSwitch"] == true)
        {
            var h = DeckRules.Pick(doc, (string)JsonSerializer.SerializeToNode(Deck.Foreground())?["exe"] ?? "", DateTime.Now, I18n.T("서브 모니터"));
            // 규칙이 바뀔 때만 옮긴다: 직접 고른 페이지는 상황이 바뀔 때까지 그대로
            if (h != null && h.Key != _rule?.Key) { int i = pages.ToList().FindIndex(p => (string)p?["id"] == h.Page); if (i >= 0 && i != _deckPage) { _deckPage = i; Invalidate(); } }
            _rule = h;
        }
        else _rule = null;
        var btns = (pages[Math.Min(_deckPage, pages.Count - 1)]?["buttons"] as JsonArray)?.Where(b => b != null).ToList() ?? new(); var deck = CurDeck();
        var ask = btns.Where(b => b["stateFrom"] != null).Select(b => (key: deck.Key((string)b["id"]), from: b["stateFrom"].DeepClone())).ToList();
        if (ask.Count > 0 && Interlocked.Exchange(ref _busyLive, 1) == 0)
            Task.Run(async () =>
            {
                try { bool any = false; foreach (var (k, from) in ask) { var s = await StateWatch.Check(from, k); if (!_live.TryGetValue(k, out var o) || o != s) { _live[k] = s; any = true; } } if (any) BeginInvoke(Invalidate); }
                catch { }
                finally { Interlocked.Exchange(ref _busyLive, 0); }
            });
        var due = btns.Where(b => b["piece"] != null && (!_pieces.TryGetValue(deck.Key((string)b["id"]), out var p) || (DateTime.UtcNow - p.at).TotalSeconds >= Math.Max(1, (double?)b["piece"]["sec"] ?? 2) * Slow - 0.2)).Select(b => (key: deck.Key((string)b["id"]), spec: b["piece"].DeepClone())).ToList();
        if (due.Count > 0 && Interlocked.Exchange(ref _busyPiece, 1) == 0)
            Task.Run(() =>
            {
                try
                {
                    foreach (var (k, spec) in due)
                    {
                        Bitmap im = null; string hash = null, err = null;
                        try { im = DeckPiece.Crop(spec, 600); hash = DeckPiece.Hash(DeckPiece.Jpeg(im, 60)); } catch (Exception ex) { err = ex.Message; }
                        BeginInvoke(() =>
                        {
                            _pieces.TryGetValue(k, out var old);
                            if (err == null && old.hash == hash) { im.Dispose(); _pieces[k] = (old.im, hash, DateTime.UtcNow, null); if (old.err != null) Invalidate(); return; }
                            if (err == null) old.im?.Dispose();
                            _pieces[k] = (im ?? old.im, hash, DateTime.UtcNow, err); Invalidate();
                        });
                    }
                }
                catch { }
                finally { Interlocked.Exchange(ref _busyPiece, 0); }
            });
    }

    StateWatch.St? LiveOf(JsonNode b) => b["stateFrom"] != null && _live.TryGetValue(CurDeck().Key((string)b["id"]), out var s) ? s : null;
    bool IsOn(JsonNode b) => LiveOf(b)?.S switch { "on" => true, "off" => false, _ => (string)b["kind"] == "toggle" && (bool?)b["state"] == true };

    DateTime _clipsAt;

    void Push(string key, float? v)
    {
        if (!_hist.TryGetValue(key, out var l)) _hist[key] = l = new List<float>();
        l.Add(v ?? float.NaN);   // 값 없음 = 그래프에서 건너뜀
        if (l.Count > 120) l.RemoveAt(0);
    }

    void LoadIcons()
    {
        if (_mixer?["apps"] is not JsonArray apps) return;
        foreach (var a in apps)
        {
            int pid = (int?)a?["pid"] ?? 0;
            if (pid <= 0) continue;
            lock (_icons) { if (_icons.ContainsKey(pid) || !_iconLoading.Add(pid)) continue; }
            Image im = null;
            try { var b = Audio.Icon(pid); if (b != null) { using var ms = new MemoryStream(b); im = new Bitmap(ms); } } catch { }
            lock (_icons) { _icons[pid] = im; _iconLoading.Remove(pid); }
        }
    }

    // ─────────────────────────────────────────────
    //  덱
    // ─────────────────────────────────────────────
    JsonNode _deckDoc; int _deckRev = -1; string _deckProfile; int _deckPage;
    readonly List<string> _sliders = new();
    readonly Dictionary<string, int> _sliderVals = new();
    readonly Dictionary<string, Image> _imgs = new();

    Deck CurDeck()
    {
        string p = Program.Cfg.SubMonitor?.DeckProfile ?? "";
        try { return string.IsNullOrEmpty(p) ? Program.Deck : (DeckStore.Exists(p) ? DeckStore.Get(p) : Program.Deck); }
        catch { return Program.Deck; }
    }

    JsonNode DeckDoc()
    {
        var d = CurDeck();
        if (_deckDoc == null || _deckRev != d.Rev || _deckProfile != d.Profile)
        {
            try { _deckDoc = JsonNode.Parse(d.Json); } catch { _deckDoc = new JsonObject { ["pages"] = new JsonArray() }; }
            if (_deckProfile != d.Profile) _deckPage = 0;
            _deckRev = d.Rev; _deckProfile = d.Profile;
        }
        return _deckDoc;
    }

    async void RunTile(JsonNode b, string part, int? value = null, PointF? at = null)
    {
        string id = (string)b["id"]; string kind = (string)b["kind"] ?? "button";
        if (kind == "folder")
        {
            string pid = (string)b["page"];
            var pages = DeckDoc()["pages"] as JsonArray;
            int idx = pages == null ? -1 : pages.Select((p, i) => (p, i)).Where(x => (string)x.p?["id"] == pid).Select(x => x.i).DefaultIfEmpty(-1).First();
            if (idx >= 0) { _deckPage = idx; Invalidate(); } else Toast("폴더 페이지를 찾지 못했습니다", true);
            return;
        }
        try
        {
            var deck = CurDeck();
            var r = await Task.Run(() => deck.RunButton(id, part, value, at?.X, at?.Y));
            if (part != "set" && !string.IsNullOrWhiteSpace(r.message)) Toast(r.message, false);
            if (r.state != null) { _deckRev = -1; }
            if (b["stateFrom"] != null || b["piece"] != null) { _live.TryRemove(deck.Key(id), out _); if (_pieces.TryGetValue(deck.Key(id), out var pc)) _pieces[deck.Key(id)] = pc with { at = default }; RefreshDeck(); }
        }
        catch (Exception ex) { Toast(ex.Message, true); }
        Invalidate();
    }

    // ─────────────────────────────────────────────
    //  눌림 · 끌기 (마우스 · 터치)
    // ─────────────────────────────────────────────
    sealed class Hit
    {
        public RectangleF R;
        public Action<int> Click;          // 누른 시간(ms)
        public Action<float> Slide;        // 0..1 (가로)
        public string Key;
    }
    readonly List<Hit> _hits = new();
    Hit _press; DateTime _pressAt; PointF _pressPt;

    Hit HitAt(Point p) { for (int i = _hits.Count - 1; i >= 0; i--) if (_hits[i].R.Contains(p)) return _hits[i]; return null; }
    /// <summary>번인 방지로 옮겨 그린 만큼 되돌린 위치</summary>
    Point Unshift(Point p) { p = ToVirtual(p); return new((int)Math.Round(p.X - _shiftNow.X), (int)Math.Round(p.Y - _shiftNow.Y)); }
    PointF _shiftNow;
    bool _swallow;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        // 화면 보호기를 깨운 누름은 버튼으로 보내지 않는다 (터치는 움직임이 먼저 와서 깨우므로 잠깐 동안도)
        if (Wake(true) || (DateTime.Now - _wokeAt).TotalMilliseconds < 700) { _swallow = true; _press = null; return; }
        var p = Unshift(e.Location);
        _press = HitAt(p); _pressAt = DateTime.Now; _pressPt = p;
        if (_press?.Slide != null) _press.Slide(Frac(_press, p.X));
        Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var cp = Cursor.Position;
        if (Math.Abs(cp.X - _lastMovePt.X) + Math.Abs(cp.Y - _lastMovePt.Y) > 4) { _lastMovePt = cp; Wake(false); }
        var p = Unshift(e.Location);
        TrackTabHover(p);
        if (!_swallow && _press?.Slide != null && e.Button == MouseButtons.Left) { _press.Slide(Frac(_press, p.X)); Invalidate(); }
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_swallow) { _swallow = false; return; }
        var p = Unshift(e.Location);
        var h = _press; _press = null;
        if (h != null)
        {
            if (h.Slide != null) { h.Slide(Frac(h, p.X)); _slideEnd?.Invoke(); _slideEnd = null; }
            else if (h.Click != null && h.R.Contains(p)) h.Click((int)(DateTime.Now - _pressAt).TotalMilliseconds);
        }
        Invalidate();
    }
    static float Frac(Hit h, float x) => Math.Clamp((x - h.R.X) / Math.Max(1, h.R.Width), 0, 1);
    Action _slideEnd;

    string _toast; bool _toastBad; DateTime _toastUntil;
    void Toast(string msg, bool bad) { _toast = I18n.T(msg); _toastBad = bad; _toastUntil = DateTime.Now.AddSeconds(bad ? 4 : 2.2); Invalidate(); }

    // ─────────────────────────────────────────────
    //  그리기 도구
    // ─────────────────────────────────────────────
    float S => Math.Clamp(Math.Min(VS.Width, VS.Height) / 1080f, 0.5f, 4f);
    int P(float v) => (int)Math.Round(v * S);
    readonly Dictionary<(float, FontStyle, bool, string), Font> _fonts = new();
    /// <summary>글꼴 (크기 = 1080p 기준 픽셀) · 글자는 '글자 크기' 설정만큼 키움 (아이콘은 그대로)</summary>
    Font F(float px, FontStyle st = FontStyle.Regular, bool icon = false) => FA(px * S * (icon ? 1 : TS), st, icon);
    /// <summary>글꼴 (크기 = 실제 픽셀) · fam 을 주면 그 글꼴 (가는 · 중간 굵기 · 고정폭)</summary>
    Font FA(float size, FontStyle st = FontStyle.Regular, bool icon = false, string fam = null)
    {
        size = Math.Max(6, size);
        string name = icon ? "Segoe MDL2 Assets" : fam ?? T.Cur.Font.FontFamily.Name;
        var k = (MathF.Round(size, 1), st, icon, name);
        if (!_fonts.TryGetValue(k, out var f))
        {
            try { f = new Font(name, size, st, GraphicsUnit.Pixel); }
            catch { f = new Font(FontFamily.GenericSansSerif, size, st, GraphicsUnit.Pixel); }
            _fonts[k] = f;
        }
        return f;
    }
    /// <summary>덱 버튼 글자 글꼴: 서브 모니터 설정의 '덱 글꼴' (비었거나 지워진 글꼴이면 앱 글꼴)</summary>
    static string DeckFam { get { var n = Program.Cfg.SubMonitor?.DeckFont; return Theme.IsInstalled(n) ? n : null; } }
    /// <summary>글꼴 설정이 바뀌면 만들어 둔 글꼴을 버리고 다시 그림</summary>
    public void ResetFonts()
    {
        foreach (var x in _fonts.Values) x.Dispose();
        _fonts.Clear();
        Invalidate();
    }
    static Theme Th => T.Cur;
    Color CardC => Th.Dark ? Theme.Mix(Th.Surface, Th.Window, 0.35f) : Th.Surface;
    Color Card2 => Th.Dark ? Theme.Mix(Th.Surface2, Th.Window, 0.2f) : Th.Surface2;

    // 글자 그리기 (서브 모니터는 Graphics 이동을 쓰지 않으므로 TextRenderer 그대로)
    static void TR(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags fl) => TextRenderer.DrawText(g, s, f, r, c, fl);
    static void TR(Graphics g, string s, Font f, Point p, Color c, TextFormatFlags fl) => TextRenderer.DrawText(g, s, f, p, c, fl);
    static void Txt(Graphics g, string s, Font f, RectangleF r, Color c, TextFormatFlags fl = TextFormatFlags.Left | TextFormatFlags.VerticalCenter)
        => TR(g, s ?? "", f, Rectangle.Round(r), c, fl | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    static void Txt(Graphics g, string s, Font f, float x, float y, Color c) => TR(g, s ?? "", f, new Point((int)x, (int)y), c, TextFormatFlags.NoPadding);
    static Size Measure(string s, Font f) => TextRenderer.MeasureText(s ?? "", f, Size.Empty, TextFormatFlags.NoPadding);

    void Box(Graphics g, RectangleF r, Color fill, float rad = 18, Color? border = null)
    {
        using var p = Theme.RoundRect(r, P(Rad(rad)));
        using (var b = new SolidBrush(fill)) g.FillPath(b, p);
        if (border is Color bc) using (var pen = new Pen(bc, Math.Max(1, S))) g.DrawPath(pen, p);
    }

    void Button(Graphics g, RectangleF r, string text, string glyph, bool primary, Action click, bool enabled = true, float rad = 14)
    {
        bool down = _press != null && _press.R == r;
        var fill = !enabled ? Theme.Mix(Card2, CardC, 0.5f) : primary ? (down ? Theme.Darken(Th.Accent, 0.15f) : Th.Accent) : (down ? Th.Pressed : Card2);
        ButtonFace(g, r, fill, rad, primary, down, enabled);
        var fg = !enabled ? Th.SubText : primary ? Th.AccentText : Th.Text;
        float fs = Math.Min(24, r.Height / S * 0.36f);
        string label = text == null ? null : I18n.T(text);
        if (glyph != null && string.IsNullOrEmpty(label))
            Txt(g, glyph, F(fs * 1.25f, FontStyle.Regular, true), r, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        else
        {
            var tf = F(fs, FontStyle.Bold);
            float gw = glyph != null ? fs * S * 1.5f : 0;
            float tw = Math.Min(r.Width - P(16) - gw, Measure(label, tf).Width);
            float x = r.X + (r.Width - tw - gw) / 2;
            if (glyph != null) Txt(g, glyph, F(fs * 1.1f, FontStyle.Regular, true), new RectangleF(x, r.Y, gw, r.Height), fg);
            Txt(g, label, tf, new RectangleF(x + gw, r.Y, tw + 2, r.Height), fg);
        }
        if (enabled && click != null) _hits.Add(new Hit { R = r, Click = _ => click() });
    }

    void Bar(Graphics g, RectangleF r, float frac, Color c, Color? back = null)
    {
        Box(g, r, back ?? Theme.Mix(Card2, Th.Border, 0.3f), r.Height / 2 / S);
        frac = Math.Clamp(frac, 0, 1);
        if (frac > 0.002f) Box(g, new RectangleF(r.X, r.Y, Math.Max(r.Height, r.Width * frac), r.Height), c, r.Height / 2 / S);
    }

    static Color LoadColor(float v) => v >= 90 ? Th.Danger : v >= 70 ? Th.Warn : Th.Accent;

    // ─────────────────────────────────────────────
    //  화면
    // ─────────────────────────────────────────────
    // 화면 돌리기: 글자(TextRenderer · GDI)는 회전을 따르지 않으므로
    // 돌린 크기(VS) 그대로 비트맵에 그린 뒤 그 비트맵을 돌려서 붙인다
    // 번인 방지 픽셀 이동도 같은 방식: Graphics 이동(TranslateTransform)은 TextRenderer 글자와 도형이 다르게 움직이므로
    // (화면 · 캡처에 따라 0배 또는 2배) 이동 없이 비트맵에 그린 뒤 그 비트맵을 옮겨 붙인다 → 글자 · 도형이 늘 같이 움직임
    Bitmap _rotBuf;
    protected override void OnPaint(PaintEventArgs e)
    {
        _shiftNow = _saverNow != null ? PointF.Empty : Shift;
        int dx = (int)Math.Round(_shiftNow.X), dy = (int)Math.Round(_shiftNow.Y);
        _shiftNow = new PointF(dx, dy);
        if (Rot == 0 && dx == 0 && dy == 0) { _rotBuf?.Dispose(); _rotBuf = null; PaintAll(e.Graphics); return; }
        var vs = VS;
        if (_rotBuf == null || _rotBuf.Size != vs) { _rotBuf?.Dispose(); _rotBuf = new Bitmap(Math.Max(1, vs.Width), Math.Max(1, vs.Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb); }
        using (var bg = Graphics.FromImage(_rotBuf)) { bg.Clear(Color.Black); PaintAll(bg); }
        var g = e.Graphics;
        ApplyRotation(g);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
        int w = vs.Width, h = vs.Height;
        g.DrawImage(_rotBuf, new Rectangle(dx, dy, w, h));
        // 옮겨서 빈 가장자리는 그 가장자리 한 줄을 늘려 채움 (위쪽 탭 색 · 배경이 끊기지 않게)
        if (dy > 0) g.DrawImage(_rotBuf, new Rectangle(dx, 0, w, dy), new Rectangle(0, 0, w, 1), GraphicsUnit.Pixel);
        if (dy < 0) g.DrawImage(_rotBuf, new Rectangle(dx, h + dy, w, -dy), new Rectangle(0, h - 1, w, 1), GraphicsUnit.Pixel);
        if (dx > 0) g.DrawImage(_rotBuf, new Rectangle(0, 0, dx, h), new Rectangle(0, 0, 1, h), GraphicsUnit.Pixel);
        if (dx < 0) g.DrawImage(_rotBuf, new Rectangle(w + dx, 0, -dx, h), new Rectangle(w - 1, 0, 1, h), GraphicsUnit.Pixel);
    }

    void PaintAll(Graphics g)
    {
        Theme.HQ(g);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        if (_saverNow != null) { _hits.Clear(); _press = null; DrawSaver(g); return; }
        PaintBack(g, new RectangleF(0, 0, VS.Width, VS.Height));
        var pressKey = _press;
        _hits.Clear();
        // 탭을 숨긴 동안: 기본은 자리를 그대로 두고(누를 곳이 안 움직임), '빈 자리 채우기' 면 위까지 늘림
        float bar = BarFilled ? 0 : P(84);
        // 위쪽 탭 자동 숨기기: 자리는 그대로 두고 (누를 곳이 움직이지 않게) 그리지만 않는다
        if (!_barHidden && !_hideFillPreview) PaintTopBar(g, new RectangleF(0, 0, VS.Width, bar));
        // 번인 방지: 몇 분마다 화면 전체를 몇 픽셀씩 옮김 — OnPaint 에서 그린 그림째 옮긴다 (누른 위치도 같이 되돌림)
        var saved = g.Save();
        if (!_barHidden && !_hideFillPreview) DrawTop(g, new RectangleF(0, 0, VS.Width, bar));
        float top = bar > 0 ? bar + P(8) : P(28);
        var body = new RectangleF(P(28), top, VS.Width - P(56), VS.Height - top - P(28));
        try
        {
            switch (_page)
            {
                // PC 상태: 태블릿 대시보드처럼 테마마다 다른 모양을 가장자리까지
                case "stats": DrawDash(g, new RectangleF(0, bar, VS.Width, VS.Height - bar)); break;
                case "media": DrawMedia(g, body); break;
                case "clock": DrawClockOnly(g, body); break;
                case "clocknotif": DrawClockNotif(g, body); break;
                case "clockdeck": DrawClockDeck(g, body); break;
                case "renow": DrawReNowPage(g, body); break;
                default: DrawDeck(g, body); break;
            }
        }
        catch (Exception ex) { Txt(g, ex.Message, F(20), body, Th.Danger); }
        // 누르고 있는 동안 다시 그려도 같은 자리의 새 영역으로 이어 간다 (값이 바뀐 슬라이더)
        if (pressKey != null && _press == pressKey) { var same = _hits.FirstOrDefault(h => h.R == pressKey.R); if (same != null) _press = same; }
        g.Restore(saved);
        DrawToast(g);
        // 오래 안 만지면 어둡게 (밝기 = 설정의 %)
        if (_dimNow)
            using (var b = new SolidBrush(Color.FromArgb((int)(255 * (1 - Math.Clamp(Opt.DimLevel, 5, 90) / 100f)), 0, 0, 0))) g.FillRectangle(b, new Rectangle(Point.Empty, VS));
    }

    bool IsClockPage => _page == "clock" || _page == "clocknotif" || _page == "clockdeck";

    void DrawTop(Graphics g, RectangleF r)
    {
        float h = P(56), y = r.Y + (r.Height - h) / 2;
        // 오른쪽: 닫기 · 설정 (늘 보임)
        float rx = r.Right - P(24) - h;
        Button(g, new RectangleF(rx, y, h, h), null, "", false, () => Close());
        rx -= h + P(10);
        Button(g, new RectangleF(rx, y, h, h), null, "", false, () => OpenSettings?.Invoke());
        rx -= P(16);

        // 탭 모양 (설정 › 화면 모양 › 위쪽 탭): 아이콘만 · 글자만 · 고른/올린 탭만 글자 · 늘 아이콘+글자
        // 자리가 모자라면 덜 중요한 것부터 뺀다: 시계 → 로고 → ReNow 상태 → (늘 아이콘+글자) 글자를 아이콘 아래 짧게
        var vis = VisiblePages(Program.Cfg.SubMonitor);
        var tf = F(22, FontStyle.Bold);
        var sf = F(15, FontStyle.Bold);
        float tabGap = P(8);
        string mode = TabStyleNow is "icon" or "text" or "hover" ? TabStyleNow : "both";
        bool stacked = false, shortText = false;
        float TabW(string k)
        {
            bool lbl = mode switch { "icon" => false, "hover" => k == _page || k == _hoverTab, _ => true };
            if (!lbl) return P(70);
            if (mode == "text") return Measure(shortText ? I18n.T(PageShort(k)) : I18n.T(PageName(k)), tf).Width + P(28);
            if (stacked) return Math.Max(P(70), Measure(I18n.T(PageShort(k)), sf).Width + P(20));
            return Measure(I18n.T(PageName(k)), tf).Width + P(84);
        }
        float TabsW() => vis.Sum(TabW) + tabGap * (vis.Count - 1);
        var lf = F(26, FontStyle.Bold);
        float logoW = Ch == Chrome.XP ? Measure(Program.AppName, lf).Width + P(60) + P(20) : Measure(Program.AppName, lf).Width + P(24);
        string state = (string)_renow?["state"];
        string rnText = _renow == null ? null : "Rewynd " + (state == "buffering" ? $"{(double?)_renow["bufferedSeconds"] ?? 0:0}s" : I18n.T(RnWord(state)));
        var rf = F(20, FontStyle.Bold);
        float rnW = rnText == null ? 0 : Measure(rnText, rf).Width + P(14) + P(10) + P(26);
        string now = HourMin(DateTime.Now) + (AmPm(DateTime.Now) is { Length: > 0 } apm ? " " + apm : "");
        var cf = F(30, FontStyle.Bold);
        float clockW = IsClockPage ? 0 : Measure(now, cf).Width + P(8);
        float avail = rx - P(24);
        bool logo = true, clock = clockW > 0, rn = rnText != null;
        float Need() => (logo ? logoW : 0) + TabsW() + (rn ? rnW : 0) + (clock ? clockW : 0) + P(16);
        if (Need() > avail) clock = false;
        if (Need() > avail) logo = false;
        if (Need() > avail && mode == "both") stacked = true;
        if (Need() > avail && mode == "text") shortText = true;
        if (Need() > avail) rn = false;

        if (rn)
        {
            var col = state == "buffering" ? Th.Rec : state == "error" ? Th.Warn : Th.SubText;
            float tw = Measure(rnText, rf).Width;
            rx -= tw;
            Txt(g, rnText, rf, new RectangleF(rx, r.Y, tw + 2, r.Height), BarText);
            float d = P(14); rx -= d + P(10);
            using (var b = new SolidBrush(col)) g.FillEllipse(b, rx, r.Y + (r.Height - d) / 2, d, d);
            rx -= P(26);
        }
        if (clock)
        {
            float tw = Measure(now, cf).Width;
            Txt(g, now, cf, new RectangleF(rx - tw, r.Y, tw + 2, r.Height), BarText);
            rx -= tw + P(8);
        }

        float x = P(24);
        if (logo)
        {
            if (Ch == Chrome.XP) { PaintXpStart(g, new RectangleF(0, r.Y + P(6), 0, r.Height - P(12)), Program.AppName, lf); x = logoW; }
            else { Txt(g, Program.AppName, lf, new RectangleF(x, r.Y, logoW, r.Height), BarText); x += logoW; }
        }
        // 탭이 남는 자리를 채운다 (오른쪽에 빈칸이 남지 않게 · 모자라면 같은 비율로 줄이고 글자는 …)
        float tabEnd = rx - P(16), natural = vis.Sum(TabW), room = tabEnd - x - tabGap * (vis.Count - 1);
        float k0 = natural > 0 ? Math.Max(0.2f, room / natural) : 1;
        _tabRects.Clear();
        var cc = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;
        foreach (var k in vis)
        {
            float w = TabW(k) * k0;
            bool tall = mode == "both" && stacked;
            var tr = tall ? new RectangleF(x, r.Y + P(5), w, r.Height - P(10)) : new RectangleF(x, y, w, h);
            bool sel = _page == k;
            var fg = PaintTab(g, tr, sel, _press?.R == tr);
            var gf = F(24, FontStyle.Regular, true);
            bool lbl = mode switch { "icon" => false, "hover" => k == _page || k == _hoverTab, _ => true };
            if (!lbl) Txt(g, PageGlyph(k), gf, tr, fg, cc);
            else if (mode == "text") Txt(g, I18n.T(shortText ? PageShort(k) : PageName(k)), tf, RectangleF.Inflate(tr, -P(10), 0), fg, cc);
            else if (tall)
            {
                // 아이콘 위 · 짧은 이름 아래 (세로 모니터 · 큰 글자)
                Txt(g, PageGlyph(k), F(22, FontStyle.Regular, true), new RectangleF(tr.X, tr.Y + P(4), tr.Width, tr.Height * 0.52f), fg, cc);
                Txt(g, I18n.T(PageShort(k)), sf, new RectangleF(tr.X + P(4), tr.Y + tr.Height * 0.52f, tr.Width - P(8), tr.Height * 0.44f), fg, cc);
            }
            else
            {
                // 아이콘 + 이름을 가운데로 (넓어진 탭에서도 가운데)
                string label = I18n.T(PageName(k));
                float lw = Math.Min(Measure(label, tf).Width, tr.Width - P(64)), gw = P(38), sx = tr.X + Math.Max(P(10), (tr.Width - gw - lw) / 2);
                Txt(g, PageGlyph(k), gf, new RectangleF(sx, tr.Y, P(32), tr.Height), fg);
                Txt(g, label, tf, new RectangleF(sx + gw, tr.Y, Math.Max(P(10), lw + 2), tr.Height), fg);
            }
            string key = k;
            _tabRects[key] = tr;
            _hits.Add(new Hit { R = tr, Click = _ => Go(key) });
            x += w + tabGap;
        }
    }

    // 위쪽 탭: 마우스를 올린 탭 ('고른/올린 탭만 글자' 모양)
    readonly Dictionary<string, RectangleF> _tabRects = new();
    string _hoverTab;
    void TrackTabHover(Point p)
    {
        string over = null;
        foreach (var (k, rr) in _tabRects) if (rr.Contains(p)) { over = k; break; }
        if (over != _hoverTab) { _hoverTab = over; if (TabStyleNow == "hover") Invalidate(); }
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hoverTab != null) { _hoverTab = null; if (TabStyleNow == "hover") Invalidate(); } }

    static string RnWord(string state) => state switch { "error" => "오류", "starting" => "시작 중", "waiting" => "대기 중", "stopped" => "일시정지", _ => "꺼짐" };

    void DrawToast(Graphics g)
    {
        if (_toast == null || DateTime.Now > _toastUntil) return;
        var f = F(24, FontStyle.Bold);
        var sz = Measure(_toast, f);
        float w = Math.Min(VS.Width - P(80), sz.Width + P(60)), h = PT(64);
        var r = new RectangleF((VS.Width - w) / 2, VS.Height - h - P(40), w, h);
        Box(g, r, _toastBad ? Th.Danger : Theme.Mix(Th.Text, Th.Window, 0.12f), 32);
        Txt(g, _toast, f, r, _toastBad ? Color.White : Th.Window, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    // ── 덱 ──────────────────────────────────────
    void DrawDeck(Graphics g, RectangleF body)
    {
        var doc = DeckDoc();
        var pages = doc?["pages"] as JsonArray ?? new JsonArray();
        _sliders.Clear();
        if (pages.Count == 0) { Txt(g, I18n.T("덱이 비어 있습니다 — TapDeck 창의 '덱 편집' 에서 버튼을 만드세요."), F(26), body, Th.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); return; }
        if (_deckPage >= pages.Count) _deckPage = 0;
        var page = pages[_deckPage];
        // 아래: 페이지 고르기 (숨긴 폴더 페이지면 '뒤로')
        var visible = pages.Select((p, i) => (p, i)).Where(x => (bool?)x.p?["hidden"] != true).ToList();
        bool inFolder = (bool?)page?["hidden"] == true;
        float tabH = (visible.Count > 1 || inFolder) ? P(64) : 0;
        if (tabH > 0)
        {
            float x = body.X, y = body.Bottom - tabH;
            if (inFolder)
            {
                var br = new RectangleF(x, y, P(170), tabH);
                Button(g, br, "뒤로", "", true, () => { _deckPage = visible.FirstOrDefault().i; Invalidate(); });
                x += br.Width + P(12);
            }
            foreach (var (p, i) in visible)
            {
                string name = (string)p?["name"] ?? $"{i + 1}";
                var f = F(22, FontStyle.Bold);
                float w = Math.Min(P(320), Measure(name, f).Width + P(48));
                if (x + w > body.Right) break;
                var tr = new RectangleF(x, y, w, tabH);
                int idx = i;
                Button(g, tr, name, null, i == _deckPage, () => { _deckPage = idx; Invalidate(); });
                x += w + P(10);
            }
            // 왜 이 페이지인지 (탭 오른쪽)
            if (_rule != null && _rule.Why[0] != "늘" && (string)page?["id"] == _rule.Page && body.Right - x > P(160)) Txt(g, "✦ " + string.Join(" · ", _rule.Why.Select(DeckTools.WhyText)), F(18), new RectangleF(x + P(10), y, body.Right - x - P(10), tabH), Th.SubText, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            body = new RectangleF(body.X, body.Y, body.Width, body.Height - tabH - P(18));
        }
        var btns = (page?["buttons"] as JsonArray)?.Where(b => b != null).ToList() ?? new();
        if (btns.Count == 0) { Txt(g, I18n.T("이 페이지에는 버튼이 없습니다"), F(26), body, Th.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); return; }
        int cols = Math.Clamp((int?)doc["columns"] ?? 5, 1, 12);
        if (Portrait) cols = Math.Min(cols, 4);   // 세로 배치
        int rows = (int?)doc["rows"] ?? 0;
        int need = (btns.Count + cols - 1) / cols;
        rows = Math.Max(rows > 0 ? rows : need, need);
        float gap = P(Math.Clamp((int?)doc["gap"] ?? 16, 4, 40) * 1.2f);
        float tile = Math.Min((body.Width - gap * (cols - 1)) / cols, (body.Height - gap * (rows - 1)) / rows);
        float gw = cols * tile + (cols - 1) * gap, gh = rows * tile + (rows - 1) * gap;
        float ox = body.X + (body.Width - gw) / 2, oy = body.Y + (body.Height - gh) / 2;
        int labelSize = (int?)doc["labelSize"] ?? 14;
        float radius = (float?)doc["radius"] is float rr ? rr * S * 1.4f : P(22);
        int longMs = (int?)doc["longMs"] ?? 500;
        for (int i = 0; i < btns.Count; i++)
        {
            var b = btns[i];
            var r = new RectangleF(ox + i % cols * (tile + gap), oy + i / cols * (tile + gap), tile, tile);
            DrawTile(g, b, r, Math.Min(radius, tile / 2), labelSize);
            string kind = (string)b["kind"] ?? "button";
            if (kind == "empty") continue;
            var bb = b;
            if (kind == "slider" && (string)b["slider"]?["target"] != "steps")
            {
                string id = (string)b["id"]; _sliders.Add(id);
                var tr = new RectangleF(r.X + r.Width * 0.1f, r.Y, r.Width * 0.8f, r.Height);
                _hits.Add(new Hit
                {
                    R = tr,
                    Slide = f =>
                    {
                        int v = (int)Math.Round(f * 100);
                        lock (_sliderVals) { if (_sliderVals.TryGetValue(id, out var old) && old == v) return; _sliderVals[id] = v; }
                        if ((DateTime.Now - _lastSet).TotalMilliseconds > 60) { _lastSet = DateTime.Now; RunTile(bb, "set", v); }
                        _slideEnd = () => { int fv; lock (_sliderVals) fv = _sliderVals[id]; RunTile(bb, "set", fv); };
                    }
                });
            }
            else if (kind == "dial")
            {
                float third = r.Width / 3;
                _hits.Add(new Hit { R = new RectangleF(r.X, r.Y, third, r.Height), Click = _ => RunTile(bb, "left") });
                _hits.Add(new Hit { R = new RectangleF(r.X + third, r.Y, third, r.Height), Click = _ => RunTile(bb, "press") });
                _hits.Add(new Hit { R = new RectangleF(r.X + third * 2, r.Y, third, r.Height), Click = _ => RunTile(bb, "right") });
            }
            else
                _hits.Add(new Hit { R = r, Click = ms =>
                {
                    bool lng = ms >= longMs && bb["longAction"] != null; PointF? at = null;
                    if (!lng && bb["piece"] != null && _pieces.TryGetValue(CurDeck().Key((string)bb["id"]), out var pc) && pc.im != null) { var q = PieceRect(r, pc.im); at = new(Math.Clamp((_pressPt.X - q.X) / q.Width, 0, 1), Math.Clamp((_pressPt.Y - q.Y) / q.Height, 0, 1)); }
                    RunTile(bb, lng ? "long" : "main", null, at);
                } });
        }
    }
    DateTime _lastSet;

    /// <summary>타일 가운데에 비율 그대로 들어간 조각의 자리</summary>
    static RectangleF PieceRect(RectangleF r, Image im) { float k = Math.Min(r.Width / im.Width, r.Height / im.Height); return new(r.X + (r.Width - im.Width * k) / 2, r.Y + (r.Height - im.Height * k) / 2, im.Width * k, im.Height * k); }

    void DrawTile(Graphics g, JsonNode b, RectangleF r, float radius, int deckLabel)
    {
        string kind = (string)b["kind"] ?? "button";
        using var path = Theme.RoundRect(r, radius);
        if (kind == "empty")
        {
            using var pen = new Pen(Color.FromArgb(60, Th.SubText), Math.Max(1, 2 * S)) { DashStyle = DashStyle.Dash };
            g.DrawPath(pen, path);
            return;
        }
        bool on = IsOn(b); var live = LiveOf(b);
        bool down = _press != null && r.Contains(_press.R.X + _press.R.Width / 2, _press.R.Y + _press.R.Height / 2);
        var c = DeckEditor.ParseColor(on ? ((string)b["onColor"] ?? (string)b["color"]) : (string)b["color"], Card2);
        if (down) c = Theme.Darken(c, 0.25f);
        PaintTile(g, r, radius, c, on);
        var fg = DeckEditor.ParseColor((string)b["textColor"], b["color"] == null && !on ? Th.Text : Color.White);
        bool hideLabel = (bool?)b["hideLabel"] == true;
        float iconArea = hideLabel ? 0.62f : 0.46f;
        string img = (string)b["image"];
        _pieces.TryGetValue(b["piece"] != null ? CurDeck().Key((string)b["id"]) : "", out var piece);
        if (piece.im != null)
        {
            var st = g.Save(); g.SetClip(path, CombineMode.Intersect); g.Clear(Color.Black); g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(piece.im, PieceRect(r, piece.im)); g.Restore(st);
            if (piece.err != null) { using var dim = new SolidBrush(Color.FromArgb(170, 0, 0, 0)); g.FillPath(dim, path); }
        }
        else if (img != null)
        {
            if (!_imgs.TryGetValue(img, out var im)) _imgs[img] = im = DeckEditor.DataUrlToImage(img);
            if (im != null)
            {
                float sz = Math.Min(r.Width, r.Height) * iconArea;
                var ir = new RectangleF(r.X + (r.Width - sz) / 2, r.Y + r.Height * (hideLabel ? 0.19f : 0.12f), sz, sz);
                g.DrawImage(im, ir);
            }
        }
        else
        {
            string ic = (on ? (string)b["onIcon"] : null) ?? (string)b["icon"] ?? "";
            string glyph = Glyph(ic);
            var ir = new RectangleF(r.X, r.Y + r.Height * (hideLabel ? 0.18f : 0.1f), r.Width, r.Height * iconArea);
            if (glyph != null)
                TR(g, glyph, F(r.Height * 0.3f / S, FontStyle.Regular, true), Rectangle.Round(ir), Color.FromArgb(235, fg), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            else
            {
                string label0 = (string)b["label"] ?? ic;
                string letter = string.IsNullOrEmpty(label0) ? "" : char.ToUpper(label0[0]).ToString();
                TR(g, letter, FA(r.Height * 0.26f, FontStyle.Bold, false, DeckFam), Rectangle.Round(ir), Color.FromArgb(200, fg), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
        if (kind == "slider")
        {
            int v; lock (_sliderVals) v = _sliderVals.TryGetValue((string)b["id"] ?? "", out var x) ? x : -1;
            var sr = new RectangleF(r.X + r.Width * 0.12f, r.Y + r.Height * 0.56f, r.Width * 0.76f, Math.Max(4, r.Height * 0.06f));
            Bar(g, sr, v < 0 ? 0 : v / 100f, Color.FromArgb(240, fg), Color.FromArgb(70, 0, 0, 0));
            if (v >= 0) TR(g, v + "%", FA(r.Height * 0.09f, FontStyle.Bold, false, DeckFam), new Point((int)(sr.Right - P(2)), (int)(sr.Y - r.Height * 0.14f)), fg, TextFormatFlags.Right | TextFormatFlags.NoPadding);
        }
        if (kind == "dial")
        {
            var f = F(r.Height * 0.12f / S, FontStyle.Bold);
            TR(g, "⟲", f, Rectangle.Round(new RectangleF(r.X, r.Y + r.Height * 0.1f, r.Width * 0.3f, r.Height * 0.3f)), Color.FromArgb(180, fg), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TR(g, "⟳", f, Rectangle.Round(new RectangleF(r.Right - r.Width * 0.3f, r.Y + r.Height * 0.1f, r.Width * 0.3f, r.Height * 0.3f)), Color.FromArgb(180, fg), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        if (!hideLabel)
        {
            string label = (on ? (string)b["onLabel"] : null) ?? (string)b["label"] ?? "";
            if (kind == "folder") label = "› " + label;
            float size = Math.Clamp(((int?)b["labelSize"] ?? deckLabel) * r.Width / 150f, 8, 80);
            var f = FA(size, FontStyle.Bold, false, DeckFam);
            var lr = new RectangleF(r.X + r.Width * 0.06f, r.Y + r.Height * 0.62f, r.Width * 0.88f, r.Height * 0.34f);
            // Windows 10 라이브 타일: 이름은 왼쪽 아래
            var lf = Ch == Chrome.Win10 ? TextFormatFlags.Left | TextFormatFlags.Bottom : TextFormatFlags.HorizontalCenter | TextFormatFlags.Top;
            if (Ch == Chrome.Win10) lr = new RectangleF(r.X + r.Width * 0.07f, r.Y + r.Height * 0.6f, r.Width * 0.86f, r.Height * 0.34f);
            if (piece.im != null) { using var strip = new SolidBrush(Color.FromArgb(150, 0, 0, 0)); g.FillRectangle(strip, r.X, lr.Y + lr.Height * 0.3f, r.Width, r.Bottom - lr.Y - lr.Height * 0.3f); lr.Y += lr.Height * 0.4f; lr.Height *= 0.6f; }
            TR(g, I18n.T(label), f, Rectangle.Round(lr), fg, lf | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
        if (piece.err != null) TR(g, I18n.T(piece.err), FA(r.Height * 0.075f, FontStyle.Regular, false, DeckFam), Rectangle.Round(RectangleF.Inflate(r, -r.Width * 0.08f, -r.Height * 0.2f)), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        if (live != null || b["piece"] == null)
        {
            // 하는 중: 노란 점 셋 · 문제: 빨간 표시
            float d = r.Width * 0.17f; var mark = new RectangleF(r.Right - d * 1.3f, r.Bottom - d * 1.3f, d, d);
            if (live?.S == "busy" || FlowRuns.Running(CurDeck().Key((string)b["id"]))) { using var w = new SolidBrush(Color.Gold); for (int i = 0; i < 3; i++) g.FillEllipse(w, mark.X + i * d * 0.36f, mark.Y + d * 0.5f, d * 0.24f, d * 0.24f); }
            else if (live?.S == "bad")
            {
                using var red = new SolidBrush(Color.FromArgb(229, 72, 77)); using var pen = new Pen(Color.White, Math.Max(1.5f, r.Width * 0.012f)); g.FillEllipse(red, mark); g.DrawEllipse(pen, mark);
                TR(g, "!", FA(d * 0.62f, FontStyle.Bold, false, DeckFam), Rectangle.Round(mark), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
        if (b["longAction"] != null) { float d = Math.Max(5, r.Width * 0.045f); using var dot = new SolidBrush(Color.FromArgb(200, 255, 255, 255)); g.FillEllipse(dot, r.Right - d * 2.4f, r.Y + d * 1.4f, d, d); }
    }

    /// <summary>덱 아이콘 이름 → Segoe MDL2 글리프 (없는 건 null → 라벨 첫 글자)</summary>
    static string Glyph(string name) => name switch
    {
        "bolt" or "macro" => "", "replay" => "", "timer" => "", "screenshot" or "camera" => "", "monitor" or "desktop" => "",
        "prev" => "", "play" => "", "pause" => "", "next" => "", "stop" => "", "mute" => "", "volup" => "",
        "voldown" => "", "mic" or "micon" => "", "headset" => "", "speaker" => "", "calc" => "", "web" => "",
        "copy" => "", "paste" => "", "cut" => "", "lock" => "", "unlock" => "", "undo" => "", "redo" => "",
        "save" => "", "folder" => "", "folderopen" => "", "game" or "steam" => "", "music" or "spotify" => "", "chat" or "discord" => "",
        "power" => "", "restart" or "refresh" => "", "sleep" or "dark" => "", "star" => "", "heart" => "", "photo" => "",
        "keyboard" => "", "mouse" => "", "home" => "", "search" => "", "settings" => "", "terminal" => "", "code" => "",
        "bug" => "", "cloud" => "", "download" => "", "upload" => "", "mail" => "", "phone" => "", "calendar" => "",
        "clock" or "alarm" => "", "light" or "brightness" => "", "wifi" => "", "bluetooth" => "", "battery" => "", "print" => "",
        "share" => "", "link" => "", "edit" => "", "delete" => "", "add" => "", "remove" => "", "check" => "",
        "close" => "", "up" => "", "down" => "", "left" or "back" => "", "right" => "", "fullscreen" => "",
        "zoomin" => "", "zoomout" => "", "record" => "", "live" or "stream" or "obs" or "twitch" or "youtube" => "", "document" => "",
        "note" => "", "chart" => "", "storage" => "", "flag" => "", "pin" => "", "bookmark" => "", "tag" => "",
        "shop" => "", "car" or "travel" => "", "person" => "", "group" => "", "smile" => "", "shield" => "",
        "eye" => "", "eyeoff" => "", "apps" or "grid" => "", "list" => "", "cpu" or "memory" => "", "dial" => "", "toggle" => "",
        "windows" => "", "translate" or "dictionary" => "", "key" => "", "money" or "gift" => "", "fire" or "rocket" => "",
        _ => null
    };

    static string Join(params string[] parts) => string.Join("  ·  ", parts.Where(p => !string.IsNullOrEmpty(p)));

    // ── 미디어 · 믹서 ───────────────────────────
    readonly Dictionary<string, (int v, DateTime until)> _held = new();

    void DrawMedia(Graphics g, RectangleF body)
    {
        bool portrait = Portrait;
        float gap = P(24);
        RectangleF left, right;
        if (portrait) { left = new RectangleF(body.X, body.Y, body.Width, body.Height * 0.38f); right = new RectangleF(body.X, left.Bottom + gap, body.Width, body.Bottom - left.Bottom - gap); }
        else { left = new RectangleF(body.X, body.Y, body.Width * 0.4f, body.Height); right = new RectangleF(left.Right + gap, body.Y, body.Right - left.Right - gap, body.Height); }
        DrawNowPlaying(g, left);
        DrawMixer(g, right);
    }

    void DrawNowPlaying(Graphics g, RectangleF r)
    {
        var c = CardBox(g, r, "지금 재생 중", "");
        var np = _np;
        bool active = (bool?)np?["active"] == true;
        float btnH = P(92), btnW = P(120);
        float infoH = PT(150);
        float art = Math.Max(P(60), Math.Min(c.Width, c.Height - btnH - infoH - P(30)));
        var ar = new RectangleF(c.X + (c.Width - art) / 2, c.Y, art, art);
        if (_art != null && active)
        {
            using var p = Theme.RoundRect(ar, P(18));
            var clip = g.Clip; g.SetClip(p); g.DrawImage(_art, ar); g.Clip = clip;
        }
        else
        {
            Box(g, ar, Card2, 18);
            Txt(g, "", F(art / S * 0.35f, FontStyle.Regular, true), ar, Th.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        float y = ar.Bottom + P(18);
        var cflag = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;
        Txt(g, active ? (string)np["title"] : I18n.T("재생 중인 미디어 없음"), F(30, FontStyle.Bold), new RectangleF(c.X, y, c.Width, PT(44)), Th.Text, cflag); y += PT(46);
        Txt(g, active ? Join((string)np["artist"], (string)np["app"]) : I18n.T("음악 · 동영상을 틀면 여기에 나옵니다"), F(21), new RectangleF(c.X, y, c.Width, PT(32)), Th.SubText, cflag); y += PT(40);
        double pos = (double?)np?["positionSec"] ?? 0, dur = (double?)np?["durationSec"] ?? 0;
        if (active && dur > 0)
        {
            Bar(g, new RectangleF(c.X, y + P(6), c.Width, P(8)), (float)(pos / dur), Th.Accent);
            Txt(g, $"{(int)pos / 60}:{(int)pos % 60:00}", F(16), new RectangleF(c.X, y + P(18), PT(100), PT(24)), Th.SubText);
            Txt(g, $"{(int)dur / 60}:{(int)dur % 60:00}", F(16), new RectangleF(c.Right - PT(100), y + P(18), PT(100), PT(24)), Th.SubText, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
        float bx = c.X + (c.Width - btnW * 3 - P(24) * 2) / 2, by = c.Bottom - btnH;
        bool playing = (bool?)np?["playing"] == true;
        Button(g, new RectangleF(bx, by, btnW, btnH), null, "", false, () => Media("prev"), true, 46);
        Button(g, new RectangleF(bx + btnW + P(24), by, btnW, btnH), null, playing ? "" : "", true, () => Media("playpause"), true, 46);
        Button(g, new RectangleF(bx + (btnW + P(24)) * 2, by, btnW, btnH), null, "", false, () => Media("next"), true, 46);
    }

    void Media(string a)
    {
        Task.Run(() => { try { SystemControl.Media(a); } catch { } });
        // 바로 다시 읽기 (재생/일시정지 아이콘)
        Task.Delay(350).ContinueWith(_ => { Interlocked.Exchange(ref _busyNp, 0); try { BeginInvoke(new Action(() => RefreshData(true))); } catch { } });
    }

    int ShownVol(string key, int real)
    {
        lock (_held) { if (_held.TryGetValue(key, out var h) && (h.until > DateTime.Now || _press != null)) return h.v; }
        return real;
    }
    void Hold(string key, int v) { lock (_held) _held[key] = (v, DateTime.Now.AddSeconds(1.2)); }

    void DrawMixer(Graphics g, RectangleF r)
    {
        var m = _mixer;
        var c = CardBox(g, r, "볼륨 믹서", "");
        if (m == null) { Txt(g, I18n.T("소리 장치를 읽는 중…"), F(22), c, Th.SubText); return; }
        Txt(g, (string)m["device"], F(18), new RectangleF(r.X + PT(200), r.Y + P(16), r.Width - PT(200) - P(22), PT(32)), Th.SubText, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        var rowsList = new List<(string key, string name, int vol, bool muted, double peak, Image icon, string glyph, Action<int> set, Action mute)>();
        var ms = m["master"];
        rowsList.Add(("master", I18n.T("전체 볼륨"), (int?)ms?["volume"] ?? 0, (bool?)ms?["muted"] == true, (double?)ms?["peak"] ?? 0, null, "",
            v => Task.Run(() => SystemControl.SetVolume(v, null)), () => { bool mu = (bool?)ms?["muted"] == true; Task.Run(() => SystemControl.SetVolume(null, !mu)); }));
        var mic = (m["mics"] as JsonArray)?.FirstOrDefault(x => (bool?)x?["default"] == true);
        if (mic != null)
        {
            string id = (string)mic["id"];
            rowsList.Add(("mic", (string)mic["name"] ?? I18n.T("마이크"), (int?)mic["volume"] ?? 0, (bool?)mic["muted"] == true, (double?)mic["peak"] ?? 0, null, "",
                v => Task.Run(() => Audio.SetMic(id, v, null)), () => { bool mu = (bool?)mic["muted"] == true; Task.Run(() => Audio.SetMic(id, null, !mu)); }));
        }
        foreach (var a in (m["apps"] as JsonArray)?.Where(x => x != null) ?? Enumerable.Empty<JsonNode>())
        {
            string id = (string)a["id"]; int pid = (int?)a["pid"] ?? 0;
            Image ic = null; lock (_icons) _icons.TryGetValue(pid, out ic);
            rowsList.Add(("app:" + id, (string)a["name"], (int?)a["volume"] ?? 0, (bool?)a["muted"] == true, (double?)a["peak"] ?? 0, ic, (bool?)a["system"] == true ? "" : "",
                v => Task.Run(() => Audio.SetApp(id, v, null, null)), () => { bool mu = (bool?)a["muted"] == true; Task.Run(() => Audio.SetApp(id, null, null, !mu)); }));
        }
        float rh = P(86);
        int fit = Math.Max(1, (int)(c.Height / rh));
        if (rowsList.Count > fit) rowsList = rowsList.Take(fit).ToList();
        rh = Math.Min(P(104), c.Height / Math.Max(4, rowsList.Count));
        for (int i = 0; i < rowsList.Count; i++)
        {
            var row = rowsList[i];
            var rr = new RectangleF(c.X, c.Y + i * rh, c.Width, rh - P(10));
            if (i == 0 || i == 1 && row.key == "mic") Box(g, rr, Card2, 14);
            float isz = Math.Min(P(44), rr.Height * 0.6f);
            var ir = new RectangleF(rr.X + P(14), rr.Y + (rr.Height - isz) / 2, isz, isz);
            if (row.icon != null) g.DrawImage(row.icon, ir);
            else Txt(g, row.glyph, F(isz / S * 0.7f, FontStyle.Regular, true), ir, Th.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            float nx = ir.Right + P(14), nw = Math.Min(P(300), rr.Width * 0.3f);
            Txt(g, row.name, F(20, FontStyle.Bold), new RectangleF(nx, rr.Y, nw, rr.Height), row.muted ? Th.SubText : Th.Text);
            float mw = Math.Min(P(80), rr.Height);
            var mr = new RectangleF(rr.Right - mw - P(8), rr.Y + (rr.Height - mw * 0.8f) / 2, mw, mw * 0.8f);
            var rowM = row;
            Button(g, mr, null, row.muted ? "" : (row.key == "mic" ? "" : ""), row.muted, () => { rowM.mute(); Requery(); }, true, 12);
            float vx = mr.X - PT(84);
            int shown = ShownVol(row.key, row.vol);
            Txt(g, $"{shown}%", F(22, FontStyle.Bold), new RectangleF(vx, rr.Y, PT(76), rr.Height), Th.Text, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            var tr = new RectangleF(nx + nw + P(16), rr.Y + rr.Height / 2 - P(9), vx - nx - nw - P(36), P(18));
            Bar(g, tr, shown / 100f, row.muted ? Th.SubText : Th.Accent);
            // 소리 막대
            var pr = new RectangleF(tr.X, tr.Bottom + P(8), tr.Width, P(5));
            Bar(g, pr, (float)Math.Sqrt(Math.Clamp(row.peak, 0, 1)) * (shown / 100f), Th.Good, Theme.Mix(Card2, Th.Border, 0.15f));
            // 끌기 영역은 막대보다 크게 (터치)
            string key = row.key;
            _hits.Add(new Hit
            {
                R = new RectangleF(tr.X - P(10), rr.Y, tr.Width + P(20), rr.Height),
                Slide = f =>
                {
                    int v = (int)Math.Round(f * 100);
                    Hold(key, v);
                    if ((DateTime.Now - _lastSet).TotalMilliseconds > 50) { _lastSet = DateTime.Now; rowM.set(v); }
                    _slideEnd = () => { rowM.set(v); Requery(); };
                }
            });
        }
    }

    void Requery() => Task.Delay(150).ContinueWith(_ => { try { BeginInvoke(new Action(() => RefreshData(true))); } catch { } });

    // ── 시계 · 시계+알림 · 시계+알림+덱 ──────────
    /// <summary>세로 배치 (설정 › 배치 방향: 자동이면 돌린 뒤의 화면 모양으로)</summary>
    bool Portrait => (_layoutPreview ?? Opt.Layout) switch { "portrait" => true, "landscape" => false, _ => VS.Width < VS.Height };

    void DrawClockOnly(Graphics g, RectangleF body) => DrawClockFace(g, body);

    void DrawClockNotif(Graphics g, RectangleF body)
    {
        float gap = P(24);
        if (Portrait)
        {
            DrawClockFace(g, new RectangleF(body.X, body.Y, body.Width, body.Height * 0.36f));
            DrawNotifs(g, new RectangleF(body.X, body.Y + body.Height * 0.36f + gap, body.Width, body.Height * 0.64f - gap));
        }
        else
        {
            DrawClockFace(g, new RectangleF(body.X, body.Y, body.Width * 0.56f, body.Height));
            DrawNotifs(g, new RectangleF(body.X + body.Width * 0.56f + gap, body.Y, body.Width * 0.44f - gap, body.Height));
        }
    }

    void DrawClockDeck(Graphics g, RectangleF body)
    {
        float gap = P(24);
        if (Portrait)
        {
            float ch = body.Height * 0.2f, dh = body.Height * 0.5f;
            DrawClockFace(g, new RectangleF(body.X, body.Y, body.Width, ch));
            DrawDeck(g, new RectangleF(body.X, body.Y + ch, body.Width, dh));
            DrawNotifs(g, new RectangleF(body.X, body.Y + ch + dh + gap, body.Width, body.Height - ch - dh - gap));
        }
        else
        {
            float lw = body.Width * 0.36f, ch = body.Height * 0.4f;
            DrawClockFace(g, new RectangleF(body.X, body.Y, lw, ch));
            DrawNotifs(g, new RectangleF(body.X, body.Y + ch + gap, lw, body.Height - ch - gap));
            DrawDeck(g, new RectangleF(body.X + lw + gap, body.Y, body.Width - lw - gap, body.Height));
        }
    }

    // ── ReNow ──────────────────────────────────
    void DrawReNowPage(Graphics g, RectangleF body)
    {
        float gap = P(24);
        RectangleF left, right;
        if (Portrait) { left = new RectangleF(body.X, body.Y, body.Width, body.Height * 0.56f); right = new RectangleF(body.X, left.Bottom + gap, body.Width, body.Bottom - left.Bottom - gap); }
        else { left = new RectangleF(body.X, body.Y, body.Width * 0.5f, body.Height); right = new RectangleF(left.Right + gap, body.Y, body.Right - left.Right - gap, body.Height); }
        DrawReNow(g, left);
        DrawClips(g, right);
    }

    void DrawReNow(Graphics g, RectangleF r)
    {
        var c = CardBox(g, r, "Rewynd · 리플레이", "\uE714");
        var rn = _renow;
        if (rn == null)
        {
            bool inst = ReNowSetup.FindExe() != null;
            Txt(g, I18n.T(inst ? "Rewynd 가 꺼져 있습니다" : "Rewynd 가 설치되어 있지 않습니다 (따로 설치하는 앱입니다)"), F(22), new RectangleF(c.X, c.Y, c.Width, P(80)), Th.SubText, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
            if (inst) Button(g, new RectangleF(c.X, c.Bottom - P(96), Math.Min(c.Width, P(320)), P(96)), "Rewynd 실행", "\uE768", true, () => { try { ReNowSetup.Launch(); Toast("Rewynd 를 실행했습니다", false); } catch (Exception ex) { Toast(ex.Message, true); } });
            return;
        }
        string state = (string)rn["state"];
        var col = state == "buffering" ? Th.Rec : state == "error" ? Th.Warn : Th.SubText;
        float d = P(20);
        using (var b = new SolidBrush(col)) g.FillEllipse(b, c.X, c.Y + P(10), d, d);
        Txt(g, I18n.T((string)rn["status"]), F(28, FontStyle.Bold), new RectangleF(c.X + d + P(14), c.Y, c.Width - d - P(14), PT(40)), Th.Text);
        double buf = (double?)rn["bufferedSeconds"] ?? 0; int rep = (int?)rn["replaySeconds"] ?? 30, sh = (int?)rn["shortSeconds"] ?? 15;
        float y = c.Y + PT(56);
        Bar(g, new RectangleF(c.X, y, c.Width, P(14)), (float)(buf / Math.Max(1, rep)), Th.Rec);
        y += P(22);
        Txt(g, $"{I18n.T("버퍼")} {buf:0} / {rep}s" + ((double?)rn["bufferMB"] is double mb && mb > 0 ? $"  ·  {mb:0} MB" : ""), F(19), new RectangleF(c.X, y, c.Width, PT(30)), Th.SubText);
        y += PT(44);

        // 정보 (두 줄씩)
        var ac = rn["autoClip"];
        var info = new List<(string k, string v)>
        {
            ("대상", (string)rn["target"]),
            ("인코더", Join((string)rn["encoder"], (string)rn["resolution"], (int?)rn["bitrateKbps"] is int kb && kb > 0 ? $"{kb / 1000.0:0.#} Mbps" : null)),
            ("단축키", (string)rn["hotkey"]),
            ("자동 클립", ac == null ? null : I18n.T((bool?)ac["enabled"] == true ? "켬" : "끔") + ((int?)ac["clipsToday"] is int ct && ct > 0 ? $"  ·  {I18n.T("오늘")} {ct}" : "")),
            ("마지막 클립", (string)rn["lastClip"]),
            ("저장 폴더", (string)rn["saveDir"]),
        }.Where(x => !string.IsNullOrEmpty(x.v)).ToList();
        float bh = Math.Min(P(120), Math.Max(P(64), (c.Bottom - y) * 0.26f));
        float infoBottom = c.Bottom - bh * 2 - P(14) - P(16);
        float lh = PT(40), kw = Math.Min(PT(170), c.Width * 0.34f);
        foreach (var (k, v) in info)
        {
            if (y + lh > infoBottom) break;
            Txt(g, I18n.T(k), F(18), new RectangleF(c.X, y, kw, lh), Th.SubText);
            Txt(g, v, F(20, FontStyle.Bold), new RectangleF(c.X + kw, y, c.Width - kw, lh), Th.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.PathEllipsis);
            y += lh;
        }

        bool on = state == "buffering";
        bool running = (bool?)rn["running"] == true;
        Button(g, new RectangleF(c.X, c.Bottom - bh * 2 - P(14), c.Width, bh), $"{I18n.T("리플레이 저장")} {rep}s", "\uE74E", true, () => SaveReplay(0), on, 20);
        float hw = (c.Width - P(14)) / 2;
        Button(g, new RectangleF(c.X, c.Bottom - bh, hw, bh), $"{I18n.T("짧게 저장")} {sh}s", "\uE916", false, () => SaveReplay(sh), on, 20);
        Button(g, new RectangleF(c.X + hw + P(14), c.Bottom - bh, hw, bh), running ? "일시정지" : "버퍼 시작", running ? "\uE769" : "\uE768", !running, () => BufferToggle(), true, 20);
    }

    void DrawClips(Graphics g, RectangleF r)
    {
        var c = CardBox(g, r, "최근 클립", "\uE8B2");
        var list = _clips;
        if (_renow == null || list == null || list.Count == 0)
        {
            Txt(g, I18n.T(_renow == null ? "Rewynd 가 켜져 있으면 최근 클립이 여기에 나옵니다" : list == null ? "클립 목록을 읽는 중…" : "아직 저장한 클립이 없습니다"),
                F(20), new RectangleF(c.X, c.Y, c.Width, P(80)), Th.SubText, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
            return;
        }
        float y = c.Y, ih = PT(88);
        foreach (var n in list)
        {
            if (y + ih > c.Bottom + P(4)) break;
            var rr = new RectangleF(c.X, y, c.Width, ih - P(10));
            Box(g, rr, Card2, 14);
            Txt(g, "\uE714", F(26, FontStyle.Regular, true), new RectangleF(rr.X + P(14), rr.Y, P(40), rr.Height), Th.Accent);
            float tx = rr.X + P(66);
            string when = DateTime.TryParse((string)n["created"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) ? Ago(dt) : "";
            Txt(g, when, F(16), new RectangleF(rr.Right - PT(200), rr.Y + PT(10), PT(186), PT(26)), Th.SubText, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            Txt(g, (string)n["name"], F(20, FontStyle.Bold), new RectangleF(tx, rr.Y + PT(8), rr.Width - (tx - rr.X) - PT(210), PT(32)), Th.Text);
            double dur = (double?)n["duration"] ?? 0; long size = (long?)n["size"] ?? 0;
            string meta = Join((string)n["game"], dur > 0 ? $"{(int)dur / 60}:{(int)dur % 60:00}" : null, size > 0 ? (size >= 1L << 30 ? $"{size / 1073741824.0:0.0} GB" : $"{size / 1048576.0:0} MB") : null, (string)n["tag"]);
            Txt(g, meta, F(17), new RectangleF(tx, rr.Y + PT(42), rr.Width - (tx - rr.X) - P(16), PT(26)), Th.SubText);
            y += ih;
        }
    }

    static string Ago(DateTime t)
    {
        var ago = DateTime.Now - t;
        return ago.TotalMinutes < 1 ? I18n.T("방금") : ago.TotalHours < 1 ? $"{(int)ago.TotalMinutes}{I18n.T("분 전")}" : ago.TotalDays < 1 ? $"{(int)ago.TotalHours}{I18n.T("시간 전")}" : t.ToString("MM-dd HH:mm");
    }

    async void SaveReplay(int seconds)
    {
        Toast("저장 중…", false);
        try
        {
            var (code, body) = await Program.Replay.Call("POST", "/api/save" + (seconds > 0 ? "?seconds=" + seconds : ""));
            var n = JsonNode.Parse(body);
            if (code < 300 && (bool?)n?["ok"] == true) Toast(I18n.T("저장함") + ": " + Path.GetFileName((string)n["path"] ?? ""), false);
            else Toast((string)n?["message"] ?? (string)n?["error"] ?? $"HTTP {code}", true);
        }
        catch (Exception ex) { Toast(ex.Message, true); }
        Interlocked.Exchange(ref _busyRn, 0);
        RefreshData(true);
    }

    async void BufferToggle()
    {
        try
        {
            var (code, body) = await Program.Replay.Call("POST", "/api/buffer?action=toggle");
            if (code < 300) _renow = JsonNode.Parse(body); else Toast((string)JsonNode.Parse(body)?["error"] ?? $"HTTP {code}", true);
        }
        catch (Exception ex) { Toast(ex.Message, true); }
        Invalidate();
    }

    /// <summary>알림 글자에 섞인 방향 제어 문자(⁨ ⁩ 등) 빼기 — 네모 상자로 보였다</summary>
    static string Clean(string s) => string.IsNullOrEmpty(s) ? s : new string(s.Where(ch => char.GetUnicodeCategory(ch) != UnicodeCategory.Format).ToArray());
    static string AppName(string app)
    {
        app = Clean(app) ?? "";
        // com.squirrel.Discord.Discord → Discord
        if (app.Contains('.') && !app.Contains(' ')) app = app.Split('.', StringSplitOptions.RemoveEmptyEntries).Last();
        return app;
    }

    void DrawNotifs(Graphics g, RectangleF r)
    {
        var c = CardBox(g, r, "알림", "");
        var list = _notifs;
        if (list.Count == 0)
        {
            Txt(g, _notifErr != null ? I18n.T("Windows 알림을 읽지 못했습니다") + ": " + _notifErr : I18n.T("새 알림이 없습니다 (TapDeck 이 켜진 뒤 온 Windows 알림이 여기에 나옵니다)"),
                F(19), new RectangleF(c.X, c.Y, c.Width, P(80)), Th.SubText, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak);
            return;
        }
        float y = c.Y, ih = PT(92);
        foreach (var n in list)
        {
            if (y + ih > c.Bottom + P(4)) break;
            var rr = new RectangleF(c.X, y, c.Width, ih - P(10));
            Box(g, rr, Card2, 14);
            long t = (long?)n["time"] ?? 0;
            string when = Ago(DateTimeOffset.FromUnixTimeMilliseconds(t).LocalDateTime);
            Txt(g, AppName((string)n["app"]), F(16), new RectangleF(rr.X + P(16), rr.Y + PT(8), rr.Width * 0.6f, PT(24)), Th.Accent);
            Txt(g, when, F(16), new RectangleF(rr.Right - PT(200), rr.Y + PT(8), PT(184), PT(24)), Th.SubText, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            Txt(g, Clean((string)n["title"]), F(19, FontStyle.Bold), new RectangleF(rr.X + P(16), rr.Y + PT(32), rr.Width - P(32), PT(26)), Th.Text);
            Txt(g, Clean((string)n["body"] ?? "").Replace('\n', ' '), F(17), new RectangleF(rr.X + P(16), rr.Y + PT(56), rr.Width - P(32), PT(24)), Th.SubText);
            y += ih;
        }
    }

    // ─────────────────────────────────────────────
    //  개발용 스크린샷: 화면 밖에 띄워 페이지별로 캡처
    // ─────────────────────────────────────────────
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    internal static async Task Shots(string dir, int theme, Point off)
    {
        foreach (var size in DevShots.SubSize is Size one ? new[] { one } : new[] { new Size(1920, 1080), new Size(1080, 1920) })
        {
            using var f = new SubMonitorForm(new Rectangle(off, size), "deck", true);
            f.Show();
            await Task.Delay(1500);
            foreach (var k in PageKeys)
            {
                f.Go(k);
                await Task.Delay(k == "stats" ? 7000 : k == "media" || k == "renow" || k.StartsWith("clock") ? 1800 : 900);   // PC 상태: 그래프가 몇 칸 쌓이게
                using var bmp = new Bitmap(f.Width, f.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
                bmp.Save(Path.Combine(dir, $"sub_{theme}_{k}{(size.Width < size.Height ? "_portrait" : "")}.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            if (DevShots.SubQuick) { f.Close(); continue; }
            // 시계 모양 · 화면 보호기 (가로 · 세로 모두)
            string tail = size.Width < size.Height ? "_portrait" : "";
            void Save(string name) { using var bmp = new Bitmap(f.Width, f.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb); f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size)); bmp.Save(Path.Combine(dir, $"sub_{theme}_{name}{tail}.png"), System.Drawing.Imaging.ImageFormat.Png); }
            foreach (var ck in ClockKeys.Skip(1))
            {
                f._clockPreview = ck; f.Go("clock"); f.Invalidate();
                await Task.Delay(400);
                Save("clock_" + ck);
            }
            f._clockPreview = null;
            foreach (var sk in SaverKeys)
            {
                f._saverForce = sk; f.UpdateLook(); f.Invalidate();
                await Task.Delay(sk == "stars" || sk == "aurora" ? 2500 : 600);
                Save("saver_" + sk);
            }
            f._saverForce = null; f.UpdateLook();
            // 위쪽 탭 모양 (보통 · 큰 글자)
            f.Go("deck");
            foreach (var (tk, tsz) in new[] { ("icon", 100), ("text", 100), ("hover", 100), ("both", 100), ("both", 140), ("text", 140), ("hover", 140) })
            {
                f._tabPreview = tk; f._tsPreview = tsz; f._hoverTab = tk == "hover" ? "media" : null; f.Invalidate();
                await Task.Delay(500);
                Save($"tabs_{tk}_{tsz}");
            }
            f._tabPreview = null; f._tsPreview = null; f._hoverTab = null;
            // 탭 숨김 + 빈 자리 채우기
            f._hideFillPreview = true;
            foreach (var pk in new[] { "stats", "clock", "clocknotif", "deck", "media" }) { f.Go(pk); f.Invalidate(); await Task.Delay(pk == "stats" ? 2500 : 900); Save("hidefill_" + pk); }
            f._hideFillPreview = false; f.Go("deck");
            // 픽셀 이동: 글자도 도형과 같이 움직이는지 (크게 옮겨서)
            f._shiftPreview = new PointF(f.P(30), -f.P(30));
            foreach (var pk in new[] { "deck", "stats", "clocknotif" })
            {
                f.Go(pk); f.Invalidate(); await Task.Delay(pk == "stats" ? 2500 : 900); Save("shift_" + pk);
                // 실제 화면 그리기 경로(WM_PAINT) 그대로: PrintWindow 로도 캡처 (DrawToBitmap 과 글자 처리가 다를 수 있음)
                using var pw = new Bitmap(f.ClientSize.Width, f.ClientSize.Height);
                using (var pg = Graphics.FromImage(pw)) { var hdc = pg.GetHdc(); PrintWindow(f.Handle, hdc, 3); pg.ReleaseHdc(hdc); }
                pw.Save(Path.Combine(dir, $"sub_{theme}_shiftpw_{pk}{tail}.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            f._shiftPreview = null; f.Go("deck");
            // 배치 방향 · 화면 돌리기 (가로 모니터에서)
            if (size.Width > size.Height)
            {
                f._layoutPreview = "portrait";
                foreach (var pk in new[] { "deck", "clocknotif", "media" }) { f.Go(pk); f.Invalidate(); await Task.Delay(900); Save("layoutportrait_" + pk); }
                f._layoutPreview = null; f._rotPreview = 90;
                foreach (var pk in new[] { "deck", "clocknotif" }) { f.Go(pk); f.Invalidate(); await Task.Delay(900); Save("rotate90_" + pk); }
                f._rotPreview = null; f.Go("deck");
            }
            f.Close();
        }
    }
}
