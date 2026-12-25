using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text.Json;
using System.Text.Json.Nodes;

using PcLink.UI;

namespace PcLink;

/// <summary>
/// PC 에서 덱 편집: 페이지(추가/이름/삭제/순서/숨김/자동 전환 프로그램) · 버튼 격자(끌어서 순서 바꾸기) · 버튼 속성 · 동작 편집 · 내보내기/가져오기.
/// 태블릿 앱과 같은 deck.json 을 고친다 (저장하면 태블릿이 몇 초 안에 새로 읽음).
/// </summary>
public sealed class DeckEditor : ThemedForm
{
    static Color Bg => T.Cur.Window; static Color Card => TCard.CardFill; static Color Fg => T.Cur.Text; static Color Sub => T.Cur.SubText; static Color Accent => T.Cur.Accent;
    public static readonly string[] Icons =
    {
        "bolt","replay","timer","screenshot","monitor","desktop","prev","play","pause","next","stop","mute","volup","voldown","mic","micon","headset","speaker",
        "calc","web","copy","paste","cut","lock","unlock","windows","undo","redo","save","macro","folder","folderopen","game","music","chat","power","restart","sleep",
        "star","heart","camera","photo","keyboard","mouse","home","search","settings","terminal","code","bug","cloud","download","upload","mail","phone","calendar",
        "clock","alarm","light","dark","brightness","wifi","bluetooth","battery","print","share","link","edit","delete","add","remove","check","close","refresh",
        "up","down","left","right","fullscreen","zoomin","zoomout","record","live","stream","discord","youtube","spotify","steam","twitch","obs","document","note",
        "chart","cpu","memory","storage","fire","rocket","flag","pin","bookmark","tag","gift","shop","car","travel","coffee","food","pets","sports","fitness",
        "person","group","smile","translate","dictionary","school","work","money","key","shield","eye","eyeoff","back","apps","grid","list","dial","toggle"
    };
    /// <summary>버튼 위에 크게 보여 줄 실시간 값 (폰 · 태블릿 앱이 /api/stats 로 채움)</summary>
    internal static readonly Dictionary<string, string> LiveKinds = new()
    {
        [""] = "없음", ["clock"] = "시계", ["date"] = "날짜", ["cpu"] = "CPU 사용률", ["cputemp"] = "CPU 온도", ["gpu"] = "GPU 사용률", ["gputemp"] = "GPU 온도",
        ["ram"] = "메모리 사용률", ["down"] = "내려받기 속도", ["up"] = "올리기 속도", ["volume"] = "PC 볼륨"
    };
    static readonly Dictionary<string, string> Kinds = new() { ["button"] = "버튼", ["toggle"] = "켜기/끄기", ["dial"] = "회전 다이얼", ["slider"] = "슬라이더", ["folder"] = "폴더", ["empty"] = "빈 칸" };
    static readonly Dictionary<string, string> SliderTargets = new() { ["volume"] = "PC 볼륨", ["app"] = "앱 볼륨", ["mic"] = "마이크 볼륨", ["renow"] = "Rewynd 녹음 믹서", ["steps"] = "단계 (끈 만큼 동작 반복)" };
    /// <summary>편집 중인 프리셋 (기본 = PC 공용)</summary>
    Deck _deck = Program.Deck;
    readonly ComboBox _profile = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = T.Dpi(200), Margin = new Padding(3, 5, 6, 3) };
    readonly Label _profileUsers = new() { AutoSize = true, Margin = new Padding(3, 9, 12, 3) };
    readonly NumericUpDown _tapMs = Num(120, 900), _longMs = Num(200, 2000), _dialDeg = Num(8, 90);

    JsonObject _doc;
    JsonArray Pages => _doc["pages"].AsArray();
    int _page, _sel = -1;
    bool _dirty, _loading;
    JsonNode _base; int _seen;   // 고치기 시작한 덱과 그때의 편집 번호 (폰에서 고친 것을 알아차리고 합치려고)

    readonly ListBox _pages = new() { Dock = DockStyle.Fill, BackColor = Card, ForeColor = Fg, BorderStyle = BorderStyle.None, IntegralHeight = false, Font = new Font(Theme.UiFamily(), Theme.Pt(10f)) };
    readonly CheckBox _pageHidden = new() { Text = "탭에 숨김 (폴더 전용)", AutoSize = true, ForeColor = Fg };
    readonly TextBox _pageApps = new() { Dock = DockStyle.Top, BackColor = Card, ForeColor = Fg, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = I18n.T("예: chrome.exe, obs64.exe") };
    readonly GridPanel _grid;
    readonly Panel _props = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(10) };
    readonly NumericUpDown _cols = Num(2, 10), _rows = Num(0, 10), _labelSize = Num(8, 28), _gap = Num(0, 40), _radius = Num(0, 60);
    readonly CheckBox _auto = new() { Text = "앞 창에 따라 페이지 자동 전환", AutoSize = true, ForeColor = Fg, Margin = new Padding(12, 6, 3, 3) };
    readonly Button _bgBtn = Btn("배경색");
    readonly Label _status = new() { AutoSize = true, ForeColor = Sub, Margin = new Padding(12, 9, 3, 3) };

    static NumericUpDown Num(int min, int max) => new() { Minimum = min, Maximum = max, Width = T.Dpi(54), BackColor = Card, ForeColor = Fg, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(3, 5, 10, 3) };
    static Button Btn(string t) => new() { Text = t, FlatStyle = FlatStyle.Flat, ForeColor = Fg, BackColor = T.Cur.Surface2, AutoSize = true, Margin = new Padding(3) };
    static Label Lbl(string t) => new() { Text = t, AutoSize = true, ForeColor = Sub, Margin = new Padding(3, 8, 2, 3) };

    public DeckEditor()
    {
        Text = "TapDeck · 덱 편집";
        BackColor = Bg; ForeColor = Fg; Font = new Font(Theme.UiFamily(), Theme.Pt(9.5f));
        StartPosition = FormStartPosition.CenterScreen;
        Size = DeckTools.Fit(1280, 800); MinimumSize = DeckTools.Fit(960, 600);   // 작은 화면에서 아래 단추가 화면 밖으로 나가지 않게
        Icon = Owner?.Icon;
        _grid = new GridPanel(this) { Dock = DockStyle.Fill };

        // 위: 덱 설정
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8, 6, 8, 6), BackColor = Card, WrapContents = true };
        // 프리셋 (여러 기기): 기기마다 태블릿에서 어떤 프리셋을 쓸지 고른다
        var profNew = Btn("새 프리셋"); var profDel = Btn("지우기");
        _profileUsers.ForeColor = Sub;
        top.Controls.AddRange(new Control[] { Lbl("프리셋"), _profile, profNew, profDel, _profileUsers });
        top.SetFlowBreak(_profileUsers, true);
        foreach (var n in new[] { _tapMs, _longMs }) { n.Increment = 10; n.Width = T.Dpi(64); }
        top.Controls.AddRange(new Control[] { Lbl("열"), _cols, Lbl("행 (0=스크롤)"), _rows, Lbl("글자 크기"), _labelSize, Lbl("간격"), _gap, Lbl("모서리"), _radius, _bgBtn, _auto,
            Lbl("두·세 번 간격 ms"), _tapMs, Lbl("길게 ms"), _longMs, Lbl("다이얼 한 칸 °"), _dialDeg });
        var rulesBtn = Btn("상황 덱…"); top.Controls.Add(rulesBtn);
        rulesBtn.Click += (s, e) => { if (DeckTools.EditRules(this, _doc)) Dirty(); };
        foreach (var n in new[] { _cols, _rows, _labelSize, _gap, _radius, _tapMs, _longMs, _dialDeg }) n.ValueChanged += (s, e) => { if (_loading) return; ApplyDeckSettings(); };
        FillProfiles();
        _profile.SelectedIndexChanged += (s, e) =>
        {
            if (_loading || _profile.SelectedIndex < 0) return;
            string name = DeckStore.Names()[_profile.SelectedIndex];
            if (name == _deck.Profile) return;
            if (_dirty)
            {
                var r = I18n.Box(this, "저장하지 않은 변경이 있습니다. 저장할까요?", "덱 편집", MessageBoxButtons.YesNoCancel);
                if (r == DialogResult.Yes) Save();
                if (r == DialogResult.Cancel || r == DialogResult.Yes && _dirty) { FillProfiles(); return; }
            }
            _deck = DeckStore.Get(name); _page = 0; LoadDoc(); FillProfiles();
        };
        profNew.Click += (s, e) =>
        {
            var n = Ask("새 프리셋 이름 (지금 덱을 복사)", ""); if (n == null) return;
            try { if (_dirty) Save(); _deck = DeckStore.Create(n, _deck.Profile); _page = 0; LoadDoc(); FillProfiles(); }
            catch (Exception ex) { I18n.Box(this, ex.Message); }
        };
        profDel.Click += (s, e) =>
        {
            if (_deck.Profile.Length == 0) { I18n.Box(this, "PC 공용(기본) 덱은 지울 수 없습니다."); return; }
            if (I18n.Box(this, $"'{_deck.Profile}' 프리셋을 지울까요? 이 프리셋을 쓰던 기기는 PC 공용 덱을 쓰게 됩니다.", "덱 편집", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            try { DeckStore.Delete(_deck.Profile); } catch (Exception ex) { I18n.Box(this, "지우지 못했습니다: " + ex.Message); return; }
            _deck = Program.Deck; _page = 0; LoadDoc(); FillProfiles();
        };
        _auto.CheckedChanged += (s, e) => { if (_loading) return; _doc["autoSwitch"] = _auto.Checked; Dirty(); };
        _bgBtn.Click += (s, e) => { var c = PickColor((string)_doc["background"]); if (c != null) { _doc["background"] = c; Dirty(); _grid.Invalidate(); } };

        // 왼쪽: 페이지
        var left = new Panel { Dock = DockStyle.Left, Width = T.Dpi(230), Padding = new Padding(8), BackColor = Bg };
        var pageBtns = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = true };
        var pAdd = Btn("추가"); var pRen = Btn("이름"); var pDel = Btn("삭제"); var pUp = Btn("▲"); var pDown = Btn("▼");
        pageBtns.Controls.AddRange(new Control[] { pAdd, pRen, pDel, pUp, pDown });
        var pageOpts = new Panel { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        var appsLbl = new Label { Text = "자동 전환 프로그램 (쉼표로 구분)", Dock = DockStyle.Top, ForeColor = Sub, AutoSize = true, MaximumSize = new Size(T.Dpi(214), 0), Padding = new Padding(0, 3, 0, 3) };
        var appsFg = new Button { Text = "지금 앞 창 넣기 (3초 뒤)", Dock = DockStyle.Top, FlatStyle = FlatStyle.Flat, ForeColor = Fg, BackColor = T.Cur.Surface2, AutoSize = true, MaximumSize = new Size(T.Dpi(214), 0), Padding = new Padding(0, 2, 0, 2) };
        _pageHidden.Dock = DockStyle.Top;
        pageOpts.Controls.Add(appsFg); pageOpts.Controls.Add(_pageApps); pageOpts.Controls.Add(appsLbl); pageOpts.Controls.Add(_pageHidden);
        left.Controls.Add(_pages); left.Controls.Add(pageOpts); left.Controls.Add(pageBtns);
        left.Controls.Add(new Label { Text = "페이지", Dock = DockStyle.Top, ForeColor = Sub, AutoSize = true, Padding = new Padding(0, 0, 0, 4) });
        _pages.SelectedIndexChanged += (s, e) => { if (_loading || _pages.SelectedIndex < 0) return; _page = _pages.SelectedIndex; _sel = -1; LoadPage(); };
        pAdd.Click += (s, e) => { Pages.Add(new JsonObject { ["id"] = "p" + DateTime.Now.Ticks, ["name"] = "페이지 " + (Pages.Count + 1), ["buttons"] = new JsonArray() }); _page = Pages.Count - 1; Dirty(); Reload(); };
        pRen.Click += (s, e) => { var n = Ask("페이지 이름", (string)Pages[_page]["name"]); if (n != null) { Pages[_page]["name"] = n; Dirty(); Reload(); } };
        pDel.Click += (s, e) =>
        {
            if (Pages.Count <= 1) { I18n.Box(this, "페이지는 1개 이상 있어야 합니다."); return; }
            if (I18n.Box(this, $"'{Pages[_page]["name"]}' 페이지와 버튼을 지울까요?", "덱 편집", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            Pages.RemoveAt(_page); _page = Math.Max(0, _page - 1); Dirty(); Reload();
        };
        pUp.Click += (s, e) => MovePage(-1);
        pDown.Click += (s, e) => MovePage(1);
        _pageHidden.CheckedChanged += (s, e) => { if (_loading) return; Pages[_page]["hidden"] = _pageHidden.Checked; Dirty(); };
        _pageApps.TextChanged += (s, e) =>
        {
            if (_loading) return;
            var arr = new JsonArray(); foreach (var a in _pageApps.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) arr.Add(a);
            Pages[_page]["apps"] = arr; Dirty();
        };
        appsFg.Click += async (s, e) =>
        {
            appsFg.Enabled = false; appsFg.Text = "3초 안에 원하는 창을 누르세요…";
            await Task.Delay(3000);
            var fg = JsonSerializer.SerializeToNode(Deck.Foreground());
            string exe = (string)fg?["exe"] ?? "";
            appsFg.Text = "지금 앞 창 넣기 (3초 뒤)"; appsFg.Enabled = true;
            if (exe.Length == 0 || exe.Equals("PcLinkHost.exe", StringComparison.OrdinalIgnoreCase) || exe.Equals("TapDeck.exe", StringComparison.OrdinalIgnoreCase) || exe.Equals("DeckNow.exe", StringComparison.OrdinalIgnoreCase)) return;
            var list = _pageApps.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            if (!list.Contains(exe, StringComparer.OrdinalIgnoreCase)) { list.Add(exe); _pageApps.Text = string.Join(", ", list); }
            Activate();
        };

        // 오른쪽: 속성
        var right = new Panel { Dock = DockStyle.Right, Width = T.Dpi(360), BackColor = Card };
        right.Controls.Add(_props);

        foreach (var c in new Control[] { _props, _pages }) HostWindow.DarkBars(c);
        // 아래: 저장 등
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(8, 6, 8, 6), BackColor = Card };
        var bAdd = Btn("버튼 추가"); var bEmpty = Btn("빈 칸 추가"); var bDup = Btn("복제"); var bDel = Btn("삭제"); var bTest = Btn("시험 실행");
        var save = Btn("저장"); save.BackColor = Accent;
        var undo = Btn("↶ 되돌리기"); var redo = Btn("↷ 다시 하기"); var hist = Btn("기록 · 비교…"); var revert = Btn("저장한 대로"); var exp = Btn("내보내기…"); var imp = Btn("가져오기…");
        bottom.Controls.AddRange(new Control[] { bAdd, bEmpty, bDup, bDel, bTest, new Label { Width = T.Dpi(24) }, save, undo, redo, hist, revert, exp, imp, _status });
        bAdd.Click += (s, e) => AddButton(new JsonObject { ["id"] = NewId(), ["label"] = "새 버튼", ["icon"] = "bolt", ["color"] = "#6E56CF", ["action"] = new JsonObject { ["type"] = "hotkey", ["keys"] = "ctrl+c" } });
        bEmpty.Click += (s, e) => AddButton(new JsonObject { ["id"] = NewId(), ["kind"] = "empty", ["label"] = "" });
        bDup.Click += (s, e) => { var b = SelButton; if (b == null) return; var c = b.DeepClone().AsObject(); c["id"] = NewId(); c.Remove("state"); Buttons.Insert(_sel + 1, c); _sel++; Dirty(); LoadPage(); };
        bDel.Click += (s, e) => { if (SelButton == null) return; Buttons.RemoveAt(_sel); _sel = Math.Min(_sel, Buttons.Count - 1); Dirty(); LoadPage(); };
        bTest.Click += async (s, e) =>
        {
            var a = SelButton?["action"]; if (a == null) return;
            try { _status.Text = await Program.Deck.Press("editor|" + SelButton["id"], WithPiece(SelButton)); } catch (Exception ex) { _status.Text = "실패: " + ex.Message; }
        };
        save.Click += (s, e) => Save();
        undo.Click += (s, e) => Undo(false); redo.Click += (s, e) => Undo(true);
        hist.Click += (s, e) => { var r = DeckTools.History(this, _deck, _doc); if (r != null) { _doc = r; _sel = -1; _page = Math.Clamp(_page, 0, Pages.Count - 1); Dirty(); Reload(); _status.Text = "되돌림 (저장을 눌러야 적용)"; } };
        revert.Click += (s, e) => { if (!_dirty || I18n.Box(this, "저장하지 않은 변경을 버릴까요?", "덱 편집", MessageBoxButtons.YesNo) == DialogResult.Yes) { LoadDoc(); } };
        exp.Click += (s, e) =>
        {
            string name = _deck.Profile.Length > 0 ? "TapDeck-" + _deck.Profile : "TapDeck-deck";
            using var d = new SaveFileDialog { Filter = "덱 파일 (*.json)|*.json", FileName = name + ".json" };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try { File.WriteAllText(d.FileName, Pretty(_doc)); _status.Text = I18n.T("내보냄: ") + Path.GetFileName(d.FileName); }
            catch (Exception ex) { _status.Text = "내보내지 못함"; I18n.Box(this, "내보내기 실패: " + ex.Message); }
        };
        imp.Click += (s, e) =>
        {
            using var d = new OpenFileDialog { Filter = "덱 파일 (*.json)|*.json" };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                JsonNode n0; try { n0 = JsonNode.Parse(File.ReadAllText(d.FileName).TrimStart('\uFEFF')); } catch (JsonException) { throw new InvalidDataException("덱 파일이 아니거나 깨져 있습니다"); }
                _doc = DeckCheck.Clean(n0); _page = 0; _sel = -1; Dirty(); Reload(); _status.Text = "가져옴 (저장을 눌러야 적용)";
            }
            catch (Exception ex) { I18n.Box(this, "가져오기 실패: " + ex.Message); }
        };

        Controls.Add(_grid); Controls.Add(right); Controls.Add(left); Controls.Add(bottom); Controls.Add(top);
        KeyPreview = true;
        KeyDown += (s, e) => { if (e.Control && e.KeyCode == Keys.S) { Save(); e.Handled = true; }
            else if (e.Control && e.KeyCode is Keys.Z or Keys.Y && e.Control && ActiveControl is not TextBoxBase) { Undo(e.KeyCode == Keys.Y || e.Shift); e.Handled = true; } };
        var (draft, _) = SafeFile.Read(DraftPath, s => JsonNode.Parse(s) as JsonObject is { } o && o["deck"]?["pages"] is JsonArray ? o : null);
        LoadDoc();
        if (draft != null) Shown += (s, e) => { if (DevShots.Dir == null) BeginInvoke(() => OfferDraft(draft)); };
        _watch.Tick += (s, e) => WatchDeck(); _watch.Start(); Disposed += (s, e) => _watch.Dispose();
    }

    public bool Unsaved => _dirty;
    /// <summary>Windows 가 끝나는 중처럼 물을 수 없을 때: 그대로 저장 (원치 않으면 되돌리기로 돌아감)</summary>
    public void SaveQuietly() { if (_dirty) try { SaveDoc(); _dirty = false; } catch (Exception ex) { Log.Write("덱 저장 실패: " + ex.Message); } }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason != CloseReason.UserClosing) SaveQuietly();
        else if (_dirty)
        {
            var r = I18n.Box(this, "변경 내용을 저장할까요?", "덱 편집", MessageBoxButtons.YesNoCancel);
            if (r == DialogResult.Cancel) { e.Cancel = true; return; }
            if (r == DialogResult.Yes) { Save(); if (_dirty) { e.Cancel = true; return; } }   // 저장하지 못했으면 닫지 않는다
        }
        DropDraft();
        base.OnFormClosing(e);
    }

    // ───────── 데이터 ─────────

    internal JsonArray Buttons
    {
        get { var p = Pages[_page].AsObject(); if (p["buttons"] is not JsonArray a) { a = new JsonArray(); p["buttons"] = a; } return a; }
    }
    internal JsonObject SelButton => _sel >= 0 && _sel < Buttons.Count ? Buttons[_sel]?.AsObject() : null;
    internal JsonObject Doc => _doc;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int Selected { get => _sel; set { _sel = value; LoadProps(); _grid.Invalidate(); } }
    static string NewId() => "u" + DateTime.Now.Ticks.ToString("x");
    static string Pretty(JsonNode n) => n.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    void LoadDoc()
    {
        _seen = _deck.Edits; _doc = JsonNode.Parse(_deck.Json).AsObject(); _base = _doc.DeepClone(); DropDraft();
        _dirty = false; _page = Math.Min(_page, Pages.Count - 1); _sel = -1;
        _last = _doc.ToJsonString(); _undo.Clear(); _redo.Clear();
        Reload(); _status.Text = "";
    }

    void Reload()
    {
        _loading = true;
        _pages.Items.Clear();
        foreach (var p in Pages) _pages.Items.Add(((string)p["name"] ?? "?") + ((bool?)p["hidden"] == true ? "  (숨김)" : ""));
        _pages.SelectedIndex = Math.Clamp(_page, 0, Pages.Count - 1);
        _cols.Value = Math.Clamp((int?)_doc["columns"] ?? 5, 2, 10);
        _rows.Value = Math.Clamp((int?)_doc["rows"] ?? 0, 0, 10);
        _labelSize.Value = Math.Clamp((int?)_doc["labelSize"] ?? 13, 8, 28);
        _gap.Value = Math.Clamp((int?)_doc["gap"] ?? 12, 0, 40);
        _radius.Value = Math.Clamp((int?)_doc["radius"] ?? 18, 0, 60);
        _auto.Checked = (bool?)_doc["autoSwitch"] ?? false;
        _tapMs.Value = Math.Clamp((int?)_doc["tapMs"] ?? 300, 120, 900);
        _longMs.Value = Math.Clamp((int?)_doc["longMs"] ?? 500, 200, 2000);
        _dialDeg.Value = Math.Clamp((int?)_doc["dialDeg"] ?? 24, 8, 90);
        _loading = false;
        LoadPage();
    }

    void LoadPage()
    {
        _loading = true;
        var p = Pages[_page];
        _pageHidden.Checked = (bool?)p["hidden"] == true;
        _pageApps.Text = string.Join(", ", (p["apps"] as JsonArray ?? new JsonArray()).Select(x => (string)x));
        _loading = false;
        LoadProps(); _grid.Invalidate();
    }

    void ApplyDeckSettings()
    {
        _doc["columns"] = (int)_cols.Value; _doc["rows"] = (int)_rows.Value; _doc["labelSize"] = (int)_labelSize.Value;
        _doc["gap"] = (int)_gap.Value; _doc["radius"] = (int)_radius.Value;
        _doc["tapMs"] = (int)_tapMs.Value; _doc["longMs"] = (int)_longMs.Value; _doc["dialDeg"] = (int)_dialDeg.Value;
        Dirty(); _grid.Invalidate();
    }

    /// <summary>프리셋 목록 + 이 프리셋을 쓰는 기기</summary>
    void FillProfiles()
    {
        bool was = _loading; _loading = true;
        var names = DeckStore.Names();
        _profile.Items.Clear();
        foreach (var n in names) _profile.Items.Add(n.Length == 0 ? I18n.T(DeckStore.Label(n)) : n);
        _profile.SelectedIndex = Math.Max(0, names.FindIndex(n => n.Equals(_deck.Profile, StringComparison.OrdinalIgnoreCase)));
        var users = DeckStore.Devices().Where(d => d.Profile.Equals(_deck.Profile, StringComparison.OrdinalIgnoreCase)).Select(d => d.Device).ToList();
        var all = DeckStore.Devices();
        _profileUsers.Text = (users.Count > 0 ? "이 프리셋을 쓰는 기기: " + string.Join(", ", users) : "이 프리셋을 쓰는 기기 없음")
            + (all.Count > 0 ? "   ·   연결된 덱 기기: " + string.Join(", ", all.Select(d => $"{d.Device}→{DeckStore.Label(d.Profile)}")) : "")
            + "   (기기마다 폰/태블릿의 덱 화면 → 프리셋에서 고릅니다)";
        Text = "TapDeck · 덱 편집 · " + DeckStore.Label(_deck.Profile);
        _loading = was;
    }

    void MovePage(int d)
    {
        int j = _page + d; if (j < 0 || j >= Pages.Count) return;
        var n = Pages[_page]; Pages.RemoveAt(_page); Pages.Insert(j, n); _page = j; Dirty(); Reload();
    }

    void AddButton(JsonObject b) { Buttons.Insert(_sel >= 0 ? _sel + 1 : Buttons.Count, b); _sel = _sel >= 0 ? _sel + 1 : Buttons.Count - 1; Dirty(); LoadPage(); _grid.ShowCell(_sel); }

    internal void MoveButton(int from, int to)
    {
        if (from == to || from < 0 || from >= Buttons.Count) return;
        to = Math.Clamp(to, 0, Buttons.Count - 1);
        var n = Buttons[from]; Buttons.RemoveAt(from); Buttons.Insert(to, n); _sel = to; Dirty(); LoadProps(); _grid.Invalidate();
    }

    /// <summary>화면 조각을 누르는 동작은 버튼의 조각과 함께 보내야 한다</summary>
    internal static JsonNode WithPiece(JsonNode b) { var a = b["action"].DeepClone(); if ((string)a["type"] == "piece") a["piece"] = b["piece"]?.DeepClone(); return a; }

    // 되돌리기: 저장하기 전의 것은 이 창이, 저장한 것은 덱의 기록이 (폰에서 고친 것까지)
    readonly List<string> _undo = new(), _redo = new(); string _last = ""; DateTime _lastAt;
    internal void Dirty()
    {
        _dirty = true; _status.Text = "저장 안 됨"; _draftAt = DateTime.UtcNow;
        string now = _doc.ToJsonString(); if (now == _last) return;
        if ((DateTime.UtcNow - _lastAt).TotalMilliseconds > 900 || _undo.Count == 0) { _undo.Add(_last); if (_undo.Count > 60) _undo.RemoveAt(0); }   // 이어서 치는 글자는 한 번으로
        _redo.Clear(); _last = now; _lastAt = DateTime.UtcNow;
    }
    void Undo(bool redo)
    {
        var from = redo ? _redo : _undo; var to = redo ? _undo : _redo;
        if (from.Count > 0)
        {
            to.Add(_last); _last = from[^1]; from.RemoveAt(from.Count - 1); _lastAt = default;
            _draftAt = DateTime.UtcNow; _doc = JsonNode.Parse(_last).AsObject(); _dirty = !JsonNode.DeepEquals(_doc, JsonNode.Parse(_deck.Json)); _page = Math.Clamp(_page, 0, Pages.Count - 1); _sel = -1; Reload();
            _status.Text = redo ? "다시 함" : "되돌림"; return;
        }
        if (_dirty) return;
        string t = _deck.Undo(redo);
        if (t == null) { _status.Text = redo ? "다시 할 것이 없습니다" : "되돌릴 것이 없습니다"; return; }
        LoadDoc(); _status.Text = I18n.T(redo ? "다시 함" : "되돌림") + ": " + I18n.T(t);
    }

    int SaveDoc() => _deck.Replace(_doc.ToJsonString(), from: _base);
    void Save()
    {
        try
        {
            int merged = SaveDoc(), page = _page, sel = _sel;
            LoadDoc(); _page = Math.Min(page, Pages.Count - 1); _sel = Math.Min(sel, Buttons.Count - 1); Reload();
            _status.Text = I18n.T("저장됨") + " · " + DateTime.Now.ToString("HH:mm:ss") + (merged > 0 ? " · " + string.Format(I18n.T("그 사이 폰/태블릿에서 고친 것 {0}개도 합침"), merged) : "");
        }
        catch (Exception ex) { I18n.Box(this, "저장 실패: " + ex.Message); }
    }

    /// <summary>폰에서 덱을 고쳤으면: 고치던 것이 없으면 새 덱을 보여 주고, 있으면 알려만 준다 (저장할 때 합침)</summary>
    void WatchDeck()
    {
        SaveDraft();
        if (_deck.Edits == _seen || !Visible) return;
        if (_dirty || OwnedForms.Length > 0) { _seen = _deck.Edits; _status.Text = "폰/태블릿에서도 덱을 고쳤습니다. 저장하면 합칩니다"; return; }
        int page = _page, sel = _sel; LoadDoc(); _page = Math.Min(page, Pages.Count - 1); _sel = Math.Min(sel, Buttons.Count - 1); Reload(); _status.Text = "폰/태블릿에서 고친 덱을 다시 읽었습니다";
    }

    // 저장하기 전의 덱도 1초 안에 파일로: 강제 종료 · 정전 뒤 다시 열면 이어서 고칠 수 있게
    readonly System.Windows.Forms.Timer _watch = new() { Interval = 1000 };
    DateTime? _draftAt;
    static string DraftPath => Path.Combine(HostConfig.Dir, "deck-draft.json");
    void SaveDraft()
    {
        if (!_dirty || _draftAt == null) return; _draftAt = null;
        try { SafeFile.Write(DraftPath, new JsonObject { ["profile"] = _deck.Profile, ["deck"] = _doc.DeepClone(), ["base"] = _base.DeepClone() }.ToJsonString()); } catch (Exception ex) { Log.Write("편집 중인 덱 보관 실패: " + ex.Message); }
    }
    static void DropDraft() { try { File.Delete(DraftPath); File.Delete(DraftPath + ".bak"); } catch { } }
    void OfferDraft(JsonObject d)
    {
        if (I18n.Box(this, "지난번에 저장하지 못하고 꺼진 덱 편집이 있습니다. 이어서 고칠까요?\n\n아니요를 누르면 버립니다.", "덱 편집", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) { DropDraft(); return; }
        try { _deck = DeckStore.Get((string)d["profile"]); LoadDoc(); FillProfiles(); _doc = DeckCheck.Clean(d["deck"].DeepClone()); _base = d["base"]?.DeepClone() ?? _base; _page = 0; Dirty(); Reload(); _status.Text = "이어서 고치는 중 (저장을 눌러야 적용)"; }
        catch (Exception ex) { I18n.Box(this, "이어서 열지 못했습니다: " + ex.Message); }
    }

    string Ask(string title, string value)
    {
        using var f = new ThemedForm { ShowMinMax = false, Text = title, Size = new Size(T.Dpi(380), T.Dpi(190)), StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, BackColor = Bg, ForeColor = Fg };
        var t = new TextBox { Text = value ?? "", Dock = DockStyle.Top, BackColor = Card, ForeColor = Fg };
        var ok = new Button { Text = "확인", DialogResult = DialogResult.OK, Dock = DockStyle.Bottom, FlatStyle = FlatStyle.Flat };
        f.Controls.Add(t); f.Controls.Add(ok); f.AcceptButton = ok; f.Padding = new Padding(10);
        return f.ShowDialog(this) == DialogResult.OK && t.Text.Trim().Length > 0 ? t.Text.Trim() : null;
    }

    string PickColor(string cur)
    {
        using var d = new ColorDialog { FullOpen = true, Color = ParseColor(cur, Accent) };
        return d.ShowDialog(this) == DialogResult.OK ? $"#{d.Color.R:X2}{d.Color.G:X2}{d.Color.B:X2}" : null;
    }

    internal static Color ParseColor(string s, Color fallback)
    {
        try { if (!string.IsNullOrEmpty(s) && s.StartsWith('#')) return ColorTranslator.FromHtml(s.Length == 9 ? "#" + s[3..] : s); } catch { }
        return fallback;
    }

    // ───────── 속성 패널 ─────────

    void LoadProps()
    {
        _props.SuspendLayout();
        foreach (Control c in _props.Controls.Cast<Control>().ToList()) c.Dispose();
        var b = SelButton;
        var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Dock = DockStyle.Top, Width = T.Dpi(320) };
        _props.Controls.Add(flow);
        if (b == null)
        {
            flow.Controls.Add(new Label { Text = "버튼을 눌러 고르세요.\n\n· 끌어서 순서를 바꿉니다\n· 두 번 누르면 시험 실행\n· Ctrl+S 저장", AutoSize = true, ForeColor = Sub });
            _props.ResumeLayout(); return;
        }
        string kind = (string)b["kind"] ?? "button";

        void Row(string label, Control c) { flow.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Sub, Margin = new Padding(0, 8, 0, 2) }); c.Width = T.Dpi(310); flow.Controls.Add(c); }
        TextBox Text(string key, string label)
        {
            var t = new TextBox { Text = (string)b[key] ?? "", BackColor = Bg, ForeColor = Fg, BorderStyle = BorderStyle.FixedSingle };
            t.TextChanged += (s, e) => { b[key] = t.Text; Dirty(); _grid.Invalidate(); };
            Row(label, t); return t;
        }
        void ColorRow(string key, string label, string def)
        {
            var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            var sw = new Button { Width = T.Dpi(40), Height = T.Dpi(26), FlatStyle = FlatStyle.Flat, BackColor = ParseColor((string)b[key] ?? def, Accent) };
            var hex = new TextBox { Text = (string)b[key] ?? "", Width = T.Dpi(90), BackColor = Bg, ForeColor = Fg, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = def };
            var clr = new Button { Text = "기본", FlatStyle = FlatStyle.Flat, AutoSize = true, ForeColor = Fg };
            sw.Click += (s, e) => { var c = PickColor((string)b[key] ?? def); if (c != null) hex.Text = c; };
            hex.TextChanged += (s, e) => { if (hex.Text.Length == 0) b.Remove(key); else b[key] = hex.Text; sw.BackColor = ParseColor(hex.Text, ParseColor(def, Accent)); Dirty(); _grid.Invalidate(); };
            clr.Click += (s, e) => hex.Text = "";
            p.Controls.AddRange(new Control[] { sw, hex, clr });
            flow.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Sub, Margin = new Padding(0, 8, 0, 2) }); flow.Controls.Add(p);
        }
        ComboBox Combo(IEnumerable<KeyValuePair<string, string>> items, string cur, Action<string> set, string label, bool own = false)
        {
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Bg, ForeColor = Fg, FlatStyle = FlatStyle.Flat };
            var list = items.ToList();
            foreach (var kv in list) c.Items.Add(own ? kv.Value : I18n.T(kv.Value));   // own = 사용자가 지은 이름
            c.SelectedIndex = Math.Max(0, list.FindIndex(kv => kv.Key == cur));
            c.SelectedIndexChanged += (s, e) => set(list[c.SelectedIndex].Key);
            c.MouseWheel += (s, e) => { if (!c.DroppedDown) ((HandledMouseEventArgs)e).Handled = true; };   // 속성을 굴리다 값이 바뀌지 않게
            Row(label, c); return c;
        }
        void ActionRow(string key, string label, bool optional)
        {
            var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            var sum = new Label { Text = Summary(b[key]), AutoSize = false, Width = T.Dpi(180), Height = T.Dpi(26), ForeColor = Fg, TextAlign = ContentAlignment.MiddleLeft };
            var ed = new Button { Text = "편집…", FlatStyle = FlatStyle.Flat, AutoSize = true, ForeColor = Fg };
            ed.Click += (s, e) => { var r = ActionDialog.Edit(this, b[key]?.AsObject()); if (r != null) { b[key] = r; Dirty(); sum.Text = Summary(r); } };
            p.Controls.Add(sum); p.Controls.Add(ed);
            if (optional)
            {
                var rm = new Button { Text = "없음", FlatStyle = FlatStyle.Flat, AutoSize = true, ForeColor = Fg };
                rm.Click += (s, e) => { b.Remove(key); Dirty(); sum.Text = Summary(null); };
                p.Controls.Add(rm);
            }
            flow.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Sub, Margin = new Padding(0, 8, 0, 2) }); flow.Controls.Add(p);
        }

        Combo(Kinds, kind, k => { if (k == "button") b.Remove("kind"); else b["kind"] = k; Dirty(); LoadProps(); _grid.Invalidate(); }, "종류");
        if (kind == "empty") { _props.ResumeLayout(); return; }
        Text("label", "이름");
        var hide = new CheckBox { Text = "이름 숨기기", Checked = (bool?)b["hideLabel"] == true, ForeColor = Fg, AutoSize = true };
        hide.CheckedChanged += (s, e) => { if (hide.Checked) b["hideLabel"] = true; else b.Remove("hideLabel"); Dirty(); _grid.Invalidate(); };
        flow.Controls.Add(hide);
        if (kind is "button" or "toggle" or "folder")
            Combo(LiveKinds, (string)b["live"] ?? "", v => { if (v.Length == 0) b.Remove("live"); else b["live"] = v; Dirty(); _grid.Invalidate(); }, "실시간 값 표시 (폰/태블릿)");
        Combo(Icons.Select(i => new KeyValuePair<string, string>(i, i)), (string)b["icon"] ?? "bolt", v => { b["icon"] = v; Dirty(); _grid.Invalidate(); }, "아이콘 (폰/태블릿에서 그림으로 보임)");
        var imgRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        var pick = new Button { Text = "이미지 고르기…", FlatStyle = FlatStyle.Flat, AutoSize = true, ForeColor = Fg };
        var noImg = new Button { Text = "이미지 빼기", FlatStyle = FlatStyle.Flat, AutoSize = true, ForeColor = Fg, Enabled = b["image"] != null };
        pick.Click += (s, e) =>
        {
            using var d = new OpenFileDialog { Filter = "그림|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico" };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try { b["image"] = ImageToDataUrl(d.FileName); Dirty(); LoadProps(); _grid.Invalidate(); } catch (Exception ex) { I18n.Box(this, "그림을 읽지 못했습니다: " + ex.Message); }
        };
        noImg.Click += (s, e) => { b.Remove("image"); Dirty(); LoadProps(); _grid.Invalidate(); };
        imgRow.Controls.Add(pick); imgRow.Controls.Add(noImg);
        flow.Controls.Add(new Label { Text = "내 그림 (아이콘 대신)", AutoSize = true, ForeColor = Sub, Margin = new Padding(0, 8, 0, 2) }); flow.Controls.Add(imgRow);
        ColorRow("color", "버튼 색", "#6E56CF");
        ColorRow("textColor", "글자 색", "#FFFFFF");
        var ls = new NumericUpDown { Minimum = 0, Maximum = 32, Value = Math.Clamp((int?)b["labelSize"] ?? 0, 0, 32), BackColor = Bg, ForeColor = Fg };
        ls.ValueChanged += (s, e) => { if (ls.Value == 0) b.Remove("labelSize"); else b["labelSize"] = (int)ls.Value; Dirty(); _grid.Invalidate(); };
        ls.MouseWheel += (s, e) => ((HandledMouseEventArgs)e).Handled = true;
        Row("글자 크기 (0 = 덱 기본)", ls);

        void OnLook()
        {
            Text("onLabel", "켜졌을 때 이름");
            Combo(new[] { new KeyValuePair<string, string>("", "(같음)") }.Concat(Icons.Select(i => new KeyValuePair<string, string>(i, i))), (string)b["onIcon"] ?? "", v => { if (v == "") b.Remove("onIcon"); else b["onIcon"] = v; Dirty(); }, "켜졌을 때 아이콘");
            ColorRow("onColor", "켜졌을 때 색", "#3DD68C");
        }
        if (kind is "button" or "toggle")
        {
            var st = new CheckBox { Text = "실제 상태로 바뀌는 그림", Checked = b["stateFrom"] is JsonObject, ForeColor = Fg, AutoSize = true, Margin = new Padding(0, 12, 0, 2) };
            st.CheckedChanged += (s, e) => { if (st.Checked) b["stateFrom"] = DeckTools.Suggest(b["action"]); else b.Remove("stateFrom"); Dirty(); BeginInvoke(LoadProps); };
            flow.Controls.Add(st);
            if (b["stateFrom"] is JsonObject from) { flow.Controls.Add(new DeckTools.StateBox(from, DeckTools.StateKinds, 310, Dirty)); if (kind == "button") OnLook(); }
            else flow.Controls.Add(new Label { Text = "마이크, 녹화, 조명, 빌드처럼 지금 상태를 보고 모양이 바뀝니다.", AutoSize = true, ForeColor = Sub, MaximumSize = new Size(T.Dpi(310), 0) });
        }
        if (kind == "button")
        {
            var pr = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            var pk = new Button { Text = b["piece"] == null ? "PC 창에서 고르기…" : "다시 고르기…", FlatStyle = FlatStyle.Flat, AutoSize = true, ForeColor = Fg }; pr.Controls.Add(pk);
            pk.Click += (s, e) =>
            {
                var p = DeckTools.PickPiece(this, b["piece"] as JsonObject); if (p == null) return;
                if (b["piece"] == null) { b["hideLabel"] = true; b["action"] = new JsonObject { ["type"] = "piece" }; }
                b["piece"] = p; Dirty(); LoadProps(); _grid.Invalidate();
            };
            flow.Controls.Add(new Label { Text = "화면 조각 (PC 창의 한 부분을 그대로)", AutoSize = true, ForeColor = Sub, Margin = new Padding(0, 12, 0, 2) }); flow.Controls.Add(pr);
            if (b["piece"] is JsonObject pc)
            {
                var off = new Button { Text = "빼기", FlatStyle = FlatStyle.Flat, AutoSize = true, ForeColor = Fg }; pr.Controls.Add(off);
                off.Click += (s, e) => { b.Remove("piece"); if ((string)b["action"]?["type"] == "piece") b.Remove("action"); Dirty(); LoadProps(); _grid.Invalidate(); };
                var tt = new TextBox { Text = (string)pc["title"] ?? "", BackColor = Bg, ForeColor = Fg, BorderStyle = BorderStyle.FixedSingle };
                tt.TextChanged += (s, e) => { if (tt.Text.Trim().Length == 0) pc.Remove("title"); else pc["title"] = tt.Text.Trim(); Dirty(); }; Row($"{pc["app"]} · " + I18n.T("창 제목에 든 글자 (선택)"), tt);
                Combo(new Dictionary<string, string> { ["1"] = "1초", ["2"] = "2초", ["5"] = "5초", ["15"] = "15초" }, pc["sec"]?.ToString() ?? "2", v => { pc["sec"] = int.Parse(v); Dirty(); }, "새로 그리는 간격");
                bool T1(string k) => pc[k]?.ToString() is "true" or "True"; string how = (string)b["action"]?["type"] != "piece" ? "no" : T1("quiet") ? "quiet" : T1("stay") ? "stay" : "back";
                Combo(new Dictionary<string, string> { ["back"] = "그 자리를 클릭하고 돌아오기", ["stay"] = "클릭하고 그 창에 머물기", ["quiet"] = "창을 꺼내지 않고 클릭 (일부 앱은 안 됨)", ["no"] = "다른 동작" }, how, v =>
                {
                    pc.Remove("quiet"); pc.Remove("stay"); if (v is "quiet" or "stay") pc[v] = true;
                    if (v != "no") b["action"] = new JsonObject { ["type"] = "piece" }; else if ((string)b["action"]?["type"] == "piece") b.Remove("action");
                    Dirty(); BeginInvoke(LoadProps);
                }, "누르면");
            }
        }

        switch (kind)
        {
            case "toggle":
                ActionRow("action", "켤 때 동작", false);
                ActionRow("offAction", "끌 때 동작 (없으면 같은 동작)", true);
                OnLook();
                break;
            case "dial":
                ActionRow("left", "왼쪽으로 돌리기 / 왼쪽 누르기", false);
                ActionRow("right", "오른쪽으로 돌리기 / 오른쪽 누르기", false);
                ActionRow("press", "가운데 누르기 (선택)", true);
                break;
            case "slider":
            {
                if (b["slider"] is not JsonObject sl) { sl = new JsonObject { ["target"] = "volume", ["vertical"] = true }; b["slider"] = sl; Dirty(); }
                string target = (string)sl["target"] ?? "volume";
                Combo(SliderTargets, target, v => { sl["target"] = v; Dirty(); LoadProps(); _grid.Invalidate(); }, "조절할 것 (누르거나 끈 위치가 값)");
                if (target == "app")
                {
                    var t = new TextBox { Text = (string)sl["app"] ?? "", BackColor = Bg, ForeColor = Fg, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = "spotify.exe · discord.exe" };
                    t.TextChanged += (s, e) => { sl["app"] = t.Text.Trim(); Dirty(); };
                    Row("앱 (exe)", t);
                }
                if (target == "renow")
                    Combo(new Dictionary<string, string> { ["desktop"] = "시스템 · 게임 소리", ["mic"] = "마이크" }, (string)sl["channel"] ?? "desktop", v => { sl["channel"] = v; Dirty(); }, "Rewynd 채널 (슬라이더 100% = 녹음 200%)");
                if (target == "steps") { ActionRow("right", "올릴 때 (위/오른쪽으로 끌기)", false); ActionRow("left", "내릴 때 (아래/왼쪽으로 끌기)", false); }
                var vert = new CheckBox { Text = "세로 슬라이더 (끄면 가로)", Checked = (bool?)sl["vertical"] ?? true, ForeColor = Fg, AutoSize = true };
                vert.CheckedChanged += (s, e) => { sl["vertical"] = vert.Checked; Dirty(); };
                flow.Controls.Add(vert);
                break;
            }
            case "folder":
            {
                var pages = Pages.Select(p => new KeyValuePair<string, string>((string)p["id"], (string)p["name"])).Where(kv => kv.Key != (string)Pages[_page]["id"]).ToList();
                if (pages.Count == 0) { flow.Controls.Add(new Label { Text = "열 페이지가 없습니다. 먼저 페이지를 추가하세요.", AutoSize = true, ForeColor = Color.Orange }); break; }
                if (b["page"] == null) { b["page"] = pages[0].Key; Dirty(); }
                Combo(pages, (string)b["page"], v => { b["page"] = v; Dirty(); }, "열 페이지 (숨김으로 두면 폴더처럼 동작)", true);
                break;
            }
            default:
                if ((string)b["action"]?["type"] != "piece") ActionRow("action", "누를 때 동작", false);
                break;
        }
        if (kind != "folder" && kind != "slider") ActionRow("longAction", "길게 누를 때 동작 (선택)", true);
        if (kind is "button" or "toggle")
        {
            if (b["deepAction"] != null) ActionRow("deepAction", "더 길게 누를 때 동작 (폰 실험실)", true);
            ActionRow("doubleAction", "두 번 누를 때 동작 (선택)", true);
            ActionRow("tripleAction", "세 번 누를 때 동작 (선택)", true);
            flow.Controls.Add(new Label { Text = "두·세 번 간격은 위 막대에서 정합니다 (폰/태블릿에서 인식).", AutoSize = true, ForeColor = Sub, MaximumSize = new Size(T.Dpi(310), 0) });
        }
        _props.ResumeLayout();
    }

    internal static string Summary(JsonNode a)
    {
        if (a == null) return "(없음)";
        string t = (string)a["type"] ?? "";
        return t switch
        {
            "hotkey" => "단축키 " + a["keys"],
            "text" => "글자: " + Trunc((string)a["text"]),
            "key" => "키 " + a["key"],
            "launch" => "실행: " + ((string)a["name"] ?? Path.GetFileName((string)a["path"] ?? "")),
            "launch_multi" => $"{(a["apps"] as JsonArray)?.Count ?? 0}개 실행: " + Trunc(string.Join(", ", ((a["apps"] as JsonArray) ?? new JsonArray()).Select(x => (string)x?["name"] ?? Path.GetFileNameWithoutExtension((string)x?["path"] ?? "")))),
            "url" => "열기: " + Trunc((string)a["url"]),
            "http" => ((string)a["method"] ?? "GET").ToUpperInvariant() + " " + Trunc((string)a["url"]),
            "window" => "창 " + ((string)a["op"] ?? "focus") + (string.IsNullOrEmpty((string)a["app"]) ? "" : ": " + a["app"]),
            "media" => "미디어 " + a["action"],
            "volume" => a["level"] != null ? "볼륨 " + a["level"] : a["mute"] != null ? Mute(a) : "볼륨 " + ((int?)a["delta"] > 0 ? "+" : "") + a["delta"],
            "power" => "전원 " + a["action"],
            "replay" => "리플레이 " + a["op"],
            "now" => Trunc(NowApps.Summary(a)),
            "macro" => (FlowRun.IsFlow(a) ? "흐름 " : "매크로 ") + $"{(a["steps"] as JsonArray)?.Count ?? 0}단계",
            "mic" => a["level"] != null ? "마이크 볼륨 " + a["level"] : (string)a["mute"] switch { "on" => "마이크 끄기", "off" => "마이크 켜기", _ => "마이크 켜기/끄기" },
            "app_volume" => $"{a["app"]} " + (a["level"] != null ? "볼륨 " + a["level"] : a["mute"] != null ? Mute(a) : "볼륨 " + ((int?)a["delta"] > 0 ? "+" : "") + a["delta"]),
            "obs" => $"OBS {a["action"]} {a["scene"]}".Trim(),
            "piece" => "화면 조각 누르기",
            "command" => "명령: " + Trunc((string)a["cmd"]),
            "page" => "페이지 이동",
            _ => t
        };
        static string Mute(JsonNode a) => (string)a["mute"] switch { "on" => "소리 끄기", "off" => "소리 켜기", _ => "음소거 전환" };
        static string Trunc(string s) => s == null ? "" : s.Length > 22 ? s[..22] + "…" : s;
    }

    /// <summary>그림 → 가운데 정사각형으로 잘라 192px PNG data URL</summary>
    internal static string ImageToDataUrl(string path)
    {
        using var src = Image.FromFile(path);
        int side = Math.Min(src.Width, src.Height);
        using var dst = new Bitmap(192, 192, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(dst))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(src, new Rectangle(0, 0, 192, 192), new Rectangle((src.Width - side) / 2, (src.Height - side) / 2, side, side), GraphicsUnit.Pixel);
        }
        using var ms = new MemoryStream();
        dst.Save(ms, ImageFormat.Png);
        return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
    }

    internal static Image DataUrlToImage(string url)
    {
        try { int i = url.IndexOf(','); return i < 0 ? null : Image.FromStream(new MemoryStream(Convert.FromBase64String(url[(i + 1)..]))); } catch { return null; }
    }

    // ───────── 격자 미리보기 ─────────

    sealed class GridPanel : Panel
    {
        readonly DeckEditor _ed;
        int _down = -1, _hover = -1; Point _downAt; bool _drag;
        readonly Dictionary<string, Image> _imgCache = new();
        public GridPanel(DeckEditor ed) { _ed = ed; DoubleBuffered = true; BackColor = T.Cur.Dark ? Theme.Darken(T.Cur.Window, 0.3f) : T.Cur.Surface2; Controls.Add(_bar); _bar.ValueChanged += (s, e) => { if (!_laying) { _top = _bar.Value; Invalidate(); } }; HostWindow.DarkBars(_bar); }

        (int cols, float cell, float gap, float ox, float oy) Metrics()
        {
            int cols = Math.Clamp((int?)_ed.Doc["columns"] ?? 5, 2, 10);
            float gap = (int?)_ed.Doc["gap"] ?? 12;
            float cell = Math.Min((Width - 40 - SystemInformation.VerticalScrollBarWidth - gap * (cols - 1)) / cols, T.Dpi(150));
            int rows = (int?)_ed.Doc["rows"] ?? 0;
            if (rows > 0) cell = Math.Min(cell, (Height - 40 - gap * (rows - 1)) / rows);
            return (cols, Math.Max(cell, 30), gap, 20, 20);
        }

        RectangleF CellRect(int i)
        {
            var (cols, cell, gap, ox, oy) = Metrics();
            return new RectangleF(ox + (i % cols) * (cell + gap), oy - _top + (i / cols) * (cell + gap), cell, cell);
        }

        // 버튼이 화면보다 많으면 굴림 막대 · 휠로 (행 0 = 스크롤 인 덱)
        readonly VScrollBar _bar = new() { Dock = DockStyle.Right, Visible = false }; int _top; bool _laying;
        internal void Lay()
        {
            if (_laying || Height < 60) return; _laying = true;
            var (cols, cell, gap, _, oy) = Metrics(); int rows = (_ed.Buttons.Count + cols - 1) / cols, all = (int)(oy * 2 + rows * (cell + gap)), max = Math.Max(0, all - Height);
            _bar.Visible = max > 0; if (max > 0) { _bar.LargeChange = Height; _bar.SmallChange = Math.Max(1, (int)((cell + gap) / 2)); _bar.Maximum = all; }
            _top = Math.Clamp(_top, 0, max); if (_bar.Visible) _bar.Value = Math.Min(_top, Math.Max(0, _bar.Maximum - _bar.LargeChange + 1));
            _laying = false;
        }
        void ScrollTo(int y) { _top = y; Lay(); Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); if (_bar.Visible) ScrollTo(_top - e.Delta * _bar.SmallChange / 60); }
        internal void ShowCell(int i) { if (i < 0 || !IsHandleCreated) return; Lay(); var r = CellRect(i); if (r.Top < 8) ScrollTo(_top + (int)r.Top - 20); else if (r.Bottom > Height - 8) ScrollTo(_top + (int)(r.Bottom - Height) + 20); }
        protected override void OnInvalidated(InvalidateEventArgs e) { base.OnInvalidated(e); if (IsHandleCreated) Lay(); }

        int HitTest(Point p, bool nearest = false)
        {
            var (cols, cell, gap, ox, oy) = Metrics();
            int c = (int)Math.Floor((p.X - ox) / (cell + gap)), r = (int)Math.Floor((p.Y - oy + _top) / (cell + gap));
            if (c < 0 || c >= cols || r < 0) return nearest ? 0 : -1;
            int i = r * cols + c;
            if (nearest) return Math.Min(i, _ed.Buttons.Count - 1);
            return i < _ed.Buttons.Count && CellRect(i).Contains(p) ? i : -1;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _down = HitTest(e.Location); _downAt = e.Location; _drag = false;
            _ed.Selected = _down;
            Focus();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_down >= 0 && e.Button == MouseButtons.Left && !_drag && (Math.Abs(e.X - _downAt.X) > 6 || Math.Abs(e.Y - _downAt.Y) > 6)) _drag = true;
            if (_drag && _bar.Visible && (e.Y < 30 || e.Y > Height - 30)) { int t0 = _top; ScrollTo(_top + (e.Y < 30 ? -12 : 12)); _downAt.Y -= _top - t0; }   // 끝에 대면 굴림
            int h = _drag ? HitTest(e.Location, true) : HitTest(e.Location);
            if (h != _hover || _drag) { _hover = h; Invalidate(); }
            Cursor = _drag ? Cursors.SizeAll : h >= 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_drag && _down >= 0) _ed.MoveButton(_down, HitTest(e.Location, true));
            _down = -1; _drag = false; Cursor = Cursors.Default; Invalidate();
        }

        protected override async void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            var b = _ed.SelButton; if (b?["action"] == null) return;
            try { await Program.Deck.Press("editor|" + b["id"], WithPiece(b)); } catch (Exception ex) { I18n.Box(this, ex.Message); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(ParseColor((string)_ed.Doc["background"], BackColor));
            float radius = (int?)_ed.Doc["radius"] ?? 18;
            int deckLabel = (int?)_ed.Doc["labelSize"] ?? 13;
            var btns = _ed.Buttons;
            for (int i = 0; i < btns.Count; i++)
            {
                var b = btns[i]; if (b == null) continue;
                var r = CellRect(i);
                if (_drag && i == _down) continue;
                DrawTile(g, b, r, radius, deckLabel, i == _ed.Selected, _drag && i == _hover);
            }
            if (_drag && _down >= 0 && _down < btns.Count)
            {
                var p = PointToClient(MousePosition); var r = CellRect(_down);
                r.Offset(p.X - _downAt.X, p.Y - _downAt.Y);
                DrawTile(g, btns[_down], r, radius, deckLabel, true, false, 0.8f);
            }
            if (btns.Count == 0) TextRenderer.DrawText(g, I18n.T("버튼이 없습니다. 아래 '버튼 추가'를 누르세요."), Font, new Point(24, 24), Sub);
        }

        void DrawTile(Graphics g, JsonNode b, RectangleF r, float radius, int deckLabel, bool sel, bool target, float alpha = 1f)
        {
            string kind = (string)b["kind"] ?? "button";
            using var path = Round(r, Math.Min(radius, r.Width / 2));
            if (kind == "empty")
            {
                using var pen = new Pen(Color.FromArgb(70, Sub), 1.5f) { DashStyle = DashStyle.Dash };
                g.DrawPath(pen, path);
            }
            else
            {
                bool on = kind == "toggle" && (bool?)b["state"] == true;
                var c = ParseColor(on ? ((string)b["onColor"] ?? (string)b["color"]) : (string)b["color"], T.Cur.Surface2);
                using var br = new SolidBrush(Color.FromArgb((int)(255 * alpha), c));
                g.FillPath(br, path);
                string img = b["piece"] != null ? null : (string)b["image"];
                if (img != null)
                {
                    if (!_imgCache.TryGetValue(img, out var im)) _imgCache[img] = im = DataUrlToImage(img);
                    if (im != null)
                    {
                        var ir = RectangleF.Inflate(r, -r.Width * 0.18f, -r.Height * 0.18f); ir.Offset(0, -r.Height * 0.07f);
                        g.DrawImage(im, ir);
                    }
                }
                else
                {
                    string ic = (on ? (string)b["onIcon"] : null) ?? (string)b["icon"] ?? "";
                    if (b["piece"] is JsonObject pc) ic = I18n.T("화면 조각") + "\n" + pc["app"];
                    using var f0 = new Font(Theme.UiFamily(), Math.Max(7, r.Width / 11f));
                    TextRenderer.DrawText(g, I18n.T(ic), f0, Rectangle.Round(new RectangleF(r.X, r.Y + r.Height * 0.22f, r.Width, r.Height * 0.3f)), b["color"] == null && !on ? Sub : Color.FromArgb(150, 255, 255, 255), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
                if ((bool?)b["hideLabel"] != true)
                {
                    string label = (on ? (string)b["onLabel"] : null) ?? (string)b["label"] ?? "";
                    if (kind == "dial") label = "⟲  " + label + "  ⟳";
                    if (kind == "slider") label = "▮ " + label;
                    if (kind == "folder") label = "📁 " + label;
                    float size = Math.Clamp(((int?)b["labelSize"] ?? deckLabel) * r.Width / 150f, 6, 30);
                    using var f = (Theme.FontOverride.Length > 0 ? new Font(Theme.FontOverride, size, FontStyle.Bold) : new Font("Segoe UI Semibold", size));
                    TextRenderer.DrawText(g, I18n.T(label), f, Rectangle.Round(new RectangleF(r.X + 4, r.Y + r.Height * 0.6f, r.Width - 8, r.Height * 0.36f)),
                        ParseColor((string)b["textColor"], b["color"] == null && !on ? T.Cur.Text : Color.White), TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
                }
                if (b["longAction"] != null) using (var dot = new SolidBrush(Color.FromArgb(200, 255, 255, 255))) g.FillEllipse(dot, r.Right - 14, r.Y + 8, 6, 6);
            }
            if (sel || target)
            {
                using var pen = new Pen(target ? Color.Orange : Color.White, 3f);
                g.DrawPath(pen, path);
            }
        }

        static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = Math.Max(rad * 2, 1);
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure();
            return p;
        }
    }
}

/// <summary>동작 하나 편집 (종류 + 필드, 매크로는 JSON)</summary>
static class ActionDialog
{
    static readonly (string key, string name)[] Types =
    {
        ("hotkey","단축키"),("text","글자 입력"),("key","키 하나 (누르기/떼기)"),("launch","프로그램 실행"),("launch_multi","여러 프로그램 한꺼번에 실행"),("url","웹 주소 열기"),("http","웹 요청 (웹훅 · HTTP API)"),("window","창 제어 (앞으로 · 최소화 · 모니터 옮기기)"),("media","미디어"),
        ("volume","볼륨"),("app_volume","앱 볼륨"),("audio_device","출력 장치 바꾸기"),("mic","마이크 켜기/끄기"),("sound","소리 재생 (사운드보드)"),("sound_stop","소리 모두 멈춤"),
        ("obs","OBS"),("power","전원"),("now","Now 앱"),("replay","리플레이 (Rewynd)"),("renow_mixer","Rewynd 녹음 믹서"),("macro","흐름 · 매크로 (여러 단계)"),("clipboard_text","클립보드에 글자 넣기"),("open_folder","받은 파일 폴더 열기"),("command","명령 실행"),("page","페이지 이동 (폰/태블릿)")
    };

    static readonly Dictionary<string, (string key, string label, string hint)[]> Fields = new()
    {
        ["hotkey"] = new[] { ("keys", "키 조합", "ctrl+shift+esc · win+d · alt+tab · f12") },
        ["text"] = new[] { ("text", "입력할 글자", "한글 가능") },
        ["key"] = new[] { ("key", "키", "enter · space · a · f5"), ("state", "상태 (비우면 누르고 떼기)", "down / up") },
        ["launch"] = new[] { ("path", "프로그램 경로", @"예: notepad.exe · C:\Program Files\OBS\obs64.exe · discord:"), ("args", "인수 (선택)", ""), ("cwd", "작업 폴더 (선택)", "") },
        ["url"] = new[] { ("url", "주소", "https://… · steam://rungameid/730") },
        ["http"] = new[] { ("method", "방식", "GET · POST · PUT · PATCH · DELETE"), ("url", "주소", "http://homeassistant.local:8123/api/services/light/toggle"), ("body", "보낼 내용 (선택, GET 은 무시)", "{\"entity_id\": \"light.desk\"}"), ("contentType", "내용 형식 (선택)", "비우면 { [ 로 시작하면 application/json"), ("headers", "헤더 (선택, 한 줄에 '이름: 값')", "Authorization: Bearer …") },
        ["window"] = new[] { ("op", "동작", "focus(앞으로) · minimize · maximize · close · topmost(항상 위) · next_monitor"), ("app", "앱 (실행 파일 이름, 비우면 지금 앞 창)", "chrome · discord · obs64"), ("path", "없으면 실행할 경로 (focus, 선택)", @"C:\Program Files\Discord\Update.exe") },
        ["media"] = new[] { ("action", "동작", "playpause · next · prev · stop · volup · voldown · mute") },
        ["volume"] = new[] { ("delta", "변화량 (예: 10, -10)", ""), ("level", "또는 값 (0~100)", ""), ("mute", "또는 음소거", "toggle / on / off") },
        ["app_volume"] = new[] { ("app", "앱 (실행 파일 이름)", "discord · chrome · spotify · system"), ("delta", "변화량", "10 / -10"), ("level", "또는 값 (0~100)", ""), ("mute", "또는 음소거", "toggle / on / off") },
        ["audio_device"] = new[] { ("device", "장치 이름 일부 (next = 다음 장치)", "헤드셋 · 스피커 · next") },
        ["mic"] = new[] { ("mute", "마이크", "toggle / on(끄기) / off(켜기)") },
        ["sound"] = new[] { ("file", "소리 파일 (문서/TapDeck/사운드)", "airhorn.mp3"), ("volume", "음량 0~100", "100"), ("device", "출력 장치 (선택)", "") },
        ["sound_stop"] = Array.Empty<(string, string, string)>(),
        ["obs"] = new[] { ("action", "동작", "scene · record · stream · pause · replay · replay_save · mute · source · virtualcam"), ("scene", "장면 이름", ""), ("input", "오디오 입력 (mute)", ""), ("source", "소스 (source)", ""), ("state", "상태", "toggle / on / off") },
        ["clipboard_text"] = new[] { ("text", "넣을 글자", "") },
        ["open_folder"] = new[] { ("box", "폴더", "inbox / outbox / sounds") },
        ["power"] = new[] { ("action", "동작", "lock · display_off · sleep · hibernate · restart · shutdown · cancel") },
        ["replay"] = new[] { ("op", "동작", "save · short · toggle · record(녹화 시작/정지) · record_pause(녹화 일시정지)"), ("seconds", "초 (short)", "15") },
        ["renow_mixer"] = new[] { ("channel", "채널", "desktop · mic · app:discord"), ("delta", "변화량 %", "10 / -10"), ("level", "또는 값 (0~200 %)", ""), ("mute", "또는 음소거", "toggle / on / off") },
        ["command"] = new[] { ("cmd", "명령 (cmd /c)", "TapDeck 창에서 허용해야 동작") },
        ["page"] = new[] { ("page", "페이지 id (비우면 뒤로)", "") },
    };
    static readonly HashSet<string> IntFields = new() { "delta", "level", "seconds", "volume" };
    /// <summary>여러 줄 칸 (웹 요청의 내용 · 헤더)</summary>
    static readonly HashSet<string> MultiFields = new() { "body", "headers" };

    public static JsonObject Edit(IWin32Window owner, JsonObject cur)
    {
        var Bg = T.Cur.Window; var Card = TCard.CardFill; var Fg = T.Cur.Text;
        using var f = new ThemedForm { ShowMinMax = false, Text = "동작 편집", Size = DeckTools.Fit(560, 680), StartPosition = FormStartPosition.CenterParent, BackColor = Bg, ForeColor = Fg, Font = new Font(Theme.UiFamily(), Theme.Pt(9.5f)), MinimizeBox = false, MaximizeBox = false };
        var type = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top, BackColor = Card, ForeColor = Fg };
        foreach (var t in Types) type.Items.Add(I18n.T(t.name));
        var body = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(0, 8, 0, 0) };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        var ok = new Button { Text = "확인", DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat, AutoSize = true };
        var cancel = new Button { Text = "취소", DialogResult = DialogResult.Cancel, FlatStyle = FlatStyle.Flat, AutoSize = true };
        var test = new Button { Text = "시험 실행", FlatStyle = FlatStyle.Flat, AutoSize = true };
        var status = new Label { AutoSize = true, ForeColor = T.Cur.SubText, Margin = new Padding(6, 8, 6, 0) };
        buttons.Controls.AddRange(new Control[] { ok, cancel, test, status });
        f.Padding = new Padding(12, f.Padding.Top + 8, 12, 12);
        f.Controls.Add(body); f.Controls.Add(type); f.Controls.Add(buttons);
        f.AcceptButton = null; f.CancelButton = cancel;
        HostWindow.DarkBars(body); body.ControlAdded += (s, e) => { void D(Control c) { if (c is ListBox or TextBox { Multiline: true }) HostWindow.DarkBars(c); foreach (Control k in c.Controls) D(k); } D(e.Control); };

        var boxes = new Dictionary<string, TextBox>();
        TextBox appList = null; DeckTools.FlowBox steps = null; CheckBox wait = null;
        (string app, NowApps.Op op) nowPick = default;
        void Build()
        {
            foreach (Control c in body.Controls.Cast<Control>().ToList()) c.Dispose();
            boxes.Clear(); steps = null; appList = null; wait = null;
            string t = Types[type.SelectedIndex].key;
            if (t == "launch_multi")
            {
                LaunchModeRow(true);
                body.Controls.Add(new Label { Text = "한 줄에 프로그램 하나. 버튼을 누르면 모두 한꺼번에 실행됩니다.", AutoSize = true, MaximumSize = new Size(T.Dpi(470), 0), Margin = new Padding(0, 8, 0, 2) });
                appList = new TextBox
                {
                    Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true, Width = T.Dpi(470), Height = T.Dpi(120), BackColor = Card, ForeColor = Fg, Font = new Font("Consolas", Theme.Pt(9.5f)),
                    Text = cur != null && (string)cur["type"] == "launch_multi" ? AppsToText(cur["apps"] as JsonArray) : "",
                    PlaceholderText = I18n.T("위 목록에서 고르거나, 한 줄에 하나씩 경로를 적으세요")
                };
                body.Controls.Add(appList);
                DirectPanel(true);
                ApplyLaunchMode();
                return;
            }
            if (t == "macro")
            {
                steps = new DeckTools.FlowBox((string)cur?["type"] == "macro" ? cur["steps"] as JsonArray : null, 480, 420);
                body.Controls.Add(steps);
                return;
            }
            if (t == "now") { NowPanel(); return; }
            if (t == "launch") LaunchModeRow(false);
            foreach (var (key, label, hint) in Fields.GetValueOrDefault(t, Array.Empty<(string, string, string)>()))
            {
                body.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = T.Cur.SubText, Margin = new Padding(0, 6, 0, 2) });
                var tb = new TextBox { Width = T.Dpi(470), BackColor = Card, ForeColor = Fg, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = I18n.T(hint), Text = cur != null && (string)cur["type"] == t ? cur[key]?.ToString() ?? "" : "" };
                if (MultiFields.Contains(key)) { tb.Multiline = true; tb.AcceptsReturn = true; tb.ScrollBars = ScrollBars.Vertical; tb.Height = T.Dpi(70); tb.Font = new Font("Consolas", Theme.Pt(9f)); tb.Text = tb.Text.Replace("\r\n", "\n").Replace("\n", "\r\n"); }
                boxes[key] = tb; body.Controls.Add(tb);
            }
            if (t == "launch") { DirectPanel(false); ApplyLaunchMode(); }
            if (t == "command") { wait = new CheckBox { Text = "끝날 때까지 기다리기 (실패하면 알려 줌 · 다시 누르면 멈춤)", AutoSize = true, Margin = new Padding(0, 8, 0, 4), Checked = (string)cur?["type"] == "command" && cur["wait"]?.ToString() is "true" or "True" }; body.Controls.Add(wait); }
            if (t == "command") body.Controls.Add(new Label { Text = "주의: 아무 명령이나 실행됩니다. TapDeck 창의 '명령 실행 허용'이 켜져 있어야 합니다.", AutoSize = true, ForeColor = Color.Orange, MaximumSize = new Size(T.Dpi(470), 0) });
        }

        // ── Now 앱: 앱 고르기 → 동작 고르기 → 동작에 필요한 칸 ──
        void NowPanel()
        {
            var apps = NowApps.Scan().OrderBy(x => x.found == null).ToList();
            bool mine = cur != null && (string)cur["type"] == "now";
            Label Cap(string s) => new() { Text = s, AutoSize = true, ForeColor = T.Cur.SubText, MaximumSize = new Size(T.Dpi(470), 0), Margin = new Padding(0, 6, 0, 2) };
            var appBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = T.Dpi(470), BackColor = Card, ForeColor = Fg };
            var opBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = T.Dpi(470), BackColor = Card, ForeColor = Fg };
            foreach (var x in apps) appBox.Items.Add(NowApps.NameOf(x.app.Id) + " — " + I18n.T(x.app.Desc) + (x.found == null ? "  (" + I18n.T("설치 안 됨") + ")" : ""));
            var args = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0) };
            body.Controls.Add(Cap("앱")); body.Controls.Add(appBox); body.Controls.Add(Cap("동작")); body.Controls.Add(opBox); body.Controls.Add(args);
            List<NowApps.Op> ops = new();
            void PickOp()
            {
                args.Controls.Clear(); boxes.Clear();
                var op = ops[opBox.SelectedIndex]; string id = apps[appBox.SelectedIndex].app.Id;
                nowPick = (id, op);
                bool same = mine && (string)cur["app"] == id && ((string)cur["op"] ?? "open") == op.Id;
                foreach (var p in op.Params ?? Array.Empty<NowApps.Param>())
                {
                    args.Controls.Add(Cap(p.Label));
                    var tb = new TextBox { Width = T.Dpi(470), BackColor = Card, ForeColor = Fg, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = I18n.T(p.Hint), Text = same ? cur[p.Key]?.ToString() ?? "" : "" };
                    boxes[p.Key] = tb; args.Controls.Add(tb);
                }
                if (op.Admin) args.Controls.Add(Cap("관리자 권한이 필요합니다. TapDeck 이 일반 권한이면 누를 때 PC 에 확인 창이 뜹니다."));
                I18n.Apply(args);
            }
            void PickApp()
            {
                ops = NowApps.OpsFor(apps[appBox.SelectedIndex].app).ToList();
                opBox.Items.Clear(); foreach (var o in ops) opBox.Items.Add(I18n.T(o.Label));
                int i = mine && (string)cur["app"] == apps[appBox.SelectedIndex].app.Id ? ops.FindIndex(o => o.Id == ((string)cur["op"] ?? "open")) : 0;
                opBox.SelectedIndex = Math.Max(0, i);
            }
            opBox.SelectedIndexChanged += (s, e) => PickOp();
            appBox.SelectedIndexChanged += (s, e) => PickApp();
            appBox.SelectedIndex = Math.Max(0, mine ? apps.FindIndex(x => x.app.Id == (string)cur["app"]) : 0);
        }

        // ── 프로그램 실행: '설치된 프로그램에서 고르기' / '직접 경로 입력' ──
        string launchMode = cur != null && ((string)cur["type"] == "launch" || (string)cur["type"] == "launch_multi")
            ? ((string)cur["from"] == "installed" ? "installed" : "path") : "installed";
        Control pickPanel = null, directPanel = null;
        void ApplyLaunchMode()
        {
            if (pickPanel != null) pickPanel.Visible = launchMode == "installed";
            if (directPanel != null) directPanel.Visible = launchMode != "installed";
        }
        void LaunchModeRow(bool multi)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 4) };
            var rbApps = new RadioButton { Text = "설치된 프로그램에서 고르기", AutoSize = true, Checked = launchMode == "installed" };
            var rbPath = new RadioButton { Text = "직접 경로 입력", AutoSize = true, Checked = launchMode != "installed", Margin = new Padding(16, 3, 3, 3) };
            rbApps.CheckedChanged += (s, e) => { if (rbApps.Checked) { launchMode = "installed"; ApplyLaunchMode(); } };
            rbPath.CheckedChanged += (s, e) => { if (rbPath.Checked) { launchMode = "path"; ApplyLaunchMode(); } };
            row.Controls.Add(rbApps); row.Controls.Add(rbPath);
            body.Controls.Add(row);

            var panel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0) };
            var search = new TextBox { Width = T.Dpi(470), BackColor = Card, ForeColor = Fg, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = I18n.T("검색 (예: obs, 디스코드, 계산기)") };
            var list = new ListBox { Width = T.Dpi(470), Height = T.Dpi(150), BackColor = Card, ForeColor = Fg, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false, SelectionMode = multi ? SelectionMode.MultiExtended : SelectionMode.One };
            var info = new Label { AutoSize = true, ForeColor = T.Cur.SubText, Text = "설치된 프로그램을 불러오는 중…", MaximumSize = new Size(T.Dpi(470), 0) };
            panel.Controls.Add(search); panel.Controls.Add(list);
            List<InstalledApps.App> all = new();
            void Fill()
            {
                string q = search.Text.Trim();
                list.BeginUpdate(); list.Items.Clear();
                foreach (var a in all.Where(a => q.Length == 0 || a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Path.Contains(q, StringComparison.OrdinalIgnoreCase))) list.Items.Add(a);
                list.EndUpdate();
            }
            search.TextChanged += (s, e) => Fill();
            if (multi)
            {
                var add = new Button { Text = "선택한 프로그램 넣기 ↓", FlatStyle = FlatStyle.Flat, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
                void AddSel()
                {
                    var lines = list.SelectedItems.Cast<InstalledApps.App>().Select(a => a.Path).ToList();
                    if (lines.Count == 0 || appList == null) return;
                    appList.Text = appList.Text.TrimEnd() + (appList.Text.Trim().Length > 0 ? "\r\n" : "") + string.Join("\r\n", lines);
                    list.ClearSelected();
                }
                add.Click += (s, e) => AddSel();
                list.DoubleClick += (s, e) => AddSel();
                panel.Controls.Add(add);
                info.Text = "Ctrl · Shift 로 여러 개를 고른 뒤 '넣기' (두 번 눌러도 들어갑니다). 경로 뒤에 | 를 붙여 인수를 줄 수 있습니다.";
            }
            else
            {
                list.SelectedIndexChanged += (s, e) =>
                {
                    if (list.SelectedItem is InstalledApps.App a && boxes.TryGetValue("path", out var pb)) pb.Text = a.Path;
                };
            }
            panel.Controls.Add(info);
            body.Controls.Add(panel);
            pickPanel = panel;
            string doneText = multi ? info.Text : "고르면 아래 '프로그램 경로'에 들어갑니다. 스토어 앱은 인수를 받지 않습니다.";
            info.Text = "설치된 프로그램을 불러오는 중…";
            void Loaded(Task<List<InstalledApps.App>> t2)
            {
                if (list.IsDisposed) return;
                if (t2.IsFaulted) { info.Text = "목록을 불러오지 못했습니다. '직접 경로 입력'을 쓰세요."; return; }
                all = t2.Result; Fill(); info.Text = $"{all.Count}개 · " + doneText;
            }
            var load = InstalledApps.LoadAsync();
            if (load.IsCompleted) Loaded(load);   // 두 번째부터는 바로 (창 핸들이 아직 없어도)
            else load.ContinueWith(Loaded, TaskScheduler.FromCurrentSynchronizationContext());
        }
        void DirectPanel(bool multi)
        {
            var panel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0) };
            var browse = new Button { Text = multi ? "프로그램 찾아 추가…" : "찾아보기…", FlatStyle = FlatStyle.Flat, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
            browse.Click += (s, e) =>
            {
                using var dlg = new OpenFileDialog { Title = multi ? "추가할 프로그램" : "실행할 프로그램", Filter = "프로그램 (*.exe;*.lnk;*.bat;*.cmd)|*.exe;*.lnk;*.bat;*.cmd|모든 파일 (*.*)|*.*", Multiselect = multi };
                if (dlg.ShowDialog(f) != DialogResult.OK) return;
                if (multi && appList != null) appList.Text = appList.Text.TrimEnd() + (appList.Text.Trim().Length > 0 ? "\r\n" : "") + string.Join("\r\n", dlg.FileNames);
                else if (boxes.TryGetValue("path", out var pb)) pb.Text = dlg.FileName;
            };
            panel.Controls.Add(browse);
            panel.Controls.Add(new Label { Text = "문법 예시", AutoSize = true, ForeColor = T.Cur.SubText, Margin = new Padding(0, 10, 0, 2) });
            static string Ex(params (string code, string what)[] rows) => string.Join("\r\n", rows.Select(r => r.what == null ? r.code : r.code.PadRight(40) + "  " + I18n.T(r.what)));
            string ex = multi
                ? Ex((@"C:\Program Files\obs-studio\bin\64bit\obs64.exe | --startreplaybuffer", null),
                     ("chrome.exe | https://twitch.tv", null),
                     (@"%LOCALAPPDATA%\Discord\Update.exe | --processStart Discord.exe", null),
                     ("steam://rungameid/730", null),
                     (@"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", null),
                     ("# memo", "# 으로 시작하는 줄은 메모 (실행하지 않음)"))
                : Ex(("notepad.exe", "Windows 에 있는 프로그램 이름"),
                     (@"C:\Program Files\OBS\obs64.exe", "전체 경로 (따옴표 없이)"),
                     (@"%LOCALAPPDATA%\Discord\Update.exe", "환경 변수"),
                     (@"C:\Tools\start.bat  /  game.lnk", "배치 파일 / 바로 가기"),
                     ("discord:  /  steam://rungameid/730", "앱 주소"),
                     (@"shell:AppsFolder\<AppID>", "스토어 앱 (목록에서 고르면 자동)"),
                     ("--profile \"Game 1\"", "인수 칸 예시"),
                     (@"C:\Games", "작업 폴더 칸 예시"));
            var exBox = new TextBox { Text = ex, Multiline = true, ReadOnly = true, Width = T.Dpi(470), Height = T.Dpi(multi ? 122 : 150), BorderStyle = BorderStyle.FixedSingle, BackColor = Card, ForeColor = T.Cur.SubText, Font = new Font("Consolas", Theme.Pt(8.5f)), ScrollBars = ScrollBars.Horizontal, WordWrap = false };
            panel.Controls.Add(exBox);
            if (multi) panel.Controls.Add(new Label { Text = "인수는 '경로 | 인수' 처럼 | 뒤에. 경로에 띄어쓰기가 있어도 따옴표는 필요 없습니다.", AutoSize = true, ForeColor = T.Cur.SubText, MaximumSize = new Size(T.Dpi(470), 0) });
            body.Controls.Add(panel);
            directPanel = panel;
        }

        JsonObject Result(out string error)
        {
            error = null;
            string t = Types[type.SelectedIndex].key;
            var a = new JsonObject { ["type"] = t };
            if (t == "launch_multi")
            {
                var arr = new JsonArray();
                foreach (var raw in appList.Text.Split('\n'))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith('#')) continue;
                    int bar = line.IndexOf('|');
                    string p = (bar < 0 ? line : line[..bar]).Trim().Trim('"'), args = bar < 0 ? "" : line[(bar + 1)..].Trim();
                    if (p.Length == 0) continue;
                    var o = new JsonObject { ["path"] = p };
                    if (args.Length > 0) o["args"] = args;
                    if (InstalledApps.NameOf(p) is string nm) o["name"] = nm;
                    arr.Add(o);
                }
                if (arr.Count == 0) { error = "실행할 프로그램을 한 줄에 하나씩 적으세요"; return null; }
                a["apps"] = arr;
                a["from"] = launchMode;
                return a;
            }
            if (t == "macro")
            {
                if (!steps.Read(out error)) return null;
                if (steps.Steps.Count == 0) { error = "단계를 하나 이상 넣으세요"; return null; }
                a["steps"] = steps.Steps.DeepClone();
                return a;
            }
            if (t == "now")
            {
                a["app"] = nowPick.app; a["op"] = nowPick.op.Id;
                foreach (var p in nowPick.op.Params ?? Array.Empty<NowApps.Param>())
                {
                    string v = boxes[p.Key].Text.Trim();
                    if (v.Length > 0) a[p.Key] = v;
                    else if (!p.Optional) { error = $"'{p.Label}' 칸을 채우세요"; return null; }
                }
                return a;
            }
            foreach (var (k, tb) in boxes)
            {
                string v = tb.Text.Trim();
                if (v.Length == 0) continue;
                if (IntFields.Contains(k)) { if (int.TryParse(v, out int n)) a[k] = n; else { error = I18n.T(Fields[t].First(x => x.key == k).label) + ": " + I18n.T("숫자로 적으세요"); return null; } }
                else a[k] = k == "text" ? tb.Text : MultiFields.Contains(k) ? tb.Text.Replace("\r\n", "\n") : v;
            }
            if (wait?.Checked == true) a["wait"] = true;
            // 비워 두면 눌러도 아무 일이 없는 칸은 여기서 알려 준다
            string need = t switch { "hotkey" => "keys", "key" => "key", "launch" => "path", "url" or "http" => "url", "sound" => "file", "command" => "cmd", "media" or "power" or "obs" => "action", "app_volume" => "app", "audio_device" => "device", _ => null };
            if (need != null && a[need] == null) { error = I18n.T("칸을 채우세요: ") + I18n.T(Fields[t].First(x => x.key == need).label); return null; }
            if (t is "volume" or "app_volume" && a["delta"] == null && a["level"] == null && a["mute"] == null) { error = "변화량, 값, 음소거 가운데 하나를 적으세요"; return null; }
            try { if (t == "hotkey") Input.Parse((string)a["keys"]); else if (t == "key") Input.Known((string)a["key"]); } catch (ArgumentException ex) { error = ex.Message; return null; }
            if (t == "launch")
            {
                a["from"] = launchMode;
                if (InstalledApps.NameOf((string)a["path"] ?? "") is string nm) a["name"] = nm;
            }
            return a;
        }

        static string AppsToText(JsonArray apps) => string.Join("\r\n", (apps ?? new JsonArray()).Select(x =>
            (string)x?["path"] + (string.IsNullOrEmpty((string)x?["args"]) ? "" : " | " + (string)x["args"])));
        type.SelectedIndexChanged += (s, e) => Build();
        type.SelectedIndex = Math.Max(0, Array.FindIndex(Types, t => t.key == ((string)cur?["type"] ?? "hotkey")));
        test.Click += async (s, e) =>
        {
            var a = Result(out var err); if (a == null) { status.Text = err; return; }
            try { status.Text = await Program.Deck.Press("dialog|" + f.GetHashCode(), a); } catch (Exception ex) { status.Text = "실패: " + ex.Message; }
        };
        ok.Click += (s, e) => { if (Result(out var err) == null) { status.Text = err; f.DialogResult = DialogResult.None; } };
        return f.ShowDialog(owner) == DialogResult.OK ? Result(out _) : null;
    }
}
