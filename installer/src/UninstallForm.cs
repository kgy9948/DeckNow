using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NowSetup
{
    /// <summary>제거 창: 데이터 유지하고 제거 / 데이터까지 전부 삭제 / 다시 설치 / 취소</summary>
    sealed class UninstallForm : Frame
    {
        readonly string _dir;
        readonly Ini _dat;
        string _page = "choose", _error;
        bool _busy, _purge;
        List<string> _left = new List<string>();

        public UninstallForm(string dir, Ini dat, string action = null)
        {
            _dir = dir; _dat = dat; Rebuild = Render; Render();
            // /action=… : 고르기 화면을 건너뛰고 바로 (전부 삭제는 확인 창은 그대로)
            if (action == "keep") Shown += (s, e) => BeginInvoke(new Action(() => Run(false)));
            else if (action == "reinstall") Shown += (s, e) => BeginInvoke(new Action(Reinstall));
            else if (action == "purge") Shown += (s, e) => BeginInvoke(new Action(() => { foreach (var c in Body.Controls.OfType<Choice>().Skip(1).Take(1)) c.PerformClick(); }));
        }

        string Name0 => _dat["name"];

        /// <summary>개발용: 모든 화면을 PNG 로 (ko · en)</summary>
        public void Shots(string dir)
        {
            foreach (bool ko in new[] { true, false })
            {
                L.Ko = ko; string lg = ko ? "ko" : "en";
                foreach (var pg in new[] { "choose", "progress", "done" })
                {
                    _page = pg; _left = pg == "done" ? new List<string> { _dir + "\\settings.json" } : new List<string>(); Render();
                    if (pg == "progress") { _bar.Value = 0.6; _status.Text = L.S("파일 지우는 중: ", "Deleting: ") + _dat["exe"]; }
                    Snap(Path.Combine(dir, "uninstall_" + Name0 + "_" + lg + "_" + pg + ".png"));
                }
            }
        }
        string Desc => L.Ko ? _dat.Get("desc.ko", "") : _dat.Get("desc.en", "");
        bool Global => _dat.Get("tag", "").Length == 0;

        /// <summary>지금 있는 사용자 데이터 폴더</summary>
        List<string> DataDirs() => !Global ? new List<string>() : Engine.DataDirs(_dat).Where(Directory.Exists).ToList();

        void Render()
        {
            Clear();
            Text = L.S(Name0 + " 제거", "Uninstall " + Name0);
            Header(L.S(Name0 + " 제거", "Uninstall " + Name0), L.S("버전 ", "Version ") + _dat.Get("version", "") + (string.IsNullOrEmpty(Desc) ? "" : "  ·  " + Desc));
            switch (_page)
            {
                case "choose": Choose(); break;
                case "progress": Progress(); break;
                case "done": Finished(); break;
                case "error": Failed(); break;
            }
            Done();
        }

        void Choose()
        {
            H(L.S("어떻게 할까요?", "What would you like to do?"));
            Para(L.S("설치 위치: ", "Installed in: ") + Ui.Fit(_dir, Ui.Small, W - Ui.P(80)), true);
            var data = DataDirs();
            string dataNote = data.Count == 0 ? L.S(" (지금 남아 있는 사용자 데이터는 없습니다)", " (no user data found right now)") : "";

            var keep = Add(new Choice(L.S("제거 — 사용자 데이터 유지", "Uninstall — keep my data"),
                L.S("프로그램만 지웁니다. 설정 · 페어링한 기기 · 로그는 남겨 두어, 다시 설치하면 그대로 이어집니다.",
                    "Removes the program only. Settings, paired devices and logs stay, so a reinstall picks up where you left off.") + dataNote, W));
            keep.Click += (s, e) => Run(false);

            var purge = Add(new Choice(L.S("제거 — 사용자 데이터 전부 삭제", "Uninstall — delete all my data"),
                L.S("프로그램과 함께 설정 · 페어링한 기기 · 로그 · 내려받은 도구까지 모두 지웁니다. ", "Removes the program plus settings, paired devices, logs and downloaded tools. ")
                + (L.Ko ? _dat.Get("keep.ko", "") : _dat.Get("keep.en", "")) + dataNote, W, true));
            purge.Click += (s, e) =>
            {
                var list = DataDirs();
                string msg = L.S("다음을 영구히 지웁니다. 되돌릴 수 없습니다.\n\n", "This permanently deletes the following. It can't be undone.\n\n")
                           + L.S("• 프로그램: ", "• Program: ") + _dir + "\n"
                           + (list.Count > 0 ? string.Join("\n", list.Select(d => "• " + d)) + "\n" : "")
                           + (PurgeWhat != null ? "• " + PurgeWhat + L.S(" (관리자 권한 확인)", " (admin approval)") + "\n" : "")
                           + L.S("\n계속할까요?", "\nContinue?");
                if (MessageBox.Show(this, msg, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes) Run(true);
            };

            string src = _dat["source"];
            bool have = Payload.IsSetup(src);
            var re = Add(new Choice(L.S("다시 설치", "Reinstall"),
                L.S("사용자 데이터는 그대로 두고 프로그램 파일만 같은 위치에 새로 설치합니다. ", "Keeps your data and installs fresh program files to the same place. ")
                + (have ? L.S("설치 파일: ", "Installer: ") + Path.GetFileName(src) : L.S("처음 설치한 파일을 찾지 못해, 설치 파일(" + Name0 + "-…-Setup.exe)을 직접 고릅니다.", "The original installer wasn't found; you'll pick the " + Name0 + "-…-Setup.exe file.")), W));
            re.Click += (s, e) => Reinstall();

            var cancel = Add(new Choice(L.S("취소", "Cancel"), L.S("아무것도 바꾸지 않고 닫습니다.", "Close without changing anything."), W));
            cancel.Click += (s, e) => { ExitCode = 2; Close(); };

            var c = Button(L.S("닫기", "Close"), Btn.Kind.Normal, () => { ExitCode = 2; Close(); });
            CancelButton = c; ActiveControl = keep;
        }

        /// <summary>전부 삭제 때 같이 지우는 것 (DeckNow: 가상 모니터 드라이버 — 설치돼 있을 때만). 없으면 null</summary>
        string PurgeWhat
        {
            get
            {
                string pif = Environment.ExpandEnvironmentVariables(_dat.Get("purge.if", ""));
                if (_dat.Get("purge.exec", "").Length == 0 || _dat.Get("tag", "").Length > 0) return null;
                if (pif.Length > 0 && !Directory.Exists(pif) && !File.Exists(pif)) return null;
                return _dat.Get(L.Ko ? "purge.what.ko" : "purge.what.en", "");
            }
        }

        void Run(bool purge)
        {
            if (_busy) return;
            if (!InstallForm.CloseRunning(this, Text, new[] { _dir })) return;
            _purge = purge; _busy = true; _page = "progress"; Render();
            Task.Run(() => Engine.Uninstall(_dir, purge, (v, what) => BeginInvoke(new Action(() =>
            {
                if (_bar == null || _bar.IsDisposed) return;
                _bar.Value = v; if (what != null) _status.Text = what;
            })))).ContinueWith(t => BeginInvoke(new Action(() =>
            {
                _busy = false;
                if (t.Exception != null) { _error = t.Exception.GetBaseException().Message; ExitCode = 1; _page = "error"; Render(); return; }
                _left = t.Result; ExitCode = 0; _page = "done"; Render();
            })));
        }

        void Reinstall()
        {
            string src = _dat["source"];
            if (!Payload.IsSetup(src))
            {
                src = Ui.PickFile(this, L.S(Name0 + " 설치 파일을 고르세요", "Choose the " + Name0 + " installer"), L.S("설치 파일", "Installer") + " (*-Setup.exe)|*-Setup.exe;*.exe");
                if (src == null) return;
                if (!Payload.IsSetup(src)) { MessageBox.Show(this, L.S("이 파일은 설치 파일이 아닙니다.", "That file isn't an installer."), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            }
            bool all = _dat["scope"] == "all";
            var lnks = _dat.All("lnk").ToList();
            var a = new StringBuilder("/auto ");
            a.Append(all ? "/allusers " : "/me ").Append(Args.Q("D", _dir)).Append(" /noextra ");
            if (!lnks.Any(l => Sys.Under(l, Sys.StartMenu(all)))) a.Append("/nostartmenu ");
            if (lnks.Any(l => Sys.Under(l, Sys.Desktop(all)))) a.Append("/desktop ");
            string apk = _dat["apk"];
            if (!string.IsNullOrEmpty(apk) && !_dat.All("file").Any(f => string.Equals(f, apk, StringComparison.OrdinalIgnoreCase))) a.Append("/noapk ");
            if (!Global) a.Append("/tag=").Append(_dat["tag"]).Append(' ');
            a.Append("/lang=").Append(L.Ko ? "ko" : "en");
            try
            {
                Process.Start(new ProcessStartInfo(src, a.ToString()) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(src) });
                ExitCode = 0; Close();
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        Bar _bar; Label _status;
        void Progress()
        {
            H(L.S("제거하는 중…", "Uninstalling…"));
            _bar = Add(new Bar { Width = W, Margin = new Padding(0, Ui.P(8), 0, Ui.P(10)) });
            _status = Para(L.S("준비하는 중", "Getting ready"), true);
            _status.AutoEllipsis = true;
            if (Global && !Sys.IsAdmin && _dat.Get("firewall", "").Length > 0)
                Para(L.S("방화벽 규칙을 지울 때 관리자 권한(UAC) 창이 뜰 수 있습니다.", "A UAC prompt may appear to remove the firewall rules."), true);
        }

        void Finished()
        {
            H(L.S("제거했습니다", "Uninstalled"));
            Para(_purge ? string.Format(L.S("{0} 와 사용자 데이터를 지웠습니다.", "{0} and your data were removed."), Name0)
                        : string.Format(L.S("{0} 를 지웠습니다. 사용자 데이터는 남겨 두었습니다.", "{0} was removed. Your data was kept."), Name0));
            if (_left.Count > 0)
            {
                Para(L.S("다음은 지우지 못했습니다 (사용 중이거나 권한이 없음). 직접 지워 주세요:", "These couldn't be removed (in use or no permission). Please delete them yourself:"), true, 0, Ui.Danger);
                foreach (var l in _left.Take(8)) Para("• " + Ui.Fit(l, Ui.Small, W - Ui.P(30)), true, Ui.P(8));
            }
            string comp = _dat["companion"];
            if (!string.IsNullOrEmpty(comp) && Sys.Find(comp, _dat.Get("tag", "")) != null)
                Para(string.Format(L.S("{0} 는 따로 설치된 앱이라 그대로 있습니다. 필요 없으면 Windows 설정 › 앱에서 지우세요.", "{0} is a separate app and was left installed. Remove it in Windows Settings › Apps if you don't need it."), comp), true);
            var c = Button(L.S("닫기", "Close"), Btn.Kind.Primary, () => Close());
            AcceptButton = c; ActiveControl = c;
        }

        void Failed()
        {
            H(L.S("제거하지 못했습니다", "Uninstall failed"));
            Para(_error ?? "", false, 0, Ui.Danger);
            var c = Button(L.S("닫기", "Close"), Btn.Kind.Normal, () => Close());
            Button(L.S("처음으로", "Back"), Btn.Kind.Primary, () => { _page = "choose"; Render(); });
            CancelButton = c;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_busy) { e.Cancel = true; return; }
            base.OnFormClosing(e);
        }
    }
}
