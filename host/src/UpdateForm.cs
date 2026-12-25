using System.Diagnostics;
using PcLink.UI;

namespace PcLink;

/// <summary>업데이트 확인 창: GitHub 최신 릴리스와 비교 · 새 버전이면 변경 내역과 '받아서 설치'</summary>
public sealed class UpdateForm : ThemedForm
{
    readonly Label _head, _sub, _status;
    readonly RichTextBox _notes;
    readonly TButton _install, _close; readonly Label _note;
    /// <summary>설치를 시작한 뒤 DeckNow 를 끝내기</summary>
    public Action Quit;
    /// <summary>설치하기 전에: 저장하지 않은 덱 편집이 있으면 물어보고, 그만두면 false</summary>
    public Func<bool> Ready;
    UpdateCheck.Release _r;
    CancellationTokenSource _cts;

    public UpdateForm(UpdateCheck.Release known = null)
    {
        var t = T.Cur;
        Text = Program.AppName + " 업데이트";
        Subtitle = "v" + UpdateCheck.CurrentText;
        ShowMinMax = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(T.Dpi(620), T.Dpi(460));
        MinimumSize = new Size(T.Dpi(440), T.Dpi(200));
        Icon = HostWindow.MakeIcon();

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = t.Window, Padding = new Padding(T.Dpi(24), T.Dpi(16), T.Dpi(24), T.Dpi(14)) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _head = new Label { AutoSize = true, Font = t.Header, ForeColor = t.Text, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, T.Dpi(4)) };
        _sub = new Label { AutoSize = true, ForeColor = t.SubText, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, T.Dpi(10)) };
        _notes = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = t.Window, ForeColor = t.Text, Font = t.Font, DetectUrls = true, Visible = false };
        _notes.LinkClicked += (s, e) => Open(e.LinkText);
        _install = new TButton("지금 업데이트", BtnKind.Primary, "") { Visible = false };
        _close = new TButton("닫기", BtnKind.Normal, "");
        _status = new Label { AutoSize = true, ForeColor = t.SubText, BackColor = Color.Transparent, Margin = new Padding(T.Dpi(8), T.Dpi(8), 0, 0) };
        var bar = L.Row(_install, _close, _status);
        foreach (Control b in bar.Controls) b.Margin = new Padding(0, T.Dpi(10), T.Dpi(6), 0);
        // DeckNow 만의 안내
        _note = new Label { AutoSize = true, MaximumSize = new Size(T.Dpi(572), 0), ForeColor = t.Text, BackColor = t.Surface, Padding = new Padding(T.Dpi(12), T.Dpi(9), T.Dpi(12), T.Dpi(9)), Margin = new Padding(0, 0, 0, T.Dpi(12)), Visible = false,
            Text = "설치하는 동안 폰 · 태블릿의 덱과 화면 스트리밍이 잠깐 끊겼다가 다시 연결됩니다. 덱 구성과 연결한 기기는 그대로입니다. 폰 앱은 폰에서 따로 업데이트하세요." };
        root.Controls.Add(_head, 0, 0);
        var subs = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = t.Window, Margin = Padding.Empty, Font = t.Font };
        subs.Controls.Add(_sub); subs.Controls.Add(_note);
        root.Controls.Add(subs, 0, 1);
        root.Controls.Add(_notes, 0, 2);
        root.Controls.Add(bar, 0, 3);
        Controls.Add(root);

        _install.Click += async (s, e) => await Install();
        _close.Click += (s, e) => Close();
        FormClosed += (s, e) => _cts?.Cancel();
        if (known != null) Shown += (s, e) => ShowResult(known);
        else Shown += async (s, e) => await Check();
    }

    static void Open(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }

    async Task Check()
    {
        _head.Text = I18n.T("업데이트 확인 중…");
        _sub.Text = I18n.T("지금 버전: v") + UpdateCheck.CurrentText; Fit();
        var r = await UpdateCheck.Latest();
        if (IsDisposed) return;
        ShowResult(r);
    }

    /// <summary>변경 내역이 없으면 창을 내용 높이로 줄임 (빈 자리 없이)</summary>
    void Fit()
    {
        if (_notes.Visible) { if (ClientSize.Height < T.Dpi(400)) ClientSize = new Size(ClientSize.Width, T.Dpi(460)); return; }
        var root = _notes.Parent;
        int h = root.Padding.Vertical + _head.Height + _head.Margin.Vertical + _sub.Parent.Height + _install.Parent.Height + _install.Parent.Margin.Vertical + T.Dpi(8);
        ClientSize = new Size(ClientSize.Width, Math.Max(T.Dpi(150), h));
    }

    void ShowResult(UpdateCheck.Release r)
    {
        _r = r;
        string cur = UpdateCheck.CurrentText;
        if (r.Error != null)
        {
            _head.Text = I18n.T("TapDeck 의 새 버전을 확인하지 못했습니다");
            _sub.Text = I18n.T(r.Error) + "\n" + I18n.T("지금 버전: v") + cur;
            Fit();
            return;
        }
        string latest = r.Ver.ToString(3);
        if (r.Newer)
        {
            _head.Text = I18n.T("TapDeck 새 버전이 나왔습니다: v") + latest; _note.Visible = true; _close.Text = I18n.T("나중에"); _close.Fit();
            _sub.Text = I18n.T("지금 버전: v") + cur + " → v" + latest;
            _install.Visible = r.SetupUrl != null;
            if (r.Notes.Trim().Length > 0) { ChangelogForm.Render(_notes, PickLang(r.Notes)); _notes.Visible = true; }
        }
        else
        {
            _head.Text = I18n.T("TapDeck 최신 버전을 쓰고 있습니다");
            _sub.Text = I18n.T("지금 버전: v") + cur;
        }
        Fit();
    }

    /// <summary>모든 사용자용으로 설치돼 있나. 설치 기록(uninstall.dat)의 범위를 보고, 기록이 없으면 Program Files 아래인지로 앎
    /// (폴더를 직접 고른 모든 사용자용 설치를 '나만'으로 잘못 보면 업데이트가 사용자 폴더에 하나 더 깔리고, 쓰던 것은 옛 버전으로 남음)</summary>
    internal static bool ForAll(string exe)
    {
        string scope = Recorded(Path.GetDirectoryName(exe), "scope"); if (!string.IsNullOrEmpty(scope)) return scope == "all";
        return new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }.Select(Environment.GetFolderPath).Any(d => d.Length > 0 && exe.StartsWith(d.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
    }
    /// <summary>그 폴더의 설치 기록에서 값 하나 (기록이 없으면 null)</summary>
    static string? Recorded(string? dir, string key)
    {
        try { string f = Path.Combine(dir ?? "", "uninstall.dat"); return File.Exists(f) ? File.ReadAllLines(f, System.Text.Encoding.UTF8).FirstOrDefault(l => l.StartsWith(key + "=", StringComparison.Ordinal))?.Substring(key.Length + 1).Trim() : null; }
        catch (Exception) { return null; }
    }
    /// <summary>업데이트할 때 설치 프로그램에 줄 인자: 지금 범위 · 지금 폴더 그대로 (폴더는 설치 기록이 있을 때만)</summary>
    internal static string SetupArgs(string exe, bool run)
    {
        string dir = (Path.GetDirectoryName(exe) ?? "").TrimEnd('\\');
        return "/S" + (ForAll(exe) ? " /allusers" : " /me") + (Recorded(dir, "name") != null && dir.Length > 3 ? " \"/D=" + dir + "\"" : "") + (run ? " /run" : "");
    }

    async Task Install()
    {
        if (_r == null || Ready?.Invoke() == false) return;
        _install.Enabled = false;
        _cts = new CancellationTokenSource();
        try
        {
            string path = await UpdateCheck.Download(_r, p => BeginInvoke(new Action(() => _status.Text = I18n.T("받는 중… ") + p + "%")), _cts.Token);
            if (IsDisposed) return;
            Log.Write("업데이트: " + _r.Tag + " 설치 " + path);
            string exe = Path.GetFullPath(Environment.ProcessPath ?? Application.ExecutablePath);
            bool installed = File.Exists(Path.Combine(Path.GetDirectoryName(exe), "uninstall.exe"));
            var psi = new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetTempPath() };
            if (installed)
            {
                // 설치된 앱: 같은 곳에 조용히 덮어쓰고 다시 엶 (모든 사용자용이면 권한을 물음 · 취소하면 그대로)
                bool all = ForAll(exe);
                psi.Arguments = SetupArgs(exe, Program.Cfg.Relaunch);
                if (all && !Environment.IsPrivilegedProcess) psi.Verb = "runas";
                _status.Text = I18n.T(Program.Cfg.Relaunch ? "TapDeck 새 버전을 설치하는 중… 끝나면 다시 열립니다." : "TapDeck 새 버전을 설치하는 중… 끝나도 다시 켜지 않습니다.");
            }
            else _status.Text = I18n.T("설치 없이 쓰는 폴더라 설치 창을 엽니다");
            try { Process.Start(psi); }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                _status.Text = I18n.T("관리자 권한 요청을 취소해 업데이트하지 않았습니다. 지금 버전을 그대로 씁니다."); _install.Enabled = true; return;
            }
            if (installed) { Close(); Quit?.Invoke(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (IsDisposed) return;
            _status.Text = I18n.T("받지 못했습니다: ") + ex.Message;
            _install.Enabled = true;
        }
    }

    /// <summary>릴리스 글에서 지금 언어 부분만 (한국어 --- 영어)</summary>
    static string PickLang(string md)
    {
        var parts = System.Text.RegularExpressions.Regex.Split(md.Replace("\r", ""), @"\n\s*(?:---+|\*\*\*+)\s*\n").Where(p => p.Trim().Length > 0).ToArray();
        if (parts.Length < 2) return md;
        bool Ko(string p) => p.Count(c => c >= 0xAC00 && c <= 0xD7A3) * 2 > p.Count(c => c < 128 && char.IsLetter(c));
        var pick = parts.Where(p => Ko(p) != I18n.En).ToArray();
        return pick.Length > 0 ? string.Join("\n\n", pick) : md;
    }
}
