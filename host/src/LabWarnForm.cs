using PcLink.UI;

namespace PcLink;

/// <summary>
/// 실험실 '시스템 튜닝' 을 켜기 전 경고 창: 무엇을 바꾸는지 · 생길 수 있는 문제 · 되돌리는 법을 보여 주고
/// '이해했고 켭니다' 를 눌러야 켜진다. (각 줄은 i18n_en.tsv 에 따로 있음 — 줄 단위로 번역)
/// </summary>
public sealed class LabWarnForm : ThemedForm
{
    LabWarnForm(string title, string[] change, string[] risk, string[] undo)
    {
        var t = T.Cur;
        Text = "실험실 · 시스템 설정 변경";
        ShowMinMax = false;
        StartPosition = FormStartPosition.CenterParent;
        Icon = HostWindow.MakeIcon();
        int w = 600;
        var f = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Location = new Point(T.Dpi(24), TitleH + T.Dpi(12)), BackColor = t.Window
        };
        var head = L.Text("⚠ " + I18n.T(title), false, w); head.ForeColor = t.Warn; head.Font = t.Bold; head.Margin = new Padding(0, 0, 0, T.Dpi(8));
        f.Controls.Add(head);
        void Section(string name, string[] lines)
        {
            var h = L.Text(name, false, w); h.Font = t.Bold; h.Margin = new Padding(0, T.Dpi(6), 0, T.Dpi(2));
            f.Controls.Add(h);
            foreach (var s in lines) { var l = L.Text("•  " + I18n.T(s), false, w); l.Margin = new Padding(T.Dpi(6), T.Dpi(1), 0, T.Dpi(1)); f.Controls.Add(l); }
        }
        Section("바꾸는 것", change);
        Section("생길 수 있는 문제", risk);
        Section("되돌리는 법", undo);
        var ok = new TButton("이해했고 켭니다", BtnKind.Primary, "");
        var cancel = new TButton("취소", BtnKind.Normal, "");
        ok.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
        cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
        var row = L.Row(ok, cancel); row.Margin = new Padding(0, T.Dpi(16), 0, 0);
        f.Controls.Add(row);
        Controls.Add(f);
        void Fit() { var sz = f.PreferredSize; ClientSize = new Size(Math.Max(T.Dpi(w + 48), sz.Width + T.Dpi(48)), TitleH + sz.Height + T.Dpi(36)); }
        Fit();
        Load += (s, e) => Fit();   // 영어로 바뀐 뒤 줄 수가 달라질 수 있음
        CancelButton = null;
        KeyPreview = true;
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
    }

    /// <summary>경고를 보여 주고 '이해했고 켭니다' 를 눌렀는지</summary>
    public static bool Confirm(IWin32Window owner, string title, string[] change, string[] risk, string[] undo)
    {
        using var d = new LabWarnForm(title, change, risk, undo);
        return d.ShowDialog(owner) == DialogResult.OK;
    }
}
