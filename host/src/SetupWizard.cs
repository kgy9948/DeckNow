using System.Diagnostics;
using PcLink.UI;

namespace PcLink;

/// <summary>
/// 처음 실행할 때 태블릿과 연결하기까지 필요한 것을 단계별로 정한다.
///   환영 · 언어 · 테마 → 방화벽 → ReNow → Windows 시작 시 → 태블릿 연결(PIN) → 준비 완료
/// 방화벽 · 시작 방식 · ReNow 설치는 그 단계에서 바로 적용된다 (UAC 창이 뜰 수 있음).
/// X 로 닫으면 '나중에': 다음에 창을 열 때 다시 뜬다. 창 위쪽 '처음이신가요?' · 트레이 메뉴로 언제든 다시 열 수 있다.
/// </summary>
public sealed class SetupWizard : ThemedForm
{
    public static readonly string[] Steps = { "환영합니다", "방화벽 허용", "ReNow (리플레이 녹화)", "Windows 시작 시", "DeckNow 마이크 (사운드보드)", "폰/태블릿 연결", "준비 완료" };

    readonly Action _lookChanged;
    int _step;
    bool _finished, _restarting, _busy;
    readonly FlowLayoutPanel _body;
    readonly Label _stepNo, _title;
    readonly TProgress _bar;
    readonly TButton _back, _next, _skip;
    readonly System.Windows.Forms.Timer _tick = new() { Interval = 1000 };
    int _devicesAtStart;
    Action _onTick;
    /// <summary>개발용 스크린샷: 화면 밖 · 포커스 안 뺏음</summary>
    public bool NoActivate;
    protected override bool ShowWithoutActivation => NoActivate;

    /// <param name="lookChanged">언어 · 테마를 바꾸면 호스트 창도 다시 그리게 부른다</param>
    public SetupWizard(Action lookChanged, int step = 0, int devicesAtStart = -1)
    {
        _lookChanged = lookChanged;
        _step = Math.Clamp(step, 0, Steps.Length - 1);
        lock (Program.Cfg.Devices) _devicesAtStart = devicesAtStart >= 0 ? devicesAtStart : Program.Cfg.Devices.Count;
        var t = T.Cur;
        Text = Program.AppName + " 초기 설정";
        ShowMinMax = false;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        var wa = Screen.PrimaryScreen!.WorkingArea;
        ClientSize = new Size(Math.Min(T.Dpi(720), wa.Width - 40), Math.Min(T.Dpi(640), wa.Height - 40));
        Icon = HostWindow.MakeIcon();

        var head = new Panel { Dock = DockStyle.Top, Height = T.Dpi(96), BackColor = t.Window };
        _stepNo = new Label { AutoSize = true, Font = t.Small, ForeColor = t.SubText, BackColor = Color.Transparent, Location = new Point(T.Dpi(28), T.Dpi(12)) };
        _title = new Label { AutoSize = true, Font = t.Header, ForeColor = t.Text, BackColor = Color.Transparent, Location = new Point(T.Dpi(28), T.Dpi(32)) };
        _bar = new TProgress(100) { Location = new Point(T.Dpi(28), T.Dpi(78)) };
        head.Controls.AddRange(new Control[] { _stepNo, _title, _bar });
        head.Resize += (o, e) => _bar.Width = head.Width - T.Dpi(56);

        var foot = new Panel { Dock = DockStyle.Bottom, Height = T.Dpi(64), BackColor = t.Chrome == Chrome.XP ? t.Surface : Theme.Mix(t.Window, t.Surface, 0.5f) };
        _skip = new TButton("나중에 하기", BtnKind.Ghost);
        _back = new TButton("이전", BtnKind.Normal);
        _next = new TButton("다음", BtnKind.Primary);
        foot.Controls.AddRange(new Control[] { _skip, _back, _next });
        foot.Resize += (o, e) => LayoutFoot(foot);
        _skip.Click += (o, e) => Skip();
        _back.Click += (o, e) => Go(_step - 1);
        _next.Click += (o, e) => { if (_step == Steps.Length - 1) Finish(); else Go(_step + 1); };

        _body = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
            Padding = new Padding(T.Dpi(28), T.Dpi(10), T.Dpi(28), T.Dpi(10)), BackColor = t.Window
        };
        Controls.Add(_body);
        Controls.Add(foot);
        Controls.Add(head);
        Shown += (o, e) => { Build(); LayoutFoot(foot); };
        _tick.Tick += (o, e) => { if (!IsDisposed) _onTick?.Invoke(); };
        _tick.Start();
        Program.Auth.Changed += OnAuthChanged;
        FormClosed += (o, e) => { _tick.Stop(); _tick.Dispose(); Program.Auth.Changed -= OnAuthChanged; };
        FormClosing += (o, e) =>
        {
            if (_finished || _restarting || NoActivate) return;
            if (_busy) { e.Cancel = true; return; }
            if (e.CloseReason == CloseReason.UserClosing && Program.Cfg.SetupPending)
                Program.Notifier?.Invoke(Program.AppName, "초기 설정은 창 위쪽 '처음이신가요?' 에서 이어서 할 수 있습니다.", null);
        };
    }

    void OnAuthChanged() { try { BeginInvoke(new Action(() => { if (_step == 5 || _step == 6) Build(); })); } catch { } }

    int BodyW => _body.ClientSize.Width - _body.Padding.Horizontal - T.Dpi(6);

    void LayoutFoot(Panel foot)
    {
        int pad = T.Dpi(28), y = (foot.Height - _next.Height) / 2;
        _next.Location = new Point(foot.Width - pad - _next.Width, y);
        _back.Location = new Point(_next.Left - T.Dpi(8) - _back.Width, y);
        _skip.Location = new Point(pad, (foot.Height - _skip.Height) / 2);
    }

    void Go(int step)
    {
        if (step < 0 || step >= Steps.Length) return;
        _step = step;
        Build();
    }

    void Restart()
    {
        _restarting = true;
        var w = new SetupWizard(_lookChanged, _step, _devicesAtStart) { StartPosition = FormStartPosition.Manual };
        w.Location = new Point(Left + (Width - w.Width) / 2, Top + (Height - w.Height) / 2);
        Opened?.Invoke(w);
        w.Show();
        Close();
    }

    /// <summary>언어를 바꿔 새 창이 열릴 때 (호스트 창이 새 창을 추적하도록)</summary>
    public static Action<SetupWizard> Opened;

    void Build()
    {
        _onTick = null;
        _body.SuspendLayout();
        foreach (Control c in _body.Controls.Cast<Control>().ToArray()) c.Dispose();
        _body.Controls.Clear();
        _stepNo.Text = I18n.T($"{_step + 1} / {Steps.Length} 단계");
        _title.Text = Steps[_step];
        _bar.Value = (_step + 1) / (double)Steps.Length;
        _back.Visible = _step > 0;
        _next.Text = _step == Steps.Length - 1 ? "완료" : "다음";
        _next.Fit();
        _skip.Visible = _step < Steps.Length - 1;
        switch (_step)
        {
            case 0: BuildWelcome(); break;
            case 1: BuildFirewall(); break;
            case 2: BuildReNow(); break;
            case 3: BuildStartup(); break;
            case 4: BuildVoice(); break;
            case 5: BuildPair(); break;
            default: BuildDone(); break;
        }
        ThemeKit.Apply(_body);
        _body.ResumeLayout(true);
        if (_next.Parent is Panel p) LayoutFoot(p);
        _onTick?.Invoke();
    }

    // ── 도우미 ──
    Label Para(string s, bool sub = false)
    {
        var l = L.Text(s, sub, 1000);
        l.MaximumSize = new Size(BodyW, 0);
        l.Margin = new Padding(0, T.Dpi(2), 0, T.Dpi(8));
        if (sub) l.Tag = "sub";
        _body.Controls.Add(l);
        return l;
    }

    TCard Card(string title, string sub = null)
    {
        var c = new TCard(title, sub);
        c.SetWidth(BodyW);
        _body.Controls.Add(c);
        return c;
    }

    static void Row(TCard c, string label, Control ctl)
    {
        int r = c.Body.RowCount++;
        var l = L.Text(label);
        l.Margin = new Padding(0, T.Dpi(8), T.Dpi(8), T.Dpi(6));
        c.Body.Controls.Add(l, 0, r);
        c.Body.Controls.Add(ctl, 1, r);
    }

    static void Span(TCard c, Control ctl)
    {
        int r = c.Body.RowCount++;
        c.Body.Controls.Add(ctl, 0, r);
        c.Body.SetColumnSpan(ctl, 2);
    }

    static Label Sub(string s) { var l = L.Text(s, sub: true); l.Tag = "sub"; return l; }

    // ═════════════════════════════════════════════════════════
    //  1. 환영 · 언어 · 테마
    // ═════════════════════════════════════════════════════════
    void BuildWelcome()
    {
        Para($"{Program.AppName} 는 태블릿 · 폰을 PC 의 스트림덱 · 미니 모니터 · 리모컨 · 믹서로 쓰게 해 줍니다. 이 PC 쪽에서 필요한 준비를 몇 단계로 끝내겠습니다.");
        var c = Card("언어 · 테마");
        string[] langs = { "auto", "ko", "en" };
        var lang = new TCombo(240, "자동 (Windows 언어)", "한국어", "English") { SelectedIndex = Math.Max(0, Array.IndexOf(langs, Program.Cfg.Language ?? "auto")) };
        lang.SelectedIndexChanged += (o, e) =>
        {
            string v = langs[Math.Max(0, lang.SelectedIndex)];
            if (v == (Program.Cfg.Language ?? "auto")) return;
            Program.Cfg.Language = v; Program.Cfg.Save(); I18n.Init(v);
            _lookChanged?.Invoke();
            BeginInvoke(new Action(Restart));
        };
        Row(c, "언어 · Language", lang);
        var theme = new TCombo(300, Theme.All.Select(x => (object)$"{x.Name}  ·  {x.Description}").ToArray())
            { SelectedIndex = Math.Max(0, Array.FindIndex(Theme.All, x => x.Name == Program.Cfg.Theme)) };
        theme.SelectedIndexChanged += (o, e) =>
        {
            var name = Theme.All[Math.Max(0, theme.SelectedIndex)].Name;
            if (name == Program.Cfg.Theme) return;
            Program.Cfg.Theme = name; Program.Cfg.Save(); ThemeSync.Push(Program.Cfg.Theme, Program.Cfg.ThemeFollowSystem);
            BeginInvoke(new Action(() => { ThemeKit.Set(Program.ActiveTheme); _lookChanged?.Invoke(); Restart(); }));
        };
        Row(c, "PC 창 테마", L.Stack(theme, Sub("폰/태블릿 앱의 테마는 앱에서 따로 고릅니다.")));
        var how = Card("준비할 것");
        Span(how, L.Text("① 태블릿 · 폰에 DeckNow 앱 설치 (이 폴더의 Android\\DeckNow-*.apk)\n② PC 와 태블릿을 같은 Wi-Fi(공유기)에 연결\n③ 이 창이 알려 주는 PIN 을 앱에 입력하면 끝", false, 600));
    }

    // ═════════════════════════════════════════════════════════
    //  2. 방화벽
    // ═════════════════════════════════════════════════════════
    void BuildFirewall()
    {
        Para("폰/태블릿이 이 PC 를 찾고(검색) 연결하려면 Windows 방화벽이 DeckNow 를 막지 않아야 합니다. 개인 네트워크(집 · 사무실 Wi-Fi)에서만 허용합니다.", true);
        var c = Card("Windows 방화벽");
        var state = L.Text(I18n.T("확인 중…"));
        var net = Sub("");
        var allow = new TButton("방화벽에서 허용 (관리자 확인)", BtnKind.Primary);
        void Refresh()
        {
            Task.Run(CheckFirewall).ContinueWith(t => { try { BeginInvoke(new Action(() =>
            {
                if (state.IsDisposed) return;
                var (st, cat) = t.Result;
                state.Text = I18n.T(st == "off" ? "이 네트워크에서 방화벽이 꺼져 있어 따로 허용할 필요가 없습니다 ✓" : st == "rule" ? "허용됨 ✓" : st == "none" ? "아직 허용되지 않음" : "확인하지 못했습니다");
                state.ForeColor = st == "none" ? T.Cur.Warn : st == "?" ? T.Cur.SubText : T.Cur.Good;
                allow.Text = I18n.T(st == "none" ? "방화벽에서 허용 (관리자 확인)" : "규칙 추가 (방화벽을 켤 때 대비)");
                allow.Kind = st == "none" ? BtnKind.Primary : BtnKind.Normal; allow.Fit(); allow.Invalidate();
                net.Text = cat.Length == 0 ? "" : I18n.T("지금 네트워크: ") + I18n.T(cat == "Public" ? "공용" : cat == "Private" ? "개인" : cat)
                    + (cat == "Public" ? I18n.T(" — 공용 네트워크에서는 허용 규칙이 적용되지 않습니다. Windows 설정 › 네트워크 › Wi-Fi 속성에서 '개인'으로 바꾸세요.") : "");
                net.ForeColor = cat == "Public" ? T.Cur.Warn : T.Cur.SubText;
            })); } catch { } });
        }
        allow.Click += (o, e) =>
        {
            AllowFirewall(this);
            int n = 0;
            _onTick = () => { if (++n % 3 == 0 && n < 45) Refresh(); };
        };
        Row(c, "상태", L.Stack(state, net));
        Row(c, "", allow);
        Span(c, Sub($"규칙: '{Program.AppName} Host' (프로그램 · 개인 네트워크) · '{Program.AppName} Host (검색)' (UDP {Program.Cfg.DiscoveryPort}). 처음 실행 때 Windows 가 묻는 창에서 '허용'을 눌렀다면 이미 됐을 수 있습니다."));
        Refresh();
    }

    /// <summary>지금 인터넷에 연결된 네트워크 기준: off(방화벽 꺼짐) · rule(이 exe 허용 규칙 있음) · none · ? 와 네트워크 종류</summary>
    public static (string state, string category) CheckFirewall()
    {
        try
        {
            string exe = (Environment.ProcessPath ?? "").Replace("'", "''");
            string ps = "$c=(Get-NetConnectionProfile | Where-Object IPv4Connectivity -eq 'Internet' | Select-Object -First 1).NetworkCategory; if(-not $c){$c='Private'}; $n=[string]$c; if($n -eq 'DomainAuthenticated'){$n='Domain'}; " +
                        "$s = if(-not (Get-NetFirewallProfile -Name $n).Enabled){'off'} elseif(Get-NetFirewallApplicationFilter -Program '" + exe + "' -ErrorAction SilentlyContinue | Get-NetFirewallRule | Where-Object { $_.Enabled -eq 'True' -and $_.Direction -eq 'Inbound' -and $_.Action -eq 'Allow' }){'rule'} else {'none'}; $s + '|' + $n";
            var p = Process.Start(new ProcessStartInfo("powershell", "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(ps)))
                { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true });
            if (p == null) return ("?", "");
            string o = p.StandardOutput.ReadToEnd().Trim(); p.WaitForExit(15000);
            var parts = o.Split('|');
            return parts.Length == 2 ? (parts[0], parts[1]) : ("?", "");
        }
        catch { return ("?", ""); }
    }

    /// <summary>관리자 권한(UAC)으로 방화벽 규칙 추가 (호스트 창과 같은 규칙)</summary>
    public static void AllowFirewall(IWin32Window owner)
    {
        var exe = Environment.ProcessPath;
        string args = $"/c netsh advfirewall firewall add rule name=\"{Program.AppName} Host\" dir=in action=allow program=\"{exe}\" enable=yes profile=private " +
                      $"& netsh advfirewall firewall add rule name=\"{Program.AppName} Host (검색)\" dir=in action=allow protocol=UDP localport={Program.Cfg.DiscoveryPort} profile=private";
        try { Process.Start(new ProcessStartInfo("cmd.exe", args) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }); }
        catch (Exception ex) { I18n.Box(owner, "방화벽 규칙을 추가하지 못했습니다: " + ex.Message, Program.AppName); }
    }

    // ═════════════════════════════════════════════════════════
    //  3. ReNow
    // ═════════════════════════════════════════════════════════
    void BuildReNow()
    {
        Para("ReNow 는 게임 장면을 단축키로 저장하는 리플레이 녹화기입니다. 폰/태블릿의 '클립' 탭과 덱의 리플레이 버튼이 ReNow 를 씁니다. 필요 없으면 건너뛰어도 됩니다.", true);
        var c = Card("ReNow");
        var state = L.Text("");
        var btn = new TButton("ReNow 설치", BtnKind.Primary);
        void Refresh()
        {
            bool running = ReNowSetup.Running; string exe = running ? null : ReNowSetup.FindExe();
            state.Text = I18n.T(running ? "실행 중 ✓" : exe != null ? "설치됨 · 꺼져 있음" : ReNowSetup.BundledDir != null ? "설치되어 있지 않음" : "설치되어 있지 않음 · 설치 파일(ReNow 폴더)도 없음");
            state.ForeColor = running ? T.Cur.Good : exe != null ? T.Cur.Text : T.Cur.Warn;
            btn.Text = I18n.T(exe != null ? "ReNow 실행" : "ReNow 설치하고 실행");
            btn.Visible = !running && (exe != null || ReNowSetup.BundledDir != null);
            btn.Fit();
        }
        btn.Click += (o, e) =>
        {
            try
            {
                if (ReNowSetup.FindExe() != null) ReNowSetup.Launch();
                else ReNowSetup.Install();
            }
            catch (Exception ex) { I18n.Box(this, "ReNow 설치 실패: " + ex.Message, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error); }
            Refresh();
        };
        Row(c, "상태", state);
        Row(c, "", btn);
        Span(c, Sub("설치 위치: " + ReNowSetup.InstallDir + " · ReNow 를 처음 켜면 ReNow 의 초기 설정(저장 폴더 · FFmpeg · 단축키)이 따로 뜹니다."));
        int n = 0;
        _onTick = () => { if (++n % 3 == 0) Refresh(); };
        Refresh();
    }

    // ═════════════════════════════════════════════════════════
    //  4. Windows 시작 시
    // ═════════════════════════════════════════════════════════
    void BuildStartup()
    {
        Para("PC 를 켤 때 DeckNow 를 자동으로 실행하면, 폰/태블릿에서 바로 연결할 수 있습니다. 창을 띄울지 트레이로 최소화할지도 고를 수 있습니다.", true);
        var c = Card("Windows 시작 시");
        var startup = new TCombo(400, StartupManager.Modes.Select(m => (object)StartupManager.Label(m)).ToArray())
            { SelectedIndex = Math.Max(0, Array.IndexOf(StartupManager.Modes, Program.Cfg.StartupMode)) };
        var note = Sub("관리자 권한이면 관리자로 실행된 게임 · 프로그램도 조작할 수 있습니다. 'UAC 창 없음'은 작업 스케줄러에 등록합니다 (한 번만 확인).");
        note.MaximumSize = new Size(BodyW - T.Dpi(200), 0);
        startup.SelectedIndexChanged += (o, e) =>
        {
            string mode = StartupManager.Modes[Math.Max(0, startup.SelectedIndex)];
            if (mode == Program.Cfg.StartupMode) return;
            startup.Enabled = false; _busy = true; note.Text = I18n.T("바꾸는 중…");
            Task.Run(() => StartupManager.Apply(Program.StartupName, Environment.ProcessPath!, mode, Program.StartupArgs)).ContinueWith(t => BeginInvoke(new Action(() =>
            {
                _busy = false;
                if (IsDisposed || startup.IsDisposed) return;
                if (t.Result == null) { Program.Cfg.StartupMode = mode; Program.Cfg.Save(); note.Text = I18n.T("설정됨: ") + I18n.T(StartupManager.Label(mode)); _lookChanged?.Invoke(); }
                else { note.Text = t.Result; startup.SelectedIndex = Math.Max(0, Array.IndexOf(StartupManager.Modes, Program.Cfg.StartupMode)); }
                startup.Enabled = true;
            })));
        };
        Row(c, "시작 방식", L.Stack(startup, note));
        var view = new TCombo(400, StartupManager.Views.Select(m => (object)StartupManager.ViewLabel(m)).ToArray())
            { SelectedIndex = Math.Max(0, Array.IndexOf(StartupManager.Views, Program.Cfg.StartupView)) };
        view.SelectedIndexChanged += (o, e) => { Program.Cfg.StartupView = StartupManager.Views[Math.Max(0, view.SelectedIndex)]; Program.Cfg.Save(); };
        Row(c, "시작할 때", view);
    }

    // ═════════════════════════════════════════════════════════
    //  5. 태블릿 연결 (PIN)
    // ═════════════════════════════════════════════════════════
    void BuildPair()
    {
        var t = T.Cur;
        int now; lock (Program.Cfg.Devices) now = Program.Cfg.Devices.Count;
        var newest = NewestDevice();
        bool paired = now > _devicesAtStart && newest != null;
        if (paired)
        {
            var ok = Card("연결됐습니다 ✓");
            Span(ok, L.Color_(I18n.T("페어링한 기기: ") + newest!.Name, t.Good, true));
            Span(ok, Sub("다른 태블릿 · 폰도 같은 방법으로 더 연결할 수 있습니다. [다음]을 누르세요."));
        }
        var c = Card("앱에서 이 PC 고르기");
        Span(c, L.Text("① 태블릿 · 폰에서 DeckNow 앱을 엽니다 (처음이면 앱의 초기 설정이 이어집니다).\n② 'PC 찾기' 목록에서 아래 이름을 누릅니다.\n③ 아래 PIN 6자리를 입력합니다.", false, 600));
        var ips = Net.LanIPs();
        Row(c, "PC 이름", L.Text($"{Program.Cfg.HostName}"));
        Row(c, "주소", L.Text($"{(ips.Count > 0 ? string.Join(", ", ips) : I18n.T("네트워크 없음"))}  ·  {I18n.T("포트")} {Program.Cfg.Port}"));
        var pin = new Label { AutoSize = true, Font = new Font(t.Font.FontFamily, Theme.Pt(34f), FontStyle.Bold), ForeColor = t.Accent, BackColor = Color.Transparent, Margin = new Padding(0, T.Dpi(2), 0, 0) };
        var left = Sub("");
        var newPin = new TButton("새 PIN");
        newPin.Click += (o, e) => Program.Auth.NewPin();
        Row(c, "PIN", L.Stack(L.Row(pin, newPin), left));
        _onTick = () =>
        {
            if (pin.IsDisposed) return;
            var a = Program.Auth;
            pin.Text = a.Pin.Length >= 6 ? a.Pin[..3] + " " + a.Pin[3..] : a.Pin;
            var l = a.PinExpires - DateTime.Now;
            if (l < TimeSpan.Zero) { a.NewPin(); return; }
            left.Text = I18n.T($"{(int)l.TotalMinutes}:{l.Seconds:00} 뒤 바뀜 · 한 번 쓰면 새 PIN 으로 바뀝니다");
        };
        var apkDir = Path.Combine(AppContext.BaseDirectory, "Android");
        var help = Card("앱이 PC 를 못 찾으면");
        Span(help, Sub("· 같은 Wi-Fi 인지 확인 (게스트 Wi-Fi · 모바일 데이터는 안 됨)\n· 이전 단계의 방화벽 허용\n· 앱의 '주소로 연결'에 위 주소와 포트를 직접 입력"));
        if (Directory.Exists(apkDir))
        {
            var open = new TButton("앱 설치 파일(APK) 폴더 열기");
            open.Click += (o, e) => { try { Process.Start("explorer.exe", "\"" + apkDir + "\""); } catch { } };
            Span(help, open);
        }
        if (!paired) _next.Text = I18n.T("연결 없이 다음");
        else _next.Text = I18n.T("다음");
        _next.Fit();
    }

    static PairedDevice NewestDevice()
    {
        lock (Program.Cfg.Devices) return Program.Cfg.Devices.OrderByDescending(d => d.LastSeen).FirstOrDefault();
    }

    // ═════════════════════════════════════════════════════════
    //  6. 준비 완료
    // ═════════════════════════════════════════════════════════
    void BuildDone()
    {
        Para("준비가 끝났습니다. [완료]를 누르면 DeckNow 창이 열립니다. 창을 닫아도 트레이에서 계속 동작합니다.");
        var c = Card("설정 요약");
        var (fws, _) = CheckFirewall();
        bool fw = fws != "none";
        bool rn = ReNowSetup.Running || ReNowSetup.FindExe() != null;
        int n; lock (Program.Cfg.Devices) n = Program.Cfg.Devices.Count;
        void Item(string k, string v, int step, bool bad = false)
        {
            var lv = bad ? L.Color_(v, T.Cur.Warn) : L.Text(v);
            var edit = new TButton("바꾸기", BtnKind.Ghost);
            edit.Click += (o, e) => Go(step);
            Row(c, k, L.Row(lv, edit));
        }
        Item("언어 · 테마", (Program.Cfg.Language == "en" ? "English" : Program.Cfg.Language == "ko" ? "한국어" : I18n.T("자동")) + " · " + Program.Cfg.Theme, 0);
        Item("방화벽", fw ? I18n.T("허용됨") : I18n.T("허용 안 됨 — 폰/태블릿이 못 찾을 수 있음"), 1, !fw);
        Item("ReNow", rn ? I18n.T("설치됨") : I18n.T("없음 (클립 기능 꺼짐)"), 2);
        Item("Windows 시작 시", I18n.T(StartupManager.Label(Program.Cfg.StartupMode)) + (Program.Cfg.StartupMode == "off" ? "" : " · " + I18n.T(StartupManager.ViewLabel(Program.Cfg.StartupView))), 3);
        bool cab = VoiceMix.CableInstalled;
        Item("DeckNow 마이크", cab ? I18n.T(Program.Cfg.Voice?.Mode == "mic" ? "켜짐 · Discord 에서 'DeckNow' 를 마이크로" : "설치됨 · 꺼짐") : I18n.T("설치 안 함 (사운드보드는 스피커로만)"), 4);
        Item("연결된 기기", n > 0 ? I18n.T($"{n}대") : I18n.T("아직 없음"), 5, n == 0);
        Span(c, Sub("이 과정은 창 위쪽 '처음이신가요?' 또는 트레이 아이콘 › 초기 설정… 으로 다시 열 수 있습니다."));
    }

    // ═════════════════════════════════════════════════════════
    //  5. DeckNow 마이크 (가상 케이블 · 사운드보드를 Discord 마이크로)
    // ═════════════════════════════════════════════════════════
    void BuildVoice()
    {
        Para("사운드보드를 Discord · 게임 음성 채팅에서 마이크처럼 쓰려면 가상 오디오 케이블이 필요합니다. 버튼 하나로 VB-CABLE(VB-Audio 의 무료 기부형 드라이버)을 받아 설치하고, 이름을 'DeckNow' 로 바꿔 내 마이크와 사운드보드를 함께 보냅니다. 필요 없으면 건너뛰세요.", true);
        var c = Card("가상 케이블 'DeckNow'");
        var state = L.Text("");
        var btn = new TButton("설치하기 (VB-CABLE)", BtnKind.Primary);
        void Refresh()
        {
            if (state.IsDisposed) return;
            bool inst = VoiceMix.CableInstalled;
            state.Text = I18n.T(VoiceMix.Busy ? "설치 중… VB-Audio 창에서 'Install Driver' 를 누르세요" : inst ? "설치됨 ✓" : "설치되어 있지 않음");
            state.ForeColor = VoiceMix.Busy ? T.Cur.Accent : inst ? T.Cur.Good : T.Cur.Text;
            btn.Visible = !inst; btn.Enabled = !VoiceMix.Busy;
        }
        btn.Click += async (o, e) =>
        {
            if (I18n.Box(this, "vb-audio.com 의 공식 VB-CABLE 파일을 받아 확인한 뒤 VB-Audio 설치 창을 엽니다.\n관리자 확인 후 그 창에서 'Install Driver' 를 누르세요. 끝나면 DeckNow 가 이름을 바꾸고 연결합니다.\n\nVB-CABLE 은 VB-Audio 의 기부형 제품입니다 (www.vb-cable.com).",
                    Program.AppName, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
            btn.Enabled = false; Refresh();
            try { await VoiceMix.Install(); }
            catch (Exception ex) { I18n.Box(this, "가상 케이블 설치: " + ex.Message, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            if (!IsDisposed) Build();
        };
        Row(c, "상태", state);
        Row(c, "", btn);
        if (VoiceMix.CableInstalled)
        {
            var st = System.Text.Json.JsonSerializer.SerializeToNode(VoiceMix.Status());
            var mics = st["mics"].AsArray().Select(x => (id: (string)x["id"], name: (string)x["name"])).ToList();
            string cur = st["inputs"].AsArray().Select(x => (string)x["id"]).FirstOrDefault();
            var combo = new TCombo(T.Dpi(300), new object[] { "마이크 없음 (사운드보드만)" }.Concat(mics.Select(m => (object)m.name)).ToArray()) { SelectedIndex = Math.Max(0, mics.FindIndex(m => m.id == cur) + 1) };
            combo.SelectedIndexChanged += (o, e) =>
            {
                var list = new System.Text.Json.Nodes.JsonArray();
                if (combo.SelectedIndex > 0) list.Add(new System.Text.Json.Nodes.JsonObject { ["id"] = mics[combo.SelectedIndex - 1].id, ["gain"] = 100 });
                VoiceMix.Apply(new System.Text.Json.Nodes.JsonObject { ["inputs"] = list, ["mode"] = "mic" });
            };
            Row(c, "내 마이크", combo);
            var defRec = new TCheck("Windows 기본 녹음 장치를 DeckNow 로") { Checked = Program.Cfg.Voice?.DefaultRecording == true };
            defRec.CheckedChanged += (o, e) => VoiceMix.Apply(new System.Text.Json.Nodes.JsonObject { ["defaultRecording"] = defRec.Checked, ["mode"] = "mic" });
            Row(c, "", defRec);
        }
        Span(c, Sub("설치 후 Discord › 설정 › 음성 및 비디오 › 입력 장치에서 'DeckNow' 를 고르세요. 마이크 여러 개 · 같이 듣기 · 음성 변조 · 폰/태블릿을 PC 스피커로는 DeckNow 창 › 마이크 · 사운드보드에서 바꿉니다."));
        int n = 0;
        _onTick = () => { if (++n % 2 == 0) Refresh(); };
        Refresh();
    }

    // ═════════════════════════════════════════════════════════
    void Finish()
    {
        _finished = true;
        Program.Cfg.SetupPending = false;
        Program.Cfg.Save();
        Done?.Invoke();
        Close();
    }

    /// <summary>[완료] · [나중에 하기 → 끝내기] 뒤 호스트 창을 띄운다</summary>
    public Action Done;

    void Skip()
    {
        var r = I18n.Box(this, "초기 설정을 여기서 끝낼까요?\n\n예: 끝내기 (다시 묻지 않음 · 창 위쪽 '처음이신가요?' 로 언제든 다시)\n아니요: 다음에 창을 열 때 다시 묻기",
            Program.AppName, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        if (r == DialogResult.Yes) Finish();
        else if (r == DialogResult.No) Close();
    }
}
