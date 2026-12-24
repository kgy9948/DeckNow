using PcLink.UI;

namespace PcLink;

/// <summary>
/// 실험실 '시스템 튜닝' 을 켜기 전 경고 창: 무엇을 바꾸는지 · 생길 수 있는 문제 · 되돌리는 법을 보여 주고
/// '이해했고 켭니다' 를 눌러야 켜진다. (각 줄은 i18n_en.tsv 에 따로 있음 — 줄 단위로 번역)
/// </summary>
public sealed class LabWarnForm : ThemedForm
{
    LabWarnForm(string title, string[] change, string[] risk, string[] undo, string caption)
    {
        var t = T.Cur;
        Text = caption ?? "실험실 · 시스템 설정 변경";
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

    /// <summary>실험실 시스템 튜닝마다의 경고 내용 (설정 › 실험실 · 초기 설정 › 실험실이 같이 씀)</summary>
    public static (string title, string[] change, string[] risk, string[] undo) For(string key) => key switch
    {
        Labs.KeepAwake => ("PC 잠자기 막기 (시스템)",
            new[] { "Windows 전원 요청 'TapDeck' (시스템 필요 · 화면도 켜 두기를 고르면 화면 필요)", "전원 계획 값은 바꾸지 않습니다 (powercfg /requests 에 보임)" },
            new[] { "폰 · 태블릿을 쓰는 동안에는 PC 가 잠들지 않아 전기를 더 씁니다 (노트북 배터리)", "앱이 연결된 채 두면 마지막 사용 뒤 2분까지 깨어 있습니다" },
            new[] { "여기서 끄거나 TapDeck 을 끝내면 Windows 가 바로 원래대로 합니다", "설정 › 실험실 › 모두 되돌리기" }),
        Labs.WifiPower => ("Wi-Fi 어댑터 절전 끄기 (시스템)",
            new[] { "지금 쓰는 전원 계획 › 무선 어댑터 설정 › 절전 모드 (전원 연결 · 배터리 둘 다) → 최대 성능", "바꾸기 전 값은 설정 폴더의 labs-restore.json 에 적어 둡니다" },
            new[] { "노트북 배터리가 조금 더 빨리 닳습니다", "회사 · 학교 PC 는 정책 때문에 바뀌지 않을 수 있습니다" },
            new[] { "여기서 끄거나 TapDeck 을 끝내면 적어 둔 값으로 정확히 되돌립니다 (다음에 켜면 다시 적용)", "TapDeck 이 강제로 끝났으면 다음 시작 때 · 제거할 때 되돌립니다", "그사이 직접 바꾼 값은 건드리지 않습니다" }),
        Labs.WlanStream => ("Wi-Fi 스트리밍 모드 (시스템)",
            new[] { "연결된 Wi-Fi 어댑터의 백그라운드 검색 끄기 · 미디어 스트리밍 모드 켜기 (Windows WLAN API)", "화면을 보거나 조작하는 동안만 · 저장되는 설정은 없습니다" },
            new[] { "그동안 Windows 가 더 좋은 Wi-Fi 를 찾아 옮겨 가지 않고, Wi-Fi 목록이 늦게 새로 고쳐집니다", "일부 Wi-Fi 드라이버는 무시합니다 (유선 연결이면 효과 없음)" },
            new[] { "화면 보기를 멈추거나 · 여기서 끄거나 · TapDeck 을 끝내면 Windows 가 바로 원래대로 합니다", "설정 › 실험실 › 모두 되돌리기" }),
        _ => throw new ArgumentException(key)
    };

    /// <summary>시스템 튜닝 켜기/끄기 체크: 켤 때 경고 창, 끌 때 바로 원래대로. result 에 결과를 적는다</summary>
    public static TCheck Check(IWin32Window owner, string key, Label result)
    {
        var on = new TCheck("켜기") { Checked = Labs.On(key) };
        on.CheckedChanged += (s, e) =>
        {
            if (on.Checked == Labs.On(key)) return;
            if (!on.Checked) { Labs.Set(key, false); result.Text = I18n.T("껐습니다 · 바꾼 값은 원래대로 되돌렸습니다."); return; }
            if (!Confirm(owner, key)) { on.Checked = false; return; }
            string err = Labs.Enable(key);
            if (err != null) { on.Checked = false; result.Text = I18n.T("켜지 못했습니다: " + err); }
            else result.Text = I18n.T("켰습니다.");
        };
        return on;
    }

    /// <summary>For(key) 의 경고를 보여 주고 '이해했고 켭니다' 를 눌렀는지</summary>
    public static bool Confirm(IWin32Window owner, string key)
    {
        var (title, change, risk, undo) = For(key);
        return Confirm(owner, title, change, risk, undo);
    }

    /// <summary>경고를 보여 주고 '이해했고 켭니다' 를 눌렀는지</summary>
    public static bool Confirm(IWin32Window owner, string title, string[] change, string[] risk, string[] undo, string caption = null)
    {
        using var d = new LabWarnForm(title, change, risk, undo, caption);
        return d.ShowDialog(owner) == DialogResult.OK;
    }
}
