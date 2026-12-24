using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PcLink;

/// <summary>
/// 앱이 스스로 알려 주는 DeckNow 동작: 앱 폴더(실행 파일 옆)의 decknow.json. DeckNow 를 고치지 않아도 새 Now 앱의 동작이 나온다.
/// { "desc": "설명", "desc_en": "…", "color": "#RRGGBB", "icon": "document", "ops": [
///   { "id": "pdf", "label": "PDF 로 저장", "label_en": "Save as PDF", "icon": "save",
///     "params": [ { "key": "file", "label": "문서", "label_en": "Document", "hint": "D:\\a.hwpx", "optional": false } ],
///     "args": [ "pdf", "{file}", "{file:.pdf}" ],
///     "show": false, "confirm": false, "admin": false, "tray": false, "gui": false } ] }
/// args: {칸} = 적은 값 · {칸:.pdf} = 그 파일 옆의 새 .pdf (있는 파일은 덮지 않음) · {칸:.{형식칸}} = 형식을 다른 칸에서
///       · [ "--to", "{to}" ] 처럼 묶으면 칸이 비었을 때 통째로 뺌
/// 그 앱의 명령줄(앱.com · 앱.exe)만 부른다. 다른 프로그램은 실행할 수 없다.
/// </summary>
public static class NowManifest
{
    sealed record Entry(DateTime At, long Size, JsonObject Doc, NowApps.Op[] Ops);
    static readonly Dictionary<string, Entry> Cache = new(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, Dictionary<string, string>> En = new(StringComparer.OrdinalIgnoreCase);
    static readonly Regex Hole = new(@"\{(\w+)(?::\.(\w+|\{\w+\}))?\}", RegexOptions.Compiled);
    static readonly Regex Name = new(@"^[A-Za-z0-9_]{1,32}$", RegexOptions.Compiled);
    static readonly HashSet<string> Taken = new() { "app", "op", "type", "local" };   // 덱 동작 JSON 에서 이미 쓰는 이름

    /// <summary>decknow.json 의 동작을 더한 앱. 같은 id 는 앱이 알려 준 것을 씀. 파일이 없거나 틀리면 그대로</summary>
    public static NowApps.App Merge(NowApps.App app, string exe)
    {
        if (exe == null) return app;
        string f = Path.Combine(Path.GetDirectoryName(exe), "tapdeck.json"); if (!File.Exists(f)) f = Path.Combine(Path.GetDirectoryName(exe), "decknow.json");   // 옛 이름의 파일도 읽음
        Entry e;
        try
        {
            var fi = new FileInfo(f);
            if (!fi.Exists || fi.Length > 256 * 1024) return app;
            lock (Cache) Cache.TryGetValue(f, out e);
            if (e == null || e.At != fi.LastWriteTimeUtc || e.Size != fi.Length)
            {
                e = Read(app.Id, f, fi);
                lock (Cache) Cache[f] = e;
            }
        }
        catch { return app; }
        if (e.Doc == null) return app;
        string S(string k, string old) => Str(e.Doc, k) is { Length: > 0 } v ? v : old;
        string color = S("color", app.Color);
        return app with
        {
            Desc = S("desc", app.Desc), Icon = S("icon", app.Icon), Color = Regex.IsMatch(color, "^#[0-9A-Fa-f]{6}$") ? color : app.Color,
            Ops = app.Ops.Where(o => e.Ops.All(n => n.Id != o.Id)).Concat(e.Ops).ToArray()
        };
    }

    /// <summary>폰에 같이 보내는 영어 (한국어 → 영어). 없으면 null</summary>
    public static Dictionary<string, string> English(string id) { lock (En) return En.TryGetValue(id, out var d) && d.Count > 0 ? new(d) : null; }

    static string Str(JsonObject o, string k) => o[k] is JsonValue v && v.TryGetValue(out string s) ? s.Trim() : null;
    static bool Flag(JsonObject o, string k) => o[k] is JsonValue v && v.TryGetValue(out bool b) && b;

    static Entry Read(string id, string file, FileInfo fi)
    {
        var en = new Dictionary<string, string>();
        var ops = new List<NowApps.Op>();
        JsonObject doc = null;
        try
        {
            doc = JsonNode.Parse(File.ReadAllText(file), null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject ?? throw new FormatException("{ … } 가 아닙니다");
            Tr(doc, "desc", en);
            foreach (var n in doc["ops"] as JsonArray ?? new JsonArray())
                try { ops.Add(One(n as JsonObject ?? throw new FormatException("동작이 { … } 가 아닙니다"), en)); }
                catch (Exception ex) { Log.Write($"Now 앱: {id} decknow.json 의 동작 하나를 건너뜀 — {ex.Message}"); }
        }
        catch (Exception ex) { doc = null; Log.Write($"Now 앱: {id} decknow.json 을 읽지 못함 — {ex.Message}"); }
        foreach (var (ko, e) in en) I18n.Add(ko, e);
        lock (En) En[id] = en;
        return new Entry(fi.LastWriteTimeUtc, fi.Length, doc, ops.GroupBy(o => o.Id).Select(g => g.First()).ToArray());
    }

    static string Tr(JsonObject o, string k, Dictionary<string, string> en)
    {
        string ko = Str(o, k), e = Str(o, k + "_en");
        if (!string.IsNullOrEmpty(ko) && !string.IsNullOrEmpty(e)) en[ko] = e;
        return ko;
    }

    static NowApps.Op One(JsonObject o, Dictionary<string, string> en)
    {
        string id = Str(o, "id");
        if (id == null || !Name.IsMatch(id) || id == "open" || id.StartsWith("win_")) throw new FormatException("id 가 없거나 쓸 수 없습니다: " + id);
        string label = Tr(o, "label", en);
        if (string.IsNullOrEmpty(label)) throw new FormatException(id + ": label 이 없습니다");
        var ps = (o["params"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().Select(p =>
        {
            string k = Str(p, "key");
            if (k == null || !Name.IsMatch(k) || Taken.Contains(k)) throw new FormatException($"{id}: 칸 이름을 쓸 수 없습니다: {k}");
            return new NowApps.Param(k, Tr(p, "label", en) is { Length: > 0 } l ? l : k, Tr(p, "hint", en) ?? "", Flag(p, "optional"));
        }).ToArray();
        var args = (o["args"] as JsonArray)?.Select(a => a is JsonArray g ? (group: true, parts: g.Select(x => (string)x).ToArray()) : (group: false, parts: new[] { (string)a })).ToArray();
        if (args == null || args.Length == 0) throw new FormatException(id + ": args 가 없습니다");
        foreach (var m in args.SelectMany(a => a.parts).SelectMany(p => Hole.Matches(p)))
            foreach (var k in new[] { m.Groups[1].Value, m.Groups[2].Value.StartsWith('{') ? m.Groups[2].Value.Trim('{', '}') : null })
                if (k != null && ps.All(p => p.Key != k)) throw new FormatException($"{id}: args 의 {{{k}}} 칸이 params 에 없습니다");
        return new NowApps.Op(id, label, Str(o, "icon") ?? "bolt", v => Fill(args, v), ps.Length > 0 ? ps : null,
            Admin: Flag(o, "admin"), Confirm: Flag(o, "confirm"), Resident: Flag(o, "tray"), Show: Flag(o, "show"), Gui: Flag(o, "gui"));
    }

    static string[] Fill((bool group, string[] parts)[] args, Func<string, string> v)
    {
        var r = new List<string>();
        foreach (var (group, parts) in args)
        {
            if (group && parts.SelectMany(p => Hole.Matches(p)).Any(m => v(m.Groups[1].Value).Length == 0)) continue;
            foreach (var p in parts)
                r.Add(Hole.Replace(p, m =>
                {
                    string val = v(m.Groups[1].Value), ext = m.Groups[2].Value;
                    if (ext.Length == 0) return val;
                    if (ext[0] == '{') ext = v(ext.Trim('{', '}')).TrimStart('.');
                    if (!Regex.IsMatch(ext, "^[A-Za-z0-9]{1,10}$")) throw new ArgumentException("쓸 수 없는 형식입니다: " + ext);
                    return NowApps.Beside(val, "", "." + ext);
                }));
        }
        return r.ToArray();
    }
}
