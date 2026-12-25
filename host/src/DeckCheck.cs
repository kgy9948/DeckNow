using System.Text.Json.Nodes;

namespace PcLink;

/// <summary>
/// 밖에서 들어온 덱(가져온 파일 · 폰 · 손으로 고친 deck.json)을 쓸 수 있는 모양으로. 페이지 · 버튼이 아닌 것은 빼고, 없는 id 는 만들고, 겹친 id 는 새로 준다
/// (id 가 겹치면 늘 앞의 버튼이 눌린다). 모르는 칸은 건드리지 않는다. 페이지가 하나도 없으면 오류
/// </summary>
public static class DeckCheck
{
    static int _n;
    static string NewId(string p) => p + DateTime.UtcNow.Ticks.ToString("x") + Interlocked.Increment(ref _n).ToString("x");
    static string Text(JsonNode n) => n is JsonValue v ? v.TryGetValue(out string s) ? s : v.ToString() : null;

    static readonly string[] Numbers = { "columns", "rows", "labelSize", "gap", "radius", "tapMs", "longMs", "dialDeg" };
    static readonly string[] Actions = { "action", "longAction", "doubleAction", "tripleAction", "offAction", "deepAction", "left", "right", "press", "slider", "stateFrom", "piece" };
    static readonly string[] Texts = { "label", "icon", "image", "color", "textColor", "onLabel", "onIcon", "onColor", "kind", "live", "page" };

    public static JsonObject Clean(JsonNode doc)
    {
        if (doc is not JsonObject d || d["pages"] is not JsonArray pages) throw new ArgumentException("덱 파일이 아닙니다 (pages 가 없음)");
        foreach (var k in Numbers) Number(d, k);
        foreach (var k in new[] { "autoSwitch", "rulesOn", "preferBig" }) Bool(d, k);
        if (d.ContainsKey("background") && Text(d["background"]) is not { } bg) d.Remove("background");
        if (d.ContainsKey("rules") && d["rules"] is not JsonArray) d.Remove("rules");
        var seenPages = new HashSet<string>(); var seen = new HashSet<string>();
        for (int i = pages.Count - 1; i >= 0; i--) if (pages[i] is not JsonObject) pages.RemoveAt(i);
        if (pages.Count == 0) throw new ArgumentException("pages 배열이 필요합니다 (페이지 1개 이상)");
        foreach (JsonObject p in pages)
        {
            Id(p, seenPages, "p"); if (p["name"] is not null && Text(p["name"]) is null) p.Remove("name");
            p["name"] ??= "페이지"; Str(p, "name"); Bool(p, "hidden");
            if (p.ContainsKey("apps") && p["apps"] is not JsonArray) p.Remove("apps");
            if (p["buttons"] is not JsonArray l) p["buttons"] = l = new JsonArray();
            for (int i = l.Count - 1; i >= 0; i--) if (l[i] is not JsonObject) l.RemoveAt(i);
            foreach (JsonObject b in l)
            {
                Id(b, seen, "u"); Number(b, "labelSize"); Bool(b, "state"); Bool(b, "hideLabel");
                foreach (var k in Texts) Str(b, k);
                foreach (var k in Actions) if (b.ContainsKey(k) && b[k] is not JsonObject) b.Remove(k);
            }
        }
        return d;
    }

    static void Id(JsonObject o, HashSet<string> seen, string p) { string id = Text(o["id"]); if (string.IsNullOrEmpty(id) || !seen.Add(id)) seen.Add(id = NewId(p)); if (o["id"] is not JsonValue v || !v.TryGetValue(out string s) || s != id) o["id"] = id; }
    static void Str(JsonObject o, string k) { if (!o.ContainsKey(k)) return; if (Text(o[k]) is not { } s) o.Remove(k); else if (!((JsonValue)o[k]).TryGetValue(out string _)) o[k] = s; }
    static void Number(JsonObject o, string k)
    {
        if (!o.ContainsKey(k) || o[k] is JsonValue v && v.TryGetValue(out int _)) return;
        if (double.TryParse(Text(o[k]), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d) && Math.Abs(d) < 1e6) o[k] = (int)Math.Round(d); else o.Remove(k);
    }
    static void Bool(JsonObject o, string k) { if (!o.ContainsKey(k) || o[k] is JsonValue v && v.TryGetValue(out bool _)) return; if (bool.TryParse(Text(o[k]), out bool b)) o[k] = b; else o.Remove(k); }

    /// <summary>
    /// 둘이 같은 덱을 따로 고쳤을 때: base 에서 시작해 theirs(이미 저장된 것)와 mine(지금 저장하려는 것)을 합친다. 같은 버튼 · 페이지 · 설정을 둘 다 고쳤으면 mine.
    /// 돌려주는 값: 합친 덱과 theirs 에서 가져온 개수
    /// </summary>
    public static (JsonNode deck, int taken) Merge(JsonNode @base, JsonNode mine, JsonNode theirs)
    {
        var my = DeckDiff.Compare(@base, mine); var keys = my.Select(c => c.Key).ToHashSet();
        var their = DeckDiff.Compare(@base, theirs); if (their.Count == 0) return (mine, 0);
        JsonNode r = mine.DeepClone(); int n = 0;
        // 덱 설정은 칸마다
        foreach (var k in theirs.AsObject().Select(x => x.Key).Union(@base.AsObject().Select(x => x.Key)).Where(k => k != "pages").ToList())
            if (!JsonNode.DeepEquals(@base[k], theirs[k]) && JsonNode.DeepEquals(@base[k], mine[k])) { if (theirs[k] == null) r.AsObject().Remove(k); else r[k] = theirs[k].DeepClone(); n++; }
        HashSet<string> OnPage(JsonNode d, string id) => ((d["pages"] as JsonArray)?.FirstOrDefault(p => (string)p?["id"] == id)?["buttons"] as JsonArray ?? new()).Select(b => (string)b?["id"]).ToHashSet();
        foreach (var c in their.Where(c => c.Key != "settings" && !keys.Contains(c.Key)).OrderBy(c => c.Key.StartsWith("page:") ? 0 : c.Key.StartsWith("move:") ? 2 : 1))
        {
            string id = c.Key[(c.Key.IndexOf(':') + 1)..];
            // 저쪽에서 지운 것을 이쪽에서 고치고 있었으면 지우지 않는다
            if (c.What == "page_removed") { var on = OnPage(mine, id); if (keys.Contains("pageset:" + id) || my.Any(m => m.Key.Contains(':') && on.Contains(m.Key[(m.Key.IndexOf(':') + 1)..]))) continue; }
            if (c.What == "removed" && keys.Contains("move:" + id)) continue;
            try { r = DeckDiff.Take(theirs, r, c.Key); n++; } catch (InvalidOperationException) { }   // 그 버튼이 있던 페이지를 이쪽에서 지움
        }
        return (r, n);
    }
}
