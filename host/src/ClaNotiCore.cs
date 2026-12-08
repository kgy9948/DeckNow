// ClaNotiNow 의 pc/src/Core.cs 그대로 (github.com/kgy9948/ClaNotiNow). 고칠 때는 양쪽 같이
// ClaNotiNow 공용 코어: Claude Code 후크 입력 → 세션 추적 → transcript 요약 → 알림 내용 만들기
// ClaNotiNow.exe 와 DeckNow 호스트(실험실 플러그인)가 이 파일을 그대로 같이 쓴다. 전송 방식만 각자 다르다.
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ClaNotiNow.Core;

/// <summary>폰으로 보내는 알림 한 건. JSON 키는 camelCase (안드로이드 앱 · DeckNow 앱이 같은 키를 읽음)</summary>
public sealed class Alert
{
    public int V { get; set; } = 1;
    /// <summary>done (세션 하나 끝) · all (모든 세션 끝) · ask (답이 필요함) · input (권한 확인 대기) · test</summary>
    public string Kind { get; set; } = "done";
    public string Title { get; set; } = "";
    /// <summary>알림에 바로 보이는 요약: 무엇을 했는지</summary>
    public string Body { get; set; } = "";
    /// <summary>어떻게: 걸린 시간 · 수정한 파일 · 실행한 명령</summary>
    public string How { get; set; }
    /// <summary>Claude 가 사용자에게 묻는 질문 (없으면 null)</summary>
    public string Ask { get; set; }
    /// <summary>질문의 선택지 (버튼 이름)</summary>
    public List<string> Options { get; set; }
    /// <summary>Claude 가 제안한 후속 작업</summary>
    public List<string> Followups { get; set; }
    /// <summary>마지막 답변 전문 (앱에서 눌러 볼 때)</summary>
    public string Detail { get; set; }
    public string Session { get; set; }
    public string Project { get; set; }
    public List<string> Files { get; set; }
    public int Dur { get; set; }
    /// <summary>사용량 (5시간 · 주간). 폰 앱이 초기화 시각에 맞춰 알람을 건다</summary>
    public UsageInfo Usage { get; set; }
    public long Ts { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
    public string ToJson() => JsonSerializer.Serialize(this, Json);
    public static Alert FromJson(string s) => JsonSerializer.Deserialize<Alert>(s, Json);
}

public sealed class UsageWindow
{
    /// <summary>사용한 비율 0~100</summary>
    public double Pct { get; set; }
    /// <summary>초기화 시각 (유닉스 초)</summary>
    public long Reset { get; set; }
}
public sealed class UsageInfo
{
    public UsageWindow Five { get; set; }
    public UsageWindow Week { get; set; }
    public long At { get; set; }
}

/// <summary>알림 규칙 (ClaNotiNow 설정 창 · DeckNow 앱 실험실에서 고름)</summary>
public sealed class Rules
{
    /// <summary>"all" = 진행 중인 세션이 모두 끝났을 때 한 번 · "each" = 세션이 끝날 때마다</summary>
    public string Mode { get; set; } = "all";
    /// <summary>이보다 짧게 끝난 작업은 알리지 않음 (질문은 예외)</summary>
    public int MinSeconds { get; set; } = 20;
    /// <summary>권한 확인 · 입력 대기 알림</summary>
    public bool PermissionAlerts { get; set; } = true;
    /// <summary>요약 · 질문 내용을 알림에 넣음 (끄면 제목만)</summary>
    public bool IncludeContent { get; set; } = true;
    /// <summary>이만큼 지나도 끝나지 않은 '진행 중' 표시는 무시 (Claude 가 비정상 종료한 경우)</summary>
    public int StaleHours { get; set; } = 6;
    /// <summary>사용량 알림 (statusline 으로 받은 5시간 · 주간 사용량)</summary>
    public bool UsageAlerts { get; set; } = true;
    /// <summary>이 비율을 넘을 때마다 한 번씩 알림 (주황 · 빨강 · 99 · 100)</summary>
    public int[] UsageLevels { get; set; } = { 80, 90, 99, 100 };
}

/// <summary>Claude Code 가 후크 명령의 stdin 으로 넘기는 JSON</summary>
public sealed class HookInput
{
    public string Event, SessionId, TranscriptPath, Cwd, Message, NotificationType, ToolName;
    public JsonObject ToolInput;
    public static HookInput Parse(string json)
    {
        var o = JsonNode.Parse(json) as JsonObject ?? throw new FormatException("후크 입력이 JSON 객체가 아닙니다");
        string S(string k) => o[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        return new HookInput
        {
            Event = S("hook_event_name"), SessionId = S("session_id"), TranscriptPath = S("transcript_path"),
            Cwd = S("cwd"), Message = S("message"), NotificationType = S("notification_type"),
            ToolName = S("tool_name"), ToolInput = o["tool_input"] as JsonObject,
        };
    }
}

/// <summary>transcript(.jsonl) 에서 마지막 턴을 읽은 결과</summary>
public sealed class TurnInfo
{
    public string Title, Cwd, Recap, Ask, LastText;
    public bool Blocked, HasAssistant;
    public List<string> Options = new(), Files = new(), Followups = new();
    public int Tools, Commands;
    public DateTimeOffset? Start, End;
}

public static class Transcript
{
    static readonly Dictionary<string, string> ActionNames = new()
    {
        ["commit"] = "커밋", ["create_pr"] = "PR 만들기", ["merge"] = "병합", ["fix_ci"] = "CI 고치기",
        ["address_comments"] = "리뷰 반영", ["resolve_conflicts"] = "충돌 해결", ["verify"] = "확인하기",
        ["archive"] = "보관", ["new_session"] = "새 세션",
    };

    /// <summary>마지막 사용자 메시지부터 끝까지(= 이번 턴)를 요약한다. 파일을 못 읽으면 빈 TurnInfo</summary>
    public static TurnInfo Read(string path)
    {
        var t = new TurnInfo();
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return t;
        List<string> lines;
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var sr = new StreamReader(fs, Encoding.UTF8))
        {
            lines = new List<string>();
            string l;
            while ((l = sr.ReadLine()) != null) lines.Add(l);
        }
        // 1) 제목 · 작업 폴더 · 이번 턴 시작 위치
        int start = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            JsonObject o;
            try { o = JsonNode.Parse(lines[i]) as JsonObject; } catch { continue; }
            if (o == null) continue;
            string type = Str(o, "type");
            if (type == "custom-title" && Str(o, "customTitle") is { Length: > 0 } ct) t.Title = ct;
            else if (type == "summary" && t.Title == null && Str(o, "summary") is { Length: > 0 } sm) t.Title = sm;
            if (Str(o, "cwd") is { Length: > 0 } cwd) t.Cwd = cwd;
            if (type == "user" && IsRealPrompt(o)) { start = i; t.Start = Time(o) ?? t.Start; }
        }
        // 2) 이번 턴의 assistant 내용
        for (int i = start; i < lines.Count; i++)
        {
            JsonObject o;
            try { o = JsonNode.Parse(lines[i]) as JsonObject; } catch { continue; }
            if (o == null) continue;
            if (Time(o) is { } ts) t.End = ts;
            if (Str(o, "type") != "assistant" || o["isSidechain"]?.GetValue<bool>() == true) continue;
            if (o["message"]?["content"] is not JsonArray content) continue;
            foreach (var c in content.OfType<JsonObject>())
            {
                string ctype = Str(c, "type");
                if (ctype == "text" && Str(c, "text") is { } tx && tx.Trim().Length > 0) { t.LastText = tx.Trim(); t.HasAssistant = true; }
                else if (ctype == "tool_use")
                {
                    t.HasAssistant = true; t.Tools++;
                    string name = Str(c, "name") ?? "";
                    var inp = c["input"] as JsonObject;
                    switch (name)
                    {
                        case "Edit" or "Write" or "MultiEdit" or "NotebookEdit":
                            if ((Str(inp, "file_path") ?? Str(inp, "notebook_path")) is { } fp)
                            {
                                string fn = Path.GetFileName(fp.Replace('\\', '/').TrimEnd('/'));
                                if (fn.Length > 0 && !t.Files.Contains(fn)) t.Files.Add(fn);
                            }
                            break;
                        case "Bash" or "PowerShell": t.Commands++; break;
                        // AskUserQuestion · ExitPlanMode 는 PreToolUse 후크가 그 순간 바로 알린다 (Stop 때는 이미 답한 뒤)
                    }
                    if (name.EndsWith("__wrap_up"))
                    {
                        t.Recap = Str(inp, "recap") ?? t.Recap;
                        if (Str(inp, "ask") is { Length: > 0 } ask) t.Ask = ask;
                        t.Blocked = inp?["blocked"]?.GetValue<bool>() == true;
                        if (inp?["actions"] is JsonArray acts)
                            t.Options = acts.OfType<JsonObject>()
                                .Select(a => Str(a, "label") ?? (Str(a, "action") is { } k && ActionNames.TryGetValue(k, out var n) ? n : Str(a, "action")))
                                .Where(x => !string.IsNullOrEmpty(x)).ToList();
                    }
                    else if (name.EndsWith("__start_session") && Str(inp, "initiation") == "own_initiative" && Str(inp, "title") is { Length: > 0 } st)
                        t.Followups.Add(st);
                }
            }
        }
        // 3) 요약 도구를 안 썼으면 마지막 답변에서 질문 한 줄을 찾는다
        if (t.Ask == null && t.LastText != null)
        {
            var qline = t.LastText.Split('\n').Select(s => Plain(s)).LastOrDefault(s => s.Length > 3);
            if (qline != null && (qline.EndsWith('?') || qline.EndsWith('？'))) t.Ask = qline;
        }
        return t;
    }

    static bool IsRealPrompt(JsonObject o)
    {
        if (o["isMeta"]?.GetValue<bool>() == true || o["isSidechain"]?.GetValue<bool>() == true) return false;
        var c = o["message"]?["content"];
        if (c is JsonValue v && v.TryGetValue<string>(out var s)) return !s.StartsWith("<local-command") && s.Trim().Length > 0;
        if (c is JsonArray a) return a.OfType<JsonObject>().Any(b => Str(b, "type") is "text" or "image");
        return false;
    }

    static DateTimeOffset? Time(JsonObject o) => Str(o, "timestamp") is { } s && DateTimeOffset.TryParse(s, out var d) ? d : null;

    static string Str(JsonObject o, string k)
    {
        if (o?[k] is JsonValue v && v.TryGetValue<string>(out var s)) return s;
        return null;
    }

    /// <summary>마크다운 기호를 걷어 낸 평문</summary>
    public static string Plain(string s)
    {
        if (string.IsNullOrEmpty(s)) return s ?? "";
        s = Regex.Replace(s, @"```[\s\S]*?```", " ");
        s = Regex.Replace(s, @"!?\[([^\]]*)\]\([^)]*\)", "$1");
        s = Regex.Replace(s, @"(\*\*|__|`|~~)", "");
        s = Regex.Replace(s, @"^\s{0,3}(#{1,6}\s+|[-*+]\s+|>\s?)", "", RegexOptions.Multiline);
        return s.Trim();
    }
}

/// <summary>세션별 '진행 중' 표시와 '모두 끝나면' 모아 둔 요약. 여러 후크 프로세스가 동시에 써도 되게 파일 하나씩</summary>
public sealed class Tracker
{
    readonly string _busy, _done;
    public Tracker(string stateDir)
    {
        _busy = Path.Combine(stateDir, "busy"); _done = Path.Combine(stateDir, "done");
        Directory.CreateDirectory(_busy); Directory.CreateDirectory(_done);
    }
    static string Safe(string sid) => Regex.Replace(sid ?? "unknown", @"[^A-Za-z0-9_-]", "_");

    public void MarkBusy(string sid, string title)
        => File.WriteAllText(Path.Combine(_busy, Safe(sid)), JsonSerializer.Serialize(new { start = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), title }));

    /// <summary>진행 중 표시를 지우고, 시작 시각을 돌려준다 (없으면 null)</summary>
    public DateTimeOffset? Finish(string sid)
    {
        string f = Path.Combine(_busy, Safe(sid));
        DateTimeOffset? at = null;
        try { if (JsonNode.Parse(File.ReadAllText(f))?["start"]?.GetValue<long>() is long ms) at = DateTimeOffset.FromUnixTimeMilliseconds(ms); } catch { }
        try { File.Delete(f); } catch { }
        return at;
    }

    /// <summary>다른 세션 중 아직 진행 중인 것 (오래된 표시는 지움)</summary>
    public List<string> OthersBusy(string sid, int staleHours)
    {
        var list = new List<string>();
        foreach (var f in Directory.GetFiles(_busy))
        {
            if (Path.GetFileName(f) == Safe(sid)) continue;
            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > TimeSpan.FromHours(staleHours)) { try { File.Delete(f); } catch { } continue; }
            string title = null;
            try { title = JsonNode.Parse(File.ReadAllText(f))?["title"]?.GetValue<string>(); } catch { }
            list.Add(title ?? Path.GetFileName(f));
        }
        return list;
    }

    public void Queue(string sid, Alert a) => File.WriteAllText(Path.Combine(_done, Safe(sid) + "_" + a.Ts), a.ToJson());

    public List<Alert> TakeQueue()
    {
        var list = new List<Alert>();
        foreach (var f in Directory.GetFiles(_done).OrderBy(File.GetLastWriteTimeUtc))
        {
            try { list.Add(Alert.FromJson(File.ReadAllText(f))); } catch { }
            try { File.Delete(f); } catch { }
        }
        return list;
    }
}

/// <summary>후크 이벤트 → 보낼 알림 (0개 또는 1개)</summary>
public static class Composer
{
    public static Alert OnHook(HookInput h, Rules r, Tracker tr)
    {
        switch (h.Event)
        {
            case "UserPromptSubmit":
                tr.MarkBusy(h.SessionId, TitleOf(Transcript.Read(h.TranscriptPath), h.Cwd));
                return null;
            case "SessionEnd":
                tr.Finish(h.SessionId);
                return null;
            case "Notification":
                return OnNotification(h, r);
            case "Stop":
                return OnStop(h, r, tr);
            case "PreToolUse":
                return OnQuestionTool(h, r);
            default:
                return null;
        }
    }

    static Alert OnNotification(HookInput h, Rules r)
    {
        if (!r.PermissionAlerts) return null;
        string msg = h.Message ?? "";
        bool permission = h.NotificationType is "permission_prompt" or "elicitation_dialog" || msg.Contains("permission", StringComparison.OrdinalIgnoreCase);
        if (!permission) return null;   // idle_prompt 등은 '작업 완료' 알림과 겹치므로 보내지 않음
        var t = Transcript.Read(h.TranscriptPath);
        var m = Regex.Match(msg, @"permission to use (.+)$", RegexOptions.IgnoreCase);
        string body = m.Success ? $"{m.Groups[1].Value.Trim()} 사용 허락을 기다리고 있습니다" : msg;
        return new Alert
        {
            Kind = "input", Title = "⏳ 확인 필요 · " + TitleOf(t, h.Cwd), Body = r.IncludeContent ? body : "Claude 가 확인을 기다리고 있습니다",
            Session = TitleOf(t, h.Cwd), Project = ProjectOf(t, h.Cwd),
        };
    }

    /// <summary>Claude 가 작업 도중에 질문하거나(AskUserQuestion) 계획 승인을 기다릴 때(ExitPlanMode)</summary>
    static Alert OnQuestionTool(HookInput h, Rules r)
    {
        string ask = null; List<string> options = null;
        if (h.ToolName == "AskUserQuestion" && h.ToolInput?["questions"] is JsonArray qs)
        {
            var list = qs.OfType<JsonObject>().ToList();
            if (list.Count == 0) return null;
            ask = string.Join("\n", list.Select(q => q["question"]?.GetValue<string>()).Where(x => !string.IsNullOrEmpty(x)));
            options = (list[0]["options"] as JsonArray)?.OfType<JsonObject>().Select(o => o["label"]?.GetValue<string>()).Where(x => x != null).Take(4).ToList();
        }
        else if (h.ToolName == "ExitPlanMode") ask = "계획을 확인하고 승인해 주세요";
        else return null;
        var t = Transcript.Read(h.TranscriptPath);
        string session = TitleOf(t, h.Cwd);
        string plan = h.ToolName == "ExitPlanMode" ? h.ToolInput?["plan"]?.GetValue<string>() : null;
        return new Alert
        {
            Kind = "ask", Title = "❓ 답이 필요해요 · " + session, Session = session, Project = ProjectOf(t, h.Cwd),
            Body = r.IncludeContent ? Cut(Transcript.Plain(ask), 500) : "Claude 가 답을 기다리고 있습니다",
            Ask = r.IncludeContent ? Cut(Transcript.Plain(ask), 300) : "질문이 있습니다 (내용은 PC 에서 확인)",
            Options = r.IncludeContent && options is { Count: > 0 } ? options : null,
            Detail = r.IncludeContent && plan != null ? Cut(Transcript.Plain(plan), 4000) : null,
        };
    }

    static Alert OnStop(HookInput h, Rules r, Tracker tr)
    {
        // transcript 가 아직 다 안 써졌을 수 있어 잠깐 기다렸다가 다시 읽는다
        var t = Transcript.Read(h.TranscriptPath);
        for (int i = 0; i < 3 && !t.HasAssistant; i++) { Thread.Sleep(300); t = Transcript.Read(h.TranscriptPath); }
        var startedAt = tr.Finish(h.SessionId) ?? t.Start;
        int dur = startedAt is { } s ? (int)Math.Max(0, ((t.End ?? DateTimeOffset.UtcNow) - s).TotalSeconds) : 0;
        var a = FromTurn(t, h.Cwd, dur, r.IncludeContent);
        bool question = a.Ask != null || t.Blocked;

        if (question)
        {
            // 답이 필요하면 다른 세션이 돌고 있어도 바로 알린다
            a.Kind = "ask";
            a.Title = "❓ 답이 필요해요 · " + a.Session;
            return a;
        }
        if (r.Mode == "each")
            return dur >= r.MinSeconds || dur == 0 ? a : null;

        // all: 다른 세션이 아직 돌고 있으면 모아 두기만
        tr.Queue(h.SessionId, a);
        var busy = tr.OthersBusy(h.SessionId, r.StaleHours);
        if (busy.Count > 0) return null;
        var done = tr.TakeQueue();
        if (done.Count == 0) return null;
        if (done.Max(x => x.Dur) < r.MinSeconds && done.All(x => x.Dur > 0)) return null;
        if (done.Count == 1) return done[0];
        return Merge(done);
    }

    /// <summary>세션 하나가 끝났을 때의 알림</summary>
    public static Alert FromTurn(TurnInfo t, string cwd, int dur, bool content)
    {
        string session = TitleOf(t, cwd);
        var a = new Alert
        {
            Kind = "done", Title = "✅ 작업 완료 · " + session, Session = session, Project = ProjectOf(t, cwd), Dur = dur,
        };
        string recap = Transcript.Plain(t.Recap ?? FirstParagraph(t.LastText) ?? "");
        a.Body = content ? Cut(recap.Length > 0 ? recap : "작업을 마쳤습니다", 600) : "작업을 마쳤습니다";
        if (content)
        {
            a.How = HowLine(dur, t);
            a.Ask = t.Ask is { } q ? Cut(Transcript.Plain(q), 300) : null;
            a.Options = t.Options.Count > 0 ? t.Options.Take(4).ToList() : null;
            a.Followups = t.Followups.Count > 0 ? t.Followups.Take(5).ToList() : null;
            a.Files = t.Files.Count > 0 ? t.Files.Take(20).ToList() : null;
            a.Detail = t.LastText is { } lt ? Cut(Transcript.Plain(lt), 4000) : null;
        }
        else if (t.Ask != null) a.Ask = "질문이 있습니다 (내용은 PC 에서 확인)";
        return a;
    }

    /// <summary>여러 세션이 다 끝났을 때 하나로 묶은 알림</summary>
    public static Alert Merge(List<Alert> done)
    {
        var sb = new StringBuilder();
        foreach (var d in done) sb.Append("• ").Append(d.Session).Append(": ").Append(Cut(FirstSentence(d.Body), 140)).Append('\n');
        var detail = new StringBuilder();
        foreach (var d in done)
        {
            detail.Append("■ ").Append(d.Session).Append('\n').Append(d.Body).Append('\n');
            if (d.How != null) detail.Append(d.How).Append('\n');
            if (d.Followups != null) detail.Append("후속 작업 제안: ").Append(string.Join(", ", d.Followups)).Append('\n');
            detail.Append('\n');
        }
        return new Alert
        {
            Kind = "all", Title = $"✅ 모든 작업 완료 · 세션 {done.Count}개", Body = sb.ToString().TrimEnd(),
            Detail = detail.ToString().TrimEnd(), Dur = done.Max(x => x.Dur),
            Followups = done.Where(d => d.Followups != null).SelectMany(d => d.Followups).Take(5).ToList() is { Count: > 0 } f ? f : null,
            Files = done.Where(d => d.Files != null).SelectMany(d => d.Files).Distinct().Take(20).ToList() is { Count: > 0 } fl ? fl : null,
        };
    }

    public static string HowLine(int dur, TurnInfo t)
    {
        var parts = new List<string>();
        if (dur > 0) parts.Add("⏱ " + Duration(dur));
        if (t.Files.Count > 0) parts.Add($"파일 {t.Files.Count}개 수정 ({string.Join(", ", t.Files.Take(3))}{(t.Files.Count > 3 ? " 외" : "")})");
        if (t.Commands > 0) parts.Add($"명령 {t.Commands}번 실행");
        if (t.Tools > 0 && parts.Count < 2) parts.Add($"도구 {t.Tools}번 사용");
        return parts.Count > 0 ? string.Join(" · ", parts) : null;
    }

    public static string Duration(int s) => s < 60 ? $"{s}초" : s < 3600 ? $"{s / 60}분 {s % 60}초" : $"{s / 3600}시간 {s % 3600 / 60}분";

    public static string TitleOf(TurnInfo t, string cwd) => t.Title is { Length: > 0 } x ? x : ProjectOf(t, cwd) ?? "Claude Code";
    static string ProjectOf(TurnInfo t, string cwd)
    {
        string c = (cwd ?? t.Cwd)?.TrimEnd('\\', '/');
        return string.IsNullOrEmpty(c) ? null : Path.GetFileName(c) is { Length: > 0 } n ? n : c;
    }

    static string FirstParagraph(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().Split("\n\n")[0];
    static string FirstSentence(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var m = Regex.Match(s, @"^.+?[.!?。](\s|$)");
        return m.Success ? m.Value.Trim() : s.Split('\n')[0];
    }
    public static string Cut(string s, int n) => s == null || s.Length <= n ? s : s[..(n - 1)].TrimEnd() + "…";
}

/// <summary>
/// 사용량 알림. Claude Code 는 후크에는 사용량을 주지 않고 statusline 명령의 입력(JSON)에만
/// rate_limits.five_hour / seven_day { used_percentage, resets_at } 를 넣는다. 그 값을 받아
/// 주황(80) · 빨강(90) · 99 · 100% 를 처음 넘을 때 알리고, 초기화 시각이 바뀌면 폰에 조용히 알려(sync)
/// 폰이 그 시각에 '초기화됨' 알림을 직접 띄우게 한다 (PC 가 꺼져 있어도 울림).
/// </summary>
public static class UsageWatch
{
    sealed class State
    {
        public UsageInfo Last { get; set; }
        /// <summary>"five:초기화시각" → 이미 알린 가장 높은 단계</summary>
        public Dictionary<string, int> Sent { get; set; } = new();
        /// <summary>폰에 마지막으로 알려 준 초기화 시각 (five, week)</summary>
        public long SyncedFive { get; set; }
        public long SyncedWeek { get; set; }
    }

    public static UsageInfo Parse(JsonObject status)
    {
        if (status?["rate_limits"] is not JsonObject rl) return null;
        static UsageWindow W(JsonNode n)
        {
            if (n is not JsonObject o) return null;
            double pct = o["used_percentage"] is JsonValue p && p.TryGetValue<double>(out var d) ? d : 0;
            long reset = o["resets_at"] switch
            {
                JsonValue v when v.TryGetValue<long>(out var l) => l > 100_000_000_000 ? l / 1000 : l,
                JsonValue v when v.TryGetValue<double>(out var x) => (long)x,
                JsonValue v when v.TryGetValue<string>(out var s) && DateTimeOffset.TryParse(s, out var dt) => dt.ToUnixTimeSeconds(),
                _ => 0,
            };
            return new UsageWindow { Pct = Math.Round(pct, 1), Reset = reset };
        }
        var u = new UsageInfo { Five = W(rl["five_hour"]), Week = W(rl["seven_day"]), At = DateTimeOffset.UtcNow.ToUnixTimeSeconds() };
        return u.Five == null && u.Week == null ? null : u;
    }

    public static UsageInfo Last(string stateDir) => Load(stateDir).Last;

    /// <summary>statusline 입력 하나 → 보낼 알림 (없으면 빈 목록). 상태는 stateDir/usage.json</summary>
    public static List<Alert> OnStatus(JsonObject status, Rules r, string stateDir)
    {
        var res = new List<Alert>();
        var u = Parse(status);
        if (u == null) return res;
        var st = Load(stateDir);
        st.Last = u;
        if (r.UsageAlerts)
        {
            foreach (var (key, w, name) in new[] { ("five", u.Five, "5시간"), ("week", u.Week, "주간") })
            {
                if (w == null || w.Reset == 0) continue;
                string k = key + ":" + w.Reset;
                int level = r.UsageLevels.Where(l => w.Pct >= l).DefaultIfEmpty(0).Max();
                st.Sent.TryGetValue(k, out int sent);
                if (level > sent)
                {
                    st.Sent[k] = level;
                    res.Add(Warn(name, level, w, u));
                }
            }
            // 오래된 기록 정리 (지난 창)
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            foreach (var k in st.Sent.Keys.Where(k => long.TryParse(k.Split(':')[1], out var t) && t < now - 86400).ToList()) st.Sent.Remove(k);
        }
        // 초기화 시각이 바뀌면 폰에 알려 둔다 (경고를 보냈다면 그 안에 사용량이 들어 있으니 따로 안 보냄)
        bool changed = (u.Five?.Reset ?? 0) != st.SyncedFive || (u.Week?.Reset ?? 0) != st.SyncedWeek;
        if (changed)
        {
            st.SyncedFive = u.Five?.Reset ?? 0; st.SyncedWeek = u.Week?.Reset ?? 0;
            if (res.Count == 0) res.Add(new Alert { Kind = "sync", Title = "사용량", Body = "", Usage = u });
        }
        Save(stateDir, st);
        return res;
    }

    static Alert Warn(string name, int level, UsageWindow w, UsageInfo u)
    {
        string icon = level >= 100 ? "⛔" : level >= 99 ? "⚠️" : level >= 90 ? "🔴" : "🟠";
        string title = level >= 100 ? $"{icon} {name} 한도 도달 (100%)" : $"{icon} {name} 사용량 {Math.Floor(w.Pct)}%";
        var reset = DateTimeOffset.FromUnixTimeSeconds(w.Reset).ToLocalTime();
        int left = (int)Math.Max(0, (reset - DateTimeOffset.Now).TotalSeconds);
        string when = reset.Date == DateTime.Today ? reset.ToString("tt h:mm") : reset.ToString("M월 d일 (ddd) tt h:mm");
        return new Alert
        {
            Kind = "usage", Title = title, Session = name,
            Body = level >= 100 ? $"Claude 를 더 쓰려면 초기화를 기다려야 합니다. 초기화: {when} ({Composer.Duration(left)} 뒤)"
                                : $"초기화까지 {Composer.Duration(left)} ({when})",
            How = Line(u), Usage = u,
        };
    }

    public static string Line(UsageInfo u)
    {
        if (u == null) return null;
        var p = new List<string>();
        if (u.Five != null) p.Add($"5시간 {Math.Floor(u.Five.Pct)}%");
        if (u.Week != null) p.Add($"주간 {Math.Floor(u.Week.Pct)}%");
        return string.Join(" · ", p);
    }

    static string FilePath(string dir) => Path.Combine(dir, "usage.json");
    static State Load(string dir)
    {
        try { if (File.Exists(FilePath(dir))) return JsonSerializer.Deserialize<State>(File.ReadAllText(FilePath(dir)), Alert.Json) ?? new(); } catch { }
        return new State();
    }
    static void Save(string dir, State st)
    {
        Directory.CreateDirectory(dir);
        string tmp = FilePath(dir) + "." + Environment.ProcessId + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(st, Alert.Json));
        File.Move(tmp, FilePath(dir), true);
    }
}
