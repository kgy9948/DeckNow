using System.Text.Json.Nodes;

namespace PcLink;

/// <summary>
/// 덱 두 개의 다른 점 (되돌리기 목록 · 덱 비교). 켜기/끄기의 지금 상태(state)는 다른 점으로 치지 않는다.
/// 바뀐 것마다 key 가 있어 그것만 예전으로 되돌릴 수 있다 (Take).
/// </summary>
public static class DeckDiff
{
    /// <param name="What">added · removed · changed · moved · page_added · page_removed · page_changed · settings</param>
    public sealed record Change(string Key, string What, string Page, string Label, string Detail);

    static JsonArray Pages(JsonNode d) => d?["pages"] as JsonArray ?? new JsonArray();
    static JsonArray Btns(JsonNode p) => p?["buttons"] as JsonArray ?? new JsonArray();
    static string Id(JsonNode n) => (n as JsonObject)?["id"]?.ToString() ?? "";
    static string Name(JsonNode p) => p?["name"]?.ToString() ?? "";
    static string Label(JsonNode b) { string l = (b?["label"]?.ToString() ?? "").Replace("\n", " ").Trim(); return l.Length > 0 ? l : (string)b?["kind"] == "empty" ? "빈 칸" : "이름 없는 버튼"; }
    static JsonObject Bare(JsonNode b) { var c = b.DeepClone().AsObject(); c.Remove("state"); return c; }
    static bool Same(JsonNode a, JsonNode b) => JsonNode.DeepEquals(a, b);

    static readonly Dictionary<string, string> Words = new()
    {
        ["label"] = "이름", ["icon"] = "아이콘", ["image"] = "그림", ["color"] = "색", ["textColor"] = "글자 색", ["labelSize"] = "글자 크기", ["hideLabel"] = "이름 숨기기", ["kind"] = "종류",
        ["action"] = "누를 때", ["longAction"] = "길게 누를 때", ["doubleAction"] = "두 번 누를 때", ["tripleAction"] = "세 번 누를 때", ["offAction"] = "끌 때", ["left"] = "왼쪽", ["right"] = "오른쪽", ["press"] = "가운데",
        ["onLabel"] = "켜졌을 때 이름", ["onIcon"] = "켜졌을 때 아이콘", ["onColor"] = "켜졌을 때 색", ["live"] = "실시간 값", ["slider"] = "슬라이더", ["page"] = "열 페이지", ["stateFrom"] = "상태 그림", ["piece"] = "화면 조각", ["deepAction"] = "더 길게 누를 때",
        ["columns"] = "열", ["rows"] = "행", ["gap"] = "간격", ["radius"] = "모서리", ["background"] = "배경", ["autoSwitch"] = "자동 전환", ["rules"] = "상황 규칙", ["rulesOn"] = "상황 덱", ["preferBig"] = "크게 보기", ["tapMs"] = "두·세 번 간격", ["longMs"] = "길게 누르기", ["dialDeg"] = "다이얼 한 칸",
        ["name"] = "이름", ["hidden"] = "숨김", ["apps"] = "자동 전환 프로그램"
    };
    static string Fields(JsonObject a, JsonObject b, params string[] skip) =>
        string.Join(", ", a.Select(x => x.Key).Union(b.Select(x => x.Key)).Where(k => !skip.Contains(k) && !Same(a[k], b[k])).Select(k => Words.GetValueOrDefault(k, k)).Distinct());

    /// <summary>a(예전) → b(지금) 에서 바뀐 것</summary>
    public static List<Change> Compare(JsonNode a, JsonNode b)
    {
        var list = new List<Change>();
        var pa = Pages(a).Where(p => p is JsonObject).ToList(); var pb = Pages(b).Where(p => p is JsonObject).ToList();
        string set = Fields(a as JsonObject ?? new(), b as JsonObject ?? new(), "pages");
        if (set.Length > 0) list.Add(new("settings", "settings", "", "덱 설정", set));
        foreach (var p in pa.Where(p => pb.All(q => Id(q) != Id(p)))) list.Add(new("page:" + Id(p), "page_removed", Name(p), Name(p), $"버튼 {Btns(p).Count}개"));
        foreach (var p in pb.Where(p => pa.All(q => Id(q) != Id(p)))) list.Add(new("page:" + Id(p), "page_added", Name(p), Name(p), $"버튼 {Btns(p).Count}개"));
        var both = pb.Where(q => pa.Any(p => Id(p) == Id(q))).ToList();
        if (!pa.Where(p => pb.Any(q => Id(q) == Id(p))).Select(Id).SequenceEqual(both.Select(Id))) list.Add(new("order", "page_changed", "", "페이지", "순서"));
        foreach (var q in both)
        {
            string f = Fields(pa.First(x => Id(x) == Id(q)).AsObject(), q.AsObject(), "buttons");
            if (f.Length > 0) list.Add(new("pageset:" + Id(q), "page_changed", Name(q), Name(q), f));
        }
        // 버튼은 페이지를 넘어서도 같은 id 로 따라간다
        var fa = Flat(pa); var fb = Flat(pb);
        foreach (var (id, x) in fa) if (!fb.ContainsKey(id) && pb.Any(q => Id(q) == x.page)) list.Add(new("btn:" + id, "removed", x.name, Label(x.b), ""));
        foreach (var (id, y) in fb)
        {
            if (!fa.TryGetValue(id, out var x)) { if (pa.Any(q => Id(q) == y.page)) list.Add(new("btn:" + id, "added", y.name, Label(y.b), "")); continue; }
            string f = Fields(Bare(x.b), Bare(y.b));
            if (f.Length > 0) list.Add(new("btn:" + id, "changed", y.name, Label(y.b), f));
            if (x.page != y.page && pb.Any(q => Id(q) == x.page)) list.Add(new("move:" + id, "moved", y.name, Label(y.b), x.name + " → " + y.name));
        }
        // 같은 페이지 안의 순서: 하나를 옮기면 하나만 나오게 (가장 긴 '그대로인 줄' 밖의 것)
        foreach (var q in both)
        {
            var old = Btns(pa.First(x => Id(x) == Id(q))).Select(Id).ToList(); var now = Btns(q).Select(Id).ToList();
            var oc = old.Where(now.Contains).ToList(); var nc = now.Where(old.Contains).ToList();
            if (oc.SequenceEqual(nc)) continue;
            var keep = Longest(nc.Select(i => oc.IndexOf(i)).ToList());
            for (int i = 0; i < nc.Count; i++) if (!keep.Contains(i) && fb.TryGetValue(nc[i], out var m)) list.Add(new("move:" + nc[i], "moved", Name(q), Label(m.b), $"{oc.IndexOf(nc[i]) + 1}번째 → {i + 1}번째"));
        }
        return list;
    }

    static Dictionary<string, (string page, string name, JsonNode b)> Flat(List<JsonNode> pages)
    {
        var d = new Dictionary<string, (string, string, JsonNode)>();
        foreach (var p in pages) foreach (var b in Btns(p)) if (b is JsonObject && Id(b).Length > 0) d.TryAdd(Id(b), (Id(p), Name(p), b));
        return d;
    }

    /// <summary>가장 긴 증가 부분열의 자리들</summary>
    static HashSet<int> Longest(List<int> v)
    {
        int n = v.Count; var len = new int[n]; var prev = new int[n]; int best = -1;
        for (int i = 0; i < n; i++) { len[i] = 1; prev[i] = -1; for (int j = 0; j < i; j++) if (v[j] < v[i] && len[j] + 1 > len[i]) { len[i] = len[j] + 1; prev[i] = j; } if (best < 0 || len[i] > len[best]) best = i; }
        var s = new HashSet<int>(); for (int i = best; i >= 0; i = prev[i]) s.Add(i); return s;
    }

    /// <summary>한 줄로: "버튼 2개 바꿈 · 1개 지움"</summary>
    public static string Line(List<Change> c)
    {
        if (c.Count == 0) return "바뀐 것 없음";
        if (c.Count == 1) return One(c[0]);
        var parts = new List<string>();
        void P(string what, string text) { int n = c.Count(x => x.What == what); if (n > 0) parts.Add(string.Format(text, n)); }
        P("added", "버튼 {0}개 넣음"); P("removed", "버튼 {0}개 지움"); P("changed", "버튼 {0}개 바꿈"); P("moved", "버튼 {0}개 옮김");
        P("page_added", "페이지 {0}개 넣음"); P("page_removed", "페이지 {0}개 지움"); P("page_changed", "페이지 {0}개 바꿈");
        if (c.Any(x => x.What == "settings")) parts.Add("덱 설정 바꿈");
        return string.Join(" · ", parts);
    }
    static string One(Change c) => c.What switch
    {
        "added" => $"'{c.Label}' 버튼 넣음", "removed" => $"'{c.Label}' 버튼 지움", "changed" => $"'{c.Label}' 버튼 바꿈", "moved" => $"'{c.Label}' 버튼 옮김",
        "page_added" => $"'{c.Label}' 페이지 넣음", "page_removed" => $"'{c.Label}' 페이지 지움", "page_changed" => c.Label == "페이지" ? "페이지 순서 바꿈" : $"'{c.Label}' 페이지 바꿈",
        _ => "덱 설정 바꿈"
    };

    /// <summary>바뀐 것 하나만 예전(old)으로 되돌린 새 덱</summary>
    public static JsonNode Take(JsonNode old, JsonNode now, string key)
    {
        var d = now.DeepClone(); int c = key.IndexOf(':'); string id = c < 0 ? "" : key[(c + 1)..];
        var pages = Pages(d);
        JsonNode PageOf(JsonNode doc, string pid) => Pages(doc).FirstOrDefault(p => Id(p) == pid);
        (JsonNode page, int i) Find(JsonNode doc) { foreach (var p in Pages(doc)) { var l = Btns(p); for (int i = 0; i < l.Count; i++) if (Id(l[i]) == id) return (p, i); } return (null, -1); }
        JsonArray Home(JsonNode oldPage)
        {
            var p = PageOf(d, Id(oldPage)) ?? throw new InvalidOperationException("그 버튼이 있던 페이지가 지금은 없습니다. 페이지를 먼저 되돌리세요");
            if (p["buttons"] is not JsonArray l) p["buttons"] = l = new JsonArray();
            return l;
        }
        switch (c < 0 ? key : key[..c])
        {
            case "settings":
                foreach (var k in d.AsObject().Select(x => x.Key).Where(k => k != "pages").ToList()) d.AsObject().Remove(k);
                foreach (var (k, v) in old.AsObject()) if (k != "pages") d[k] = v?.DeepClone();
                break;
            case "page":
            {
                var op = PageOf(old, id); var np = PageOf(d, id);
                if (op == null) { if (pages.Count <= 1) throw new InvalidOperationException("페이지는 1개 이상 있어야 합니다"); pages.Remove(np); }
                else if (np == null)
                {
                    // 그 사이 다른 페이지로 옮겨 둔 버튼은 두 번 생기지 않게
                    var back = op.DeepClone(); var here = Pages(d).SelectMany(Btns).Select(Id).ToHashSet();
                    if (back["buttons"] is JsonArray l) for (int i = l.Count - 1; i >= 0; i--) if (here.Contains(Id(l[i]))) l.RemoveAt(i);
                    pages.Insert(Math.Min(Pages(old).IndexOf(op), pages.Count), back);
                }
                break;
            }
            case "order":
            {
                var want = Pages(old).Select(Id).ToList(); var all = pages.ToList(); pages.Clear();
                foreach (var p in all.OrderBy(p => { int i = want.IndexOf(Id(p)); return i < 0 ? int.MaxValue : i; })) pages.Add(p);
                break;
            }
            case "pageset":
            {
                var op = PageOf(old, id)?.AsObject(); var np = PageOf(d, id)?.AsObject(); if (op == null || np == null) break;
                foreach (var k in np.Select(x => x.Key).Where(k => k != "buttons").ToList()) np.Remove(k);
                foreach (var (k, v) in op) if (k != "buttons") np[k] = v?.DeepClone();
                break;
            }
            case "btn":
            {
                var (op, oi) = Find(old); var (np, ni) = Find(d);
                if (op == null) { if (np != null) Btns(np).RemoveAt(ni); break; }
                var b = Btns(op)[oi].DeepClone();
                if (np == null) { b.AsObject().Remove("state"); var l = Home(op); l.Insert(Math.Min(oi, l.Count), b); }
                else { var st = Btns(np)[ni]["state"]?.DeepClone(); if (st != null) b["state"] = st; else b.AsObject().Remove("state"); Btns(np)[ni] = b; }
                break;
            }
            case "move":
            {
                var (op, oi) = Find(old); var (np, ni) = Find(d); if (op == null || np == null) break;
                var l = Home(op); var b = Btns(np)[ni]; Btns(np).RemoveAt(ni); l.Insert(Math.Min(oi, l.Count), b);
                break;
            }
            default: throw new ArgumentException("알 수 없는 항목: " + key);
        }
        return d;
    }

    /// <summary>예전 덱으로 되돌릴 때도 켜기/끄기 버튼의 지금 상태는 그대로 둔다</summary>
    public static JsonNode KeepStates(JsonNode old, JsonNode now)
    {
        var d = old.DeepClone(); var cur = Flat(Pages(now).Where(p => p is JsonObject).ToList());
        foreach (var p in Pages(d)) foreach (var b in Btns(p))
            if (b is JsonObject o && cur.TryGetValue(Id(b), out var x) && (x.b["state"] != null || o["state"] != null)) { if (x.b["state"] is { } s && (string)o["kind"] == "toggle") o["state"] = s.DeepClone(); else o.Remove("state"); }
        return d;
    }
}
