using System.Drawing;
using System.Text.Json;
using System.Text.Json.Nodes;

using PcLink.UI;

namespace PcLink;

/// <summary>덱 편집 창의 1.9 도구들: 실제 상태 · 흐름 · 화면 조각 · 상황 규칙 · 기록과 비교. 폰 앱과 같은 덱 칸을 고친다</summary>
static class DeckTools
{
    public static readonly Dictionary<string, string> StateKinds = new()
    {
        ["mic"] = "마이크 켜짐", ["mute"] = "PC 소리 꺼짐", ["app_mute"] = "앱 소리 꺼짐", ["app_run"] = "앱이 켜져 있음", ["app_front"] = "앱이 맨 앞", ["rec"] = "Rewynd 녹화 중",
        ["obs_rec"] = "OBS 녹화 중", ["obs_stream"] = "OBS 방송 중", ["http"] = "웹 주소의 답", ["file"] = "PC 의 파일", ["run"] = "이 버튼의 결과"
    };
    public static readonly Dictionary<string, string> CondKinds = StateKinds.Where(k => k.Key != "run").Append(new("volume", "볼륨이 이 값 이상")).Append(new("time", "이 시간대")).ToDictionary(k => k.Key, k => k.Value);
    public static readonly Dictionary<string, string> Words = new() { ["on"] = "맞음", ["off"] = "아님", ["busy"] = "하는 중", ["bad"] = "문제" };

    static string S(JsonNode n, string k, string def = "") => (n as JsonObject)?[k]?.ToString() is { Length: > 0 } v ? v : def;
    static int I(JsonNode n, string k, int def) => int.TryParse(S(n, k), out int v) ? v : def;

    public static string StateText(JsonNode f) => S(f, "kind") switch
    {
        "app_mute" or "app_run" or "app_front" => I18n.T(StateKinds[S(f, "kind")]) + $" ({S(f, "app")})",
        "volume" => I18n.T(CondKinds["volume"]) + $" ({S(f, "min", "50")})",
        "time" => S(f, "after", "00:00") + "–" + S(f, "before", "24:00"),
        var k => I18n.T(CondKinds.GetValueOrDefault(k) ?? StateKinds.GetValueOrDefault(k) ?? "정하지 않음")
    };
    public static string StepText(JsonNode s)
    {
        string Cond() => StateText(s["from"]) + " → " + I18n.T(Words.GetValueOrDefault(S(s, "is", "on"), "맞음"));
        return S(s, "type") switch
        {
            "delay" => I18n.T($"{(I(s, "ms", 100) / 1000.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}초 기다리기"),
            "wait" => I18n.T("될 때까지 기다리기") + ": " + Cond() + " · " + I18n.T($"{I(s, "sec", 30)}초까지"),
            "if" => I18n.T("조건") + ": " + Cond(),
            "repeat" => S(s["from"], "kind").Length > 0 ? I18n.T("반복") + ": " + Cond() : I18n.T($"{I(s, "times", 2)}번 반복"),
            "stop" => I18n.T("여기서 끝"),
            _ => I18n.T(DeckEditor.Summary(s))
        };
    }

    /// <summary>이 동작에 맞는 상태</summary>
    public static JsonObject Suggest(JsonNode a) => S(a, "type") switch
    {
        "mic" => new() { ["kind"] = "mic" },
        "volume" when a["mute"] != null => new() { ["kind"] = "mute" },
        "app_volume" when a["mute"] != null => new() { ["kind"] = "app_mute", ["app"] = S(a, "app") },
        "replay" when S(a, "op").StartsWith("record") => new() { ["kind"] = "rec" },
        "obs" when S(a, "action") == "record" => new() { ["kind"] = "obs_rec" },
        "obs" when S(a, "action") == "stream" => new() { ["kind"] = "obs_stream" },
        "macro" or "command" when FlowRun.IsFlow(a) => new() { ["kind"] = "run" },
        _ => new() { ["kind"] = "mic" }
    };

    // ── 작은 부품 ──
    public static Label Cap(string t, int width) => new() { Text = t, AutoSize = true, MaximumSize = new Size(T.Dpi(width), 0), ForeColor = T.Cur.SubText, Margin = new Padding(0, 8, 0, 2) };
    public static Button Btn(string t) => new() { Text = t, FlatStyle = FlatStyle.Flat, AutoSize = true, ForeColor = T.Cur.Text, BackColor = T.Cur.Surface2, Margin = new Padding(0, 3, 6, 3) };
    public static TextBox Box(string v, string hint, int width) => new() { Text = v, PlaceholderText = I18n.T(hint), Width = T.Dpi(width), BackColor = T.Cur.Window, ForeColor = T.Cur.Text, BorderStyle = BorderStyle.FixedSingle };
    public static ComboBox Pick(IReadOnlyDictionary<string, string> items, string cur, int width, Action<string> set, bool translate = true)
    {
        var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = T.Dpi(width), BackColor = T.Cur.Window, ForeColor = T.Cur.Text };
        var keys = items.Keys.ToList();
        foreach (var k in keys) c.Items.Add(translate ? I18n.T(items[k]) : items[k]);
        if (keys.Count > 0) c.SelectedIndex = Math.Max(0, keys.IndexOf(cur));
        c.SelectedIndexChanged += (s, e) => set(keys[c.SelectedIndex]);
        c.MouseWheel += (s, e) => { if (!c.DroppedDown) ((HandledMouseEventArgs)e).Handled = true; };   // 스크롤하다 값이 바뀌지 않게
        return c;
    }
    /// <summary>화면 배율대로, 화면보다 크지 않게</summary>
    public static Size Fit(int w, int h) { var wa = Screen.FromPoint(Cursor.Position).WorkingArea; return new(Math.Min(T.Dpi(w), wa.Width - 20), Math.Min(T.Dpi(h), wa.Height - 20)); }
    public static ThemedForm Form(string title, int w, int h)
    {
        return new() { Text = title, ShowMinMax = false, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, Size = Fit(w, h), StartPosition = FormStartPosition.CenterParent, BackColor = T.Cur.Window, ForeColor = T.Cur.Text, Font = new Font(Theme.UiFamily(), Theme.Pt(9.5f)) };
    }
    /// <summary>아래 단추 줄: 확인 · 취소</summary>
    public static (Button ok, FlowLayoutPanel row) OkRow(ThemedForm f)
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 6, 0, 0) };
        var ok = Btn("확인"); ok.DialogResult = DialogResult.OK; ok.BackColor = T.Cur.Accent; ok.ForeColor = Color.White; var no = Btn("취소"); no.DialogResult = DialogResult.Cancel;
        row.Controls.Add(ok); row.Controls.Add(no); f.CancelButton = no; f.Controls.Add(row); return (ok, row);
    }

    // ───────── 실제 상태 ─────────

    /// <summary>상태 종류와 칸. 고른 것이 지금 어떤지 바로 보여 준다</summary>
    public sealed class StateBox : FlowLayoutPanel
    {
        readonly JsonObject _f; readonly Action _changed; readonly int _w;
        readonly FlowLayoutPanel _fields = new() { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
        readonly Label _now = new() { AutoSize = true, Margin = new Padding(0, 6, 0, 2) };
        readonly System.Windows.Forms.Timer _t = new() { Interval = 1200 };
        bool _busy;
        public JsonObject Value => _f;

        public StateBox(JsonObject f, IReadOnlyDictionary<string, string> kinds, int width, Action changed)
        {
            _f = f; _changed = changed; _w = width; _now.MaximumSize = new Size(T.Dpi(width), 0);
            AutoSize = true; FlowDirection = FlowDirection.TopDown; WrapContents = false; Margin = Padding.Empty;
            if (S(f, "kind").Length == 0) f["kind"] = kinds.Keys.First();
            Controls.Add(Pick(kinds, S(f, "kind"), width, k => { string app = S(_f, "app"); foreach (var x in _f.Select(x => x.Key).ToList()) _f.Remove(x); _f["kind"] = k; if (k.StartsWith("app_") && app.Length > 0) _f["app"] = app; Fill(); _changed(); }));
            Controls.Add(_fields); Controls.Add(_now);
            _t.Tick += (s, e) => Look(); Fill();
            _t.Start();
        }
        protected override void Dispose(bool d) { if (d) _t.Dispose(); base.Dispose(d); }

        void Field(string k, string label, string hint, bool multi = false)
        {
            _fields.Controls.Add(Cap(label, _w));
            var t = Box(S(_f, k), hint, _w);
            if (multi) { t.Multiline = true; t.Height = T.Dpi(54); t.AcceptsReturn = true; t.Text = t.Text.Replace("\n", "\r\n"); }
            t.TextChanged += (s, e) => { string v = t.Text.Replace("\r\n", "\n"); if (v.Trim().Length == 0) _f.Remove(k); else _f[k] = v.Trim(); _now.Text = ""; _changed(); };
            _fields.Controls.Add(t);
        }
        void Fill()
        {
            _fields.SuspendLayout();
            foreach (Control c in _fields.Controls.Cast<Control>().ToList()) c.Dispose();
            switch (S(_f, "kind"))
            {
                case "app_mute" or "app_run" or "app_front": Field("app", "앱 (실행 파일 이름)", "discord · obs64 · chrome"); break;
                case "volume": Field("min", "볼륨 (0~100)", "50"); break;
                case "time": Field("after", "부터", "18:00"); Field("before", "까지", "23:00"); break;
                case "http": Field("url", "주소", "http://homeassistant.local:8123/api/states/light.desk"); Field("headers", "헤더 (선택, 한 줄에 '이름: 값')", "Authorization: Bearer …", true); Text(true); Field("every", "확인 간격 (초, 5 이상)", "10"); break;
                case "file": Field("path", "파일 (PC 의 전체 경로)", @"C:\Work\build.log"); Text(false); break;
                case "run": _fields.Controls.Add(Cap("이 버튼이 실행한 흐름이나 '끝날 때까지 기다리는 명령' 의 결과입니다. 하는 중 · 끝남 · 실패를 보여 줍니다.", _w)); break;
            }
            void Text(bool web)
            {
                _fields.Controls.Add(Cap(web ? "답에 이 글자가 있으면 (비우면 답이 오기만 하면 켜짐)" : "파일 끝부분에 이 글자가 있으면 (비우면 파일이 있기만 하면 켜짐)", _w));
                Field("on", "켜짐", web ? "\"state\":\"on\"" : "BUILD OK"); Field("busy", "하는 중", web ? "in_progress" : "BUILDING"); Field("bad", "문제", web ? "failure" : "FAILED");
            }
            _fields.ResumeLayout(); _now.Text = ""; Look();
        }
        async void Look()
        {
            if (_busy || S(_f, "kind") is "run") return;
            _busy = true;
            try
            {
                var s = await StateWatch.Check(_f.DeepClone());
                if (IsDisposed) return;
                (_now.Text, _now.ForeColor) = s.S switch
                {
                    "on" => ("● 지금: 맞음", T.Cur.Dark ? Color.MediumSeaGreen : Color.SeaGreen), "off" => ("● 지금: 아님", T.Cur.SubText), "busy" => ("● 지금: 하는 중", Color.DarkOrange),
                    "bad" => ("● 지금: 문제", Color.IndianRed), _ => ("● 지금은 알 수 없음 (앱이 꺼져 있거나 이름이 다름)", T.Cur.SubText)
                };
                if (s.S == "bad" && s.T.Length > 0) _now.Text += "  " + s.T;
            }
            catch { }
            finally { _busy = false; }
        }
    }

    // ───────── 흐름 ─────────

    /// <summary>단계 목록: 가지가 있는 나무. 한 단계씩 시험하면 단계마다 결과가 붙는다</summary>
    public sealed class FlowBox : Panel
    {
        sealed record Spot(JsonArray List, int Index, string Path);
        public JsonArray Steps;
        readonly TreeView _tree; readonly TextBox _json; readonly FlowLayoutPanel _bar, _run; readonly Label _msg;
        readonly System.Windows.Forms.Timer _t = new() { Interval = 200 };
        FlowRun _test; int _shown = -1;
        public bool Raw => _json.Visible;

        public FlowBox(JsonArray steps, int width, int height)
        {
            Steps = steps?.DeepClone().AsArray() ?? new JsonArray();
            Size = new Size(T.Dpi(width), T.Dpi(height)); Margin = Padding.Empty;
            _tree = new TreeView { Dock = DockStyle.Fill, BackColor = T.Cur.Window, ForeColor = T.Cur.Text, BorderStyle = BorderStyle.FixedSingle, HideSelection = false, FullRowSelect = true, ShowLines = true, ItemHeight = Math.Max(24, (int)(T.Cur.Font.Height * 1.5f)) };
            _json = new TextBox { Dock = DockStyle.Fill, Visible = false, Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true, BackColor = T.Cur.Window, ForeColor = T.Cur.Text, Font = new Font("Consolas", Theme.Pt(9.5f)) };
            _bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true }; _run = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
            _msg = new Label { Dock = DockStyle.Bottom, AutoSize = true, MaximumSize = new Size(T.Dpi(width), 0), ForeColor = T.Cur.SubText, Padding = new Padding(0, 4, 0, 2) };
            Controls.Add(_tree); Controls.Add(_json); Controls.Add(_msg); Controls.Add(_bar); Controls.Add(_run); HostWindow.DarkBars(_tree); HostWindow.DarkBars(_json); _tree.BringToFront(); _json.BringToFront();

            var add = Btn("단계 넣기 ▾"); var edit = Btn("편집"); var up = Btn("▲"); var down = Btn("▼"); var del = Btn("지우기"); var raw = Btn("JSON");
            _bar.Controls.AddRange(new Control[] { add, edit, up, down, del, raw });
            var step = Btn("한 단계씩 시험"); var next = Btn("다음 단계"); var go = Btn("끝까지"); var stop = Btn("멈추기");
            _run.Controls.AddRange(new Control[] { step, next, go, stop });
            var menu = new ContextMenuStrip();
            foreach (var (k, name) in new[] { ("action", "동작…"), ("delay", "잠깐 기다리기"), ("wait", "될 때까지 기다리기"), ("if", "조건 (맞으면 · 아니면)"), ("repeat", "반복"), ("stop", "여기서 끝") }) menu.Items.Add(I18n.T(name), null, (s, e) => Add(k));
            add.Click += (s, e) => menu.Show(add, new Point(0, add.Height));
            edit.Click += (s, e) => EditSel(); _tree.NodeMouseDoubleClick += (s, e) => EditSel();
            _tree.BeforeCollapse += (s, e) => e.Cancel = true;   // 가지는 늘 펼쳐 둔다 (두 번 누르기 = 편집)
            _tree.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) { Remove(); e.Handled = true; } else if (e.KeyCode == Keys.Enter) { EditSel(); e.Handled = true; } else if (e.Alt && e.KeyCode is Keys.Up or Keys.Down && e.Alt) { Move(e.KeyCode == Keys.Up ? -1 : 1); e.Handled = true; } };
            up.Click += (s, e) => Move(-1); down.Click += (s, e) => Move(1); del.Click += (s, e) => Remove();
            raw.Click += (s, e) =>
            {
                if (_json.Visible) { if (!Read(out var err)) { _msg.Text = err; return; } _json.Visible = false; Fill(); }
                else { _json.Text = Steps.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }); _json.Visible = true; }
                raw.Text = _json.Visible ? "목록" : "JSON"; foreach (Control c in new Control[] { add, edit, up, down, del }) c.Enabled = !_json.Visible;
            };
            step.Click += (s, e) => { if (!Read(out var err)) { _msg.Text = err; return; } if (Steps.Count == 0) return; _test?.Stop(); _test = FlowRuns.Test(Steps, (a, ct) => Program.Deck.Run(a, 0, ct)); _shown = -1; };
            next.Click += (s, e) => _test?.Next(); go.Click += (s, e) => _test?.Go(); stop.Click += (s, e) => _test?.Stop();
            _t.Tick += (s, e) =>
            {
                bool on = _test?.Alive == true, wait = _test?.State == "paused";
                step.Enabled = !on; next.Enabled = go.Enabled = wait; stop.Enabled = on; _bar.Enabled = !on;
                if (_test == null) return;
                var v = JsonSerializer.SerializeToNode(_test.View()); int h = HashCode.Combine(v["trace"].AsArray().Count, (string)v["state"], (string)v["at"]);
                if (h == _shown) return; _shown = h; Fill(v);
                _msg.ForeColor = (string)v["state"] == "bad" ? Color.IndianRed : T.Cur.SubText;
                _msg.Text = (string)v["state"] switch { "paused" => "다음 단계를 누르면 표시한 단계를 실행합니다", "running" => "실행 중…", _ => (string)v["message"] };
            };
            _t.Start(); Fill();
        }
        protected override void Dispose(bool d) { if (d) { _t.Dispose(); _test?.Stop(); } base.Dispose(d); }

        /// <summary>JSON 으로 보고 있으면 그 글자를 단계로</summary>
        public bool Read(out string error)
        {
            error = null; if (!_json.Visible) return true;
            try { Steps = JsonNode.Parse(_json.Text) as JsonArray ?? throw new FormatException(I18n.T("배열이 아닙니다")); return true; }
            catch (Exception ex) { error = I18n.T("매크로 JSON 오류: ") + ex.Message; return false; }
        }

        void Fill(JsonNode run = null)
        {
            string keep = run != null ? (string)run["at"] : (_tree.SelectedNode?.Tag as Spot)?.Path;
            var trace = new Dictionary<string, JsonNode>(); foreach (var t in run?["trace"] as JsonArray ?? new JsonArray()) trace[(string)t["at"]] = t;
            bool alive = (string)run?["state"] is "paused" or "running"; TreeNode sel = null;
            void Walk(TreeNodeCollection to, JsonArray list, string path)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] is not JsonObject s) continue; string here = path + i;
                    var n = new TreeNode(StepText(s)) { Tag = new Spot(list, i, here) };
                    if (trace.TryGetValue(here, out var t)) { bool ok = (bool)t["ok"]; n.Text += (ok ? "   ✓ " : "   ✕ ") + I18n.T((string)t["text"] ?? ""); n.ForeColor = ok ? (T.Cur.Dark ? Color.MediumSeaGreen : Color.SeaGreen) : Color.IndianRed; }
                    to.Add(n); if (here == keep) sel = n;
                    void Branch(string key, string name)
                    {
                        if (s[key] is not JsonArray sub) s[key] = sub = new JsonArray();
                        var b = n; if (name != null) { b = new TreeNode(I18n.T(name)) { ForeColor = T.Cur.SubText, Tag = new Spot(sub, -1, here + "." + key) }; n.Nodes.Add(b); if (here + "." + key == keep) sel = b; }
                        Walk(b.Nodes, sub, here + "." + key + ".");
                    }
                    switch (S(s, "type")) { case "if": Branch("then", "맞으면"); Branch("else", "아니면"); break; case "repeat": Branch("steps", "반복할 단계"); break; case "macro": Branch("steps", null); break; }
                }
            }
            _tree.BeginUpdate(); _tree.Nodes.Clear(); Walk(_tree.Nodes, Steps, ""); _tree.ExpandAll(); _tree.EndUpdate();
            if (sel != null && (run == null || alive)) { _tree.SelectedNode = sel; sel.EnsureVisible(); }
            if (run == null) { _msg.ForeColor = T.Cur.SubText; _msg.Text = Steps.Count == 0 ? "아직 단계가 없습니다. 단계 넣기를 눌러 보세요" : Steps.Any(FlowRun.IsFlow) ? "버튼을 누르면 뒤에서 이어서 돌아갑니다. 도는 동안 다시 누르면 멈춥니다" : ""; }
        }
        Spot Sel => _tree.SelectedNode?.Tag as Spot;

        void Add(string kind)
        {
            JsonObject s = kind switch
            {
                "action" => ActionDialog.Edit(FindForm(), new JsonObject { ["type"] = "hotkey" }), "delay" => new() { ["type"] = "delay", ["ms"] = 500 },
                "wait" => new() { ["type"] = "wait", ["from"] = new JsonObject { ["kind"] = "app_run" }, ["is"] = "on", ["sec"] = 30 },
                "if" => new() { ["type"] = "if", ["from"] = new JsonObject { ["kind"] = "mic" }, ["is"] = "on", ["then"] = new JsonArray(), ["else"] = new JsonArray() },
                "repeat" => new() { ["type"] = "repeat", ["times"] = 3, ["steps"] = new JsonArray() }, _ => new() { ["type"] = "stop" }
            };
            if (s != null && kind is not ("action" or "stop")) s = StepForm(FindForm(), s);
            if (s == null) return;
            // 가지를 골랐으면 그 안에, 단계를 골랐으면 그 다음에
            var at = Sel; var list = at?.List ?? Steps; int i = at == null ? list.Count : at.Index < 0 ? list.Count : at.Index + 1;
            list.Insert(i, s); _test = null; Fill();
            foreach (TreeNode n in All(_tree.Nodes)) if (n.Tag is Spot p && p.List == list && p.Index == i) { _tree.SelectedNode = n; break; }
        }
        static IEnumerable<TreeNode> All(TreeNodeCollection c) { foreach (TreeNode n in c) { yield return n; foreach (var x in All(n.Nodes)) yield return x; } }
        void EditSel()
        {
            var at = Sel; if (at == null || at.Index < 0 || _test?.Alive == true) return;
            var s = at.List[at.Index].AsObject(); string t = S(s, "type"); if (t is "macro" or "stop") return;
            var r = t is "delay" or "wait" or "if" or "repeat" ? StepForm(FindForm(), s) : ActionDialog.Edit(FindForm(), s.DeepClone().AsObject());
            if (r != null) { at.List[at.Index] = r; _test = null; Fill(); }
        }
        void Move(int d)
        {
            var at = Sel; if (at == null || at.Index < 0 || at.Index + d < 0 || at.Index + d >= at.List.Count) return;
            var n = at.List[at.Index]; at.List.RemoveAt(at.Index); at.List.Insert(at.Index + d, n); _test = null; Fill();
            foreach (TreeNode x in All(_tree.Nodes)) if (x.Tag is Spot p && p.List == at.List && p.Index == at.Index + d) { _tree.SelectedNode = x; break; }
        }
        void Remove() { var at = Sel; if (at == null || at.Index < 0 || _test?.Alive == true) return; at.List.RemoveAt(at.Index); _test = null; Fill(); }
    }

    /// <summary>기다리기 · 조건 · 반복 단계의 칸</summary>
    public static JsonObject StepForm(IWin32Window owner, JsonObject s)
    {
        s = s.DeepClone().AsObject(); string t = S(s, "type"); const int W = 400;
        using var f = Form(t switch { "delay" => "잠깐 기다리기", "wait" => "될 때까지 기다리기", "if" => "조건", _ => "반복" }, 470, t == "delay" ? 220 : 560);
        var body = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true }; HostWindow.DarkBars(body); f.Controls.Add(body); var (ok, _) = OkRow(f); f.Padding = new Padding(14, f.Padding.Top + 6, 14, 12); body.BringToFront();
        void Num(string k, string label, int min, int max, int def)
        {
            body.Controls.Add(Cap(label, W)); var n = new NumericUpDown { Minimum = min, Maximum = max, Width = T.Dpi(120), Value = Math.Clamp(I(s, k, def), min, max), BackColor = T.Cur.Window, ForeColor = T.Cur.Text, BorderStyle = BorderStyle.FixedSingle };
            s[k] = (int)n.Value; n.ValueChanged += (a, e) => s[k] = (int)n.Value; body.Controls.Add(n);
        }
        void Build()
        {
            foreach (Control c in body.Controls.Cast<Control>().ToList()) c.Dispose();
            if (t == "delay") { Num("ms", "기다릴 시간 (ms, 1000 = 1초)", 0, 3_600_000, 500); return; }
            bool cond = t != "repeat" || s["from"] is JsonObject;
            if (t == "repeat") body.Controls.Add(Pick(new Dictionary<string, string> { ["n"] = "정한 횟수만큼", ["c"] = "그 상태인 동안" }, cond ? "c" : "n", W, k => { if (k == "c") { s["from"] = new JsonObject { ["kind"] = "mic" }; s["times"] = 1000; } else { s.Remove("from"); s.Remove("is"); s["times"] = 3; } f.BeginInvoke(Build); }));
            if (cond)
            {
                if (s["from"] is not JsonObject from) s["from"] = from = new JsonObject();
                body.Controls.Add(new StateBox(from, CondKinds, W, () => { })); body.Controls.Add(Cap("이 상태일 때", W)); body.Controls.Add(Pick(Words, S(s, "is", "on"), W, k => s["is"] = k));
            }
            if (t == "repeat") Num("times", cond ? "많아도 이만큼 (1~1000)" : "횟수 (1~1000)", 1, 1000, cond ? 1000 : 3);
            if (t == "wait") { Num("sec", "가장 오래 (초, 3600 까지)", 1, 3600, 30); body.Controls.Add(Cap("그때까지 안 되면", W)); body.Controls.Add(Pick(new Dictionary<string, string> { ["stop"] = "멈추고 알려 주기", ["go"] = "그냥 다음 단계로" }, S(s, "fail", "stop"), W, k => s["fail"] = k)); }
        }
        Build();
        ok.Click += (a, e) => { if (S(s["from"], "kind").StartsWith("app_") && S(s["from"], "app").Length == 0) { I18n.Box(f, "앱 이름을 적으세요 (예: spotify.exe)"); f.DialogResult = DialogResult.None; } };
        return f.ShowDialog(owner) == DialogResult.OK ? s : null;
    }

    // ───────── 화면 조각 ─────────

    /// <summary>창을 고르고 그림 위에서 끌어 네모를 정한다</summary>
    public static JsonObject PickPiece(IWin32Window owner, JsonObject old)
    {
        using var f = new PieceForm(old); return f.ShowDialog(owner) == DialogResult.OK ? f.Result : null;
    }
    internal sealed class PieceForm : ThemedForm
    {
        public JsonObject Result;
        readonly ComboBox _win = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = T.Dpi(520), BackColor = T.Cur.Surface2, ForeColor = T.Cur.Text, FlatStyle = FlatStyle.Flat, Margin = new Padding(0, 6, 8, 3) };
        readonly Canvas _c = new() { Dock = DockStyle.Fill };
        readonly List<JsonNode> _list = new();
        readonly Label _size = new() { AutoSize = true, Margin = new Padding(8, 10, 8, 0) };
        sealed class Canvas : Panel
        {
            public Image Img; public RectangleF Sel; public Action Changed; PointF _a; int _mode; RectangleF _s0;
            public Canvas() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); BackColor = Color.FromArgb(24, 24, 28); }
            public RectangleF At() { if (Img == null) return RectangleF.Empty; float k = Math.Min((Width - 20f) / Img.Width, (Height - 20f) / Img.Height); return new((Width - Img.Width * k) / 2, (Height - Img.Height * k) / 2, Img.Width * k, Img.Height * k); }
            PointF P(Point p) { var r = At(); return new(Math.Clamp((p.X - r.X) / r.Width, 0, 1) * Img.Width, Math.Clamp((p.Y - r.Y) / r.Height, 0, 1) * Img.Height); }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (Img == null) return; var p = P(e.Location); _s0 = Sel; _mode = 1; _a = p; float near = 14 * Img.Width / At().Width;
                if (!Sel.IsEmpty)
                {
                    var cs = new[] { (new PointF(Sel.Left, Sel.Top), new PointF(Sel.Right, Sel.Bottom)), (new PointF(Sel.Right, Sel.Top), new PointF(Sel.Left, Sel.Bottom)), (new PointF(Sel.Left, Sel.Bottom), new PointF(Sel.Right, Sel.Top)), (new PointF(Sel.Right, Sel.Bottom), new PointF(Sel.Left, Sel.Top)) };
                    foreach (var (c, o) in cs) if (Math.Abs(c.X - p.X) < near && Math.Abs(c.Y - p.Y) < near) { _a = o; return; }
                    if (Sel.Contains(p)) _mode = 2;
                }
            }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (Img == null || _mode == 0) return; var p = P(e.Location);
                Sel = _mode == 2 ? new(Math.Clamp(_s0.X + p.X - _a.X, 0, Img.Width - _s0.Width), Math.Clamp(_s0.Y + p.Y - _a.Y, 0, Img.Height - _s0.Height), _s0.Width, _s0.Height) : RectangleF.FromLTRB(Math.Min(_a.X, p.X), Math.Min(_a.Y, p.Y), Math.Max(_a.X, p.X), Math.Max(_a.Y, p.Y));
                Invalidate(); Changed?.Invoke();
            }
            protected override void OnMouseUp(MouseEventArgs e) { _mode = 0; if (Sel.Width < 8 || Sel.Height < 8) Sel = _s0; Invalidate(); Changed?.Invoke(); }
            protected override void OnPaint(PaintEventArgs e)
            {
                if (Img == null) return; var g = e.Graphics; var r = At(); g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear; g.DrawImage(Img, r); if (Sel.IsEmpty) return;
                float k = r.Width / Img.Width; var s = new RectangleF(r.X + Sel.X * k, r.Y + Sel.Y * k, Sel.Width * k, Sel.Height * k);
                using var dim = new SolidBrush(Color.FromArgb(150, 0, 0, 0)); using var rg = new Region(r); rg.Exclude(s); g.FillRegion(dim, rg);
                using var pen = new Pen(Color.White, 2); g.DrawRectangle(pen, s.X, s.Y, s.Width, s.Height); using var br = new SolidBrush(T.Cur.Accent);
                foreach (var p in new[] { new PointF(s.Left, s.Top), new PointF(s.Right, s.Top), new PointF(s.Left, s.Bottom), new PointF(s.Right, s.Bottom) }) { g.FillEllipse(br, p.X - 6, p.Y - 6, 12, 12); g.DrawEllipse(pen, p.X - 6, p.Y - 6, 12, 12); }
            }
        }
        public PieceForm(JsonObject old)
        {
            Text = "화면 조각 고르기"; ShowInTaskbar = false; MinimizeBox = false; StartPosition = FormStartPosition.CenterParent; Font = new Font(Theme.UiFamily(), Theme.Pt(9.5f));
            Size = Fit(1060, 760);
            var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10, 4, 10, 4) }; var again = Btn("다시 찍기"); top.Controls.Add(_win); top.Controls.Add(again); top.Controls.Add(Cap("보여 줄 곳을 끌어서 고르세요. 모서리를 끌면 크기, 안쪽을 끌면 자리가 바뀝니다", 900));
            Controls.Add(_c); Controls.Add(top); var (ok, row) = OkRow(this); row.Padding = new Padding(10, 6, 10, 8); row.Controls.Add(_size); _c.BringToFront(); ok.Enabled = false;
            foreach (var w in JsonSerializer.SerializeToNode(ScreenStream.Windows()).AsArray())
                if ((bool?)w["minimized"] != true) { _list.Add(w.DeepClone()); string t = (string)w["title"]; _win.Items.Add((string)w["exe"] + "  ·  " + (t.Length > 60 ? t[..60] + "…" : t)); }
            _c.Changed = () => { ok.Enabled = !_c.Sel.IsEmpty; _size.Text = _c.Sel.IsEmpty ? "" : $"{_c.Sel.Width:0} × {_c.Sel.Height:0}"; };
            _win.SelectedIndexChanged += (s, e) => { _c.Sel = RectangleF.Empty; _c.Changed(); Take(); }; again.Click += (s, e) => Take();
            if (_list.Count > 0) _win.SelectedIndex = Math.Max(0, _list.FindIndex(w => ((string)w["exe"] ?? "").Equals(S(old, "app"), StringComparison.OrdinalIgnoreCase)));
            if (old != null && _c.Img != null && _win.SelectedIndex >= 0 && ((string)_list[_win.SelectedIndex]["exe"] ?? "").Equals(S(old, "app"), StringComparison.OrdinalIgnoreCase)) { _c.Sel = DeckPiece.Place(old, _c.Img.Width, _c.Img.Height); _c.Changed(); }
            ok.Click += (s, e) =>
            {
                Result = old?.DeepClone().AsObject() ?? new JsonObject { ["sec"] = 2 }; var r = Rectangle.Round(_c.Sel); Result["app"] = (string)_list[_win.SelectedIndex]["exe"];
                foreach (var (k, v) in new[] { ("x", r.X), ("y", r.Y), ("w", r.Width), ("h", r.Height), ("ww", _c.Img.Width), ("wh", _c.Img.Height) }) Result[k] = v;
            };
        }
        /// <summary>스크린샷 · 시험용: 미리 고른 네모</summary>
        internal void Demo(RectangleF s) { _c.Sel = s; _c.Changed(); _c.Invalidate(); }
        void Take()
        {
            if (_win.SelectedIndex < 0) return;
            try { var (jpg, w, h) = DeckPiece.Whole((long)_list[_win.SelectedIndex]["hwnd"], 4000); _c.Img?.Dispose(); _c.Img = Image.FromStream(new MemoryStream(jpg)); if (_c.Img.Width != w) { var b = new Bitmap(_c.Img, w, h); _c.Img.Dispose(); _c.Img = b; } }
            catch (Exception ex) { _c.Img = null; _size.Text = I18n.T(ex.Message); }
            _c.Invalidate();
        }
        protected override void Dispose(bool d) { if (d) _c.Img?.Dispose(); base.Dispose(d); }
    }

    // ───────── 상황 규칙 ─────────

    public static string RuleText(JsonNode deck, JsonNode r)
    {
        var l = new List<string>(); static string J(JsonNode a) => string.Join(", ", (a as JsonArray ?? new()).Select(x => x?.ToString()));
        if (J(r["apps"]).Length > 0) l.Add(J(r["apps"]).Replace(".exe", ""));
        if (S(r, "from").Length + S(r, "to").Length > 0) l.Add(S(r, "from", "00:00") + "–" + S(r, "to", "24:00"));
        if (S(r, "days").Length is > 0 and < 7) l.Add(WhyText(DeckRules.DayText(S(r, "days"))));
        if (J(r["device"]).Length > 0) l.Add(J(r["device"]));
        string page = (deck["pages"] as JsonArray)?.FirstOrDefault(p => S(p, "id") == S(r, "page"))?["name"]?.ToString() ?? I18n.T("없어진 페이지");
        return page + "   ←   " + (l.Count > 0 ? string.Join(" · ", l) : I18n.T("늘"));
    }
    /// <summary>'월·수' 처럼 이어 붙인 요일은 하나씩 옮긴다</summary>
    public static string WhyText(string s) => s.Contains('·') && s.All(c => c == '·' || "월화수목금토일".Contains(c)) ? string.Join("·", s.Split('·').Select(I18n.T)) : I18n.T(s);

    public static bool EditRules(IWin32Window owner, JsonObject doc) { using var f = RulesForm(doc, out var apply); if (f.ShowDialog(owner) != DialogResult.OK) return false; apply(); return true; }
    internal static ThemedForm RulesForm(JsonObject doc, out Action apply)
    {
        var f = Form("상황 덱", 620, 520);
        var rules = (doc["rules"] as JsonArray ?? new()).DeepClone().AsArray();
        var on = new CheckBox { Text = "상황에 맞는 페이지로 바꾸고 까닭을 보여 주기", Checked = (bool?)doc["rulesOn"] == true, AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(0, 4, 0, 4) };
        var info = Cap("PC 의 앞 창, 시간, 기기에 맞는 규칙을 위에서부터 찾습니다. 조건을 비운 규칙은 늘 맞으므로 맨 아래에 두세요.", 570); info.Dock = DockStyle.Top;
        var list = new ListBox { Dock = DockStyle.Fill, BackColor = TCard.CardFill, ForeColor = T.Cur.Text, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false, ItemHeight = T.Dpi(28), DrawMode = DrawMode.OwnerDrawFixed };
        var now = Cap("", 570); now.Dock = DockStyle.Bottom; var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        var add = Btn("규칙 넣기"); var ed = Btn("편집"); var up = Btn("▲"); var down = Btn("▼"); var del = Btn("지우기"); bar.Controls.AddRange(new Control[] { add, ed, up, down, del });
        f.Controls.Add(list); f.Controls.Add(info); f.Controls.Add(on); f.Controls.Add(now); f.Controls.Add(bar); OkRow(f); f.Padding = new Padding(16, f.Padding.Top + 8, 16, 12); list.BringToFront();
        HostWindow.DarkBars(list); string hit = null;
        list.DrawItem += (s, e) =>
        {
            if (e.Index < 0 || e.Index >= rules.Count) return; bool sel = (e.State & DrawItemState.Selected) != 0, h = S(rules[e.Index], "id") == hit;
            using var b = new SolidBrush(sel ? T.Cur.Surface2 : TCard.CardFill); e.Graphics.FillRectangle(b, e.Bounds); if (h) { using var a = new SolidBrush(T.Cur.Accent); e.Graphics.FillRectangle(a, e.Bounds.X, e.Bounds.Y + 3, 4, e.Bounds.Height - 6); }
            TextRenderer.DrawText(e.Graphics, RuleText(doc, rules[e.Index]) + (h ? "   " + I18n.T("지금 맞음") : ""), list.Font, new Rectangle(e.Bounds.X + 10, e.Bounds.Y, e.Bounds.Width - 12, e.Bounds.Height), T.Cur.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };
        void Fill(int sel) { list.Items.Clear(); foreach (var _ in rules) list.Items.Add(""); if (sel >= 0 && sel < rules.Count) list.SelectedIndex = sel; }
        void Move(int d) { int i = list.SelectedIndex; if (i < 0 || i + d < 0 || i + d >= rules.Count) return; var n = rules[i]; rules.RemoveAt(i); rules.Insert(i + d, n); Fill(i + d); }
        void Edit() { int i = list.SelectedIndex; if (i < 0) return; var r = RuleForm(f, doc, rules[i].AsObject()); if (r != null) { rules[i] = r; Fill(i); } }
        add.Click += (s, e) => { var r = RuleForm(f, doc, new JsonObject { ["id"] = "r" + DateTime.Now.Ticks.ToString("x"), ["page"] = S(doc["pages"]?[0], "id") }); if (r != null) { rules.Add(r); on.Checked = true; Fill(rules.Count - 1); } };
        ed.Click += (s, e) => Edit(); list.DoubleClick += (s, e) => Edit(); up.Click += (s, e) => Move(-1); down.Click += (s, e) => Move(1); del.Click += (s, e) => { int i = list.SelectedIndex; if (i >= 0) { rules.RemoveAt(i); Fill(Math.Min(i, rules.Count - 1)); } };
        var t = new System.Windows.Forms.Timer { Interval = 1000 }; f.Disposed += (s, e) => t.Dispose();
        void Now()
        {
            string exe = (string)JsonSerializer.SerializeToNode(Deck.Foreground())?["exe"] ?? ""; var h = DeckRules.Pick(new JsonObject { ["pages"] = doc["pages"].DeepClone(), ["rulesOn"] = true, ["rules"] = rules.DeepClone() }, exe, DateTime.Now, "");
            if (h?.Key != hit) { hit = h?.Key; list.Invalidate(); } now.Text = I18n.T("지금 PC 앞 창: ") + (exe.Length > 0 ? exe : "—");
        }
        t.Tick += (s, e) => Now(); t.Start(); Fill(rules.Count > 0 ? 0 : -1); Now();
        apply = () => { if (rules.Count == 0) { doc.Remove("rules"); doc.Remove("rulesOn"); } else { doc["rules"] = rules.DeepClone(); doc["rulesOn"] = on.Checked; } };
        return f;
    }
    static JsonObject RuleForm(IWin32Window owner, JsonObject doc, JsonObject r)
    {
        r = r.DeepClone().AsObject(); const int W = 400; using var f = Form("규칙", 470, 540); static string J(JsonNode a) => string.Join(", ", (a as JsonArray ?? new()).Select(x => x?.ToString()));
        var b = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true }; HostWindow.DarkBars(b); f.Controls.Add(b); var (ok, _) = OkRow(f); f.Padding = new Padding(16, f.Padding.Top + 6, 16, 12); b.BringToFront();
        TextBox Row(string l, string v, string hint) { b.Controls.Add(Cap(l, W)); var t = Box(v, hint, W); b.Controls.Add(t); return t; }
        b.Controls.Add(Cap("열 페이지", W)); b.Controls.Add(Pick(doc["pages"].AsArray().ToDictionary(p => S(p, "id"), p => S(p, "name", "?")), S(r, "page"), W, k => r["page"] = k, false));
        var apps = Row("PC 앞 창의 프로그램 (선택)", J(r["apps"]), "예: chrome.exe, obs64.exe"); var from = Row("시간 (선택): 부터", S(r, "from"), "18:00"); var to = Row("까지", S(r, "to"), "23:00");
        b.Controls.Add(Cap("요일", W)); var days = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty }; string d0 = S(r, "days", "1234567");
        var boxes = Enumerable.Range(0, 7).Select(i => new CheckBox { Text = I18n.T("월화수목금토일"[i].ToString()), AutoSize = true, Checked = d0.Contains((char)('1' + i)), Margin = new Padding(0, 2, 8, 2) }).ToArray(); days.Controls.AddRange(boxes); b.Controls.Add(days);
        var dev = Row("이 기기에서만 (선택, 쉼표로 구분)", J(r["device"]), "");
        var seen = DeckStore.Devices().Select(x => x.Device).ToList(); if (seen.Count > 0) b.Controls.Add(Cap(I18n.T("지금 쓰는 기기: ") + string.Join(", ", seen), W));
        ok.Click += (s, e) =>
        {
            string bad = new[] { from, to }.Any(x => x.Text.Trim().Length > 0 && DeckRules.Minutes(x.Text) < 0) ? "시각은 18:00 처럼 적으세요" : boxes.All(x => !x.Checked) ? "요일을 하나 이상 고르세요" : null;
            if (bad != null) { I18n.Box(f, bad); f.DialogResult = DialogResult.None; return; }
            JsonArray L(string v) => new(v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => (JsonNode)x).ToArray());
            foreach (var k in new[] { "apps", "from", "to", "days", "device" }) r.Remove(k);
            if (L(apps.Text).Count > 0) r["apps"] = L(apps.Text); if (from.Text.Trim().Length > 0) r["from"] = from.Text.Trim(); if (to.Text.Trim().Length > 0) r["to"] = to.Text.Trim(); if (L(dev.Text).Count > 0) r["device"] = L(dev.Text);
            if (boxes.Any(x => !x.Checked)) r["days"] = string.Concat(boxes.Select((x, i) => x.Checked ? (i + 1).ToString() : ""));
        };
        return f.ShowDialog(owner) == DialogResult.OK ? r : null;
    }

    // ───────── 기록 · 비교 ─────────

    /// <summary>예전 때나 다른 프리셋과 편집 중인 덱의 다른 점. 고른 것만 또는 모두 되돌린 덱을 돌려준다 (저장은 편집 창에서)</summary>
    public static JsonObject History(IWin32Window owner, Deck deck, JsonObject doc) { using var f = HistoryForm(deck, doc, out var result); return f.ShowDialog(owner) == DialogResult.OK ? result() : null; }
    internal static ThemedForm HistoryForm(Deck deck, JsonObject doc, out Func<JsonObject> result)
    {
        var f = Form("편집 기록 · 비교", 900, 580); JsonObject got = null; JsonNode old = null; List<DeckDiff.Change> ch = new();
        ListView Lv(params (string, int)[] cols) { var l = new ListView { View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, HeaderStyle = ColumnHeaderStyle.None, Dock = DockStyle.Fill, BackColor = TCard.CardFill, ForeColor = T.Cur.Text, BorderStyle = BorderStyle.FixedSingle, ShowItemToolTips = true }; foreach (var (n, w) in cols) l.Columns.Add(n, T.Dpi(w)); HostWindow.DarkBars(l); return l; }
        var left = Lv(("", 215), ("", 115)); var right = Lv(("", 50), ("", 170), ("", 265)); right.MultiSelect = true;
        var lp = new Panel { Dock = DockStyle.Left, Width = T.Dpi(360), Padding = new Padding(0, 0, 12, 0) }; lp.Controls.Add(left);
        var head = Cap("왼쪽에서 비교할 때를 고르면 지금과 다른 점이 나옵니다", 850); head.Dock = DockStyle.Top; head.Padding = new Padding(0, 0, 0, 6);
        var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) }; var no = Btn("닫기"); no.DialogResult = DialogResult.Cancel; var all = Btn("모두 이때처럼"); var one = Btn("고른 것만 되돌리기"); row.Controls.AddRange(new Control[] { no, all, one }); f.CancelButton = no; all.Enabled = one.Enabled = false;
        f.Controls.Add(right); f.Controls.Add(lp); f.Controls.Add(head); f.Controls.Add(row); f.Padding = new Padding(16, f.Padding.Top + 8, 16, 12); right.BringToFront();
        foreach (var h in deck.History.List()) left.Items.Add(new ListViewItem(new[] { I18n.T(h.Text), h.At.ToLocalTime().ToString(h.At.ToLocalTime().Date == DateTime.Today ? "HH:mm" : "MM-dd HH:mm") + (h.By.Length > 0 ? " · " + h.By : "") }) { Tag = (Func<JsonNode>)(() => deck.History.Deck(h.Id)) });
        foreach (var n in DeckStore.Names().Where(n => !n.Equals(deck.Profile, StringComparison.OrdinalIgnoreCase))) left.Items.Add(new ListViewItem(new[] { I18n.T(DeckStore.Label(n)), I18n.T("프리셋") }) { ForeColor = T.Cur.Accent, Tag = (Func<JsonNode>)(() => JsonNode.Parse(DeckStore.Get(n).Json)) });
        if (left.Items.Count == 0) head.Text = "아직 고친 적이 없습니다. 덱을 고칠 때마다 바로 앞 모습이 여기에 남습니다.";
        left.SelectedIndexChanged += (s, e) =>
        {
            right.Items.Clear(); all.Enabled = one.Enabled = false; if (left.SelectedItems.Count == 0) return;
            try { old = ((Func<JsonNode>)left.SelectedItems[0].Tag)(); ch = DeckDiff.Compare(old, doc); } catch (Exception ex) { head.Text = ex.Message; return; }
            foreach (var c in ch)
            {
                string w = c.What switch { "added" or "page_added" => "넣음", "removed" or "page_removed" => "지움", "moved" => "옮김", _ => "바꿈" };
                right.Items.Add(new ListViewItem(new[] { I18n.T(w), I18n.T(c.Label), string.Join(" · ", new[] { c.Page == c.Label ? "" : c.Page, string.Join(", ", c.Detail.Split(", ").Select(I18n.T)) }.Where(x => x.Length > 0)) }) { UseItemStyleForSubItems = false, ForeColor = w == "넣음" ? (T.Cur.Dark ? Color.MediumSeaGreen : Color.SeaGreen) : w == "지움" ? Color.IndianRed : T.Cur.Accent });
            }
            foreach (ListViewItem i in right.Items) foreach (ListViewItem.ListViewSubItem x in i.SubItems) if (x != i.SubItems[0]) x.ForeColor = T.Cur.Text;
            all.Enabled = ch.Count > 0; if (ch.Count == 0) right.Items.Add(new ListViewItem(new[] { "", I18n.T("지금 덱과 같습니다"), "" }));
        };
        right.SelectedIndexChanged += (s, e) => one.Enabled = ch.Count > 0 && right.SelectedItems.Count > 0;
        all.Click += (s, e) => { got = DeckDiff.KeepStates(old, doc).AsObject(); f.DialogResult = DialogResult.OK; };
        one.Click += (s, e) =>
        {
            try { JsonNode d = doc; foreach (int i in right.SelectedIndices) d = DeckDiff.Take(old, d, ch[i].Key); got = d.AsObject(); f.DialogResult = DialogResult.OK; }
            catch (Exception ex) { I18n.Box(f, ex.Message); }
        };
        if (left.Items.Count > 0) f.Shown += (s, e) => left.Items[0].Selected = true;
        result = () => got; return f;
    }
}
