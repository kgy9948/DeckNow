using System.Drawing;
using System.Text.Json;
using System.Text.Json.Nodes;

using PcLink.UI;

namespace PcLink;

/// <summary>PC 쪽 가상 모니터 창: 드라이버 설치/제거, 가상 모니터 추가/끄기/해상도</summary>
public sealed class VirtualDisplayForm : ThemedForm
{
    static Color Bg => T.Cur.Window; static Color Card => TCard.CardFill; static Color Fg => T.Cur.Text; static Color Sub => T.Cur.SubText;
    readonly Label _state = new() { AutoSize = true, ForeColor = Fg, MaximumSize = new Size(560, 0), Margin = new Padding(3, 3, 3, 10) };
    readonly ListView _list = new() { View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable, BackColor = Card, ForeColor = Fg, BorderStyle = BorderStyle.None, Width = 560, Height = 150 };
    readonly ComboBox _res = new() { DropDownStyle = ComboBoxStyle.DropDown, Width = 130, BackColor = Card, ForeColor = Fg };
    readonly ComboBox _hz = new() { DropDownStyle = ComboBoxStyle.DropDown, Width = 70, BackColor = Card, ForeColor = Fg };
    readonly Button _install = B("드라이버 설치"), _uninstall = B("드라이버 제거"), _add = B("가상 모니터 추가"), _off = B("선택한 것 끄기"), _mode = B("선택한 것 해상도 바꾸기");
    static Button B(string t) => new() { Text = t, FlatStyle = FlatStyle.Flat, AutoSize = true, ForeColor = Fg, BackColor = T.Cur.Surface2, Margin = new Padding(3) };

    public VirtualDisplayForm()
    {
        Text = "DeckNow · 가상 모니터";
        BackColor = Bg; ForeColor = Fg; Font = new Font(PcLink.UI.Theme.UiFamily(), PcLink.UI.Theme.Pt(9.5f));
        Size = new Size(620, 470); StartPosition = FormStartPosition.CenterScreen; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false;
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(14), AutoScroll = true };
        flow.Controls.Add(new Label
        {
            Text = "실제 모니터가 없어도 Windows 에 화면을 하나 더 만들어, 폰/태블릿의 '미니 모니터'로 띄워 쓸 수 있습니다.\n" +
                   $"드라이버: Virtual Display Driver {VirtualDisplay.DriverVersion} (MIT, github.com/VirtualDrivers). 설치·제거에만 관리자 권한이 필요합니다.",
            AutoSize = true, MaximumSize = new Size(560, 0), ForeColor = Sub, Margin = new Padding(3, 3, 3, 10)
        });
        flow.Controls.Add(_state);
        _list.Columns.Add("화면", 140); _list.Columns.Add("상태", 90); _list.Columns.Add("해상도", 160); _list.Columns.Add("위치", 150);
        flow.Controls.Add(_list);
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 8, 0, 0) };
        row.Controls.Add(new Label { Text = "해상도", AutoSize = true, ForeColor = Sub, Margin = new Padding(3, 8, 3, 3) });
        row.Controls.Add(_res); row.Controls.Add(_hz); row.Controls.Add(new Label { Text = "Hz", AutoSize = true, ForeColor = Sub, Margin = new Padding(0, 8, 8, 3) });
        row.Controls.Add(_add);
        flow.Controls.Add(row);
        var row2 = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        row2.Controls.AddRange(new Control[] { _off, _mode, _install, _uninstall });
        flow.Controls.Add(row2);
        Controls.Add(flow);

        foreach (var r in new[] { "1920x1080", "2560x1600", "2560x1440", "1920x1200", "1280x800", "3840x2160" }) _res.Items.Add(r);
        _res.Text = "1920x1080";
        foreach (var h in new[] { "60", "90", "120", "144" }) _hz.Items.Add(h);
        _hz.Text = "60";

        _install.Click += async (s, e) => await Do(() => VirtualDisplay.RunElevated(false));
        _uninstall.Click += async (s, e) =>
        {
            if (I18n.Box(this, "가상 모니터 드라이버를 제거할까요? 켜져 있는 가상 모니터가 모두 사라집니다.", "가상 모니터", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            await Do(() => VirtualDisplay.RunElevated(true));
        };
        _add.Click += async (s, e) => { if (Parse(out int w, out int h, out int hz)) await Do(async () => { var d = await VirtualDisplay.Add(w, h, hz); return $"{d.name} 켬 ({d.width}x{d.height}@{d.hz})"; }); };
        _off.Click += async (s, e) => { var n = Sel(); if (n != null) await Do(() => { VirtualDisplay.Remove(n); return Task.FromResult(n + " 끔"); }); };
        _mode.Click += async (s, e) => { var n = Sel(); if (n != null && Parse(out int w, out int h, out int hz)) await Do(async () => { var d = await VirtualDisplay.SetMode(n, w, h, hz); return $"{d?.name} {d?.width}x{d?.height}@{d?.hz}"; }); };
        Shown += (s, e) => Refresh2();
    }

    string Sel() => _list.SelectedItems.Count > 0 ? (string)_list.SelectedItems[0].Tag : (I18n.Box(this, "목록에서 가상 모니터를 고르세요.") == DialogResult.OK ? null : null);

    bool Parse(out int w, out int h, out int hz)
    {
        w = h = hz = 0;
        var p = _res.Text.ToLowerInvariant().Replace('×', 'x').Split('x');
        if (p.Length != 2 || !int.TryParse(p[0].Trim(), out w) || !int.TryParse(p[1].Trim(), out h) || !int.TryParse(_hz.Text.Trim(), out hz))
        { I18n.Box(this, "해상도는 1920x1080, 주사율은 60 처럼 적으세요."); return false; }
        return true;
    }

    async Task Do(Func<Task<string>> f)
    {
        Enabled = false; UseWaitCursor = true;
        try { _state.Text = await f(); }
        catch (Exception ex) { I18n.Box(this, ex.Message, "가상 모니터", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        finally { Enabled = true; UseWaitCursor = false; Refresh2(); }
    }

    void Refresh2()
    {
        var st = JsonSerializer.SerializeToNode(VirtualDisplay.Status());
        bool installed = (bool)st["installed"], running = (bool)st["running"];
        string head = !installed ? "드라이버가 설치되어 있지 않습니다. '드라이버 설치'를 누르면 내려받아 설치합니다 (UAC·Windows 보안 확인 필요)."
                    : !running ? $"드라이버가 설치되었지만 응답하지 않습니다 (문제 코드 {st["problem"]}). 장치 관리자를 확인하거나 PC 를 다시 시작하세요."
                    : $"드라이버 실행 중 · 가상 모니터 {st["count"]}개 준비됨";
        if (!_state.Text.StartsWith("\\\\") && !_state.Text.Contains("켬") && !_state.Text.Contains("끔") && !_state.Text.Contains("완료")) _state.Text = head;
        else _state.Text = head + "\n" + _state.Text;
        _list.Items.Clear();
        foreach (var d in st["displays"]?.AsArray() ?? new JsonArray())
        {
            bool att = (bool)d["attached"];
            var it = new ListViewItem(new[] { ((string)d["name"]).TrimStart('\\', '.'), att ? "켜짐" : "꺼짐", att ? $"{d["width"]}x{d["height"]} @{d["hz"]}Hz" : "-", att ? $"{d["x"]}, {d["y"]}" : "-" }) { Tag = (string)d["name"] };
            _list.Items.Add(it);
        }
        _install.Visible = !installed; _uninstall.Visible = installed;
        _add.Enabled = _off.Enabled = _mode.Enabled = installed && running;
    }
}
