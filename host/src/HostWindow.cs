using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using PcLink.UI;

namespace PcLink;

/// <summary>
/// 호스트 창 — ReNow 와 같은 구성: 왼쪽 메뉴(TNav) + 페이지 + 아래 상태 막대.
/// 홈(머리글 · PIN · 주소 · 페어링 기기) · 서브 모니터 · 화면/가상 모니터 · 성능 프리셋 · 연동/파일 · 기능/권한 · 일반 · 테마 · 기록 + 트레이 아이콘.
/// 페이지는 열 때마다 새로 만든다 (값이 늘 최신 · 닫은 페이지 메모리 반환). 테마가 바뀌면 창 전체를 다시 만든다.
/// </summary>
public sealed partial class HostWindow : ThemedForm
{
    readonly NotifyIcon _tray;
    ToolStripItem _traySub;
    // 페이지마다 새로 만들어지는 컨트롤 (그 페이지가 아니면 null/폐기됨 → 쓰기 전에 확인)
    Label _pin, _pinSub, _addr, _footerText, _subState;
    TButton _subBtn, _footSub;
    ListView _devices;
    TextBox _log;
    TNav _nav;
    Panel _content;
    Panel _pageHost;
    FlowLayoutPanel _flow;
    string _page = "home";
    readonly Dictionary<string, Action<FlowLayoutPanel>> _builders = new();
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    readonly bool _startHidden;
    /// <summary>--tray 로 (Windows 시작 시) 실행됨</summary>
    public static bool StartedFromTray;
    bool _exiting;
    Action _balloonClick;
    Label _renowState;
    TButton _renowBtn;
    int _renowTick;

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);

    public static readonly (string key, string name, string glyph)[] Pages =
    {
        ("home", "홈", ""),
        ("submon", "서브 모니터", ""),
        (null, null, null),
        ("display", "화면 · 가상 모니터", ""),
        ("voice", "마이크 · 사운드보드", ""),
        ("perf", "성능 프리셋", ""),
        ("now", "Now 앱", "\uE71D"),
        ("link", "연동 · 파일", ""),
        ("lab", "실험실", "\uEA8F"),
        ("access", "기능 · 권한", ""),
        (null, null, null),
        ("general", "일반", ""),
        ("theme", "테마", ""),
        ("log", "기록", ""),
    };

    EventWaitHandle _showEvent;
    RegisteredWaitHandle _showWait;
    public HostWindow(bool startHidden)
    {
        _startHidden = startHidden;
        Text = Program.AppName + " 호스트";
        Subtitle = "v" + Program.Version;
        // ReNow 와 같은 크기 · 배율을 크게 해도 화면(작업 영역)을 넘지 않게
        var wa = System.Windows.Forms.Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize = new Size(Math.Min(T.Dpi(1080), wa.Width - 40), Math.Min(T.Dpi(760), wa.Height - 40));
        MinimumSize = new Size(Math.Min(T.Dpi(860), wa.Width - 40), Math.Min(T.Dpi(560), wa.Height - 40));
        StartPosition = FormStartPosition.CenterScreen;
        Icon = MakeIcon();

        _builders["home"] = BuildHome;
        _builders["submon"] = BuildSubMonitor;
        _builders["display"] = BuildDisplay;
        _builders["voice"] = BuildVoice;
        _builders["perf"] = f => f.Controls.Add(BuildResources());
        _builders["link"] = BuildLink;
        _builders["now"] = BuildNow;
        _builders["access"] = BuildAccess;
        _builders["lab"] = BuildLab;
        _builders["general"] = BuildGeneral;
        _builders["theme"] = BuildTheme;
        _builders["log"] = BuildLog;

        _tray = new NotifyIcon { Icon = Icon, Text = I18n.T(Program.AppName + " 호스트"), Visible = true }; NoFlicker.KeepTrayIcon(_tray);
        _tray.ContextMenuStrip = new ContextMenuStrip { Renderer = new TMenuRenderer() };
        _tray.ContextMenuStrip.Items.Add("열기", null, (s, e) => ShowMe());
        _tray.ContextMenuStrip.Items.Add("새 PIN", null, (s, e) => { Program.Auth.NewPinByUser(); ShowMe(); });
        _traySub = _tray.ContextMenuStrip.Items.Add("서브 모니터 열기", null, (s, e) => ToggleSub());
        _tray.ContextMenuStrip.Items.Add("덱 편집", null, (s, e) => OpenDeckEditor());
        _tray.ContextMenuStrip.Items.Add("가상 모니터", null, (s, e) => OpenVirtualDisplay());
        _tray.ContextMenuStrip.Items.Add("받은 파일 폴더", null, (s, e) => Extras.OpenFolder("inbox"));
        _tray.ContextMenuStrip.Items.Add("폰/태블릿으로 보낼 파일 폴더", null, (s, e) => Extras.OpenFolder("outbox"));
        _tray.ContextMenuStrip.Items.Add("초기 설정…", null, (s, e) => ShowSetup());
        _tray.ContextMenuStrip.Items.Add("다시 시작", null, (s, e) => RestartApp(false));
        _tray.ContextMenuStrip.Items.Add(new ToolStripSeparator());
        _tray.ContextMenuStrip.Items.Add("종료", null, (s, e) => { _exiting = true; Close(); });
        I18n.HookStrip(_tray.ContextMenuStrip);
        _tray.DoubleClick += (s, e) => ShowMe();
        // 두 번째로 실행하면서 '열기' 를 고른 경우: 이 창을 앞으로
        var ui = SynchronizationContext.Current;
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showEvent, (o, t) => ui?.Post(_ => { if (!IsDisposed) ShowMe(); }, null), null, -1, false);
        _tray.BalloonTipClicked += (s, e) => { var a = _balloonClick; _balloonClick = null; a?.Invoke(); };
        Program.Notifier = (title, text, click) => BeginInvoke(new Action(() => { _balloonClick = click; _tray.ShowBalloonTip(3000, I18n.T(title), I18n.T(text), ToolTipIcon.Info); }));
        Program.ThemeChanged = name => BeginInvoke(new Action(() => { ThemeKit.Set(name); Build(); SubMonitorForm.Current?.Invalidate(); }));
        Program.ResourcesChanged = () => { try { BeginInvoke(new Action(() => { if (!IsDisposed && _page == "perf") ShowPage("perf"); })); } catch { } };
        Program.StreamOptionsChanged = () => { try { BeginInvoke(new Action(() => { if (!IsDisposed && _page == "display") ShowPage("display"); })); } catch { } };
        SubMonitorForm.OpenSettings = ShowMe;
        // 태블릿에서 DeckNow 마이크 모드를 바꾸면 이 페이지도
        VoiceMix.Changed += () => { try { BeginInvoke(new Action(() => { if (!IsDisposed && _page == "voice") ShowPage("voice"); })); } catch { } };
        SubMonitorForm.StateChanged += () => { try { BeginInvoke(new Action(UpdateSubState)); } catch { } };

        Build();
        Log.Line += OnLog;
        Program.Auth.Changed += () => BeginInvoke(new Action(() => { UpdatePin(); FillDevices(); }));
        _timer.Tick += (s, e) => { UpdatePin(); UpdateStatus(); if (++_renowTick % 5 == 0) UpdateReNow(); };
        _timer.Start();
        SetupWizard.Opened = w => TrackWizard(w);
        // ReNow 와 테마 맞추기: ReNow 에서 바꾸면 여기도 바로
        ThemeSync.Watch(st => { try { BeginInvoke(new Action(() => ApplyThemeSync(st))); } catch { } });
        // 시작하고 20초 뒤 (트레이로 시작해도) 하루 한 번 새 버전 확인
        var ut = new System.Windows.Forms.Timer { Interval = 20000 };
        ut.Tick += (s, e) => { ut.Stop(); ut.Dispose(); AutoCheckUpdate(); };
        ut.Start();
        if (DevShots.Dir != null)
        {
            StartPosition = FormStartPosition.Manual; Location = DevShots.OffscreenPoint; ShowInTaskbar = false;
            if (DevShots.Ghost) Opacity = 0;   // 화면 안 위치에서 시험할 때: 완전히 투명 · 클릭도 통과 (사용자 화면에 보이지 않게)
            Shown += (s, e) => DevShots.Run(this);
        }
        // 설정 · 덱 파일이 깨져 되돌렸으면 알려 줌
        if (HostConfig.Repaired != null && DevShots.Dir == null)
        {
            var rt = new System.Windows.Forms.Timer { Interval = 2500 };
            rt.Tick += (s, e) => { rt.Stop(); rt.Dispose(); Program.Notify(Program.AppName, HostConfig.Repaired, () => { ShowMe(); I18n.Box(this, HostConfig.Repaired, Program.AppName); }); };
            rt.Start();
        }
        // Windows 시작 시 최소화로 실행: 알림 ON 이면 한 번 알려 줌
        if (_startHidden && Program.Cfg.StartupView != "quiet" && !Program.Cfg.SetupPending)
        {
            var nt = new System.Windows.Forms.Timer { Interval = 1500 };
            nt.Tick += (s, e) => { nt.Stop(); nt.Dispose(); _tray.ShowBalloonTip(4000, Program.AppName, I18n.T("백그라운드에서 실행 중입니다. 폰/태블릿 앱에서 연결하세요 · 트레이 아이콘을 두 번 누르면 창이 열립니다."), ToolTipIcon.Info); };
            nt.Start();
        }
        // 서브 모니터 자동 열기 (고른 보조 모니터가 연결되어 있을 때만 — 주 화면을 덮지 않게)
        if (DevShots.Dir == null && Program.Cfg.SubMonitor?.AutoOpen == true && !Program.Cfg.SetupPending)
        {
            var so = new System.Windows.Forms.Timer { Interval = 2000 };
            so.Tick += (s, e) => { so.Stop(); so.Dispose(); if (SubMonitorForm.TargetIsSecondary(Program.Cfg.SubMonitor)) SubMonitorForm.Open(); };
            so.Start();
        }
        // 처음 실행: 초기 설정 (트레이로 시작했어도 처음 한 번은 띄운다)
        if (Program.Cfg.SetupPending && !Program.NoFirstRunUi)
        {
            var st = new System.Windows.Forms.Timer { Interval = 700 };
            st.Tick += (s, e) => { st.Stop(); st.Dispose(); ShowSetup(); };
            st.Start();
        }
    }

    // ─────────────────────────────────────────────
    //  창 뼈대: 왼쪽 메뉴 · 페이지 · 아래 상태 막대
    // ─────────────────────────────────────────────
    /// <summary>창 전체를 다시 만든다 (테마 · 언어가 바뀜). 지금 페이지는 그대로</summary>
    void Build() => NoFlicker.Freeze(this, BuildCore);
    void BuildCore()
    {
        SuspendLayout();
        Controls.Clear();
        var t = T.Cur;
        BackColor = t.Window; ForeColor = t.Text; Font = t.Font;

        _nav = new TNav { Dock = DockStyle.Left };
        foreach (var p in Pages)
            _nav.Items.Add(p.key == null ? new TNav.Item { Separator = true } : new TNav.Item { Key = p.key, Text = p.name, Icon = p.glyph });
        _nav.Selected += k => ShowPage(k);

        _content = new Panel { Dock = DockStyle.Fill, BackColor = t.Window };

        var footer = new Panel { Dock = DockStyle.Bottom, Height = T.Dpi(56), BackColor = t.Chrome == Chrome.XP ? t.Window : t.Chrome == Chrome.Mac ? t.Sidebar : t.Dark ? t.Sidebar : t.Window, Padding = new Padding(T.Dpi(20), T.Dpi(12), T.Dpi(20), T.Dpi(12)) };
        footer.Paint += (s, e) => { using var pen = new Pen(T.Cur.Border); e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0); };
        var deckBtn = new TButton("덱 편집", BtnKind.Primary, "") { Dock = DockStyle.Right };
        deckBtn.Click += (s, e) => OpenDeckEditor();
        _footSub = new TButton(SubMonitorForm.IsOpen ? "서브 모니터 닫기" : "서브 모니터 열기", BtnKind.Normal, "") { Dock = DockStyle.Right };
        _footSub.Click += (s, e) => ToggleSub();
        _footerText = new Label { Dock = DockStyle.Fill, ForeColor = t.SubText, TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent, Font = t.Small, AutoEllipsis = true };   // 두 줄까지 (영어는 길다)
        footer.Controls.Add(_footerText);
        footer.Controls.Add(_footSub);
        footer.Controls.Add(new Panel { Dock = DockStyle.Right, Width = T.Dpi(8), BackColor = Color.Transparent });
        footer.Controls.Add(deckBtn);

        var right = new Panel { Dock = DockStyle.Fill, BackColor = t.Window };
        right.Controls.Add(_content);
        right.Controls.Add(footer);
        Controls.Add(right);
        Controls.Add(_nav);

        ThemeKit.Apply(this);
        ResumeLayout(true);
        ShowPage(_page);
        UpdatePin(); UpdateStatus(); UpdateSubState();
        ActiveControl = null;
    }

    // 그리기를 멈춘 채 페이지를 바꾸고 한 번에 그림 (바꾸는 동안 검은 칸 · 회색 칸이 보이지 않게)
    public void ShowPage(string key) => NoFlicker.Freeze(this, () => ShowPageCore(key));
    void ShowPageCore(string key)
    {
        if (key == null || !_builders.ContainsKey(key)) key = "home";
        _page = key;
        _nav.SelectedKey = key;
        var t = T.Cur;
        _content.SuspendLayout();
        if (_pageHost != null) { _content.Controls.Remove(_pageHost); _pageHost.Dispose(); }
        _pin = _pinSub = _addr = _subState = _renowState = null; _devices = null; _log = null; _subBtn = null; _renowBtn = null;
        var host = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(20), T.Dpi(20), T.Dpi(12)) };
        var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = t.Window, Location = new Point(T.Dpi(28), T.Dpi(20)), Margin = Padding.Empty };
        host.Controls.Add(flow);
        host.HandleCreated += (s, e) => { if (T.Cur.Dark) SetWindowTheme(host.Handle, "DarkMode_Explorer", null); };
        _pageHost = host; _flow = flow;
        _builders[key](flow);
        ThemeKit.Apply(host);
        _content.Controls.Add(host);
        host.Resize += (s, e) => LayoutCards();
        _content.ResumeLayout(true);
        LayoutCards();
        host.AutoScrollPosition = Point.Empty;
        if (key == "home") { UpdatePin(); UpdateStatus(); FillDevices(); }
        if (key == "link") UpdateReNow();
        ActiveControl = null;
    }

    void LayoutCards()
    {
        var host = _pageHost; var flow = _flow;
        if (host == null || host.IsDisposed) return;
        int w = Math.Max(T.Dpi(520), host.ClientSize.Width - host.Padding.Horizontal - T.Dpi(4));
        flow.SuspendLayout();
        foreach (Control c in flow.Controls)
        {
            if (c is TCard card) card.SetWidth(w);
            else if (c is Label lb && lb.AutoSize)
            {
                if (lb.Tag is not int orig) lb.Tag = orig = lb.MaximumSize.Width > 0 ? lb.MaximumSize.Width : int.MaxValue;
                lb.MaximumSize = new Size(Math.Min(orig, w), 0);
            }
        }
        flow.ResumeLayout(true);
        host.PerformLayout();
    }

    /// <summary>어두운 테마에서 굴림 막대도 어둡게</summary>
    internal static void DarkBars(Control c) { if (!T.Cur.Dark) return; void Set() { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { } } if (c.IsHandleCreated) Set(); c.HandleCreated += (s, e) => Set(); }

    static void PageHeader(FlowLayoutPanel f, string title, string desc)
    {
        var t = T.Cur;
        f.Controls.Add(new Label { Text = title, AutoSize = true, Font = t.Header, ForeColor = t.Text, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, T.Dpi(2)) });
        if (!string.IsNullOrEmpty(desc))
        {
            var d = L.Text(desc, true, 760); d.Tag = null;
            d.Margin = new Padding(0, 0, 0, T.Dpi(14));
            f.Controls.Add(d);
        }
    }

    static TCard Card(FlowLayoutPanel f, string title, string sub = null) { var c = new TCard(title, sub); f.Controls.Add(c); return c; }
    static void Span(TCard c, Control ctl) { c.Body.Controls.Add(ctl); c.Body.SetColumnSpan(ctl, 2); }
    static void Row(TCard c, string label, Control ctl)
    {
        var t = T.Cur;
        var l = new Label { Text = label, AutoSize = true, ForeColor = t.SubText, BackColor = Color.Transparent, Font = t.Font, Margin = new Padding(0, T.Dpi(8), T.Dpi(10), T.Dpi(6)), MaximumSize = new Size(T.Dpi(150), 0) };
        ctl.Margin = new Padding(0, T.Dpi(3), 0, T.Dpi(6));
        c.Body.Controls.Add(l);
        c.Body.Controls.Add(ctl);
    }
    static Label Sub(string s) { var l = L.Text(s, sub: true); l.Tag = "sub"; return l; }

    // ─────────────────────────────────────────────
    //  초기 설정 · 머리글 동작
    // ─────────────────────────────────────────────
    SetupWizard _wizard;
    public void ShowSetup(int step = 0)
    {
        if (_wizard != null && !_wizard.IsDisposed) { _wizard.WindowState = FormWindowState.Normal; _wizard.Activate(); return; }
        TrackWizard(new SetupWizard(() => { if (!IsDisposed) Build(); }, step));
        _wizard.Show();
        _wizard.Activate();
    }

    void TrackWizard(SetupWizard w)
    {
        _wizard = w;
        w.Done = () => { Build(); ShowMe(); };
        w.FormClosed += (s, e) => { if (_wizard == w) _wizard = null; };
    }

    /// <summary>다시 시작: 같은 인자로 새로 띄우고 지금 것은 끈다 (가상 모니터 경고는 종료와 같음)</summary>
    void RestartApp(bool ask)
    {
        if (ask && I18n.Box(this, Program.AppName + " 을 다시 시작합니다. 폰/태블릿 연결이 잠깐 끊겼다가 다시 이어집니다.", Program.AppName,
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        _restart = true;
        _exiting = true;
        Close();
        if (!_exiting) _restart = false;   // 가상 모니터 경고에서 취소
    }
    bool _restart;

    /// <summary>강제 종료: 트레이에 남기지 않고 프로세스를 끝낸다 (응답이 늦는 작업도 기다리지 않음)</summary>
    void ForceQuit()
    {
        if (I18n.Box(this, Program.AppName + " 을 완전히 끕니다 (트레이에서도 사라짐).\n폰/태블릿 연결 · 화면 스트리밍 · 진행 중인 파일 전송이 바로 끊깁니다.", Program.AppName + " 강제 종료",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
        _exiting = true;
        Close();
        if (_exiting) { Log.Write("강제 종료"); Environment.Exit(0); }
    }

    // ─────────────────────────────────────────────
    //  홈: 머리글 · 태블릿 연결(PIN · 주소) · 페어링 기기
    // ─────────────────────────────────────────────
    void BuildHome(FlowLayoutPanel f)
    {
        var t = T.Cur;
        // ── 머리글: 로고 · 이름 · 버전 · 처음이신가요? · 업데이트 로그 · GitHub · 다시 시작 · 강제 종료 (ReNow 와 같음) ──
        var hc = Card(f, null);
        var logo = new PictureBox { Image = Logo(T.Dpi(56)), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(T.Dpi(56), T.Dpi(56)), BackColor = Color.Transparent, Margin = new Padding(0, T.Dpi(2), T.Dpi(14), 0) };
        var name = new Label { Text = Program.AppName, AutoSize = true, Font = t.Huge, ForeColor = t.Text, BackColor = Color.Transparent, Margin = Padding.Empty };
        var ver = Sub($"PC 호스트 · v{Program.Version}" + (Program.Profile.Length > 1 ? $" · 프로필 {Program.Profile[1..]}" : ""));
        var help = new TButton("처음이신가요?", BtnKind.Primary, "");
        help.Click += (s, e) => ShowSetup();
        var log = new TButton("업데이트 로그", BtnKind.Normal, "");
        log.Click += (s, e) => { using var cf = new ChangelogForm(); cf.ShowDialog(this); };
        var restart = new TButton("다시 시작", BtnKind.Normal, "");
        restart.Click += (s, e) => RestartApp(true);
        var quit = new TButton("강제 종료", BtnKind.Danger, "");
        quit.Click += (s, e) => ForceQuit();
        var lastU = UpdateCheck.Last;
        var upd = new TButton(lastU?.Newer == true ? I18n.T("새 버전 v") + lastU.Ver.ToString(3) : I18n.T("업데이트 확인"), lastU?.Newer == true ? BtnKind.Primary : BtnKind.Normal, "");
        upd.Click += (s, e) => ShowUpdate(lastU?.Newer == true ? lastU : null);
        var btns = new List<Control> { help, log, upd };
        string gh = Program.GitHubRepo;
        if (gh != null)
        {
            var git = new TButton("GitHub", BtnKind.Normal, "");
            git.Click += (s, e) => { try { Process.Start(new ProcessStartInfo(gh) { UseShellExecute = true }); } catch { } };
            btns.Add(git);
        }
        btns.Add(restart); btns.Add(quit);
        var hrow = L.Row(btns.ToArray());
        foreach (Control b in hrow.Controls) b.Margin = new Padding(0, 0, T.Dpi(6), 0);
        Span(hc, L.Row(logo, L.Stack(name, ver)));
        hrow.Margin = new Padding(0, T.Dpi(10), 0, 0);
        Span(hc, hrow);
        // ── 문의 · 후원 · 버그 리포트 (NAMU.LABS 공용) ──
        var report = new TButton("버그 리포트", BtnKind.Normal, "\uEBE8");
        report.Click += (s, e) => NamuLabs.SupportCore.ShowBugReport(this, new NamuLabs.SupportInfo
        {
            App = Program.AppName, Version = Program.Version, ReportDir = Path.Combine(HostConfig.Dir, "reports"),
            Files = { Log.FilePath, Log.FilePath + ".old", Path.Combine(HostConfig.Dir, "config.json") },
            English = I18n.En, Dark = T.Cur.Dark, Accent = T.Cur.Accent
        });
        var mail = new TButton("이메일", BtnKind.Normal, "\uE715"); mail.Click += (s, e) => NamuLabs.SupportCore.OpenEmail();
        var xb = new TButton("X", BtnKind.Normal, ""); xb.Click += (s, e) => NamuLabs.SupportCore.OpenX();
        var donate = new TButton("후원", BtnKind.Normal, "\uEB51"); donate.Click += (s, e) => NamuLabs.SupportCore.OpenDonate();
        var sup = new List<Control> { report, mail, xb };
        if (NamuLabs.SupportCore.HasDiscord) { var dc = new TButton("Discord", BtnKind.Normal, ""); dc.Click += (s, e) => NamuLabs.SupportCore.OpenDiscord(); sup.Add(dc); }
        sup.Add(donate);
        var srow = L.Row(sup.ToArray());
        foreach (Control b in srow.Controls) b.Margin = new Padding(0, 0, T.Dpi(6), 0);
        srow.Margin = new Padding(0, T.Dpi(6), 0, 0);
        Span(hc, srow);

        // ── 태블릿 연결 ──
        var conn = Card(f, "폰/태블릿 연결", $"폰/태블릿의 {Program.AppName} 앱에서 이 PC 를 고르고 아래 PIN 을 입력하세요");
        _pin = new Label { Text = "--- ---", AutoSize = true, Font = new Font(t.Font.FontFamily, Theme.Pt(30f), FontStyle.Bold), ForeColor = t.Accent, Margin = Padding.Empty };
        _pinSub = Sub("");
        var newPin = new TButton("새 PIN", BtnKind.Normal, "");
        newPin.Click += (s, e) => Program.Auth.NewPinByUser();
        conn.Body.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 100); conn.Body.ColumnStyles[1] = new ColumnStyle(SizeType.AutoSize);
        conn.Body.Controls.Add(L.Stack(_pin, _pinSub), 0, 0);
        conn.Body.Controls.Add(newPin, 1, 0);
        newPin.Anchor = AnchorStyles.Right;
        _addr = L.Text("");
        conn.Body.Controls.Add(_addr, 0, 1); conn.Body.SetColumnSpan(_addr, 2);
        var vpnNote = Sub("집 밖에서는 Tailscale 같은 VPN 으로 연결할 수 있습니다: PC 와 폰/태블릿 모두 같은 VPN 에 로그인 → 폰/태블릿 'PC 연결 › 주소로 연결' 에 VPN 주소 입력. 한 번 연결하면 집(LAN) ↔ 밖(VPN) 주소를 폰/태블릿이 알아서 바꿉니다.");
        conn.Body.Controls.Add(vpnNote, 0, 2); conn.Body.SetColumnSpan(vpnNote, 2);
        // 연결 알림: 폰 · 태블릿이 페어링하려고 하면 (PIN 과 함께) · 페어링한 기기가 다시 연결되면
        var nPair = new TCheck("폰 · 태블릿이 연결(페어링)하려고 하면 알림 (PIN 함께 표시)") { Checked = Program.Cfg.NotifyPairing };
        nPair.CheckedChanged += (s, e) => { Program.Cfg.NotifyPairing = nPair.Checked; Program.Cfg.Save(); };
        var nConn = new TCheck("페어링한 기기가 10분 넘게 없다가 다시 연결되면 알림") { Checked = Program.Cfg.NotifyConnect };
        nConn.CheckedChanged += (s, e) => { Program.Cfg.NotifyConnect = nConn.Checked; Program.Cfg.Save(); };
        var alerts = L.Stack(nPair, nConn);
        alerts.Margin = new Padding(0, T.Dpi(8), 0, 0);
        conn.Body.Controls.Add(alerts, 0, 3); conn.Body.SetColumnSpan(alerts, 2);

        // ── 페어링된 기기 ──
        var dev = Card(f, "페어링된 기기", "기기를 고르고 오른쪽 클릭이나 Delete → 연결 해제");
        _devices = new ListView { View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable, BorderStyle = BorderStyle.None, Height = T.Dpi(130), Dock = DockStyle.Fill, Margin = new Padding(0) };
        _devices.Columns.Add("기기", T.Dpi(300)); _devices.Columns.Add("마지막 연결", T.Dpi(160));
        _devices.OwnerDraw = true;
        _devices.DrawColumnHeader += (s, e) =>
        {
            using (var b = new SolidBrush(T.Cur.Dark ? T.Cur.Surface2 : Theme.Mix(T.Cur.Surface2, T.Cur.Border, 0.4f))) e.Graphics.FillRectangle(b, e.Bounds);
            TextRenderer.DrawText(e.Graphics, I18n.T(e.Header.Text), T.Cur.Small, Rectangle.Inflate(e.Bounds, -6, 0), T.Cur.SubText, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        };
        _devices.DrawItem += (s, e) => e.DrawDefault = false;
        _devices.DrawSubItem += (s, e) =>
        {
            using (var b = new SolidBrush(e.Item.Selected ? Theme.Mix(T.Cur.Accent, TCard.CardFill, 0.75f) : TCard.CardFill)) e.Graphics.FillRectangle(b, e.Bounds);
            TextRenderer.DrawText(e.Graphics, I18n.T(e.SubItem.Text), T.Cur.Font, Rectangle.Inflate(e.Bounds, -6, 0), e.Item.ForeColor == SystemColors.WindowText ? T.Cur.Text : e.Item.ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        };
        var lv = _devices;
        lv.Resize += (s, e) => { if (lv.Columns.Count == 2) lv.Columns[1].Width = Math.Max(T.Dpi(120), lv.ClientSize.Width - lv.Columns[0].Width); };
        var devMenu = new ContextMenuStrip { Renderer = new TMenuRenderer() };
        void Unpair()
        {
            var sel = lv.SelectedItems.Cast<ListViewItem>().Where(x => x.Tag is string).ToList(); if (sel.Count == 0) return;
            if (I18n.Box(this, string.Format(I18n.T("{0} 의 연결을 해제할까요? 지금 쓰고 있으면 바로 끊기고, 다시 쓰려면 PIN 을 입력해야 합니다."), string.Join(", ", sel.Select(x => x.Text))), Program.AppName, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            foreach (var it in sel) Program.Auth.Unpair((string)it.Tag); FillDevices();
        }
        devMenu.Items.Add("연결 해제 (페어링 삭제)", null, (s, e) => Unpair());
        lv.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) { Unpair(); e.Handled = true; } };
        I18n.HookStrip(devMenu);
        _devices.ContextMenuStrip = devMenu;
        Span(dev, _devices);

        // ── 바로 가기 ──
        var go = Card(f, "바로 가기");
        var b1 = new TButton("서브 모니터", BtnKind.Normal, ""); b1.Click += (s, e) => ShowPage("submon");
        var b2 = new TButton("덱 편집…", BtnKind.Normal, ""); b2.Click += (s, e) => OpenDeckEditor();
        var b3 = new TButton("가상 모니터…", BtnKind.Normal, ""); b3.Click += (s, e) => OpenVirtualDisplay();
        var b4 = new TButton("받은 파일 폴더", BtnKind.Normal, ""); b4.Click += (s, e) => Extras.OpenFolder("inbox");
        Span(go, L.Row(b1, b2, b3, b4));
    }

    static Bitmap _logo;
    public static Bitmap Logo(int px)
    {
        try
        {
            using var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico");
            if (s != null) { using var ico = new Icon(s, new Size(Math.Max(64, px), Math.Max(64, px))); return _logo = ico.ToBitmap(); }
        }
        catch { }
        return MakeIcon().ToBitmap();
    }

    // ─────────────────────────────────────────────
    //  서브 모니터
    // ─────────────────────────────────────────────
    void BuildSubMonitor(FlowLayoutPanel f)
    {
        PageHeader(f, "서브 모니터", "폰/태블릿 없이 PC 에 연결된 보조 모니터를 전체 화면으로 써서 덱 버튼 · PC 상태 · 미디어/볼륨 믹서 · 시계/알림/Rewynd 를 띄웁니다. 마우스나 터치 모니터로 누르면 되고, 눌러도 게임 창의 포커스를 뺏지 않아 덱 단축키가 게임으로 그대로 갑니다.");
        var o = Program.Cfg.SubMonitor ??= new SubMonitorOptions();
        var screens = System.Windows.Forms.Screen.AllScreens;

        var c = Card(f, "서브 모니터 열기");
        _subState = L.Text("");
        _subBtn = new TButton("열기", BtnKind.Primary, "");
        _subBtn.Click += (s, e) => ToggleSub();
        Row(c, "상태", L.Row(_subBtn, _subState));
        _subState.Margin = new Padding(T.Dpi(8), T.Dpi(8), 0, 0);
        var mon = new TCombo(T.Dpi(420), screens.Select(s => (object)SubMonitorForm.Describe(s)).ToArray());
        int mi = Array.FindIndex(screens, s => s.DeviceName == o.Monitor);
        if (mi < 0) mi = Array.IndexOf(screens, SubMonitorForm.Target(o));
        mon.SelectedIndex = Math.Max(0, mi);
        var monNote = Sub(screens.Length < 2
            ? "모니터가 하나뿐입니다 — 열면 지금 화면을 덮습니다 (오른쪽 위 ✕ · 트레이 메뉴로 닫기). 보조 모니터를 연결하거나 '가상 모니터' 로 만들 수도 있습니다."
            : "주 모니터가 아닌 화면을 고르세요. 모니터 케이블이 빠지면 주 화면을 덮지 않도록 스스로 닫힙니다.");
        mon.SelectedIndexChanged += (s, e) =>
        {
            o.Monitor = screens[Math.Max(0, mon.SelectedIndex)].DeviceName; Program.Cfg.Save();
            SubMonitorForm.ApplyOptions(); UpdateSubState();
        };
        Row(c, "모니터", L.Stack(mon, monNote));
        var page = new TCombo(T.Dpi(260), SubMonitorForm.PageNames.Cast<object>().ToArray()) { SelectedIndex = Math.Max(0, Array.IndexOf(SubMonitorForm.PageKeys, o.Page)) };
        page.SelectedIndexChanged += (s, e) => { o.Page = SubMonitorForm.PageKeys[Math.Max(0, page.SelectedIndex)]; Program.Cfg.Save(); };
        Row(c, "처음 화면", page);
        var names = DeckStore.Names();
        var deck = new TCombo(T.Dpi(260), names.Select(n => (object)DeckStore.Label(n)).ToArray()) { SelectedIndex = Math.Max(0, names.IndexOf(o.DeckProfile ?? "")) };
        deck.SelectedIndexChanged += (s, e) => { o.DeckProfile = names[Math.Max(0, deck.SelectedIndex)]; Program.Cfg.Save(); SubMonitorForm.ApplyOptions(); };
        Row(c, "덱 프리셋", L.Stack(deck, Sub("폰/태블릿과 같은 덱을 씁니다 · 버튼은 '덱 편집' 에서 바꿉니다")));
        string DeckFontLabel() => Theme.IsInstalled(o.DeckFont) ? o.DeckFont : I18n.T("TapDeck 글꼴 따라가기");
        var deckFont = new TButton(DeckFontLabel(), BtnKind.Normal, "");
        deckFont.Click += (s, e) =>
        {
            var n = FontPicker.Pick(this, Theme.IsInstalled(o.DeckFont) ? o.DeckFont : "", "TapDeck 글꼴 따라가기");
            if (n == null) return;
            o.DeckFont = n; Program.Cfg.Save(); SubMonitorForm.ApplyOptions();
            deckFont.Text = DeckFontLabel();
        };
        Row(c, "덱 글꼴", L.Stack(deckFont, Sub("서브 모니터 덱 버튼의 글자에만 적용 · 기본은 '테마' 페이지의 TapDeck 글꼴")));
        int[] rotV = { 0, 10, 30, 60, 300 };
        var rot = new TCombo(T.Dpi(260), new object[] { "끔", "10초마다", "30초마다", "1분마다", "5분마다" }) { SelectedIndex = Math.Max(0, Array.IndexOf(rotV, o.RotateSeconds)) };
        rot.SelectedIndexChanged += (s, e) => { o.RotateSeconds = rotV[Math.Max(0, rot.SelectedIndex)]; Program.Cfg.Save(); };
        Row(c, "돌아가며 보기", L.Stack(rot, Sub("아무도 누르지 않으면 이 간격으로 다음 화면으로 넘어갑니다")));
        var top = new TCheck("항상 위 (다른 창이 그 모니터를 덮지 않게)") { Checked = o.TopMost };
        top.CheckedChanged += (s, e) => { o.TopMost = top.Checked; Program.Cfg.Save(); SubMonitorForm.ApplyOptions(); };
        var auto = new TCheck("TapDeck 이 켜질 때 자동으로 열기") { Checked = o.AutoOpen };
        auto.CheckedChanged += (s, e) => { o.AutoOpen = auto.Checked; Program.Cfg.Save(); };
        Row(c, "옵션", L.Stack(top, auto, Sub("자동으로 열기는 고른 보조 모니터가 연결되어 있을 때만 엽니다")));

        var c2 = Card(f, "화면 구성", "체크를 끄면 위쪽 탭에서 숨깁니다 · 화살표로 순서를 바꿉니다 · '열기' 는 그 화면을 바로 엽니다");
        FillSubPages(c2);

        // 고르기 상자 하나 (값 배열 ↔ 보이는 글자) · 바꾸면 저장하고 바로 반영
        TCombo Pick<TV>(int w, TV[] vals, string[] names, TV cur, Action<TV> set)
        {
            var cb = new TCombo(T.Dpi(w), names.Cast<object>().ToArray()) { SelectedIndex = Math.Max(0, Array.IndexOf(vals, cur)) };
            cb.SelectedIndexChanged += (s, e) => { set(vals[Math.Max(0, cb.SelectedIndex)]); Program.Cfg.Save(); SubMonitorForm.ApplyOptions(); };
            return cb;
        }
        TCheck Check(string text, bool cur, Action<bool> set)
        {
            var ck = new TCheck(text) { Checked = cur };
            ck.CheckedChanged += (s, e) => { set(ck.Checked); Program.Cfg.Save(); SubMonitorForm.ApplyOptions(); };
            return ck;
        }

        var c3 = Card(f, "화면 모양", "테마마다 서브 모니터의 모양(탭 · 카드 · 버튼 · 덱 버튼)이 다릅니다 · 테마는 '테마' 페이지에서 고릅니다");
        int[] tsV = { 80, 90, 100, 110, 120, 130, 140 };
        Row(c3, "글자 크기", L.Stack(
            Pick(200, tsV, tsV.Select(v => v == 100 ? $"{v}% ({I18n.T("기본값")})" : $"{v}%").ToArray(), tsV.Contains(o.TextScale) ? o.TextScale : 100, v => o.TextScale = v),
            Sub("서브 모니터의 카드 · 탭 · 알림 글자 크기 · 덱 버튼 글자는 '덱 편집' 의 글자 크기를 따릅니다")));
        Row(c3, "위쪽 탭 모양", L.Stack(
            Pick(420, new[] { "both", "hover", "icon", "text" }, new[] { "아이콘 + 글자 (늘)", "아이콘 + 글자 (고른 탭 · 마우스를 올린 탭만)", "아이콘만", "글자만" }, o.TabStyle ?? "both", v => o.TabStyle = v),
            Sub("탭은 남는 자리를 채웁니다 · '아이콘 + 글자 (늘)' 은 자리가 좁으면(세로 모니터 · 큰 글자) 짧은 이름을 아이콘 아래에 써서 겹치지 않습니다")));
        Row(c3, "배치 방향", L.Stack(
            Pick(300, new[] { "auto", "landscape", "portrait" }, new[] { "자동 (모니터 모양에 맞춤)", "가로 배치", "세로 배치" }, o.Layout ?? "auto", v => o.Layout = v),
            Sub("자동: 세로로 세운 모니터(높이가 더 긴 화면)면 세로 배치 — 위아래로 쌓는 카드 · 4열 덱 · 세로 PC 상태. 가로/세로로 고정할 수도 있습니다")));
        int[] turnV = { 0, 90, 180, 270 };
        Row(c3, "화면 돌리기", L.Stack(
            Pick(300, turnV, new[] { "돌리지 않음", "90° (시계 방향)", "180° (뒤집기)", "270° (반시계 방향)" }, turnV.Contains(o.Rotate) ? o.Rotate : 0, v => o.Rotate = v),
            Sub("모니터를 세워 놓았는데 Windows 디스플레이 설정에서 방향을 바꾸지 않은 경우 · 서브 모니터 화면만 돌려 그리고 누르는 위치도 맞춰 줍니다")));
        Row(c3, "시계 모양", L.Stack(
            Pick(300, SubMonitorForm.ClockKeys, SubMonitorForm.ClockNames, SubMonitorForm.ClockKeys.Contains(o.ClockStyle) ? o.ClockStyle : "theme", v => o.ClockStyle = v),
            Sub("시계 · 시계+알림 · 시계+알림+덱 화면과 '떠다니는 시계' 화면 보호기에 씁니다 · 테마에 맞춤: Windows 7 아날로그 · XP 플립 · macOS 스탠바이 · Windows 10/Ubuntu 미니멀 · 그 밖은 디지털")));
        Row(c3, "시계 옵션", L.Stack(
            Check("초 표시", o.ClockSeconds, v => o.ClockSeconds = v),
            Check("24시간제", o.Clock24, v => o.Clock24 = v)));

        var c4 = Card(f, "번인 방지 · 화면 보호기", "OLED · 플라즈마처럼 같은 그림이 오래 있으면 자국이 남는 모니터를 지킵니다");
        Row(c4, "픽셀 이동", L.Stack(
            Pick(260, new[] { "off", "weak", "normal", "strong" }, new[] { "끔", "약하게 (3px)", "보통 (6px)", "강하게 (10px)" }, o.PixelShift ?? "normal", v => o.PixelShift = v),
            Sub("3분마다 화면 전체를 9곳으로 돌아가며 조금씩 옮깁니다 · 누르는 위치는 그대로 맞습니다")));
        int[] hideV = { 5, 10, 15, 20 };
        Row(c4, "위쪽 탭", L.Stack(
            L.Row(Check("안 만지면 위쪽 탭 숨기기", o.HideTabs, v => o.HideTabs = v),
                  Pick(150, hideV, hideV.Select(v => I18n.En ? $"after {v} s" : $"{v}초 뒤").ToArray(), hideV.Contains(o.HideTabsSeconds) ? o.HideTabsSeconds : 20, v => o.HideTabsSeconds = v)),
            Check("숨기면 빈 자리 채우기 (화면을 위까지 늘림)", o.HideTabsFill, v => o.HideTabsFill = v),
            Sub("마우스를 움직이거나 누르면 다시 나옵니다 · '빈 자리 채우기' 를 끄면 배치가 그대로라 누를 곳이 움직이지 않고, 켜면 숨긴 동안 화면이 위까지 늘어나며 첫 누름은 탭만 다시 띄웁니다")));
        int[] minV = { 0, 1, 2, 5, 10, 15, 30, 60 };
        string[] MinNames() => minV.Select(v => v == 0 ? I18n.T("끔") : v == 60 ? I18n.T("1시간 뒤") : (I18n.En ? $"{v} min" : $"{v}분 뒤")).ToArray();
        int[] lvV = { 10, 20, 30, 40, 50, 60 };
        Row(c4, "어둡게", L.Stack(
            L.Row(Pick(200, minV, MinNames(), minV.Contains(o.DimMinutes) ? o.DimMinutes : 0, v => o.DimMinutes = v),
                  Pick(200, lvV, lvV.Select(v => $"{I18n.T("밝기")} {v}%").ToArray(), lvV.Contains(o.DimLevel) ? o.DimLevel : 40, v => o.DimLevel = v)),
            Sub("안 만지면 이 시간 뒤 화면을 어둡게 합니다 · 만지면 바로 밝아집니다")));
        var saverPick = Pick(260, SubMonitorForm.SaverKeys, SubMonitorForm.SaverNames, SubMonitorForm.SaverKeys.Contains(o.Saver) ? o.Saver : "clock", v => o.Saver = v);
        var preview = new TButton("미리 보기", BtnKind.Normal, "");
        preview.Click += (s, e) =>
        {
            // 닫혀 있으면 열고 보여 줌
            if (!SubMonitorForm.IsOpen) { SubMonitorForm.Open(); UpdateSubState(); }
            SubMonitorForm.Current?.PreviewSaver(o.Saver);
        };
        Row(c4, "화면 보호기", L.Stack(
            L.Row(Pick(200, minV, MinNames(), minV.Contains(o.SaverMinutes) ? o.SaverMinutes : 0, v => o.SaverMinutes = v), saverPick, preview),
            Sub("안 만지면 이 시간 뒤 화면 보호기를 켭니다 · 화면 보호기 동안에는 PC 정보를 읽지 않아 자원도 거의 쓰지 않습니다 · 누르거나 마우스를 움직이면 돌아오고, 깨운 누름은 버튼으로 가지 않습니다")));

        var c5 = Card(f, "자원 절약", "서브 모니터가 CPU · GPU 를 덜 쓰게 합니다 (TapDeck 의 다른 기능에는 영향 없음)");
        Row(c5, "화면 갱신", L.Stack(
            Pick(300, new[] { "smooth", "normal", "eco" }, new[] { "부드럽게 (시계 초침 · 막대가 매끄럽게)", "보통", "절약 (1초마다 · 정보는 2배 느리게)" }, o.Refresh ?? "normal", v => o.Refresh = v),
            Sub("절약: 소리 막대 · 그래프가 덜 자주 움직이는 대신 CPU 를 덜 씁니다")));
        Row(c5, "게임 중", L.Stack(
            Check("전체 화면 게임 · 영상이 앞에 있으면 아끼기", o.GameSaver, v => o.GameSaver = v),
            Sub("2초마다만 다시 그리고 정보는 4배 느리게 읽습니다 · 시계의 초는 숨깁니다")));
        UpdateSubState();
    }

    static readonly Dictionary<string, string> SubDesc = new()
    {
        ["deck"] = "덱 프리셋의 버튼을 크게 — 단축키 · 앱 실행 · 미디어 · 리플레이 · 매크로 · 토글 · 폴더 · 슬라이더 · 다이얼",
        ["stats"] = "폰/태블릿 'PC 상태' 대시보드와 같은 모양 (테마마다 다름) — CPU · GPU · 메모리 · 네트워크 · 디스크 · 프로그램",
        ["media"] = "지금 재생 중(앨범 아트 · 이전/재생/다음) · 전체 · 마이크 · 앱별 볼륨 슬라이더와 소리 막대",
        ["clock"] = "큰 시계와 날짜만",
        ["clocknotif"] = "큰 시계 · 날짜와 최근 Windows 알림",
        ["clockdeck"] = "시계 · 알림과 덱 버튼을 한 화면에",
        ["renow"] = "Rewynd 버퍼 상태 · 리플레이 저장 · 짧게 저장 · 버퍼 켜기/끄기와 최근 클립",
    };

    /// <summary>'화면 구성' 카드: 화면마다 보이기 체크 · 위/아래 · 열기 (바꾸면 카드만 다시 채움)</summary>
    void FillSubPages(TCard c2)
    {
        var o = Program.Cfg.SubMonitor ??= new SubMonitorOptions();
        var host = _pageHost;
        var scroll = host != null ? new Point(-host.AutoScrollPosition.X, -host.AutoScrollPosition.Y) : Point.Empty;
        c2.Body.SuspendLayout();
        var old = c2.Body.Controls.Cast<Control>().ToList();
        c2.Body.Controls.Clear();
        foreach (var x in old) x.Dispose();
        var order = SubMonitorForm.Ordered(o);
        var cells = new List<Panel>();
        void Save(bool refill)
        {
            o.Order = order.ToList();
            Program.Cfg.Save();
            SubMonitorForm.ApplyOptions();
            if (refill) BeginInvoke(new Action(() => { if (!c2.IsDisposed) FillSubPages(c2); }));
        }
        for (int i = 0; i < order.Count; i++)
        {
            string key = order[i]; int idx = i;
            bool shown = o.Hidden == null || !o.Hidden.Contains(key);
            // 글자 길이와 상관없이 화살표 열이 맞게 (번역 뒤 Fit 이 다시 줄여도 최소 폭 유지)
            var chk = new TCheck(SubMonitorForm.PageName(key)) { Checked = shown };
            chk.CheckedChanged += (s, e) =>
            {
                o.Hidden ??= new List<string>();
                if (!chk.Checked)
                {
                    // 하나는 남겨 둔다
                    if (order.Count(k => k != key && !o.Hidden.Contains(k)) == 0)
                    {
                        I18n.Box(this, "화면은 하나 이상 보여야 합니다.", Program.AppName);
                        BeginInvoke(new Action(() => chk.Checked = true));
                        return;
                    }
                    if (!o.Hidden.Contains(key)) o.Hidden.Add(key);
                }
                else o.Hidden.Remove(key);
                Save(true);
            };
            var up = new TButton("", BtnKind.Normal, "") { AutoWidth = false, Width = T.Dpi(36), Enabled = idx > 0 };
            up.Click += (s, e) => { (order[idx - 1], order[idx]) = (order[idx], order[idx - 1]); Save(true); };
            var dn = new TButton("", BtnKind.Normal, "") { AutoWidth = false, Width = T.Dpi(36), Enabled = idx < order.Count - 1 };
            dn.Click += (s, e) => { (order[idx + 1], order[idx]) = (order[idx], order[idx + 1]); Save(true); };
            var open = new TButton("열기", BtnKind.Normal) { Enabled = shown };
            open.Click += (s, e) => { SubMonitorForm.Open(key); UpdateSubState(); };
            var d = Sub(SubDesc.TryGetValue(key, out var ds) ? ds : ""); d.Margin = new Padding(T.Dpi(6), T.Dpi(8), 0, 0); d.MaximumSize = new Size(T.Dpi(460), 0);
            // 체크는 같은 폭 칸에 (글자 길이 · 번역과 상관없이 화살표 열이 맞게 — 폭은 아래에서 가장 긴 것에 맞춤)
            var cell = new Panel { Margin = chk.Margin, BackColor = Color.Transparent, Height = chk.Height, Width = chk.Width };
            chk.Margin = Padding.Empty; chk.Location = Point.Empty;
            cell.Controls.Add(chk);
            cells.Add(cell);
            Span(c2, L.Row(cell, up, dn, open, d));
        }
        ThemeKit.Apply(c2);
        int cw = cells.Count == 0 ? 0 : cells.Max(x => x.Controls[0].Width) + T.Dpi(10);
        foreach (var x in cells) { x.Width = cw; x.Height = x.Controls[0].Height; }
        c2.Body.ResumeLayout(true);
        LayoutCards();
        if (host != null && !host.IsDisposed) host.AutoScrollPosition = scroll;
    }

    void ToggleSub()
    {
        try
        {
            if (SubMonitorForm.IsOpen) SubMonitorForm.CloseIt();
            else
            {
                if (System.Windows.Forms.Screen.AllScreens.Length < 2 && Visible &&
                    I18n.Box(this, "모니터가 하나뿐이라 서브 모니터가 지금 화면 전체를 덮습니다.\n닫을 때는 오른쪽 위 ✕ 나 트레이 메뉴 '서브 모니터 닫기' 를 누르세요.\n\n열까요?", Program.AppName,
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
                SubMonitorForm.Open();
            }
        }
        catch (Exception ex) { I18n.Box(this, "서브 모니터를 열지 못했습니다: " + ex.Message, Program.AppName); }
        UpdateSubState();
    }

    void UpdateSubState()
    {
        bool open = SubMonitorForm.IsOpen;
        string txt = open ? "서브 모니터 닫기" : "서브 모니터 열기";
        if (_traySub != null) _traySub.Text = I18n.T(txt);
        if (_footSub != null && !_footSub.IsDisposed) { _footSub.Text = I18n.T(txt); _footSub.Fit(); }
        if (_subBtn != null && !_subBtn.IsDisposed) { _subBtn.Text = I18n.T(open ? "닫기" : "열기"); _subBtn.Kind = open ? BtnKind.Normal : BtnKind.Primary; _subBtn.Fit(); _subBtn.Invalidate(); }
        if (_subState != null && !_subState.IsDisposed)
            _subState.Text = open ? I18n.T("열림") + " · " + SubMonitorForm.Describe(SubMonitorForm.Target(Program.Cfg.SubMonitor)) : I18n.T("닫힘");
    }

    // ─────────────────────────────────────────────
    //  화면 · 가상 모니터
    // ─────────────────────────────────────────────
    void BuildDisplay(FlowLayoutPanel f)
    {
        PageHeader(f, "화면 · 가상 모니터", "폰/태블릿 '미니 모니터' 로 보내는 화면의 인코더와 상한, 폰/태블릿을 두 번째 화면으로 쓰는 가상 모니터를 정합니다.");
        // ── 화면 스트리밍 (ReNow 와 같은 인코더 선택) ──
        var st = Card(f, "화면 스트리밍", "해상도·프레임·비트레이트는 폰/태블릿에서 고르고, 여기서 상한을 정합니다");
        var so = Program.Cfg.Stream ?? new StreamOptions();
        var encIds = new List<string> { "auto" }; encIds.AddRange(ScreenStream.EncoderInfo.Select(x => x.id));
        var avail = Program.Screen.Available;
        var enc = new TCombo(T.Dpi(320), encIds.Select(id => (object)(id == "auto" ? "자동 (하드웨어 먼저)" : ScreenStream.EncoderInfo.First(x => x.id == id).name + (avail.Contains(id) ? "" : "  · 이 PC 에서 안 됨"))).ToArray());
        enc.SelectedIndex = Math.Max(0, encIds.IndexOf(so.Encoder));
        var pre = new TCombo(T.Dpi(320), new object[] { "성능 우선 (가장 가벼움·지연 최소)", "균형", "품질 우선" }) { SelectedIndex = Math.Clamp(so.Preset, 0, 2) };
        var rate = new TCombo(T.Dpi(320), new object[] { "CBR · 일정 (끊김 적음, 권장)", "VBR · 가변 (정지 화면에서 데이터 아낌)" }) { SelectedIndex = so.Rate == "vbr" ? 1 : 0 };
        double[] keys = { 0.5, 1, 2, 4 };
        var key = new TCombo(T.Dpi(320), new object[] { "0.5초 (깨짐 회복 가장 빠름)", "1초 (권장)", "2초", "4초 (화질 좋음, 회복 느림)" }) { SelectedIndex = Math.Max(0, Array.IndexOf(keys, so.KeySeconds)) };
        var lim = new TCombo(T.Dpi(320), new object[] { "1080p · 60fps · 20Mbps", "1440p · 120fps · 40Mbps", "4K · 120fps · 60Mbps (기본)", "4K · 240fps · 100Mbps" });
        lim.SelectedIndex = so.MaxWidth <= 1920 ? 0 : so.MaxWidth <= 2560 ? 1 : so.MaxKbps > 60000 ? 3 : 2;
        var cursor = new TCheck("마우스 커서 보이기") { Checked = so.Cursor };
        var stState = Sub($"지금 쓰는 인코더: {Program.Screen.Encoder}");
        void SaveStream()
        {
            int li = Math.Max(0, lim.SelectedIndex);
            var o = new StreamOptions
            {
                Encoder = encIds[Math.Max(0, enc.SelectedIndex)], Preset = Math.Max(0, pre.SelectedIndex), Rate = rate.SelectedIndex == 1 ? "vbr" : "cbr",
                KeySeconds = keys[Math.Max(0, key.SelectedIndex)], Cursor = cursor.Checked,
                MaxWidth = new[] { 1920, 2560, 3840, 3840 }[li], MaxFps = new[] { 60, 120, 120, 240 }[li], MaxKbps = new[] { 20000, 40000, 60000, 100000 }[li]
            };
            try { Program.Screen.SetOptions(o); stState.Text = $"지금 쓰는 인코더: {Program.Screen.Encoder} · 보고 있던 화면은 곧 다시 연결됩니다"; }
            catch (Exception ex) { stState.Text = ex.Message; }
        }
        foreach (var c in new[] { enc, pre, rate, key, lim }) c.SelectedIndexChanged += (s, e) => SaveStream();
        cursor.CheckedChanged += (s, e) => SaveStream();
        Row(st, "인코더", enc);
        Row(st, "속도 / 품질", pre);
        Row(st, "비트레이트 방식", rate);
        Row(st, "키프레임 간격", key);
        Row(st, "폰/태블릿 요청 상한", lim);
        Row(st, "", L.Stack(cursor, stState));

        // ── 가상 모니터 ──
        var vd = Card(f, "가상 모니터", "폰/태블릿을 진짜 두 번째 모니터처럼 쓰기 (드라이버 설치는 가상 모니터 창에서 · 관리자 확인)");
        var vdBtn = new TButton("가상 모니터…", BtnKind.Primary, ""); vdBtn.Click += (s, e) => OpenVirtualDisplay();
        var vdKill = new TButton("가상 모니터 모두 끄기", BtnKind.Danger);
        vdKill.Click += (s, e) =>
        {
            int n = VirtualDisplay.AttachedCount();
            if (n > 0 && I18n.Box(this, $"켜져 있는 가상 모니터 {n}개를 모두 끕니다. 그 화면의 창은 다른 모니터로 옮겨집니다.", Program.AppName, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            vdKill.Enabled = false;
            System.Threading.Tasks.Task.Run(() => VirtualDisplay.KillAll("PC 창에서 모두 끄기"))
                .ContinueWith(_ => BeginInvoke(new Action(() => { if (!vdKill.IsDisposed) vdKill.Enabled = true; })));
        };
        Row(vd, "도구", L.Row(vdBtn, vdKill));
        var vdExit = new TCheck("TapDeck 을 끄면 가상 모니터도 끄기 (끌 때 경고)") { Checked = Program.Cfg.VdOffOnExit };
        vdExit.CheckedChanged += (s, e) => { Program.Cfg.VdOffOnExit = vdExit.Checked; Program.Cfg.Save(); };
        int[] idleMins = { 0, 5, 15, 30, 60 };
        var vdIdle = new TCombo(T.Dpi(320), new object[] { "폰/태블릿을 안 써도 끄지 않음", "폰/태블릿을 5분 안 쓰면 끄기", "폰/태블릿을 15분 안 쓰면 끄기 (기본)", "폰/태블릿을 30분 안 쓰면 끄기", "폰/태블릿을 1시간 안 쓰면 끄기" });
        int ii = Array.IndexOf(idleMins, Program.Cfg.VdIdleOffMinutes); vdIdle.SelectedIndex = ii >= 0 ? ii : 2;
        vdIdle.SelectedIndexChanged += (s, e) => { Program.Cfg.VdIdleOffMinutes = idleMins[Math.Max(0, vdIdle.SelectedIndex)]; Program.Cfg.Save(); };
        Row(vd, "자동으로 끄기", L.Stack(vdExit, vdIdle));
    }

    // ─────────────────────────────────────────────
    //  성능 프리셋
    // ─────────────────────────────────────────────
    static Action _resHandler;
    /// <summary>성능 프리셋 카드: 고효율 · 효율 · 균형 · 성능 · 고성능 · 최고 · 사용자 지정</summary>
    TCard BuildResources()
    {
        var card = new TCard("성능 프리셋", "TapDeck 의 CPU · GPU · 메모리 · 전원 사용량 · 폰/태블릿 앱에서도 바꿀 수 있음");
        var o = Program.Cfg.Resources ?? new ResourceOptions();
        string[] modes = Resources.Modes;
        var mode = new TCombo(T.Dpi(360), modes.Select(m => (object)(Resources.Label(m) + (m == "balanced" ? " (권장)" : ""))).ToArray())
            { SelectedIndex = Math.Max(0, Array.IndexOf(modes, Resources.Migrate(o.Mode))) };
        var desc = Sub(Resources.Desc(o.Mode));
        int[] fpsV = { 15, 24, 30, 45, 60, 90, 120, 144, 240 };
        int[] kbpsV = { 2000, 4000, 6000, 10000, 15000, 20000, 30000, 40000, 60000, 100000, 150000 };
        int[] wV = { 854, 1280, 1600, 1920, 2560, 3840, 7680 };
        int[] strV = { 1, 2, 3, 4, 6, 8, 16 };
        int[] statV = { 500, 1000, 2000, 3000, 5000, 10000 };
        int[] lingerV = { 0, 5, 10, 20, 60, 120 };
        static int Near(int[] a, int v) { int bi = 0; for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i] - v) < Math.Abs(a[bi] - v)) bi = i; return bi; }
        var fps = new TCombo(T.Dpi(170), fpsV.Select(v => (object)$"{v} fps").ToArray()) { SelectedIndex = Near(fpsV, o.MaxFps) };
        var kbps = new TCombo(T.Dpi(170), kbpsV.Select(v => (object)$"{v / 1000.0:0.#} Mbps").ToArray()) { SelectedIndex = Near(kbpsV, o.MaxKbps) };
        var wid = new TCombo(T.Dpi(170), new object[] { "480p", "720p", "900p", "1080p", "1440p", "4K", "8K" }) { SelectedIndex = Near(wV, o.MaxWidth) };
        var str = new TCombo(T.Dpi(170), strV.Select(v => (object)$"{v}개").ToArray()) { SelectedIndex = Near(strV, o.MaxStreams) };
        var stat = new TCombo(T.Dpi(170), statV.Select(v => (object)(v < 1000 ? "0.5초마다" : $"{v / 1000}초마다")).ToArray()) { SelectedIndex = Near(statV, o.StatsMs) };
        var linger = new TCombo(T.Dpi(170), lingerV.Select(v => (object)(v == 0 ? "바로 끔" : $"{v}초")).ToArray()) { SelectedIndex = Near(lingerV, o.LingerSeconds) };
        string[] prV = { "idle", "below", "normal", "above", "high" };
        object[] priNames = SystemTuning.PriorityNames.Cast<object>().ToArray();
        var pri = new TCombo(T.Dpi(150), priNames) { SelectedIndex = Math.Max(0, Array.IndexOf(prV, o.Priority)) };
        var encPri = new TCombo(T.Dpi(150), priNames) { SelectedIndex = Math.Clamp(o.EncPriority == 2 && o.LowFfmpeg ? 1 : o.EncPriority, 0, 4) };
        var gpuPri = new TCombo(T.Dpi(150), priNames) { SelectedIndex = Math.Clamp(o.GpuPriority, 0, 4) };
        var cores = new TCombo(T.Dpi(220), SystemTuning.CoreNames.Cast<object>().ToArray()) { SelectedIndex = Math.Max(0, Array.IndexOf(SystemTuning.CoreModes, o.Cores)) };
        var power = new TCombo(T.Dpi(220), SystemTuning.PowerNames.Cast<object>().ToArray()) { SelectedIndex = Math.Max(0, Array.IndexOf(SystemTuning.PowerModes, o.Power)) };
        var eco = new TCheck("Windows 효율 모드 (전력·발열 줄임)") { Checked = o.Eco };
        var trim = new TCheck("쓰지 않을 때 메모리 반납") { Checked = o.TrimMemory };
        var timer = new TCheck("1ms 정밀 타이머 (폰/태블릿이 쓰는 동안)") { Checked = o.Timer };
        var coreNote = Sub(SystemTuning.IsHybrid ? SystemTuning.CoreSummary() : "이 CPU 는 코어 종류가 하나라 바뀌지 않습니다 (" + SystemTuning.CoreSummary() + ")");
        var powerNote = Sub("폰/태블릿이 쓰는 동안만 바꾸고, 안 쓰거나 TapDeck 을 끄면 원래대로 되돌립니다.");
        var state = Sub("");
        void ShowState()
        {
            var e = Resources.Current;
            string P(int i) => SystemTuning.PriorityNames[Math.Clamp(i, 0, 4)];
            int self = e.Priority switch { ProcessPriorityClass.Idle => 0, ProcessPriorityClass.BelowNormal => 1, ProcessPriorityClass.AboveNormal => 3, ProcessPriorityClass.High => 4, _ => 2 };
            state.Text = $"지금: {e.Level}{(e.Reason.Length > 0 ? " (" + e.Reason + ")" : "")} · 상한 {e.MaxWidth}px / {e.MaxFps}fps / {e.MaxKbps / 1000.0:0.#}Mbps · 화면 {e.MaxStreams}개 · "
                + $"우선순위 TapDeck {P(self)} · 인코더 CPU {P(e.EncPri)} · GPU {P(e.GpuPri)}{(e.Eco ? " · 효율 모드" : "")}{(e.Timer ? " · 1ms 타이머" : "")} · 전원 {SystemTuning.PowerNow()}"
                + (string.IsNullOrEmpty(Resources.PowerNote) ? "" : " (" + Resources.PowerNote + ")");
        }
        Control Pair(string label, Control c) { var t = Sub(label); t.AutoSize = true; t.MinimumSize = new Size(T.Dpi(120), 0); t.Margin = new Padding(0, T.Dpi(6), T.Dpi(6), 0); return L.Row(t, c); }
        var rows = new List<Control>();
        void Save()
        {
            var n = new ResourceOptions
            {
                Mode = modes[Math.Max(0, mode.SelectedIndex)], MaxFps = fpsV[Math.Max(0, fps.SelectedIndex)], MaxKbps = kbpsV[Math.Max(0, kbps.SelectedIndex)],
                MaxWidth = wV[Math.Max(0, wid.SelectedIndex)], MaxStreams = strV[Math.Max(0, str.SelectedIndex)], StatsMs = statV[Math.Max(0, stat.SelectedIndex)],
                LingerSeconds = lingerV[Math.Max(0, linger.SelectedIndex)], Priority = prV[Math.Max(0, pri.SelectedIndex)], Eco = eco.Checked, TrimMemory = trim.Checked,
                EncPriority = Math.Max(0, encPri.SelectedIndex), GpuPriority = Math.Max(0, gpuPri.SelectedIndex), Timer = timer.Checked,
                Cores = SystemTuning.CoreModes[Math.Max(0, cores.SelectedIndex)], Power = SystemTuning.PowerModes[Math.Max(0, power.SelectedIndex)]
            };
            try { Resources.Set(n); } catch (Exception ex) { state.Text = ex.Message; return; }
            desc.Text = I18n.T(Resources.Desc(n.Mode));
            bool c = n.Mode == "custom";
            foreach (var x in rows) x.Visible = c;
            ShowState();
        }
        foreach (var c in new[] { mode, fps, kbps, wid, str, stat, linger, pri, encPri, gpuPri, cores, power }) c.SelectedIndexChanged += (s, e) => Save();
        foreach (var c in new[] { eco, trim, timer }) c.CheckedChanged += (s, e) => Save();
        if (_resHandler != null) Resources.Changed -= _resHandler;
        _resHandler = () => { try { if (!state.IsDisposed) state.BeginInvoke(new Action(ShowState)); } catch { } };
        Resources.Changed += _resHandler;
        ShowState();
        int r = 0;
        void AddRow(string label, Control c, bool custom)
        {
            var l = L.Text(label);
            card.Body.Controls.Add(l, 0, r); card.Body.Controls.Add(c, 1, r); r++;
            if (custom) { rows.Add(l); rows.Add(c); }
        }
        AddRow("프리셋", L.Stack(mode, desc, state), false);
        AddRow("화면 상한", L.Stack(L.Row(wid, fps), L.Row(kbps)), true);
        AddRow("동시 화면 · 대기", L.Row(str, linger), true);
        AddRow("PC 상태 갱신", L.Row(stat), true);
        AddRow("우선순위", L.Stack(Pair("TapDeck", pri), Pair("화면 인코더 CPU", encPri), Pair("화면 인코더 GPU", gpuPri)), true);
        AddRow("CPU 코어", L.Stack(cores, coreNote), true);
        AddRow("전원 관리", L.Stack(power, powerNote), true);
        AddRow("그 밖에", L.Stack(eco, trim, timer), true);
        bool isCustom = Resources.Migrate(o.Mode) == "custom";
        foreach (var x in rows) x.Visible = isCustom;
        return card;
    }

    // ─────────────────────────────────────────────
    //  연동 · 파일: ReNow · 파일 주고받기 · OBS
    // ─────────────────────────────────────────────
    // ─────────────────────────────────────────────
    //  Now 앱: 설치된 Now 앱 열기 · 바로 할 수 있는 동작 · 덱 페이지 만들기 (NowApps.cs)
    // ─────────────────────────────────────────────
    void BuildNow(FlowLayoutPanel f)
    {
        PageHeader(f, "Now 앱", "이 PC 의 Now 앱을 폰/태블릿 'Now 앱' 탭과 덱 버튼에서 엽니다. 덱 편집기에서는 동작 종류 'Now 앱' 을 고르세요.");
        var all = NowApps.Scan();
        var top = Card(f, "덱에 넣기", "설치된 앱의 버튼을 PC 공용 덱에 'Now 앱' 페이지로 넣습니다. 이미 있는 버튼은 그대로 둡니다");
        var note = Sub("");
        var add = new TButton("'Now 앱' 페이지 만들기", BtnKind.Primary);
        add.Click += (s, e) =>
        {
            try { int n = NowApps.AddDeckPage(Program.Deck); note.Text = n == 0 ? "이미 모두 들어 있습니다" : $"버튼 {n}개를 넣었습니다"; }
            catch (Exception ex) { note.Text = ex.Message; }
        };
        var again = new TButton("다시 찾기"); again.Click += (s, e) => ShowPage("now");
        Span(top, L.Row(add, again, note));
        foreach (var (app, found) in all.Where(x => x.found != null))
        {
            var c = Card(f, NowApps.NameOf(app.Id), I18n.T(app.Desc) + (found.Version != null ? "  ·  " + found.Version : "") + (found.Running ? "  ·  " + I18n.T("실행 중") : ""));
            var state = Sub(""); state.Margin = new Padding(0, T.Dpi(4), 0, 0);
            var row = new List<TButton>();
            foreach (var op in NowApps.OpsFor(app).Where(o => o.Params == null && (o.Win == null || found.Running)))
            {
                var b = new TButton(op.Label, op.Id == "open" ? BtnKind.Primary : BtnKind.Normal);
                b.Click += async (s, e) =>
                {
                    if (op.Confirm && I18n.Box(this, $"{NowApps.NameOf(app.Id)}: {I18n.T(op.Label)}\n" + I18n.T("지금 실행할까요?"), Program.AppName, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                    b.Enabled = false; state.Text = "실행 중…";
                    try
                    {
                        var j = await NowApps.Start(new System.Text.Json.Nodes.JsonObject { ["app"] = app.Id, ["op"] = op.Id }, TimeSpan.FromMinutes(30));
                        if (!state.IsDisposed) state.Text = Short(j.Output, j.Ok);
                    }
                    catch (Exception ex) { if (!state.IsDisposed) state.Text = ex.Message; }
                    if (!b.IsDisposed) b.Enabled = true;
                };
                row.Add(b);
            }
            Span(c, Lines(row)); Span(c, state);
        }
        var none = all.Where(x => x.found == null).ToList();
        if (none.Count > 0)
        {
            var c = Card(f, "설치 안 된 Now 앱", "설치하면 자동으로 여기에 나옵니다. 설치하지 않고 쓰는(포터블) 앱은 한 번 켠 뒤 '다시 찾기' 를 누르세요");
            var row = new List<TButton>();
            foreach (var (app, _) in none)
            {
                var b = new TButton(NowApps.NameOf(app.Id)); string url = NowApps.Site(app);
                b.Click += (s, e) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
                row.Add(b);
            }
            Span(c, Lines(row));
        }
        // 버튼을 카드 너비에 맞춰 여러 줄로 (WrapContents 는 카드 안에서 높이를 크게 잘못 잼)
        static Control Lines(List<TButton> bs)
        {
            var rows = new List<Control>(); var cur = new List<Control>(); int w = 0, max = T.Dpi(620);
            foreach (var b in bs)
            {
                b.Margin = new Padding(0, 0, T.Dpi(6), T.Dpi(6));
                if (cur.Count > 0 && w + b.Width > max) { rows.Add(L.Row(cur.ToArray())); cur.Clear(); w = 0; }
                cur.Add(b); w += b.Width + T.Dpi(6);
            }
            if (cur.Count > 0) rows.Add(L.Row(cur.ToArray()));
            return L.Stack(rows.ToArray());
        }
        static string Short(string s, bool ok)
        {
            var lines = (s ?? "").Replace("\r", "").Split('\n').Where(x => x.Trim().Length > 0).ToArray();
            if (lines.Length == 0) return ok ? "완료" : "실패";
            return string.Join("\n", lines.Take(12)) + (lines.Length > 12 ? "\n…" : "");
        }
    }

    void BuildLink(FlowLayoutPanel f)
    {
        PageHeader(f, "연동 · 파일", "Rewynd(리플레이 녹화) · OBS Studio 와 연결하고, 폰/태블릿과 파일을 주고받습니다.");
        var rn = Card(f, "Rewynd · 리플레이 녹화", "폰/태블릿 '클립' 탭 · 덱의 리플레이 버튼 · 서브 모니터는 이 PC 의 Rewynd 를 씁니다");
        _renowState = Sub("확인 중…");
        _renowBtn = new TButton("Rewynd 웹사이트", BtnKind.Normal);
        _renowBtn.Click += (s, e) =>
        {
            try
            {
                if (ReNowSetup.FindExe() != null) ReNowSetup.Launch();
                else System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://kgy9948.github.io/Rewynd/") { UseShellExecute = true });
            }
            catch (Exception ex) { I18n.Box(this, ex.Message, Program.AppName); }
            UpdateReNow();
        };
        Row(rn, "상태", L.Row(_renowBtn, _renowState));
        _renowState.Margin = new Padding(T.Dpi(8), T.Dpi(8), 0, 0);

        var ffc = Card(f, "FFmpeg · 화면 스트리밍 엔진", "미니 모니터(PC 화면 보기) · 클립 미리보기에 씁니다. 이미 있으면 그대로 쓰고, 없으면 여기서 한 번 받으면 됩니다 (github.com/BtbN/FFmpeg-Builds · GPL)");
        var ffr = FfmpegSetup.Row(); ffr.state.Margin = new Padding(T.Dpi(8), T.Dpi(8), 0, 0);
        Row(ffc, "상태", L.Row(ffr.btn, ffr.state));

        var files = Card(f, "파일 주고받기", "폰/태블릿 → PC: 받은 파일 폴더 · PC → 폰/태블릿: 보낼 파일 폴더에 넣거나 탐색기 '보내기 → TapDeck'");
        var inbox = new TButton("받은 파일 폴더"); inbox.Click += (s, e) => Extras.OpenFolder("inbox");
        var outbox = new TButton("보낼 파일 폴더"); outbox.Click += (s, e) => Extras.OpenFolder("outbox");
        var sounds = new TButton("사운드 폴더"); sounds.Click += (s, e) => Extras.OpenFolder("sounds");
        var sendTo = new TButton("탐색기 '보내기' 메뉴에 추가");
        sendTo.Click += (s, e) => { try { Extras.InstallSendTo(); sendTo.Text = "추가됨 ✓"; } catch (Exception ex) { I18n.Box(this, ex.Message, Program.AppName); } };
        Row(files, "폴더", L.Row(inbox, outbox, sounds));
        Row(files, "탐색기", sendTo);

        var obs = Card(f, "OBS Studio 연동", "OBS → 도구 → WebSocket 서버 설정에서 서버를 켜고 주소·비밀번호를 넣으세요");
        var url = new TInput(T.Dpi(280)); url.Box.Text = Program.Cfg.ObsUrl;
        var pw = new TInput(T.Dpi(280)); pw.Box.Text = Program.Cfg.ObsPassword; pw.Box.UseSystemPasswordChar = true;
        var obsState = Sub(Obs.Connected ? "연결됨" : "연결 안 됨");
        var obsTest = new TButton("저장 · 연결 시험", BtnKind.Primary);
        obsTest.Click += async (s, e) =>
        {
            Program.Cfg.ObsUrl = url.Box.Text.Trim(); Program.Cfg.ObsPassword = pw.Box.Text; Program.Cfg.Save();
            obsState.Text = "연결 중…";
            var info = System.Text.Json.JsonSerializer.SerializeToNode(await Obs.Info());
            if (obsState.IsDisposed) return;
            obsState.Text = (bool?)info?["connected"] == true ? $"연결됨 · 장면 {(string)info["status"]?["scene"]}" : (string)info?["error"];
        };
        Row(obs, "주소", url);
        Row(obs, "비밀번호", pw);
        Row(obs, "", L.Row(obsTest, obsState));
        obsState.Margin = new Padding(T.Dpi(8), T.Dpi(8), 0, 0);
    }

    // ─────────────────────────────────────────────
    //  기능 · 권한
    // ─────────────────────────────────────────────
    void BuildAccess(FlowLayoutPanel f)
    {
        PageHeader(f, "기능 · 권한", "폰/태블릿에서 쓸 수 있는 기능과 원격 권한을 정합니다. 바로 적용되며 폰/태블릿에서는 바꿀 수 없습니다.");
        var feat = Card(f, "기능 허용", "끈 기능은 폰/태블릿에서 쓸 수 없습니다");
        var fl = Features.All.Select(x =>
        {
            var cb = new TCheck(x.Label) { Checked = Features.On(x.Key) };
            cb.CheckedChanged += (s, e) => Features.Set(x.Key, cb.Checked);
            var d = Sub(x.Desc);
            d.MaximumSize = new Size(T.Dpi(300), 0);
            d.Margin = new Padding(T.Dpi(46), 0, 0, T.Dpi(6));
            return (Control)L.Stack(cb, d);
        }).ToArray();
        int half = (fl.Length + 1) / 2;
        feat.Body.Controls.Add(L.Stack(fl.Take(half).ToArray()), 0, 0); feat.Body.Controls.Add(L.Stack(fl.Skip(half).ToArray()), 1, 0);
        feat.Body.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 50); feat.Body.ColumnStyles[1] = new ColumnStyle(SizeType.Percent, 50);

        var perm = Card(f, "권한 · 네트워크");
        var power = new TCheck("원격 전원 끄기/다시 시작 허용") { Checked = Program.Cfg.AllowPowerOff };
        power.CheckedChanged += (s, e) => { Program.Cfg.AllowPowerOff = power.Checked; Program.Cfg.Save(); };
        var cmd = new TCheck("덱 버튼의 '명령 실행' 허용 (주의)") { Checked = Program.Cfg.AllowCommands };
        cmd.CheckedChanged += (s, e) => { Program.Cfg.AllowCommands = cmd.Checked; Program.Cfg.Save(); };
        var fw = new TButton("Windows 방화벽에서 허용…"); fw.Click += (s, e) => AllowFirewall();
        var folder = new TButton("설정 폴더"); folder.Click += (s, e) => Process.Start("explorer.exe", HostConfig.Dir);
        Span(perm, L.Stack(power, cmd));
        Span(perm, L.Row(fw, folder));

        // 인터넷에서 연결: UPnP 로 공유기 포트 자동 열기 (기본 꺼짐 · 켤 때 경고, Upnp.cs)
        var up = Card(f, "🌐 인터넷에서 연결 (UPnP)", "공유기에 TapDeck 포트를 자동으로 열어 집 밖에서도 연결 — 믿을 수 있는 내 네트워크에서만");
        Span(up, UpnpUi.Build(this, 640));
    }

    // ─────────────────────────────────────────────
    //  실험실: 아직 다듬는 기능 (지금은 Claude Code 알림 = ClaNotiNow 플러그인, ClaNotiNowLab.cs)
    // ─────────────────────────────────────────────
    void BuildLab(FlowLayoutPanel f)
    {
        PageHeader(f, "실험실", "아직 다듬는 중인 기능입니다. 켜거나 설치하기 전에는 아무 것도 하지 않습니다.");
        var warn = L.Text("⚠ 실험 기능은 불안정하거나 예고 없이 바뀌거나 빠질 수 있습니다. 문제가 생기면 끄세요.", false, 760);
        warn.Tag = null; warn.ForeColor = T.Cur.Warn; warn.Font = new Font(T.Cur.Font, FontStyle.Bold); warn.Margin = new Padding(0, 0, 0, T.Dpi(12));
        f.Controls.Add(warn);
        BuildLabLock(f);
        BuildLabBackup(f);
        BuildLabSystem(f);
        var c = Card(f, "🧪 Claude Code 알림 (PingMen)", "Claude Code 가 일을 마치거나 답을 기다릴 때, 사용량이 높거나 초기화될 때 폰 · 태블릿 앱에 알림");
        var state = Sub(""); state.MaximumSize = new Size(T.Dpi(560), 0);
        var result = Sub(""); result.MaximumSize = new Size(T.Dpi(560), 0);
        void Refresh()
        {
            try
            {
                int n = ClaNotiNowLab.HooksInstalled, total = ClaNotiHooksTotal;
                string sl = ClaNotiNowLab.StatusLineState switch { "ours" => "사용량: TapDeck 이 받음", "other" => "사용량: 다른 statusline 이 있어 받지 않음", _ => "사용량: 받지 않음" };
                string usage = ClaNotiNowLab.UsageLine;
                state.Text = (n == 0 ? "후크: 설치 안 됨" : n >= total ? "후크: 설치됨" : $"후크: 일부만 설치됨 ({n}/{total})") + " · " + sl
                    + (string.IsNullOrEmpty(usage) ? "" : " · 마지막 사용량 " + usage);
            }
            catch (Exception ex) { state.Text = "상태를 읽지 못했습니다: " + ex.Message; }
            I18n.Apply(state);
        }
        var install = new TButton("후크 설치", BtnKind.Primary, "");
        var remove = new TButton("후크 제거", BtnKind.Normal, "");
        var test = new TButton("테스트 알림", BtnKind.Normal, "");
        void Hooks(bool on)
        {
            try
            {
                string bak = ClaNotiNowLab.SetHooks(on);
                result.Text = (on ? "설치했습니다. 새로 여는 Claude Code 세션부터 알립니다." : "제거했습니다.") + (string.IsNullOrEmpty(bak) ? "" : " 바꾸기 전 설정 백업: " + bak);
            }
            catch (Exception ex) { result.Text = "실패: " + ex.Message; }
            I18n.Apply(result); Refresh();
        }
        install.Click += (s, e) => Hooks(true);
        remove.Click += (s, e) => Hooks(false);
        test.Click += (s, e) => { ClaNotiNowLab.Test(); result.Text = "테스트 알림을 보냈습니다. 폰 · 태블릿 앱이 몇 초 안에 띄웁니다."; I18n.Apply(result); };
        Row(c, "상태", state);
        Span(c, L.Row(install, remove, test));
        Span(c, result);

        var r = ClaNotiNowLab.RulesNow;
        var mode = new TCombo(T.Dpi(300), new object[] { "모든 세션이 끝났을 때 한 번", "세션이 끝날 때마다" });
        mode.SelectedIndex = r.Mode == "each" ? 1 : 0;
        mode.SelectedIndexChanged += (s, e) => { r.Mode = mode.SelectedIndex == 1 ? "each" : "all"; ClaNotiNowLab.SaveRules(); };
        int[] secs = { 0, 10, 20, 60, 180 };
        var min = new TCombo(T.Dpi(300), new object[] { "모두 알림", "10초 미만은 알리지 않음", "20초 미만은 알리지 않음", "1분 미만은 알리지 않음", "3분 미만은 알리지 않음" });
        min.SelectedIndex = Math.Max(0, Array.IndexOf(secs, r.MinSeconds) is int ix && ix >= 0 ? ix : 2);
        min.SelectedIndexChanged += (s, e) => { r.MinSeconds = secs[Math.Max(0, min.SelectedIndex)]; ClaNotiNowLab.SaveRules(); };
        TCheck Ck(string text, bool cur, Action<bool> set) { var k = new TCheck(text) { Checked = cur }; k.CheckedChanged += (s, e) => set(k.Checked); return k; }
        var checks = L.Stack(
            Ck("권한 확인 · 질문 · 입력 대기도 알림", r.PermissionAlerts, v => { r.PermissionAlerts = v; ClaNotiNowLab.SaveRules(); }),
            Ck("사용량 알림 (80 · 90 · 99 · 100%)", r.UsageAlerts, v => { r.UsageAlerts = v; ClaNotiNowLab.SaveRules(); }),
            Ck("5시간 한도가 초기화되면 알림", ClaNotiNowLab.ResetFive, v => ClaNotiNowLab.ResetFive = v),
            Ck("주간 한도가 초기화되면 알림", ClaNotiNowLab.ResetWeek, v => ClaNotiNowLab.ResetWeek = v));
        Row(c, "작업 끝 알림", mode);
        Row(c, "짧은 작업", min);
        Span(c, checks);
        var note = Sub("폰 · 태블릿 앱 › 설정 › 실험실 › 'Claude Code 알림' 을 켜야 알림이 뜹니다. 후크는 ~/.claude/settings.json 에 더하며, 바꾸기 전에 백업하고 다른 설정은 그대로 둡니다. PingMen 앱을 따로 쓰고 있다면 알림이 두 번 오지 않게 한쪽 후크만 설치하세요.");
        note.MaximumSize = new Size(T.Dpi(640), 0);
        Span(c, note);
        Refresh();
    }
    static int ClaNotiHooksTotal => ClaNotiNow.HookSetup.Events.Length;

    /// <summary>실험실: 기기가 멀어지면 PC 잠금 (Labs.cs · lab.autoLock)</summary>
    void BuildLabLock(FlowLayoutPanel f)
    {
        var c = Card(f, "🧪 기기가 멀어지면 PC 잠금", "폰 · 태블릿의 TapDeck 소식이 끊기면 (앱을 닫거나 · 화면이 꺼지거나 · Wi-Fi 밖으로 나가면) PC 를 잠급니다");
        var on = new TCheck("켜기") { Checked = Labs.On(Labs.AutoLock) };
        on.CheckedChanged += (s, e) =>
        {
            if (on.Checked == Labs.On(Labs.AutoLock)) return;
            if (on.Checked && I18n.Box(this, "폰 · 태블릿 앱을 닫거나 화면이 꺼져도 PC 가 잠깁니다. 앱이 잠깐 끊기면 쓰는 중에도 잠길 수 있습니다.\n\n켤까요?", "실험실", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK)
            { on.Checked = false; return; }
            Labs.Set(Labs.AutoLock, on.Checked);
        };
        int[] secs = { 30, 60, 90, 180, 300, 600 };
        var wait = new TCombo(T.Dpi(260), new object[] { "30초", "1분", "1분 30초", "3분", "5분", "10분" });
        int ix = Array.IndexOf(secs, Program.Cfg.LabAutoLockSeconds);
        wait.SelectedIndex = ix >= 0 ? ix : 2;
        wait.SelectedIndexChanged += (s, e) => { Program.Cfg.LabAutoLockSeconds = secs[Math.Max(0, wait.SelectedIndex)]; Program.Cfg.Save(); };
        Row(c, "사용", on);
        Row(c, "소식이 끊긴 뒤", wait);
        var note = Sub("기기가 한 번 연결된 뒤 끊겼을 때만 잠급니다 (TapDeck 을 막 켰을 때 · 기기가 없을 때는 잠그지 않음). 끊길 때마다 한 번만 잠급니다.");
        note.MaximumSize = new Size(T.Dpi(640), 0);
        Span(c, note);
    }

    /// <summary>실험실: Windows 를 건드리는 실험 기능 3개 + 모두 되돌리기 (Labs.cs · LabSystem.cs)</summary>
    void BuildLabSystem(FlowLayoutPanel f)
    {
        // ── PC 잠들지 않게 ──
        var c1 = Card(f, "🧪 ⚙ 덱을 쓰는 동안 PC 잠들지 않게", "폰 · 태블릿이 화면을 보거나 버튼을 누르는 동안(마지막 사용 뒤 2분까지) Windows 절전 · 최대 절전으로 들어가지 않게 합니다");
        var r1 = Sub(""); r1.MaximumSize = new Size(T.Dpi(640), 0);
        var on1 = LabWarnForm.Check(this, Labs.KeepAwake, r1);
        var disp = new TCheck("화면도 켜 두기") { Checked = Program.Cfg.LabKeepDisplay };
        disp.CheckedChanged += (s, e) => { Program.Cfg.LabKeepDisplay = disp.Checked; Program.Cfg.Save(); };
        Row(c1, "사용", on1);
        Row(c1, "화면", disp);
        Span(c1, r1);

        // ── 무선 어댑터 절전 끄기 ──
        var c2 = Card(f, "🧪 ⚙ Wi-Fi 어댑터 절전 끄기", "TapDeck 이 켜져 있는 동안 전원 계획의 무선 어댑터 절전 모드를 '최대 성능' 으로 — 버튼 반응 · 화면 지연이 들쭉날쭉한 노트북에");
        var r2 = Sub(LabSystem.Pending().Length > 0 ? "지금 적용 중 · 원래 값은 설정 폴더의 labs-restore.json 에 있습니다." : ""); r2.MaximumSize = new Size(T.Dpi(640), 0);
        var on2 = LabWarnForm.Check(this, Labs.WifiPower, r2);
        Row(c2, "사용", on2);
        Span(c2, r2);

        // ── Wi-Fi 스트리밍 모드 ──
        var c3 = Card(f, "🧪 ⚙ 화면을 보는 동안 Wi-Fi 스트리밍 모드", "폰 · 태블릿이 PC 화면을 보거나 조작하는 동안 Wi-Fi 백그라운드 검색을 멈추고 스트리밍 모드로 — 몇 초마다 끊기듯 멈추는 현상을 줄입니다");
        var r3 = Sub(Labs.WlanNote ?? ""); r3.MaximumSize = new Size(T.Dpi(640), 0);
        var on3 = LabWarnForm.Check(this, Labs.WlanStream, r3);
        Row(c3, "사용", on3);
        Span(c3, r3);

        // ── 모두 되돌리기 ──
        var c4 = Card(f, "실험실 › 모두 되돌리기", "실험 기능을 모두 끄고, 실험실이 바꾼 Windows 설정을 원래 값으로 되돌립니다");
        var all = new TButton("모두 되돌리기", BtnKind.Danger, "");
        all.Click += (s, e) =>
        {
            if (I18n.Box(this, "실험 기능을 모두 끄고 바꾼 시스템 값을 원래대로 되돌릴까요?", "실험실", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            int n = Labs.RevertAll();
            BeginInvoke(() =>
            {
                ShowPage("lab");   // 위쪽 카드의 켜기 표시도 모두 꺼진 모습으로
                I18n.Box(this, string.Format(I18n.T("되돌렸습니다: 실험 기능을 모두 끄고 시스템 값 {0}개를 원래대로."), n), "실험실");
            });
        };
        Span(c4, all);
        var note = Sub("제거 프로그램도 지우기 전에 되돌립니다. Claude Code 알림(PingMen)은 아래 카드에서 따로 제거하세요.");
        note.MaximumSize = new Size(T.Dpi(640), 0);
        Span(c4, note);
    }

    /// <summary>실험실: 덱 자동 백업 (Labs.cs · lab.autoBackup)</summary>
    void BuildLabBackup(FlowLayoutPanel f)
    {
        var c = Card(f, "🧪 덱 자동 백업", "하루 한 번 덱(기본 덱 + 프리셋)을 설정 폴더의 backups 에 zip 으로 남깁니다 (최근 7개)");
        var on = new TCheck("켜기") { Checked = Labs.On(Labs.AutoBackup) };
        on.CheckedChanged += (s, e) => { if (on.Checked != Labs.On(Labs.AutoBackup)) Labs.Set(Labs.AutoBackup, on.Checked); };
        var result = Sub(Program.Cfg.LabLastBackupUtc == default ? "아직 백업하지 않았습니다." : "마지막 백업: " + Program.Cfg.LabLastBackupUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"));
        result.MaximumSize = new Size(T.Dpi(640), 0);
        var now = new TButton("지금 백업", BtnKind.Normal, "");
        var open = new TButton("백업 폴더 열기", BtnKind.Normal, "");
        now.Click += (s, e) =>
        {
            try { result.Text = "백업했습니다: " + Labs.BackupNow(); }
            catch (Exception ex) { result.Text = "백업 실패: " + ex.Message; }
            I18n.Apply(result);
        };
        open.Click += (s, e) => { Directory.CreateDirectory(Labs.BackupDir); Process.Start("explorer.exe", Labs.BackupDir); };
        Row(c, "사용", on);
        Span(c, L.Row(now, open));
        Span(c, result);
        var note = Sub("되돌리려면 zip 을 풀고 덱 편집 › 가져오기 로 deck.json (또는 decks 안의 프리셋)을 고르세요.");
        note.MaximumSize = new Size(T.Dpi(640), 0);
        Span(c, note);
    }

    // ─────────────────────────────────────────────
    //  일반: 도구 · 언어 · Windows 시작
    // ─────────────────────────────────────────────
    void BuildGeneral(FlowLayoutPanel f)
    {
        PageHeader(f, "일반", null);
        var c = Card(f, null);
        var deckBtn = new TButton("덱 편집…", BtnKind.Primary, ""); deckBtn.Click += (s, e) => OpenDeckEditor();
        var setup = new TButton("초기 설정 다시 열기…",BtnKind.Normal, ""); setup.Click += (s, e) => ShowSetup();
        Row(c, "도구", L.Row(deckBtn, setup));
        // 언어: 자동(Windows 표시 언어) · 한국어 · English — 바로 바뀜
        string[] langs = { "auto", "ko", "en" };
        var lang = new TCombo(T.Dpi(260), new object[] { "자동 (Windows 언어)", "한국어", "English" });
        lang.SelectedIndex = Math.Max(0, Array.IndexOf(langs, Program.Cfg.Language ?? "auto"));
        lang.SelectedIndexChanged += (s, e) =>
        {
            string v = langs[Math.Max(0, lang.SelectedIndex)];
            if (v == (Program.Cfg.Language ?? "auto")) return;
            Program.Cfg.Language = v; Program.Cfg.Save(); I18n.Init(v);
            BeginInvoke(new Action(() => { Build(); SubMonitorForm.Current?.Invalidate(); }));
        };
        Row(c, "언어 · Language", lang);

        var c2 = Card(f, "Windows 시작");
        var startup = new TCombo(T.Dpi(380), StartupManager.Modes.Select(m => (object)StartupManager.Label(m)).ToArray())
            { SelectedIndex = Math.Max(0, Array.IndexOf(StartupManager.Modes, Program.Cfg.StartupMode)) };
        var startNote = Sub("관리자 권한이면 관리자로 실행된 게임·프로그램도 조작할 수 있습니다. 'UAC 창 없음'은 작업 스케줄러에 등록합니다 (등록할 때 한 번만 확인). Windows 서비스는 화면·입력을 쓸 수 없어 이 방식을 씁니다.");
        startup.SelectedIndexChanged += (s, e) =>
        {
            string mode = StartupManager.Modes[Math.Max(0, startup.SelectedIndex)];
            if (mode == Program.Cfg.StartupMode) return;
            startup.Enabled = false; startNote.Text = "바꾸는 중…";
            System.Threading.Tasks.Task.Run(() => StartupManager.Apply(Program.StartupName, Environment.ProcessPath, mode, Program.StartupArgs)).ContinueWith(t => BeginInvoke(new Action(() =>
            {
                if (startup.IsDisposed) return;
                string err = t.Result;
                if (err == null) { Program.Cfg.StartupMode = mode; Program.Cfg.Save(); startNote.Text = "설정됨: " + StartupManager.Label(mode); Log.Write("시작 방식: " + StartupManager.Label(mode)); }
                else { startNote.Text = err; startup.SelectedIndex = Math.Max(0, Array.IndexOf(StartupManager.Modes, Program.Cfg.StartupMode)); }
                startup.Enabled = true;
            })));
        };
        Row(c2, "Windows 시작 시", L.Stack(startup, startNote));
        // 부팅 직후 잠금 화면 (로그인 전): 작업 스케줄러 '컴퓨터를 시작할 때 · SYSTEM'
        var boot = new TCheck("Windows 가 켜지면 로그인 전 잠금 화면부터 폰/태블릿으로 조작 (작업 스케줄러 · SYSTEM)") { Checked = BootAgent.TaskExists };
        var bootNote = Sub("부팅 직후 잠금 화면에서도 덱 · 키 입력이 되도록 TapDeck 을 로그인 전에 실행합니다. 로그인하면 내 TapDeck 이 이어받습니다. 등록 · 해제할 때 관리자 확인(UAC)이 한 번 뜹니다. 페어링한 기기는 로그인 전 화면도 조작할 수 있으니 믿는 기기만 페어링하세요. 로그인하기 전에는 키 · 소리 · 전원 버튼만 되고 프로그램은 켜지 않습니다.");
        bool bootBusy = false;
        boot.CheckedChanged += (s, e) =>
        {
            if (bootBusy) return;
            bool on = boot.Checked;
            boot.Enabled = false; bootNote.Text = "바꾸는 중…";
            System.Threading.Tasks.Task.Run(() => BootAgent.Apply(on)).ContinueWith(t => BeginInvoke(new Action(() =>
            {
                if (boot.IsDisposed) return;
                bool now = BootAgent.TaskExists;
                bootNote.Text = t.Result ?? (now ? "등록됨: 다음 부팅부터 잠금 화면에서도 조작됩니다." : "해제됨");
                if (now != boot.Checked) { bootBusy = true; boot.Checked = now; bootBusy = false; }
                boot.Enabled = true;
            })));
        };
        Row(c2, "잠금 화면 (부팅 직후)", L.Stack(boot, bootNote));
        // 지금 권한: 일반 권한이면 관리자로 실행된 창(작업 관리자 · 일부 게임 · MemNow 같은 도구)이 앞에 있을 때 Windows 가 입력을 막는다
        if (StartupManager.IsAdmin) Row(c2, "지금 권한", Sub("관리자 권한으로 실행 중 · 관리자로 실행된 프로그램도 폰/태블릿에서 조작할 수 있습니다."));
        else
        {
            var up = new TButton("관리자 권한으로 다시 시작", BtnKind.Normal, "");
            var upNote = Sub("일반 권한으로 실행 중 · 관리자로 실행된 프로그램이 앞에 있으면 Windows 가 폰/태블릿의 터치 · 키 입력을 막습니다. "
                + (Program.Cfg.StartupMode == "task" ? "'UAC 창 없음' 작업으로 다시 시작합니다 (안 되면 UAC 확인)." : "UAC 확인 후 다시 시작합니다."));
            up.Click += (s, e) =>
            {
                if (!StartupManager.RestartElevated(Program.StartupName, Program.Cfg.StartupMode, HostConfig.Dir, Environment.ProcessPath,
                        Program.Profile.Length > 1 ? "--profile " + Program.Profile.Substring(1) : ""))
                { upNote.Text = I18n.T("관리자 권한으로 다시 시작하지 못했습니다 (UAC 확인을 취소했을 수 있음)."); return; }
                _exiting = true;
                Close();
            };
            Row(c2, "지금 권한", L.Stack(up, upNote));
        }
        var view = new TCombo(T.Dpi(380), StartupManager.Views.Select(m => (object)StartupManager.ViewLabel(m)).ToArray())
            { SelectedIndex = Math.Max(0, Array.IndexOf(StartupManager.Views, Program.Cfg.StartupView)) };
        view.SelectedIndexChanged += (s, e) => { Program.Cfg.StartupView = StartupManager.Views[Math.Max(0, view.SelectedIndex)]; Program.Cfg.Save(); };
        Row(c2, "시작할 때", L.Stack(view, Sub("Windows 시작 시 자동으로 켜질 때 창을 띄울지, 트레이로 최소화해 둘지 정합니다. 알림 ON 이면 백그라운드에서 실행 중이라고 한 번 알려 줍니다.")));

        var bootAnim = new TCheck("앱을 켤 때 부팅 애니메이션 보기") { Checked = Program.Cfg.BootAnim };
        bootAnim.CheckedChanged += (s, e) => NowBoot.Wanted = bootAnim.Checked;
        Row(c2, "부팅 애니메이션", bootAnim);

        var c3 = Card(f, "업데이트", "TapDeck 안에서 바로 새 버전을 받아 설치합니다");
        var now = new TButton("지금 확인", BtnKind.Primary, "");
        now.Click += (s, e) => ShowUpdate();
        var last = UpdateCheck.Last;
        string lastText = last == null ? I18n.T("지금 버전: v") + UpdateCheck.CurrentText
            : last.Error != null ? I18n.T("지난 확인 실패: ") + I18n.T(last.Error)
            : last.Newer ? I18n.T("새 버전이 있습니다: v") + last.Ver.ToString(3) : I18n.T("최신 버전입니다") + " (v" + UpdateCheck.CurrentText + ")";
        Row(c3, "최신 버전", L.Stack(now, Sub(lastText)));
        var auto = new TCheck("시작할 때 새 버전 확인 (하루 한 번)") { Checked = Program.Cfg.AutoUpdateCheck };
        auto.CheckedChanged += (s, e) => { Program.Cfg.AutoUpdateCheck = auto.Checked; Program.Cfg.Save(); };
        Row(c3, "자동 확인", L.Stack(auto, Sub("새 버전이 있으면 트레이 알림으로 알려 줍니다 · 누르면 달라진 점을 보고 바로 업데이트할 수 있습니다")));
        var again = new TCheck("업데이트한 뒤 다시 켜기") { Checked = Program.Cfg.Relaunch };
        again.CheckedChanged += (s, e) => { Program.Cfg.Relaunch = again.Checked; Program.Cfg.Save(); };
        Row(c3, "설치한 뒤", L.Stack(again, Sub("끄면 새 버전을 설치만 합니다. TapDeck 을 켤 때까지 폰/태블릿에서 이 PC 를 조작할 수 없습니다")));
    }

    /// <summary>업데이트 창 (확인 결과가 있으면 그대로 보여 줌)</summary>
    void ShowUpdate(UpdateCheck.Release known = null)
    {
        ShowMe();
        using var uf = new UpdateForm(known) { Ready = CloseEditor, Quit = () => { _exiting = true; Close(); } };
        uf.ShowDialog(this);
        if (!IsDisposed && (_page == "general" || _page == "home")) ShowPage(_page);
    }

    /// <summary>시작할 때 (하루 한 번) GitHub 최신 릴리스 확인 → 새 버전이면 트레이 알림</summary>
    async void AutoCheckUpdate()
    {
        if (!Program.Cfg.AutoUpdateCheck || DevShots.Dir != null || !UpdateCheck.Due(Program.Cfg.LastUpdateCheckUtc)) return;
        var r = await UpdateCheck.Latest();
        if (IsDisposed) return;
        if (r.Error == null) { Program.Cfg.LastUpdateCheckUtc = DateTime.UtcNow; Program.Cfg.Save(); }
        Log.Write(r.Error != null ? "업데이트 확인 실패: " + r.Error : r.Newer ? $"새 버전 있음: {r.Tag} (지금 v{UpdateCheck.CurrentText})" : $"최신 버전 (v{UpdateCheck.CurrentText})");
        if (r.Newer)
        {
            _balloonClick = () => ShowUpdate(r);
            _tray.ShowBalloonTip(6000, Program.AppName, I18n.T("새 버전이 있습니다: v") + r.Ver.ToString(3) + " · " + I18n.T("눌러서 달라진 점 보기 · 업데이트"), ToolTipIcon.Info);
            if (_page == "home") ShowPage("home");
        }
    }

    // ─────────────────────────────────────────────
    //  테마 (ReNow 와 같은 미리보기 격자)
    // ─────────────────────────────────────────────
    void BuildTheme(FlowLayoutPanel f)
    {
        PageHeader(f, "테마", "창의 모양과 색을 고릅니다. 누르면 바로 바뀝니다 · Rewynd 와 같은 12가지 · 폰/태블릿 앱 설정에서도 바꿀 수 있습니다.");
        var c = Card(f, null);
        var grid = new Panel { BackColor = Color.Transparent, Margin = Padding.Empty };
        string cur = T.Cur.Name;
        foreach (var th in Theme.All) grid.Controls.Add(new ThemePreview(th, th.Name == cur, () =>
        {
            Program.Cfg.Theme = th.Name; Program.Cfg.Save(); ThemeSync.Push(Program.Cfg.Theme, Program.Cfg.ThemeFollowSystem);
            BeginInvoke(new Action(() => { ThemeKit.Set(Program.ActiveTheme); Build(); SubMonitorForm.Current?.Invalidate(); }));
        }));
        void LayGrid()
        {
            if (grid.Controls.Count == 0) return;
            var first = grid.Controls[0];
            int cw = first.Width + first.Margin.Right, ch = first.Height + first.Margin.Bottom;
            int avail = Math.Max(cw, c.Width - c.Padding.Horizontal - T.Dpi(4));
            int cols = Math.Max(1, Math.Min(grid.Controls.Count, (avail + first.Margin.Right) / cw));
            int rows = (grid.Controls.Count + cols - 1) / cols;
            int left = Math.Max(0, (avail - (cols * cw - first.Margin.Right)) / 2);
            for (int i = 0; i < grid.Controls.Count; i++) grid.Controls[i].Location = new Point(left + i % cols * cw, i / cols * ch);
            var sz = new Size(avail, rows * ch - first.Margin.Bottom);
            if (grid.Size != sz) { grid.MinimumSize = grid.MaximumSize = sz; grid.Size = sz; }
        }
        c.SizeChanged += (s, e) => LayGrid();
        Span(c, grid);
        LayGrid();
        var c2 = Card(f, "자동");
        var follow = new TCheck("Windows 밝은/어두운 모드 따라가기") { Checked = Program.Cfg.ThemeFollowSystem };
        follow.CheckedChanged += (s, e) =>
        {
            Program.Cfg.ThemeFollowSystem = follow.Checked; Program.Cfg.Save(); ThemeSync.Push(Program.Cfg.Theme, Program.Cfg.ThemeFollowSystem);
            BeginInvoke(new Action(() => { ThemeKit.Set(Program.ActiveTheme); Build(); SubMonitorForm.Current?.Invalidate(); }));
        };
        Span(c2, follow);
        Span(c2, L.Text("켜면 Windows 설정 → 개인 설정 → 색의 '앱 모드'에 맞춰 짝 테마로 바뀝니다: 심플 라이트 ↔ 심플 다크, 기본 ↔ 기본 다크, 라이트 ↔ 라이트 다크, 리퀴드 ↔ 리퀴드 다크, 오픈소스 ↔ 오픈소스 다크. 짝이 없는 테마(올드·클래식)는 그대로입니다." +
            (Program.Cfg.ThemeFollowSystem ? $"\n지금 Windows: {I18n.T(Theme.SystemDark() ? "어두움" : "밝음")} → {Program.ActiveTheme}" : ""), true, 760));
        var syncOn = new TCheck("Rewynd 와 테마 맞추기") { Checked = ThemeSync.Read().On, Margin = new Padding(0, T.Dpi(12), 0, 0) };
        syncOn.CheckedChanged += (s, e) => ThemeSync.Write(syncOn.Checked, Program.Cfg.Theme, Program.Cfg.ThemeFollowSystem);
        Span(c2, syncOn);
        Span(c2, L.Text("켜면 Rewynd 도 지금 이 테마(와 따라가기 설정)로 바뀌고, 그다음엔 어느 쪽에서 바꿔도 다른 쪽이 바로 따라 바뀝니다. Rewynd 의 테마 페이지에서 켜고 꺼도 같습니다.", true, 760));
        BuildFontCard(f);
    }

    /// <summary>테마 페이지 '글꼴' 카드: 시스템에 설치된 글꼴 · 바로 적용 (서브 모니터 덱 글꼴은 따로)</summary>
    void BuildFontCard(FlowLayoutPanel f)
    {
        var c3 = Card(f, "글꼴", "Windows 에 설치된 글꼴로 바꿉니다 · TapDeck 창 · 서브 모니터 · 덱 편집에 바로 적용");
        string curFont = Theme.FontOverride;
        var fontName = L.Text(curFont.Length > 0 ? curFont : I18n.T("테마 기본 글꼴") + $" ({T.Cur.Font.FontFamily.Name})");
        fontName.Font = T.Cur.Header;
        var pick = new TButton("글꼴 고르기…", BtnKind.Primary, "");
        var reset = new TButton("기본으로", BtnKind.Normal, "") { Enabled = curFont.Length > 0 };
        void ApplyFont(string name)
        {
            Program.Cfg.FontFamily = name ?? ""; Program.Cfg.Save();
            Theme.SetFontOverride(Program.Cfg.FontFamily);
            BeginInvoke(new Action(() => { ThemeKit.Set(Program.ActiveTheme); Build(); SubMonitorForm.Current?.ResetFonts(); }));
        }
        pick.Click += (s, e) => { var n = FontPicker.Pick(this, Theme.FontOverride, "테마 기본 글꼴"); if (n != null && n != Theme.FontOverride) ApplyFont(n); };
        reset.Click += (s, e) => ApplyFont("");
        int[] sizes = { 80, 90, 100, 110, 120, 130, 140, 150 };
        var size = new TCombo(T.Dpi(160), sizes.Select(v => (object)(v == 100 ? $"{v}% ({I18n.T("기본값")})" : $"{v}%")).ToArray())
        { SelectedIndex = Math.Max(0, Array.IndexOf(sizes, Program.Cfg.FontSizePercent)) };
        if (Array.IndexOf(sizes, Program.Cfg.FontSizePercent) < 0) size.SelectedIndex = 2;
        size.SelectedIndexChanged += (s, e) =>
        {
            int v = sizes[Math.Max(0, size.SelectedIndex)];
            if (v == Program.Cfg.FontSizePercent) return;
            Program.Cfg.FontSizePercent = v; Program.Cfg.Save();
            Theme.SetFontScale(v);
            BeginInvoke(new Action(() => { ThemeKit.Set(Program.ActiveTheme); Build(); }));
        };
        Span(c3, fontName);
        Span(c3, L.Row(pick, reset));
        Row(c3, "글꼴 크기", L.Stack(size, Sub("TapDeck 창의 글자 크기 · 서브 모니터는 '서브 모니터' 페이지의 글자 크기로 따로")));
        Span(c3, L.Text("글꼴에 없는 글자(한글 등)는 Windows 가 비슷한 글꼴로 대신 그립니다. 서브 모니터 덱 버튼의 글꼴은 '서브 모니터' 페이지에서 따로 고를 수 있습니다.", true, 760));
    }

    /// <summary>테마 미리보기 카드 (그 테마의 색과 창 모양으로 작은 창을 그림) — ReNow 와 같음</summary>
    sealed class ThemePreview : Control
    {
        readonly Theme _t; readonly bool _sel; readonly Action _click; bool _hover;
        public ThemePreview(Theme th, bool sel, Action click)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            _t = th; _sel = sel; _click = click;
            Size = new Size(T.Dpi(214), T.Dpi(130) + T.Fh(46));
            Margin = new Padding(0, 0, T.Dpi(12), T.Dpi(12));
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); }
        protected override void OnClick(EventArgs e) { if (!_sel) _click(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var cur = T.Cur; var t = _t;
            Theme.HQ(g);
            using (var b = new SolidBrush(T.BackOf(Parent))) g.FillRectangle(b, ClientRectangle);
            var win = new RectangleF(T.Dpi(6), T.Dpi(6), Width - T.Dpi(12), T.Dpi(118));
            float rad = t.Chrome == Chrome.Win10 ? 0 : t.Chrome == Chrome.XP || t.Chrome == Chrome.Win7 ? 5 : 8;
            using (var sh = Theme.RoundRect(new RectangleF(win.X, win.Y + 2, win.Width, win.Height), rad)) using (var b = new SolidBrush(Color.FromArgb(30, 0, 0, 0))) g.FillPath(b, sh);
            using (var path = Theme.RoundRect(win, rad))
            {
                var clip = g.Clip; g.SetClip(path);
                using (var b = new SolidBrush(t.Window)) g.FillRectangle(b, win);
                float th = T.Dpi(18);
                var tb = new RectangleF(win.X, win.Y, win.Width, th);
                if (t.Chrome == Chrome.XP)
                    using (var b = new LinearGradientBrush(tb, Color.FromArgb(0, 88, 238), Color.FromArgb(0, 61, 215), LinearGradientMode.Vertical)) g.FillRectangle(b, tb);
                else using (var b = new LinearGradientBrush(new RectangleF(tb.X, tb.Y - 1, tb.Width, tb.Height + 2), t.TitleBar, t.TitleBar2, LinearGradientMode.Vertical)) g.FillRectangle(b, tb);
                if (t.Chrome == Chrome.Mac)
                {
                    Color[] cs = { Color.FromArgb(255, 95, 87), Color.FromArgb(254, 188, 46), Color.FromArgb(40, 200, 64) };
                    for (int i = 0; i < 3; i++) using (var b = new SolidBrush(cs[i])) g.FillEllipse(b, win.X + T.Dpi(7) + i * T.Dpi(11), win.Y + T.Dpi(5), T.Dpi(8), T.Dpi(8));
                }
                else if (t.Chrome == Chrome.Ubuntu)
                {
                    for (int i = 0; i < 3; i++) using (var b = new SolidBrush(i == 0 ? t.Accent : Color.FromArgb(70, 70, 70))) g.FillEllipse(b, win.Right - T.Dpi(14) - i * T.Dpi(14), win.Y + T.Dpi(4), T.Dpi(10), T.Dpi(10));
                }
                else if (t.Chrome == Chrome.XP)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        var br = new RectangleF(win.Right - T.Dpi(16) - i * T.Dpi(15), win.Y + T.Dpi(3), T.Dpi(13), T.Dpi(13));
                        using (var b = new SolidBrush(i == 0 ? Color.FromArgb(214, 70, 37) : Color.FromArgb(40, 110, 245))) g.FillRectangle(b, br);
                        using (var pen = new Pen(Color.White)) g.DrawRectangle(pen, br.X, br.Y, br.Width, br.Height);
                    }
                }
                else if (t.Chrome == Chrome.Win7)
                {
                    var br = new RectangleF(win.Right - T.Dpi(30), win.Y, T.Dpi(24), T.Dpi(12));
                    using (var p = Theme.RoundRect(br, 2)) Theme.FillGlossy(g, p, br, Color.FromArgb(235, 155, 140), Color.FromArgb(215, 100, 85), Color.FromArgb(192, 55, 40), Color.FromArgb(205, 95, 75));
                }
                else
                {
                    using var pen = new Pen(t.TitleText, 1.2f);
                    float y = win.Y + th / 2, x = win.Right - T.Dpi(12);
                    g.DrawLine(pen, x - 3, y - 3, x + 3, y + 3); g.DrawLine(pen, x - 3, y + 3, x + 3, y - 3);
                    g.DrawRectangle(pen, x - T.Dpi(18), y - 3, 6, 6);
                    g.DrawLine(pen, x - T.Dpi(34), y, x - T.Dpi(28), y);
                }
                var sb = new RectangleF(win.X, win.Y + th, T.Dpi(50), win.Height - th);
                using (var b = new LinearGradientBrush(new RectangleF(sb.X, sb.Y - 1, sb.Width, sb.Height + 2), t.Sidebar, t.Sidebar2, LinearGradientMode.Vertical)) g.FillRectangle(b, sb);
                var selR = new RectangleF(sb.X + 4, sb.Y + 8, sb.Width - 8, T.Dpi(12));
                using (var p = Theme.RoundRect(selR, Math.Min(4, t.Radius))) using (var b = new SolidBrush(t.SidebarSel)) g.FillPath(b, p);
                for (int i = 0; i < 3; i++) using (var b = new SolidBrush(Color.FromArgb(110, t.SidebarText))) g.FillRectangle(b, sb.X + 8, sb.Y + T.Dpi(28) + i * T.Dpi(13), sb.Width - 18, 3);
                var card = new RectangleF(sb.Right + 8, sb.Y + 8, win.Right - sb.Right - 16, win.Bottom - sb.Y - 16);
                using (var p = Theme.RoundRect(card, Math.Min(t.CardRadius, 8))) { using (var b = new SolidBrush(!t.Dark && (t.Chrome == Chrome.Win7 || t.Chrome == Chrome.Win10) ? Color.White : t.Surface)) g.FillPath(b, p); using (var pen = new Pen(t.Border)) g.DrawPath(pen, p); }
                for (int i = 0; i < 2; i++) using (var b = new SolidBrush(Color.FromArgb(120, t.Text))) g.FillRectangle(b, card.X + 8, card.Y + 10 + i * 10, card.Width * (i == 0 ? 0.6f : 0.4f), 3);
                var btn = new RectangleF(card.X + 8, card.Bottom - T.Dpi(22), T.Dpi(54), T.Dpi(15));
                using (var p = Theme.RoundRect(btn, t.Chrome == Chrome.Mac ? 7 : Math.Min(4, t.Radius))) Theme.FillGradient(g, p, btn, t.Chrome == Chrome.Win7 || t.Chrome == Chrome.Mac ? Theme.Lighten(t.Accent, 0.25f) : t.Accent, t.Accent);
                var sw = new RectangleF(btn.Right + 8, btn.Y + 2, T.Dpi(22), T.Dpi(11));
                using (var p = Theme.RoundRect(sw, t.Switches ? sw.Height / 2 : 1)) using (var b = new SolidBrush(t.Switches ? t.Accent : Color.White)) g.FillPath(b, p);
                g.Clip = clip;
                using (var pen = new Pen(_sel ? cur.Accent : _hover ? cur.SubText : Color.FromArgb(60, 0, 0, 0), _sel ? 2.5f : 1)) g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, I18n.T(t.Name + (_sel ? "  ✓" : "")), cur.Bold, new Rectangle(T.Dpi(6), T.Dpi(130), Width, T.Fh(20)), _sel ? cur.Accent : cur.Text, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, I18n.T(t.Description), cur.Small, new Rectangle(T.Dpi(6), T.Dpi(130) + T.Fh(22), Width, T.Fh(18)), cur.SubText, TextFormatFlags.NoPadding);
        }
    }

    // ─────────────────────────────────────────────
    //  기록
    // ─────────────────────────────────────────────
    void BuildLog(FlowLayoutPanel f)
    {
        PageHeader(f, "기록", "연결 · 페어링 · 오류 기록 (최근 것부터 아래로)");
        var c = Card(f, null);
        int h = Math.Max(T.Dpi(260), (_pageHost?.ClientSize.Height ?? T.Dpi(600)) - T.Dpi(160));
        _log = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, Font = new Font("Consolas", Theme.Pt(9f)), Height = h, Dock = DockStyle.Fill, BackColor = TCard.CardFill, ForeColor = T.Cur.Text };
        lock (Log.Recent) _log.Text = string.Join(Environment.NewLine, Log.Recent) + Environment.NewLine;
        Span(c, _log);
        var folder = new TButton("설정 폴더 열기", BtnKind.Normal, ""); folder.Click += (s, e) => Process.Start("explorer.exe", HostConfig.Dir);
        Span(c, folder);
        var lg = _log;
        lg.HandleCreated += (s, e) => { lg.SelectionStart = lg.TextLength; lg.ScrollToCaret(); };
    }

    // ─────────────────────────────────────────────
    //  ReNow 상태
    // ─────────────────────────────────────────────
    protected override void OnShown(EventArgs e)
    {
        NowBoot.Load = () => Program.Cfg.BootAnim; NowBoot.Save = v => { Program.Cfg.BootAnim = v; Program.Cfg.Save(); }; NowBoot.Quiet = () => DevShots.Dir != null;
        base.OnShown(e); ActiveControl = null; if (_pageHost != null) _pageHost.AutoScrollPosition = Point.Empty; NowBoot.Play(this);
        UpdateReNow();
    }

    void UpdateReNow()
    {
        if (_renowState == null || _renowState.IsDisposed) return;
        bool running = ReNowSetup.Running; string exe = running ? null : ReNowSetup.FindExe();
        _renowState.Text = I18n.T(running ? "실행 중" : exe != null ? "설치됨 · 꺼져 있음" : "설치되어 있지 않음 · Rewynd 는 따로 설치하는 앱입니다");
        _renowBtn.Text = I18n.T(exe != null ? "Rewynd 실행" : "Rewynd 웹사이트");
        _renowBtn.Fit();
        _renowBtn.Visible = !running;
    }

    protected override void SetVisibleCore(bool value)
    {
        if (_startHidden && !IsHandleCreated) { CreateHandle(); value = false; }
        base.SetVisibleCore(value);
    }

    DeckEditor _deckEditor; VirtualDisplayForm _vdForm;
    /// <summary>덱 편집 창 닫기 (고치던 것이 있으면 묻는다). 사용자가 그만두면 false</summary>
    bool CloseEditor() { if (_deckEditor is not { IsDisposed: false }) return true; if (_deckEditor.Unsaved) { _deckEditor.WindowState = FormWindowState.Normal; _deckEditor.Activate(); } _deckEditor.Close(); return _deckEditor.IsDisposed; }
    void OpenDeckEditor()
    {
        if (_deckEditor == null || _deckEditor.IsDisposed) { _deckEditor = new DeckEditor { Icon = Icon }; _deckEditor.Show(); }
        else { _deckEditor.WindowState = FormWindowState.Normal; _deckEditor.Activate(); }
    }
    void OpenVirtualDisplay()
    {
        if (_vdForm == null || _vdForm.IsDisposed) { _vdForm = new VirtualDisplayForm { Icon = Icon }; _vdForm.Show(); }
        else _vdForm.Activate();
    }

    void ShowMe() => NoFlicker.ShowSmooth(this, () => { Show(); WindowState = FormWindowState.Normal; Activate(); });   // 트레이에서 열 때 검은 화면 · 반쯤 그린 모습 안 보이게

    void ApplyThemeSync(ThemeSync.State st)
    {
        if (IsDisposed) return;
        string n = Theme.Canon(st.Theme);
        bool change = st.On && Theme.All.Any(x => x.Name == n) && (Program.Cfg.Theme != n || Program.Cfg.ThemeFollowSystem != st.Follow);
        if (change)
        {
            Program.Cfg.Theme = n; Program.Cfg.ThemeFollowSystem = st.Follow; Program.Cfg.Save();
            Log.Write("Rewynd 와 테마 맞추기: " + n);
            ThemeKit.Set(Program.ActiveTheme); Build(); SubMonitorForm.Current?.Invalidate();
        }
        else if (_page == "theme") ShowPage("theme");   // 켜고 끈 것만 바뀜 → 체크 상태 갱신
    }

    protected override bool ShowWithoutActivation => DevShots.Dir != null;
    // 개발용 스크린샷
    internal void Rebuild() => Build();
    /// <summary>다른 배율 모니터로 옮겼을 때: 새 배율로 창 내용을 다시 만든다 (보던 페이지 · 스크롤 유지)</summary>
    protected override bool RebuildsOnDpi => true;
    protected override void OnDpiRebuild(float factor)
    {
        Log.Write($"화면 배율 바뀜: {DeviceDpi * 100 / 96}% → 창 다시 그림");
        Build();
    }
    internal bool ScrollToEnd()
    {
        if (_pageHost == null || !_pageHost.VerticalScroll.Visible) return false;
        _pageHost.AutoScrollPosition = new Point(0, _pageHost.DisplayRectangle.Height);
        return true;
    }
    internal void ScrollToTop() { if (_pageHost != null) _pageHost.AutoScrollPosition = Point.Empty; }
    /// <summary>개발용 스크린샷: 한 화면씩 아래로 (더 못 내려가면 false)</summary>
    internal bool ScrollDown()
    {
        if (_pageHost == null || !_pageHost.VerticalScroll.Visible) return false;
        int cur = -_pageHost.AutoScrollPosition.Y;
        int max = _pageHost.DisplayRectangle.Height - _pageHost.ClientSize.Height;
        if (cur >= max - 2) return false;
        _pageHost.AutoScrollPosition = new Point(0, Math.Min(max, cur + (int)(_pageHost.ClientSize.Height * 0.85)));
        return true;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_exiting && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true; Hide();
            _tray.ShowBalloonTip(2000, Program.AppName, I18n.T("트레이에서 계속 실행 중입니다."), ToolTipIcon.Info);
            return;
        }
        // 덱 편집 창에 저장하지 않은 것이 있으면 먼저 묻는다 (Windows 가 끝나는 중이면 묻지 않고 저장). 업데이트 · 다시 시작도 이 길로 온다
        if (_deckEditor is { IsDisposed: false })
        {
            if (e.CloseReason == CloseReason.UserClosing) { if (!CloseEditor()) { e.Cancel = true; _exiting = false; return; } }
            else _deckEditor.SaveQuietly();
        }
        // 끌 때 가상 모니터도 끈다 (켜져 있으면 먼저 알려 준다)
        if (_exiting && e.CloseReason == CloseReason.UserClosing && Program.Cfg.VdOffOnExit)
        {
            int n = VirtualDisplay.AttachedCount();
            if (n > 0)
            {
                var r = I18n.Box(this,
                    $"가상 모니터 {n}개가 켜져 있습니다.\n{Program.AppName} 을 끄면 가상 모니터도 함께 꺼지고, 그 화면에 있던 창은 다른 모니터로 옮겨집니다.\n\n" +
                    "예: 가상 모니터를 끄고 종료\n아니요: 가상 모니터는 그대로 두고 종료\n취소: 종료하지 않음",
                    Program.AppName + " 종료", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1);
                if (r == DialogResult.Cancel) { e.Cancel = true; _exiting = false; return; }
                if (r == DialogResult.Yes) VirtualDisplay.KillAll("TapDeck 종료");
            }
        }
        Log.Line -= OnLog;
        _tray.Visible = false;
        try { SubMonitorForm.CloseIt(); } catch { }
        try { _wizard?.Close(); } catch { }
        if (_restart) { _restart = false; try { Program.StartAgain(); Log.Write("다시 시작"); } catch (Exception ex) { Log.Write("다시 시작 실패: " + ex.Message); } }
        base.OnFormClosing(e);
    }

    void OnLog(string line)
    {
        if (IsDisposed || !IsHandleCreated) return;
        BeginInvoke(new Action(() =>
        {
            if (_log == null || _log.IsDisposed) return;
            if (_log.TextLength > 60000) _log.Text = _log.Text[^30000..];
            _log.AppendText(line + Environment.NewLine);
        }));
    }

    void UpdatePin()
    {
        var a = Program.Auth;
        var left = a.PinExpires - DateTime.Now;
        if (left < TimeSpan.Zero) { a.NewPin(); return; }
        string pin = a.Pin[..3] + " " + a.Pin[3..];
        if (_pin != null && !_pin.IsDisposed)
        {
            _pin.Text = pin;
            _pinSub.Text = I18n.T($"{(int)left.TotalMinutes}:{left.Seconds:00} 뒤 바뀜 · 한 번 쓰면 새 PIN 으로 바뀝니다");
        }
        if (_nav != null && !_nav.IsDisposed)
        {
            int viewers = ScreenStream.ActiveViewers, input = Program.InputClients;
            string foot = "PIN " + pin + "\n" + (viewers + input > 0 ? $"● {I18n.T("태블릿 사용 중")}" : $"○ {I18n.T("대기 중")}");
            if (_nav.Footer != foot) { _nav.Footer = foot; _nav.FooterColor = viewers + input > 0 ? T.Cur.Good : Color.Empty; _nav.Invalidate(); }
        }
    }

    void UpdateStatus()
    {
        if (_addr != null && !_addr.IsDisposed)
        {
            var addrs = NetAddrs.All();
            string list = addrs.Count == 0 ? I18n.T("네트워크 없음") : string.Join("  ·  ", addrs.Select(x => $"{x.ip} ({(x.kind == "vpn" ? "VPN" : "LAN")} · {x.name})"));
            string txt = $"{Program.Cfg.HostName}  ·  {I18n.T("포트")} {Program.Cfg.Port}\n{list}";
            if (_addr.Text != txt) _addr.Text = txt;
        }
        if (_footerText != null && !_footerText.IsDisposed)
            _footerText.Text = I18n.T($"화면 보는 기기 {ScreenStream.ActiveViewers} · 입력 연결 {Program.InputClients} · 소리 듣는 기기 {Audio.Listeners} · 인코더 {Program.Screen.Encoder} · Rewynd {(Program.Replay.Available ? "연결됨" : "꺼짐")} · OBS {(Obs.Connected ? "연결됨" : "-")}");
        _tray.Text = $"{Program.AppName} · PIN {Program.Auth.Pin}";
    }

    void FillDevices()
    {
        if (_devices == null || _devices.IsDisposed) return;
        _devices.BeginUpdate();
        _devices.Items.Clear();
        lock (Program.Cfg.Devices)
            foreach (var d in Program.Cfg.Devices.OrderByDescending(d => d.LastSeen))
                _devices.Items.Add(new ListViewItem(new[] { d.Name, d.LastSeen.ToString("MM-dd HH:mm") }) { Tag = d.Id });
        if (_devices.Items.Count == 0) _devices.Items.Add(new ListViewItem(new[] { "(아직 없음)", "" }) { ForeColor = T.Cur.SubText });
        _devices.EndUpdate();
    }

    /// <summary>사용자가 누르면 관리자 권한(UAC)으로 방화벽 규칙을 추가한다</summary>
    void AllowFirewall()
    {
        var exe = Environment.ProcessPath;
        string args = $"/c netsh advfirewall firewall add rule name=\"{Program.AppName} Host\" dir=in action=allow program=\"{exe}\" enable=yes profile=private " +
                      $"& netsh advfirewall firewall add rule name=\"{Program.AppName} Host (검색)\" dir=in action=allow protocol=UDP localport={Program.Cfg.DiscoveryPort} profile=private";
        try { Process.Start(new ProcessStartInfo("cmd.exe", args) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }); }
        catch (Exception ex) { I18n.Box(this, "방화벽 규칙을 추가하지 못했습니다: " + ex.Message, Program.AppName); }
    }

    public static Icon MakeIcon()
    {
        var ico = Path.Combine(AppContext.BaseDirectory, "app.ico");
        if (File.Exists(ico)) try { return new Icon(ico); } catch { }
        try { var exe = Icon.ExtractAssociatedIcon(Environment.ProcessPath); if (exe != null) return exe; } catch { }
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var b = new SolidBrush(Color.FromArgb(124, 92, 255));
            g.FillRectangle(b, 3, 6, 26, 17);
            using var w = new SolidBrush(Color.White);
            g.FillRectangle(w, 6, 9, 20, 11);
            g.FillRectangle(b, 12, 24, 8, 3);
            g.FillRectangle(b, 8, 27, 16, 2);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }
}
