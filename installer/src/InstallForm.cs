using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NowSetup
{
    /// <summary>설치 창: 고르기 → 설치하는 중 → 마침 (또는 실패)</summary>
    sealed class InstallForm : Frame
    {
        readonly Plan _p;
        readonly bool _child, _auto;
        bool _dirEdited, _busy;
        string _page = "options", _error;
        string _need = "";

        /// <param name="child">UAC 로 다시 실행된 설치: 고르기 없이 바로 설치하고, 끝나면 창을 닫는다</param>
        /// <param name="auto">'다시 설치': 고르기 없이 바로 설치 → 마침 화면</param>
        public InstallForm(Plan p, bool child, bool auto)
        {
            _p = p; _child = child; _auto = auto;
            _dirEdited = !string.IsNullOrEmpty(p.Dir) && p.Dir != p.DefaultDir();
            Rebuild = Render;
            if (child || auto) _page = "progress";
            Render();
            if (child || auto) Shown += (s, e) => BeginInvoke(new Action(() => Start()));
        }

        string Name0 => _p.Main.Name;

        /// <summary>개발용: 모든 화면을 PNG 로 (ko · en)</summary>
        public void Shots(string dir)
        {
            foreach (bool ko in new[] { true, false })
            {
                L.Ko = ko; string lg = ko ? "ko" : "en";
                foreach (var pg in new[] { "options", "progress", "done", "error" })
                {
                    _page = pg; _error = L.S("이 폴더에 쓸 수 없습니다 (예시 오류).", "Access to the folder is denied (sample error)."); Render();
                    if (pg == "progress") { _bar.Value = 0.42; _status.Text = L.S("파일 복사: ", "Copying: ") + _p.Main.Exe; }
                    Snap(Path.Combine(dir, "setup_" + _p.Main.Name + "_" + lg + "_" + pg + ".png"));
                }
            }
        }

        void Render()
        {
            Clear();
            Text = L.S(Name0 + " 설치", Name0 + " Setup");
            Header(L.S(Name0 + " 설치", "Install " + Name0), L.S("버전 ", "Version ") + _p.Main.Version + (string.IsNullOrEmpty(_p.Main.Desc) ? "" : "  ·  " + _p.Main.Desc));
            switch (_page)
            {
                case "options": Options(); break;
                case "progress": Progress(); break;
                case "done": Finished(); break;
                case "error": Failed(); break;
            }
            Done();
        }

        // ── 고르기 ──
        RadioButton _me, _all; TextBox _dir; CheckBox _start, _desk, _autoRun, _extra, _apk; Label _space, _extraWhere;

        void Options()
        {
            H(L.S("설치 방법을 고르세요", "Choose how to install"));
            if (_p.MainOld != null)
                Para(_p.Replacing ? string.Format(L.S("{0} 의 새 이름이 {1} 입니다. 지금 설치된 {0} {2} 을(를) 이어받아 설정 · 바로 가기 · 자동 실행이 그대로 남습니다.",
                                                     "{0} is now called {1}. It takes over your {0} {2}: settings, shortcuts and start-up stay as they are."), _p.MainOld.Name, Name0, _p.MainOld.Version ?? "") :
                     string.Format(L.S("{0} {1} 버전이 이미 설치되어 있습니다. 같은 곳에 덮어써서 업데이트합니다 (설정 · 페어링 정보는 그대로).",
                                       "{0} {1} is already installed. It will be updated in place (settings and pairings are kept)."),
                                   Name0, _p.MainOld.Version ?? ""), true, 0, Ui.Accent);

            Section(L.S("누가 쓰나요?", "Install for"));
            _me = Radio(L.S("나만 — 관리자 권한이 필요 없습니다", "Just me — no admin rights needed"), !_p.AllUsers);
            _all = Radio(L.S("이 PC 의 모든 사용자 — 관리자 권한(UAC)이 필요합니다", "All users of this PC — needs admin rights (UAC)"), _p.AllUsers);
            _me.CheckedChanged += (s, e) => { if (_me.Checked) Scope(false); };
            _all.CheckedChanged += (s, e) => { if (_all.Checked) Scope(true); };
            if (_p.MustAll) _me.Enabled = false;   // 모든 사용자용으로 깔린 옛 이름의 앱을 이어받음

            Section(L.S("설치 위치", "Location"));
            var row = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = false, Width = W, Height = Ui.P(38), Margin = new Padding(0, Ui.P(2), 0, Ui.P(4)), BackColor = Ui.Window };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _dir = new TextBox { Text = _p.Dir, Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, BackColor = Ui.Input, ForeColor = Ui.Text, Margin = new Padding(0, Ui.P(5), Ui.P(8), 0) };
            _dir.TextChanged += (s, e) => { if (_dir.Focused) _dirEdited = true; _p.Dir = _dir.Text.Trim(); UpdateSpace(); };
            var browse = new Btn(L.S("찾아보기…", "Browse…")) { Margin = new Padding(0) };
            browse.Click += (s, e) =>
            {
                string d = Ui.PickFolder(this, _dir.Text, L.S("설치할 폴더를 고르세요", "Choose a folder"));
                if (d == null) return;
                if (!string.Equals(Path.GetFileName(d.TrimEnd('\\')), Name0, StringComparison.OrdinalIgnoreCase)) d = Path.Combine(d, Name0);
                _dirEdited = true; _dir.Text = d; _p.Dir = d; UpdateSpace();
            };
            row.Controls.Add(_dir, 0, 0); row.Controls.Add(browse, 1, 0);
            Add(row);
            _space = Para("", true);

            Section(L.S("추가 항목", "Options"));
            _start = Check(L.S("시작 메뉴에 바로 가기 만들기", "Add to the Start menu"), _p.StartMenu);
            _start.CheckedChanged += (s, e) => _p.StartMenu = _start.Checked;
            _desk = Check(L.S("바탕 화면에 바로 가기 만들기", "Add a desktop shortcut"), _p.Desktop);
            _desk.CheckedChanged += (s, e) => _p.Desktop = _desk.Checked;
            _autoRun = Check(L.S("Windows 에 로그인하면 자동으로 실행", "Start when I sign in to Windows"), _p.AutoRun);
            _autoRun.CheckedChanged += (s, e) => _p.AutoRun = _autoRun.Checked;
            if (_p.Extra != null)
            {
                _extra = Check(string.Format(L.S("{0} 도 같이 설치", "Also install {0}"), _p.Extra.Name), _p.WithExtra);
                Para(_p.Extra.Desc, true, Ui.P(20));
                _extraWhere = Para("", true, Ui.P(20));
                _extra.CheckedChanged += (s, e) => { _p.WithExtra = _extra.Checked; UpdateSpace(); };
            }
            if (!string.IsNullOrEmpty(_p.Main.Apk))
            {
                _apk = Check(L.S("태블릿 앱 설치 파일(APK)도 같이 저장", "Also save the tablet app installer (APK)"), _p.WithApk);
                Para(L.S("설치 폴더의 Android 폴더에 저장합니다. 태블릿 · 폰으로 옮겨 설치하세요.", "Saved to the Android folder inside the install folder. Copy it to your tablet or phone to install."), true, Ui.P(20));
                _apk.CheckedChanged += (s, e) => { _p.WithApk = _apk.Checked; UpdateSpace(); };
            }
            UpdateSpace();

            FootNote.Text = Sys.IsAdmin ? L.S("관리자 권한으로 실행 중", "Running as administrator") : "";
            var cancel = Button(L.S("취소", "Cancel"), Btn.Kind.Normal, () => { ExitCode = 2; Close(); });
            var ok = Button(_p.MainOld != null ? L.S("업데이트", "Update") : L.S("설치", "Install"), Btn.Kind.Primary, () => Start());
            AcceptButton = ok; CancelButton = cancel;
            ActiveControl = ok;
        }

        void Scope(bool all)
        {
            _p.AllUsers = all;
            if (!_dirEdited) { _p.Dir = _p.DefaultDir(); _dir.Text = _p.Dir; }
            UpdateSpace();
        }

        void UpdateSpace()
        {
            if (_space == null || _space.IsDisposed) return;
            try
            {
                _need = Sys.Size(Engine.Need(_p, _p.WithExtra, _p.WithApk));
                long free = Sys.FreeBytes(string.IsNullOrEmpty(_p.Dir) ? "C:\\" : _p.Dir);
                _space.Text = string.Format(L.S("필요한 공간 약 {0}  ·  남은 공간 {1}", "Needs about {0}  ·  {1} free"), _need, Sys.Size(free));
            }
            catch { _space.Text = ""; }
            if (_extraWhere != null && !_extraWhere.IsDisposed)
            {
                Show(_extraWhere, _p.WithExtra);
                string where = SafeExtraTarget();
                _extraWhere.Text = _p.ExtraOld != null && string.Equals(_p.ExtraOld.Dir, where, StringComparison.OrdinalIgnoreCase)
                    ? string.Format(L.S("설치된 {0} {1} 버전을 업데이트 · 위치: {2}", "Updates the installed {0} {1} · {2}"), _p.Extra.Name, _p.ExtraOld.Version ?? "", Ui.Fit(where, Ui.Small, W - Ui.P(60)))
                    : L.S("위치: ", "Location: ") + Ui.Fit(where, Ui.Small, W - Ui.P(80));
                Done();
            }
        }

        string SafeExtraTarget() { try { return _p.ExtraTarget(); } catch { return ""; } }

        string CheckDir()
        {
            string d = (_p.Dir ?? "").Trim();
            if (d.Length < 4) return L.S("설치 폴더를 정하세요.", "Choose an install folder.");
            try
            {
                d = Path.GetFullPath(d);
                if (!Path.IsPathRooted(d) || Path.GetPathRoot(d).TrimEnd('\\') == d.TrimEnd('\\')) return L.S("드라이브 맨 위(C:\\ 등)에는 바로 설치할 수 없습니다. 폴더를 정하세요.", "Pick a folder, not the root of a drive.");
                foreach (var sys in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.System, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.Desktop })
                    if (string.Equals(d.TrimEnd('\\'), Environment.GetFolderPath(sys).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                        return L.S("이 폴더에는 바로 설치할 수 없습니다. 안에 새 폴더를 정하세요.", "This folder can't be used directly. Choose a folder inside it.");
                _p.Dir = d;
            }
            catch { return L.S("폴더 경로가 올바르지 않습니다.", "The folder path isn't valid."); }
            if (Directory.Exists(d) && Directory.EnumerateFileSystemEntries(d).Any() && !File.Exists(Path.Combine(d, Engine.Dat)) && !File.Exists(Path.Combine(d, _p.Main.Exe)))
                return "?" + string.Format(L.S("'{0}' 폴더가 비어 있지 않습니다. 그래도 여기에 설치할까요?", "'{0}' isn't empty. Install here anyway?"), d);
            return null;
        }

        // ── 설치 ──
        void Start()
        {
            if (_busy) return;
            if (!_child && !_auto)
            {
                string v = CheckDir();
                if (v != null)
                {
                    if (v.StartsWith("?")) { if (MessageBox.Show(this, v.Substring(1), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return; }
                    else { MessageBox.Show(this, v, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                }
            }
            // 모든 사용자 설치인데 관리자가 아니면 UAC 로 나를 다시 실행해서 맡긴다
            if (_p.AllUsers && !Sys.IsAdmin)
            {
                _busy = true; _page = "progress"; Render(); _status.Text = L.S("관리자 권한을 요청하는 중… (UAC 창을 확인하세요)", "Asking for admin rights… (check the UAC prompt)");
                Task.Run(() => RunElevated()).ContinueWith(t => BeginInvoke(new Action(() =>
                {
                    _busy = false;
                    int code = t.Result;
                    if (code == 0) { _page = "done"; Render(); }
                    else if (code == 1223 || code == 2) { _page = "options"; Render(); }
                    else { _error = string.Format(L.S("관리자 권한 설치가 끝나지 않았습니다 (코드 {0}).", "The admin install didn't finish (code {0})."), code); _page = "error"; Render(); }
                })));
                return;
            }
            if (!CloseRunning(this, Text, _p.Dirs())) { if (_child) { ExitCode = 2; Close(); } else { _page = "options"; Render(); } return; }
            _busy = true; _page = "progress"; Render();
            Task.Run(() => Engine.Install(_p, (v, what) => BeginInvoke(new Action(() =>
            {
                if (_bar == null || _bar.IsDisposed) return;
                _bar.Value = v; if (what != null) _status.Text = what;
            })))).ContinueWith(t => BeginInvoke(new Action(() =>
            {
                _busy = false;
                if (t.Exception != null)
                {
                    _error = t.Exception.GetBaseException().Message;
                    if (t.Exception.GetBaseException() is UnauthorizedAccessException && !Sys.IsAdmin)
                        _error += "\n\n" + L.S("이 폴더에 쓰려면 관리자 권한이 필요합니다. '모든 사용자'로 설치하거나 다른 폴더를 고르세요.", "Writing here needs admin rights. Install for all users or choose another folder.");
                    ExitCode = 1; _page = "error"; Render(); return;
                }
                ExitCode = 0;
                if (_child) { Close(); return; }
                _page = "done"; Render();
            })));
        }

        int RunElevated()
        {
            try
            {
                var psi = new ProcessStartInfo(Payload.Self, "/child " + _p.ToArgs()) { UseShellExecute = true, Verb = "runas" };
                using (var pr = Process.Start(psi)) { pr.WaitForExit(); return pr.ExitCode; }
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { return 1223; }
            catch { return -1; }
        }

        /// <summary>설치할 폴더에서 실행 중인 앱이 있으면 묻고 끈다</summary>
        public static bool CloseRunning(IWin32Window owner, string title, IEnumerable<string> dirs)
        {
            while (true)
            {
                var ps = dirs.SelectMany(Sys.RunningIn).ToList();
                if (ps.Count == 0) return true;
                string names = string.Join(", ", ps.Select(x => x.ProcessName).Distinct());
                var r = MessageBox.Show(owner, string.Format(L.S("{0} 가 실행 중입니다.\n계속하면 {0} 를 닫습니다 (녹화 버퍼 · 태블릿 연결이 끊깁니다).\n\n닫고 계속할까요?",
                                                                 "{0} is running.\nContinuing closes it (the replay buffer and tablet connection stop).\n\nClose it and continue?"), names),
                                        title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (r != DialogResult.Yes) { foreach (var x in ps) x.Dispose(); return false; }
                var fail = Sys.Kill(ps);
                if (fail.Count > 0 &&
                    MessageBox.Show(owner, string.Format(L.S("{0} 를 닫지 못했습니다 (관리자 권한으로 실행 중일 수 있습니다).\n트레이 아이콘에서 직접 끈 뒤 '다시 시도'를 누르세요.",
                                                            "Couldn't close {0} (it may be running as administrator).\nQuit it from its tray icon, then press Retry."), string.Join(", ", fail)),
                                    title, MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) != DialogResult.Retry) return false;
            }
        }

        Bar _bar; Label _status;
        void Progress()
        {
            H(_p.MainOld != null ? L.S("업데이트하는 중…", "Updating…") : L.S("설치하는 중…", "Installing…"));
            _bar = Add(new Bar { Width = W, Margin = new Padding(0, Ui.P(8), 0, Ui.P(10)) });
            _status = Para(L.S("준비하는 중", "Getting ready"), true);
            _status.AutoEllipsis = true;
            Para(L.S("위치: ", "Location: ") + Ui.Fit(_p.Dir, Ui.Small, W - Ui.P(60)), true);
        }

        CheckBox _run;
        void Finished()
        {
            H(_p.MainOld != null ? L.S("업데이트를 마쳤습니다", "Update complete") : L.S("설치를 마쳤습니다", "Installation complete"));
            Para(string.Format(L.S("{0} 를 설치했습니다. {1}", "{0} is installed. {1}"), Name0,
                 _p.StartMenu ? L.S("시작 메뉴에서 찾을 수 있습니다.", "You can find it in the Start menu.") : ""));
            if (_p.WithExtra) Para(string.Format(L.S("{0} 도 설치했습니다: {1}", "{0} was installed too: {1}"), _p.Extra.Name, Ui.Fit(SafeExtraTarget(), Ui.Small, W - Ui.P(160))), true);
            if (_p.WithApk)
            {
                string apk = Path.Combine(_p.Dir, _p.Main.Apk);
                Para(L.S("태블릿 앱 설치 파일: ", "Tablet app installer: ") + Ui.Fit(apk, Ui.Small, W - Ui.P(140)), true);
                Link(L.S("폴더 열기", "Open folder"), () => { try { Process.Start("explorer.exe", "/select,\"" + apk + "\""); } catch { } });
            }
            Para(L.S("작업 표시줄에 두려면: 시작 메뉴에서 " + Name0 + " 를 오른쪽 클릭 → '작업 표시줄에 고정' (Windows 는 프로그램이 스스로 고정하는 것을 막습니다).",
                     "To keep it on the taskbar: right-click " + Name0 + " in the Start menu → 'Pin to taskbar' (Windows doesn't let programs pin themselves)."), true);
            Para(L.S("지울 때는 Windows 설정 › 앱 › 설치된 앱에서 " + Name0 + " 를 고르세요.", "To remove it later, use Windows Settings › Apps › Installed apps."), true);
            _run = Check(string.Format(L.S("지금 {0} 실행", "Launch {0} now"), Name0), true);
            var fin = Button(L.S("마침", "Finish"), Btn.Kind.Primary, () =>
            {
                if (_run.Checked) Launch(Path.Combine(_p.Dir, _p.Main.Exe));
                ExitCode = 0; Close();
            });
            AcceptButton = fin; ActiveControl = fin;
        }

        /// <summary>앱 실행 (설치 프로그램이 관리자 권한이어도 앱은 일반 권한으로: 탐색기를 거쳐 실행)</summary>
        public static void Launch(string exe)
        {
            try
            {
                if (Sys.IsAdmin) Process.Start("explorer.exe", "\"" + exe + "\"");
                else Process.Start(new ProcessStartInfo(exe) { UseShellExecute = Sys.Root == null, WorkingDirectory = Path.GetDirectoryName(exe) });
            }
            catch { }
        }

        void Failed()
        {
            H(L.S("설치하지 못했습니다", "Installation failed"));
            Para(_error ?? "", false, 0, Ui.Danger);
            Para(L.S("이미 복사한 파일은 그대로 남아 있을 수 있습니다. 다시 시도하거나 다른 폴더를 고르세요.", "Some files may already have been copied. Try again or choose another folder."), true);
            var close = Button(L.S("닫기", "Close"), Btn.Kind.Normal, () => { ExitCode = 1; Close(); });
            if (!_child) Button(L.S("다시 시도", "Try again"), Btn.Kind.Primary, () => { _page = "options"; Render(); });
            CancelButton = close;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_busy) { e.Cancel = true; return; }
            base.OnFormClosing(e);
        }
    }
}
