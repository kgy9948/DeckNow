using System.Text.Json.Nodes;

namespace PcLink;

/// <summary>
/// 상황 덱 (덱 필드 rules · rulesOn): 앞 창 프로그램 · 시각 · 요일 · 기기에 맞는 페이지를 고르고 이유를 알려 준다.
/// 규칙 { id, page, apps:["obs64.exe"], from:"18:00", to:"23:00", days:"12345"(월=1), device:["거실 태블릿"] } — 적은 조건이 모두 맞아야 하고, 위에 있는 규칙이 먼저.
/// 조건이 하나도 없는 규칙은 늘 맞는다 (맨 아래에 두면 '그 밖에는 이 페이지'). 예전 '앞 창에 따라 자동 전환'(페이지의 apps)은 규칙 다음에 본다.
/// 폰 앱의 DeckRules.kt 와 같은 규칙 (tests/DeckTests 의 표로 둘을 같이 시험)
/// </summary>
public static class DeckRules
{
    public sealed record Hit(string Key, string Page, List<string> Why);

    public static Hit Pick(JsonNode deck, string exe, DateTime now, string device)
    {
        var pages = (deck?["pages"] as JsonArray)?.Where(p => p != null).ToList() ?? new();
        bool Has(string id) => !string.IsNullOrEmpty(id) && pages.Any(p => (string)p["id"] == id);
        if (IsOn(deck?["rulesOn"]) && deck["rules"] is JsonArray rules)
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i] is not JsonObject r || !Has((string)r["page"])) continue;
                var why = Why(r, exe, now, device);
                if (why != null) return new((string)r["id"] ?? "r" + i, (string)r["page"], why);
            }
        if (IsOn(deck?["autoSwitch"]) && !string.IsNullOrEmpty(exe))
            foreach (var p in pages)
                if (List(p["apps"]).Any(a => Same(a, exe))) return new("app:" + exe.ToLowerInvariant(), (string)p["id"], new() { AppWhy(exe) });
        return null;
    }

    /// <summary>조건이 모두 맞으면 이유들 (조건이 없으면 '늘'), 아니면 null</summary>
    public static List<string> Why(JsonObject r, string exe, DateTime now, string device)
    {
        var why = new List<string>();
        var apps = List(r["apps"]);
        if (apps.Count > 0) { if (string.IsNullOrEmpty(exe) || !apps.Any(a => Same(a, exe))) return null; why.Add(AppWhy(exe)); }
        string from = (string)r["from"] ?? "", to = (string)r["to"] ?? "";
        bool timed = Minutes(from) >= 0 || Minutes(to) >= 0;
        string days = (string)r["days"] ?? "";
        if (timed && !InTime(from, to, now)) return null;
        // 자정을 넘기는 시간대의 새벽 쪽은 전날 요일로 본다 (금 22:00 ~ 02:00 = 토 새벽까지)
        var day = timed && Minutes(from) > Minutes(to) && Minutes(to) >= 0 && now.Hour * 60 + now.Minute < Minutes(to) ? now.AddDays(-1) : now;
        if (days.Length is > 0 and < 7 && !days.Contains((char)('0' + DayNo(day)))) return null;
        if (timed) why.Add((Minutes(from) >= 0 ? from : "00:00") + "–" + (Minutes(to) >= 0 ? to : "24:00"));
        if (days.Length is > 0 and < 7) why.Add(DayText(days));
        var devs = List(r["device"]);
        if (devs.Count > 0) { if (!devs.Any(d => d.Equals(device ?? "", StringComparison.OrdinalIgnoreCase))) return null; why.Add("이 기기"); }
        if (why.Count == 0) why.Add("늘");
        return why;
    }

    static string AppWhy(string exe) => $"앞 창 {Bare(exe)}";
    static string Bare(string a) { a = a.Trim(); return a.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? a[..^4] : a; }
    static bool Same(string a, string exe) => Bare(a).Equals(Bare(exe), StringComparison.OrdinalIgnoreCase);
    static bool IsOn(JsonNode n) => n is JsonValue v && v.TryGetValue(out bool b) && b;
    static List<string> List(JsonNode n) => (n as JsonArray)?.Select(x => x?.ToString() ?? "").Where(x => x.Length > 0).ToList() ?? new();
    static int DayNo(DateTime d) => d.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)d.DayOfWeek;
    public static string DayText(string days) => days switch
    {
        "12345" => "평일", "67" => "주말",
        _ => string.Join("·", days.Where(c => c is >= '1' and <= '7').OrderBy(c => c).Select(c => "월화수목금토일"[c - '1']))
    };

    /// <summary>"HH:mm" → 분, 빈 칸이나 잘못된 글자면 -1</summary>
    public static int Minutes(string s)
    {
        var p = (s ?? "").Trim().Split(':');
        return p.Length == 2 && int.TryParse(p[0], out int h) && int.TryParse(p[1], out int m) && h is >= 0 and <= 24 && m is >= 0 and < 60 && h * 60 + m <= 1440 ? h * 60 + m : -1;
    }

    /// <summary>from 부터 to 바로 앞까지 (22:00 ~ 06:00 처럼 자정을 넘어도 됨). 한쪽만 적으면 그날의 처음 · 끝</summary>
    public static bool InTime(string from, string to, DateTime now)
    {
        int a = Minutes(from), b = Minutes(to), t = now.Hour * 60 + now.Minute;
        if (a < 0 && b < 0) return true;
        if (a < 0) a = 0; if (b < 0) b = 1440;
        return a == b || (a < b ? t >= a && t < b : t >= a || t < b);
    }
}
