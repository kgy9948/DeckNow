// 실험실: ClaNotiNow 플러그인 — Claude Code 가 일을 마치면 DeckNow 앱(폰 · 태블릿)으로 알림
//   Claude Code 후크 / statusline  →  curl 로 이 PC 의 DeckNow (127.0.0.1 만 받음)  →  알림 큐  →  앱이 /api/clanotinow 로 가져가 알림을 띄움
//   알림 내용 · 세션 추적 · 사용량 판단은 ClaNotiNow 와 같은 코드 (ClaNotiCore.cs · ClaNotiHookSetup.cs — github.com/kgy9948/ClaNotiNow 에서 그대로 가져옴)
//   사용량 초기화(5시간 · 주간)는 DeckNow 가 늘 켜져 있으니 PC 쪽 타이머가 알린다.
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using ClaNotiNow;
using ClaNotiNow.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace PcLink;

public static class ClaNotiNowLab
{
    /// <summary>후크 명령에 들어가는 표시. ClaNotiNow.exe 의 후크("ClaNotiNow")와 겹치지 않게 다른 이름</summary>
    public const string Marker = "deck-claude";
    public const string LocalPrefix = "/local/deck-claude/";

    sealed class Settings
    {
        public Rules Rules { get; set; } = new();
        public bool ResetFive { get; set; } = true;
        public bool ResetWeek { get; set; } = true;
    }

    static readonly object Gate = new();
    static readonly List<(long id, Alert a)> Queue = new();
    static long _nextId = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    static Settings _s;
    static System.Threading.Timer _resetTimer;
    static readonly HashSet<string> ResetDone = new();

    static string Dir => Path.Combine(HostConfig.Dir, "clanotinow");
    static string SettingsPath => Path.Combine(Dir, "settings.json");
    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    static Settings S
    {
        get
        {
            if (_s != null) return _s;
            try { if (File.Exists(SettingsPath)) _s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath), Opt); } catch { }
            _s ??= new Settings(); _s.Rules ??= new Rules();
            return _s;
        }
    }
    static void Save() { Directory.CreateDirectory(Dir); File.WriteAllText(SettingsPath, JsonSerializer.Serialize(S, Opt)); }

    /// <summary>인증 없이 받아도 되는 요청인지: 이 PC 안(루프백)에서 온 후크 · statusline 만</summary>
    public static bool IsLocalHook(HttpContext c) =>
        (c.Request.Path.Value ?? "").StartsWith(LocalPrefix) && c.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip);

    public static void Map(WebApplication app)
    {
        // Claude Code 후크 (stdin JSON 을 curl 이 그대로 보냄). 늘 빈 200 으로 끝내 Claude 를 막지 않는다
        app.MapPost(LocalPrefix + "hook", async (HttpContext c) =>
        {
            if (!IsLocalHook(c)) return Results.StatusCode(403);
            try
            {
                var h = HookInput.Parse(await new StreamReader(c.Request.Body).ReadToEndAsync());
                Alert a;
                lock (Gate) a = Composer.OnHook(h, S.Rules, new Tracker(Path.Combine(Dir, "state")));
                if (a != null) Push(a);
            }
            catch { }
            return Results.Text("");
        });
        // statusline: 사용량 기록 · 경고, 한 줄 상태를 돌려줌 (curl 이 그대로 출력)
        app.MapPost(LocalPrefix + "statusline", async (HttpContext c) =>
        {
            if (!IsLocalHook(c)) return Results.StatusCode(403);
            try
            {
                var status = JsonNode.Parse(await new StreamReader(c.Request.Body).ReadToEndAsync()) as JsonObject;
                List<Alert> list;
                lock (Gate) list = UsageWatch.OnStatus(status, S.Rules, Dir);
                foreach (var a in list) if (a.Kind != "sync") Push(a);
                var u = UsageWatch.Parse(status);
                return Results.Text(u != null ? "🔔 " + UsageWatch.Line(u) : "🔔 DeckNow", "text/plain; charset=utf-8");
            }
            catch { return Results.Text("", "text/plain"); }
        });

        // 앱: 새 알림 가져가기 + 상태
        app.MapGet("/api/clanotinow", (long? since) =>
        {
            EnsureResetTimer();
            List<object> items;
            lock (Queue) items = Queue.Where(q => q.id > (since ?? 0)).Select(q => (object)new { id = q.id, alert = JsonNode.Parse(q.a.ToJson()) }).ToList();
            return Results.Json(new
            {
                items, last = _nextId,
                hook = HookSetup.Installed(Marker), hookTotal = HookSetup.Events.Length,
                statusLine = HookSetup.StatusLine(Marker),
                usage = UsageWatch.Last(Dir) is { } u ? JsonNode.Parse(JsonSerializer.Serialize(u, Alert.Json)) : null,
                rules = JsonNode.Parse(JsonSerializer.Serialize(S.Rules, Alert.Json)),
                resetFive = S.ResetFive, resetWeek = S.ResetWeek,
            });
        });
        // 앱: Claude Code 후크 설치 · 제거 (~/.claude/settings.json, 바꾸기 전 백업)
        app.MapPost("/api/clanotinow/hook", async (HttpContext c) =>
        {
            var body = await JsonNode.ParseAsync(c.Request.Body);
            bool install = body?["install"]?.GetValue<bool>() ?? true;
            string backup = SetHooks(install);
            return Results.Json(new { ok = true, backup, hook = HookSetup.Installed(Marker), statusLine = HookSetup.StatusLine(Marker) });
        });
        // 앱: 알림 규칙
        app.MapPost("/api/clanotinow/rules", async (HttpContext c) =>
        {
            var b = await JsonNode.ParseAsync(c.Request.Body) as JsonObject;
            var r = S.Rules;
            if (b?["mode"]?.GetValue<string>() is "all" or "each") r.Mode = b["mode"]!.GetValue<string>();
            if (b?["minSeconds"] is JsonValue ms && ms.TryGetValue<int>(out var m)) r.MinSeconds = Math.Clamp(m, 0, 3600);
            if (b?["permissionAlerts"] is JsonValue pa && pa.TryGetValue<bool>(out var p)) r.PermissionAlerts = p;
            if (b?["usageAlerts"] is JsonValue ua && ua.TryGetValue<bool>(out var ub)) r.UsageAlerts = ub;
            if (b?["resetFive"] is JsonValue rf && rf.TryGetValue<bool>(out var f)) S.ResetFive = f;
            if (b?["resetWeek"] is JsonValue rw && rw.TryGetValue<bool>(out var w)) S.ResetWeek = w;
            Save();
            return Results.Json(new { ok = true });
        });
        // 앱: 테스트 알림
        app.MapPost("/api/clanotinow/test", () => { Test(); return Results.Json(new { ok = true }); });
    }

    // ── PC 창 › 실험실 (HostWindow.BuildLab) ──
    public static Rules RulesNow => S.Rules;
    public static bool ResetFive { get => S.ResetFive; set { S.ResetFive = value; Save(); } }
    public static bool ResetWeek { get => S.ResetWeek; set { S.ResetWeek = value; Save(); } }
    public static void SaveRules() => Save();
    public static int HooksInstalled => HookSetup.Installed(Marker);
    /// <summary>"ours" · "other" · "none"</summary>
    public static string StatusLineState => HookSetup.StatusLine(Marker);
    public static string UsageLine => UsageWatch.Line(UsageWatch.Last(Dir));
    /// <summary>후크 설치(true) · 제거(false). 돌려주는 값 = 바꾸기 전 settings.json 백업 경로 (없으면 null)</summary>
    public static string SetHooks(bool install)
    {
        if (!install) return HookSetup.Uninstall(Marker);
        string url = $"http://127.0.0.1:{Program.Cfg.Port}{LocalPrefix}";
        return HookSetup.Install($"curl -s -m 5 --data-binary @- {url}hook", Marker, $"curl -s -m 3 --data-binary @- {url}statusline");
    }
    public static void Test() => Push(new Alert
    {
        Kind = "test", Title = "🔔 ClaNotiNow 테스트 (DeckNow)", Session = "테스트",
        Body = $"{Environment.MachineName} 의 DeckNow 에서 보낸 알림입니다. Claude Code 가 일을 마치면 이렇게 알려 드립니다.",
        How = "⏱ 3분 12초 · 파일 2개 수정 · 명령 4번 실행", Ask = "변경 사항을 커밋할까요?", Options = new() { "커밋", "나중에" },
    });

    static void Push(Alert a)
    {
        lock (Queue)
        {
            Queue.Add((Interlocked.Increment(ref _nextId), a));
            if (Queue.Count > 50) Queue.RemoveRange(0, Queue.Count - 50);
        }
    }

    /// <summary>5시간 · 주간 초기화 시각이 지나면 한 번 알림 (DeckNow 가 켜져 있는 동안)</summary>
    static void EnsureResetTimer()
    {
        if (_resetTimer != null) return;
        _resetTimer = new System.Threading.Timer(_ =>
        {
            try
            {
                var u = UsageWatch.Last(Dir);
                if (u == null) return;
                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                foreach (var (key, w, on) in new[] { ("five", u.Five, S.ResetFive), ("week", u.Week, S.ResetWeek) })
                {
                    if (!on || w == null || w.Reset == 0 || now < w.Reset || now - w.Reset > 3600) continue;
                    if (!ResetDone.Add(key + ":" + w.Reset)) continue;
                    Push(key == "week"
                        ? new Alert { Kind = "reset", Title = "🎉 주간 사용량 완전 초기화", Body = "이번 주 한도가 새로 시작되었습니다." }
                        : new Alert { Kind = "reset", Title = "🔄 5시간 사용량 초기화", Body = "5시간 한도가 다시 채워졌습니다." });
                }
            }
            catch { }
        }, null, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30));
    }
}
