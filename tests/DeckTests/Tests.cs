using System.Text.Json.Nodes;
using PcLink;

int bad = 0, good = 0;
void Ok(bool ok, string name) { if (ok) good++; else { bad++; Console.WriteLine("FAIL " + name); } }
void Eq(object got, object want, string name) => Ok(Equals(got, want), $"{name}: got <{got}> want <{want}>");
JsonNode J(string s) => JsonNode.Parse(s);

// 창이 필요한 시험은 따로 (DeckTests window): 가려진 창의 조각을 찍고, 꺼내지 않고 누르기
if (args.Contains("window"))
{
    PcLink.Program.Cfg = new HostConfig(); int hits = 0;
    var th = new Thread(() =>
    {
        var f = new Form { Text = "Piece test", StartPosition = FormStartPosition.Manual, Location = new(60, 60), ClientSize = new(500, 300), BackColor = Color.Navy };
        var b = new Button { Bounds = new(300, 200, 120, 60), BackColor = Color.Lime, FlatStyle = FlatStyle.Flat, Text = "" }; b.FlatAppearance.BorderSize = 0; b.Click += (s, e) => hits++; f.Controls.Add(b);
        var cover = new Form { Text = "", StartPosition = FormStartPosition.Manual, Bounds = new(40, 40, 700, 500), BackColor = Color.Red, ShowInTaskbar = false }; f.Shown += (s, e) => cover.Show();
        Application.Run(f);
    }); th.SetApartmentState(ApartmentState.STA); th.IsBackground = true; th.Start(); await Task.Delay(1500);
    var p = new JsonObject { ["app"] = "DeckTests", ["title"] = "piece TEST", ["quiet"] = true, ["w"] = 40, ["h"] = 40 }; Bitmap All() { var q = p.DeepClone(); q["x"] = 0; q["y"] = 0; q["w"] = 5000; q["h"] = 5000; return DeckPiece.Crop(q, 1200); }
    using var all = All(); int bx = -1, by = -1; for (int y = 0; y < all.Height && bx < 0; y++) for (int x = 0; x < all.Width; x++) if (all.GetPixel(x, y).ToArgb() == Color.Lime.ToArgb()) { bx = x; by = y; break; }
    Ok(bx > 0, "a covered window is still drawn"); p["x"] = bx + 20; p["y"] = by + 10; p["ww"] = all.Width; p["wh"] = all.Height; using (var c = DeckPiece.Crop(p, 300)) Eq(c.GetPixel(20, 20).ToArgb(), Color.Lime.ToArgb(), "the picked part");
    await DeckPiece.Click(p, 0.5, 0.5); await Task.Delay(300); Eq(hits, 1, "quiet click reaches the control"); p["x"] = 10; p["y"] = 120; await DeckPiece.Click(p, 0.5, 0.5); await Task.Delay(300); Eq(hits, 1, "beside it does not");
    try { using var x = DeckPiece.Crop(new JsonObject { ["app"] = "DeckTests", ["title"] = "nope" }, 100); Ok(false, "title filter"); } catch (InvalidOperationException) { Ok(true, "title filter"); }
    File.WriteAllText(args[^1], $"{good} ok, {bad} failed"); return bad;
}

// ── 상황 규칙 (폰 앱도 같은 표로 시험) ──
{
    var t = J(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "rules.json")));
    int n = 0;
    foreach (var c in t["cases"].AsArray())
    {
        var h = DeckRules.Pick(t["deck"], (string)c["exe"], DateTime.Parse((string)c["at"]), (string)c["device"]);
        Eq(h?.Key, (string)c["hit"], "rule " + n); Eq(h?.Page, (string)c["page"], "rule page " + n); n++;
    }
    var d = t["deck"].DeepClone(); d["rulesOn"] = false;
    Ok(DeckRules.Pick(d, "obs64.exe", DateTime.Now, "Desk tablet") == null, "rules off");
    Ok(DeckRules.Pick(J("""{"pages":[{"id":"x"}],"rulesOn":true,"rules":[{"id":"z","page":"x"}]}"""), "", DateTime.Now, "") is { Page: "x" }, "no condition = always");
    Ok(DeckRules.Pick(J("""{"pages":[{"id":"x"}]}"""), "a.exe", DateTime.Now, "") == null, "old deck has no rules");
    Ok(DeckRules.InTime("22:00", "06:00", DateTime.Parse("2026-01-01T03:00")) && !DeckRules.InTime("22:00", "06:00", DateTime.Parse("2026-01-01T12:00")), "over midnight");
    Ok(DeckRules.Minutes("25:00") < 0 && DeckRules.Minutes("abc") < 0 && DeckRules.Minutes("24:00") == 1440, "bad times");
}

// ── 비교 · 하나만 되돌리기 ──
var A = J("""
{ "columns":5, "pages":[
 { "id":"m", "name":"Main", "buttons":[ {"id":"1","label":"One","color":"#111111"}, {"id":"2","label":"Two"}, {"id":"3","label":"Three","kind":"toggle","state":false}, {"id":"4","label":"Four"} ] },
 { "id":"w", "name":"Work", "buttons":[ {"id":"5","label":"Five"} ] } ] }
""");
JsonNode Mut(Action<JsonNode> f) { var d = A.DeepClone(); f(d); return d; }
string Keys(JsonNode b) => string.Join(" ", DeckDiff.Compare(A, b).Select(x => x.What + "=" + x.Key));
bool Back(JsonNode b) { var d = b; for (int i = 0; i < 20; i++) { var c = DeckDiff.Compare(A, d); if (c.Count == 0) return true; d = DeckDiff.Take(A, d, c[0].Key); } return false; }
{
    var M = A["pages"][0]["buttons"];
    Eq(Keys(A), "", "same");
    Eq(Keys(Mut(d => d["pages"][0]["buttons"][2]["state"] = true)), "", "toggle state is not an edit");
    var ch = Mut(d => { d["pages"][0]["buttons"][0]["label"] = "Uno"; d["pages"][0]["buttons"][0]["color"] = "#222222"; });
    Eq(Keys(ch), "changed=btn:1", "changed"); Eq(DeckDiff.Compare(A, ch)[0].Detail, "이름, 색", "what changed");
    Eq(Keys(Mut(d => d["pages"][0]["buttons"].AsArray().RemoveAt(1))), "removed=btn:2", "removed");
    Eq(Keys(Mut(d => d["pages"][0]["buttons"].AsArray().Insert(1, J("""{"id":"9","label":"New"}""")))), "added=btn:9", "added (others not moved)");
    var mv = Mut(d => { var l = d["pages"][0]["buttons"].AsArray(); var x = l[0]; l.RemoveAt(0); l.Add(x); });
    Eq(Keys(mv), "moved=move:1", "one drag = one move");
    var pg = Mut(d => { var x = d["pages"][0]["buttons"][1]; d["pages"][0]["buttons"].AsArray().RemoveAt(1); d["pages"][1]["buttons"].AsArray().Add(x); });
    Eq(Keys(pg), "moved=move:2", "to another page");
    Eq(Keys(Mut(d => d["pages"].AsArray().RemoveAt(1))), "page_removed=page:w", "page removed (its buttons not listed)");
    Eq(Keys(Mut(d => d["columns"] = 6)), "settings=settings", "settings");
    Eq(Keys(Mut(d => { d["pages"][1]["name"] = "Job"; })), "page_changed=pageset:w", "page renamed");
    Eq(Keys(Mut(d => { var x = d["pages"][0]; d["pages"].AsArray().RemoveAt(0); d["pages"].AsArray().Add(x); })), "page_changed=order", "page order");
    var all = Mut(d =>
    {
        d["gap"] = 3; d["pages"][0]["name"] = "Z"; var l = d["pages"][0]["buttons"].AsArray(); l.RemoveAt(3); var x = l[0]; l.RemoveAt(0); d["pages"][1]["buttons"].AsArray().Insert(0, x);
        l.Add(J("""{"id":"8","label":"New"}""")); d["pages"].AsArray().Add(J("""{"id":"q","name":"Q","buttons":[{"id":"7","label":"S"}]}"""));
    });
    foreach (var (b, name) in new[] { (ch, "change"), (mv, "move"), (pg, "page move"), (all, "all"), (Mut(d => d["pages"].AsArray().RemoveAt(0)), "page gone"), (Mut(d => d["pages"][0]["buttons"].AsArray().RemoveAt(0)), "button gone") }) Ok(Back(b), "taking back one by one: " + name);
    var both = Mut(d => { var x = d["pages"][1]["buttons"][0]; d["pages"].AsArray().RemoveAt(1); d["pages"][0]["buttons"].AsArray().Add(x.DeepClone()); });
    var r = DeckDiff.Take(A, both, "page:w");
    Eq(r["pages"].AsArray().SelectMany(p => p["buttons"].AsArray()).Count(b => (string)b["id"] == "5"), 1, "a moved button never doubles");
    var on = Mut(d => { d["pages"][0]["buttons"][2]["state"] = true; d["pages"][0]["buttons"][2]["label"] = "x"; });
    Eq((bool?)DeckDiff.Take(A, on, "btn:3")["pages"][0]["buttons"][2]["state"], true, "toggle keeps its state (one)");
    Eq((bool?)DeckDiff.KeepStates(A, on)["pages"][0]["buttons"][2]["state"], true, "toggle keeps its state (all)");
}

// ── 되돌리기 기록 ──
{
    string dir = Path.Combine(Path.GetTempPath(), "tapdeck-test-" + Guid.NewGuid().ToString("N"));
    var h = new DeckHistory(dir); var now = A.DeepClone();
    void Edit(string label) { var n = now.DeepClone(); n["pages"][0]["buttons"][0]["label"] = label; h.Edited(now, n, "Phone"); now = n; }
    string Now() => (string)now["pages"][0]["buttons"][0]["label"];
    Ok(h.Step(now, false) == null, "nothing to undo");
    Edit("a"); Edit("b"); Edit("b"); Edit("c");
    Eq(h.List().Count, 3, "same content adds nothing");
    now = h.Step(now, false).Value.deck; Eq(Now(), "b", "undo 1"); now = h.Step(now, false).Value.deck; Eq(Now(), "a", "undo 2");
    now = h.Step(now, true).Value.deck; Eq(Now(), "b", "redo"); Edit("d"); Ok(h.NextRedo() == null, "a new edit clears redo");
    now = h.Step(now, false).Value.deck; Eq(Now(), "b", "undo after edit");
    Eq((string)h.Deck(h.List()[^1].Id)["pages"][0]["buttons"][0]["label"], "One", "oldest");
    File.WriteAllText(Path.Combine(dir, "9999999999999999999.gz"), "broken"); Ok(h.List().All(x => x != null), "broken file is skipped");
    now = h.Step(now, false).Value.deck; Eq(Now(), "a", "undo passes a broken file");
    for (int i = 0; i < 50; i++) Edit("n" + i); Ok(h.List().Count <= 40, "keeps 40");
    try { h.Deck("..\\x"); Ok(false, "id check"); } catch (ArgumentException) { Ok(true, "id check"); }
    h.Remove(); Ok(!Directory.Exists(dir), "removed");
}

// ── 흐름 ──
{
    var log = new List<string>(); var st = new Dictionary<string, string> { ["mic"] = "on" };
    async Task<string> Run(JsonNode a, CancellationToken c) { await Task.Yield(); string t = (string)a["text"] ?? (string)a["key"] + ":" + (string)a["state"]; if (t == "boom") throw new InvalidOperationException("boom"); if (t == "off") st["mic"] = "off"; lock (log) log.Add(t); return t; }
    FlowRun Go(string steps, bool step = false) { log.Clear(); return new FlowRun(Run, f => Task.FromResult(st.GetValueOrDefault((string)f?["kind"] ?? "", "none")), step).Start(J(steps).AsArray()); }
    string T(string x) => $$"""{"type":"text","text":"{{x}}"}""";
    async Task<FlowRun> End(FlowRun f) { await Task.WhenAny(f.Done, Task.Delay(8000)); return f; }
    var f1 = await End(Go($$"""[{{T("1")}},{"type":"if","from":{"kind":"mic"},"is":"on","then":[{{T("yes")}}],"else":[{{T("no")}}]},{"type":"repeat","times":3,"steps":[{{T("r")}}]},{{T("2")}}]"""));
    Eq(string.Join(",", log), "1,yes,r,r,r,2", "if + repeat"); Eq(f1.State, "ok", "ok");
    await End(Go($$"""[{"type":"repeat","from":{"kind":"mic"},"is":"on","steps":[{{T("r")}},{{T("off")}}]},{"type":"if","from":{"kind":"mic"},"then":[{{T("yes")}}],"else":[{{T("no")}}]}]"""));
    Eq(string.Join(",", log), "r,off,no", "repeat while"); st["mic"] = "on";
    await End(Go($$"""[{"type":"if","from":{"kind":"zzz"},"is":"off","then":[{{T("bad")}}]},{{T("end")}}]""")); Eq(string.Join(",", log), "end", "unknown is not 'off'");
    var f2 = Go($$"""[{"type":"wait","from":{"kind":"mic"},"is":"off","sec":10},{{T("done")}}]"""); await Task.Delay(400); Ok(f2.Alive && log.Count == 0, "waits"); st["mic"] = "off"; await End(f2); Eq(string.Join(",", log), "done", "goes on"); st["mic"] = "on";
    var f3 = await End(Go($$"""[{"type":"wait","from":{"kind":"mic"},"is":"off","sec":1},{{T("never")}}]""")); Eq(f3.State + log.Count, "bad0", "timeout stops");
    var f4 = await End(Go($$"""[{"type":"wait","from":{"kind":"mic"},"is":"off","sec":1,"fail":"go"},{{T("on")}}]""")); Eq(f4.State + string.Join(",", log), "okon", "timeout goes on");
    var f5 = await End(Go($$"""[{"type":"repeat","times":2,"steps":[{{T("a")}},{{T("boom")}}]},{{T("z")}}]""")); Eq(f5.State + f5.Message + string.Join(",", log), "badbooma", "error stops");
    var f6 = Go($$"""[{"type":"key","key":"shift","state":"down"},{"type":"delay","ms":60000}]"""); await Task.Delay(200); f6.Stop(); await End(f6); Eq(f6.State + string.Join(",", log), "stoppedshift:down,shift:up", "held keys are let go");
    var f7 = await End(Go($$"""[{{T("a")}},{"type":"stop","text":"bye"},{{T("b")}}]""")); Eq(f7.State + f7.Message + log.Count, "okbye1", "stop");
    var f8 = Go($$"""[{{T("a")}},{"type":"if","from":{"kind":"mic"},"then":[{{T("b")}}]},{{T("c")}}]""", true); await Task.Delay(100); Eq(f8.State + f8.At + log.Count, "paused00", "step: before the first");
    f8.Next(); await Task.Delay(100); Eq(f8.At + string.Join(",", log), "1a", "step: one"); f8.Next(); await Task.Delay(100); Eq(f8.At, "1.then.0", "step: into the branch"); f8.Go(); await End(f8); Eq(f8.State + string.Join(",", log), "oka,b,c", "step: the rest");
    Ok(!FlowRun.IsFlow(J($$"""{"type":"macro","steps":[{{T("a")}},{"type":"delay","ms":10}]}""")) && FlowRun.IsFlow(J($$"""{"type":"macro","steps":[{"type":"macro","steps":[{"type":"wait"}]}]}""")), "old macros stay macros");
    Ok(FlowRun.IsFlow(J("""{"type":"command","cmd":"x","wait":true}""")) && !FlowRun.IsFlow(J("""{"type":"command","cmd":"x"}""")), "command that waits");
    int runs = 0; async Task<string> Slow(JsonNode a, CancellationToken c) { runs++; await Task.Delay(20000, c); return ""; }
    var press = FlowRuns.Press("k", J("""{"type":"command","cmd":"x","wait":true}"""), Slow); await Task.Delay(200);
    Eq(FlowRuns.LastOf("k").S, "busy", "button shows busy"); await FlowRuns.Press("k", J("""{"type":"command","cmd":"x","wait":true}"""), Slow); await press; Eq(runs + FlowRuns.LastOf("k").S, "1off", "second press stops");
    try { await FlowRuns.Press("k2", J("""{"type":"command","cmd":"x","wait":true}"""), (a, c) => throw new InvalidOperationException("no")); Ok(false, "failure is told"); } catch (InvalidOperationException) { Eq(FlowRuns.LastOf("k2").S, "bad", "button shows the failure"); }
}

// ── 1.9.2: 키 이름 · 실행 준비 · 긴 매크로 ──
{
    string K(string s) { try { return string.Join(" ", PcLink.Input.Parse(s).Select(v => PcLink.Input.Name(v))); } catch (ArgumentException) { return "error"; } }
    Eq(K("ctrl+shift+esc"), "ctrl shift esc", "keys"); Eq(K("ctrl+foo"), "error", "an unknown key is told, not left out"); Eq(K("ctrl++"), "ctrl plus", "plus key"); Eq(K("+"), "plus", "plus alone"); Eq(K("ctrl + num1"), "ctrl vk97", "number pad"); Eq(K(""), "error", "empty");
    var tmp = Directory.CreateTempSubdirectory("td 한글").FullName; string exe = Path.Combine(tmp, "a b.exe"); File.WriteAllText(exe, "");
    var i = Deck.LaunchInfo(new JsonObject { ["path"] = $"\"{exe}\"", ["args"] = "--x \"Game 1\"" }); Eq(i.FileName + "|" + i.Arguments + "|" + i.WorkingDirectory, exe + "|--x \"Game 1\"|" + tmp, "quoted path, own folder");
    Eq(Deck.LaunchInfo(new JsonObject { ["path"] = $"\"{exe}\" -y" }).Arguments, "-y", "arguments behind a quoted path"); Eq(Deck.LaunchInfo(new JsonObject { ["path"] = "notepad.exe" }).FileName, "notepad.exe", "short name stays");
    foreach (var bad0 in new[] { new JsonObject { ["path"] = "  " }, new JsonObject { ["path"] = exe, ["cwd"] = @"Q:\none" } }) try { Deck.LaunchInfo(bad0); Ok(false, "bad launch"); } catch (Exception ex) when (ex is ArgumentException or DirectoryNotFoundException) { good++; }
    Directory.Delete(tmp, true);
    Eq(Deck.WebAddress("youtube.com/watch?v=1"), "https://youtube.com/watch?v=1", "address without https"); Eq(Deck.WebAddress("steam://rungameid/730") + Deck.WebAddress("discord:") + Deck.WebAddress("http://a"), "steam://rungameid/730discord:http://a", "others stay");
    Ok(FlowRun.IsFlow(J("""{"type":"macro","steps":[{"type":"text","text":"a"},{"type":"delay","ms":60000}]}""")), "a long wait can be stopped");
}

// ── 1.9.2: 깨진 덱 · 둘이 함께 고친 덱 · 안전한 파일 ──
{
    var c = DeckCheck.Clean(J("""{"columns":"6","rows":{},"rules":3,"pages":[null,5,{"id":"a","buttons":[null,{"id":"1","label":7,"action":"x"},{"id":"1","label":"dup"},{"label":"no id"}]},{"id":"a","name":null,"buttons":{}}]}"""));
    Eq((int)c["columns"], 6, "number as text"); Ok(!c.ContainsKey("rows") && !c.ContainsKey("rules"), "wrong kinds dropped"); var pg = c["pages"].AsArray(); Eq(pg.Count, 2, "only pages"); var bs = pg[0]["buttons"].AsArray(); Eq(bs.Count, 3, "only buttons");
    Ok(bs.Select(b => (string)b["id"]).Distinct().Count() == 3 && (string)pg[0]["id"] != (string)pg[1]["id"], "ids are single"); Eq((string)bs[0]["label"], "7", "label as text"); Ok(bs[0]["action"] == null && pg[1]["buttons"] is JsonArray, "shapes"); DeckDiff.Compare(c, A);
    foreach (var no in new[] { "[]", "{}", """{"pages":[]}""", """{"pages":[1]}""" }) try { DeckCheck.Clean(J(no)); Ok(false, "not a deck " + no); } catch (ArgumentException) { good++; }
    var full = J(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "rules.json")))["deck"]; string was = full.ToJsonString(); DeckCheck.Clean(full); Ok(full["rules"] is JsonArray && full["rulesOn"] != null && was.Length <= full.ToJsonString().Length, "a good deck keeps its fields");

    string M(JsonNode mine, JsonNode theirs, out int n) { var (d, k) = DeckCheck.Merge(A, mine, theirs); n = k; return string.Join(" ", d["pages"].AsArray().Select(p => (string)p["id"] + ":" + string.Join(",", p["buttons"].AsArray().Select(b => (string)b["label"])))) + " c" + d["columns"]; }
    var mine = Mut(d => { d["pages"][0]["buttons"][0]["label"] = "Mine"; d["columns"] = 7; });
    Eq(M(mine, Mut(d => { d["pages"][0]["buttons"][1]["label"] = "Theirs"; d["pages"][0]["buttons"].AsArray().RemoveAt(3); d["gap"] = 3; }), out int n1), "m:Mine,Theirs,Three w:Five c7", "both edits stay"); Eq(n1, 3, "counted");
    Eq(M(mine, Mut(d => { d["pages"][0]["buttons"][0]["label"] = "Theirs"; d["columns"] = 9; }), out _), "m:Mine,Two,Three,Four w:Five c7", "same button: the one saving wins");
    Eq(M(mine, Mut(d => { d["pages"].AsArray().RemoveAt(0); }), out _), "m:Mine,Two,Three,Four w:Five c7", "a page being edited is not removed");
    Eq(M(mine, Mut(d => { d["pages"].AsArray().RemoveAt(1); d["pages"].AsArray().Add(J("""{"id":"n","name":"N","buttons":[{"id":"9","label":"New"}]}""")); }), out _), "m:Mine,Two,Three,Four n:New c7", "their pages come along");
    Eq(M(Mut(d => d["pages"].AsArray().RemoveAt(1)), Mut(d => d["pages"][1]["buttons"][0]["label"] = "X"), out _), "m:One,Two,Three,Four c5", "a page I removed stays removed");
    Eq(M(A, A, out int n0) + n0, "m:One,Two,Three,Four w:Five c50", "nothing new");

    string dir = Directory.CreateTempSubdirectory("tdsafe").FullName, f = Path.Combine(dir, "x.json"); Func<string, JsonNode> P = s => JsonNode.Parse(s);
    Eq(SafeFile.Read(f, P).from, SafeFile.From.None, "no file"); SafeFile.Write(f, "{\"v\":1}"); SafeFile.Write(f, "{\"v\":2}"); Eq((int)SafeFile.Read(f, P).value["v"], 2, "last one");
    File.WriteAllBytes(f, new byte[300]); var r = SafeFile.Read(f, P); Eq(r.from + ((int)r.value["v"]).ToString(), "Backup2", "zeroed file: the second copy"); Eq(Directory.GetFiles(dir, "*.bad-*").Length, 1, "the broken one is kept");
    File.WriteAllText(f + ".bak", "nope"); Eq(SafeFile.Read(f, P).from, SafeFile.From.Lost, "both broken");
    SafeFile.Write(f, "{\"v\":3}"); SafeFile.Write(f, "{\"v\":4}"); using (File.Open(f, FileMode.Open, FileAccess.Read, FileShare.None)) { r = SafeFile.Read(f, P); Eq(r.from, SafeFile.From.Locked, "held by another program"); }
    Directory.Delete(dir, true);
}

{
    Eq(NamuLabs.SupportCore.Redact("  \"obsPassword\": \"my, secret \\\"word\\\" 1\","), "  \"obsPassword\": \"[가림]\",", "whole password hidden in a bug report");
}

// ── 상태: 글자 · 파일 ──
{
    var f = J("""{"on":"\"state\": \"on\"","busy":"queued","bad":"failure"}""");
    Eq(StateWatch.Match("{\"state\": \"on\"}", f, true).S, "on", "text on"); Eq(StateWatch.Match("{}", f, true).S, "off", "text off"); Eq(StateWatch.Match("Queued failure", f, true).S, "bad", "bad first"); Eq(StateWatch.Match("QUEUED", f, true).S, "busy", "busy");
    string p = Path.GetTempFileName(); File.WriteAllText(p, new string('x', 100000) + "BUILD OK");
    Eq(StateWatch.FileState(new JsonObject { ["path"] = p, ["on"] = "build ok" }).S, "on", "end of a long file"); File.Delete(p); Eq(StateWatch.FileState(new JsonObject { ["path"] = p }).S, "off", "no file");
    Eq(StateWatch.FileState(new JsonObject { ["path"] = @"\\server\share\x" }).S, "bad", "no network paths");
}

// ── 화면 조각: 창 크기가 바뀌었을 때 ──
{
    Rectangle P(string xywh, int w, int h) { var v = xywh.Split(',').Select(int.Parse).ToArray(); return DeckPiece.Place(new JsonObject { ["x"] = v[0], ["y"] = v[1], ["w"] = v[2], ["h"] = v[3], ["ww"] = 1000, ["wh"] = 800 }, w, h); }
    Eq(P("10,20,100,50", 1000, 800), new Rectangle(10, 20, 100, 50), "same size"); Eq(P("10,20,100,50", 1400, 900), new Rectangle(10, 20, 100, 50), "top left stays");
    Eq(P("880,740,100,50", 1400, 900), new Rectangle(1280, 840, 100, 50), "bottom right follows"); Eq(P("450,20,100,50", 1400, 800), new Rectangle(650, 20, 100, 50), "middle stays in the middle");
    Eq(P("0,0,1000,800", 500, 400), new Rectangle(0, 0, 500, 400), "whole window scales"); var s = P("880,740,100,50", 60, 40); Ok(s.X >= 0 && s.Right <= 60 && s.Bottom <= 40, "stays inside a tiny window");
}

Console.WriteLine($"{good} ok, {bad} failed");
return bad == 0 ? 0 : 1;
