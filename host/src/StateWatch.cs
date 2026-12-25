using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PcLink;

/// <summary>
/// 버튼의 실제 상태 (버튼 필드 stateFrom) · 흐름의 조건 (wait · if · repeat 의 from).
///   mic(켜짐 = 마이크가 켜져 있음) · mute(PC 소리 꺼짐) · app_mute(app) · app_run(app) · app_front(app) · rec(Rewynd 녹화) · obs_rec · obs_stream
///   http(url · headers · on · busy · bad 글자 · every 초) · file(path · on · busy · bad 글자) · run(이 버튼을 마지막으로 누른 결과)
///   volume(min) · time(after · before) — 흐름의 조건에서만 고름
/// 답: on · off · busy(하는 중) · bad(문제) · none(모름). 누가 물을 때만 확인하고, 잠깐은 기억해 둔 답을 쓴다
/// </summary>
public static class StateWatch
{
    public readonly record struct St(string S, string T = "");
    static readonly St None = new("none");
    static readonly ConcurrentDictionary<string, (St st, DateTime at)> _cache = new();
    static readonly ConcurrentDictionary<string, Task<St>> _work = new();

    /// <summary>기억해 두는 시간 (ms)</summary>
    static int Keep(JsonNode from) => Kind(from) switch
    {
        "http" => Math.Clamp(Num(from["every"], 10), 5, 3600) * 1000,
        "file" or "rec" or "obs_rec" or "obs_stream" or "app_run" => 1800,
        "run" or "time" => 0,
        _ => 700
    };
    public static string Kind(JsonNode from) => (from as JsonObject)?["kind"]?.ToString() ?? "";
    /// <summary>숫자 칸 (폰은 글자로 보내기도 함)</summary>
    static int Num(JsonNode n, int def) => int.TryParse(n?.ToString(), out int v) ? v : def;

    /// <summary>지금 상태. fresh 면 기억해 둔 답을 쓰지 않고 새로 확인 (흐름의 조건 · 켜기/끄기 버튼을 누를 때). key = 버튼 (run 용)</summary>
    public static async Task<St> Check(JsonNode from, string key = null, bool fresh = false)
    {
        string kind = Kind(from);
        if (kind.Length == 0) return None;
        if (kind == "run") return FlowRuns.LastOf(key);
        if (kind == "time") return Time(from, DateTime.Now);
        string id = from.ToJsonString();
        bool has = _cache.TryGetValue(id, out var c);
        if (has && !fresh && (DateTime.UtcNow - c.at).TotalMilliseconds < Keep(from)) return c.st;
        var copy = from.DeepClone();
        var t = _work.GetOrAdd(id, _ => Task.Run(async () =>
        {
            St s;
            try { s = await Read(copy); } catch (Exception ex) { s = kind is "http" or "file" ? new St("bad", ex.Message) : None; }
            if (_cache.Count > 400) _cache.Clear();
            _cache[id] = (s, DateTime.UtcNow);
            _work.TryRemove(id, out var _x);
            return s;
        }));
        if (fresh) return await t;
        // 느린 확인(웹 · OBS)은 기다리지 않고 지난 답을 먼저 준다
        await Task.WhenAny(t, Task.Delay(has ? 150 : 900));
        return t.IsCompletedSuccessfully ? t.Result : has ? c.st : None;
    }

    /// <summary>무언가 실행했으면 기억해 둔 답을 버린다 (웹은 간격을 지킴)</summary>
    public static void Forget() { foreach (var k in _cache.Keys) if (!k.Contains("\"http\"")) _cache.TryRemove(k, out _); }

    static async Task<St> Read(JsonNode f)
    {
        string kind = Kind(f), app = AppKey((string)f["app"]);
        if (DevDry.On && DevDry.State(kind, app) is { } fake) return OnOff(fake);
        switch (kind)
        {
            case "mic":
            {
                var def = (Mix()?["mics"] as JsonArray)?.FirstOrDefault(x => (bool?)x?["default"] == true);
                return def == null ? None : OnOff((bool?)def["muted"] != true);
            }
            case "mute": return OnOff(SystemControl.GetVolume().muted);
            case "volume": { int v = SystemControl.GetVolume().level; return new(v >= Num(f["min"], 50) ? "on" : "off", v + "%"); }
            case "app_mute":
            {
                var a = (Mix()?["apps"] as JsonArray)?.FirstOrDefault(x => (string)x?["id"] == app);
                return a == null ? None : OnOff((bool?)a["muted"] == true);
            }
            case "app_run": { var ps = System.Diagnostics.Process.GetProcessesByName(app); foreach (var p in ps) p.Dispose(); return OnOff(app.Length > 0 && ps.Length > 0); }
            case "app_front": return OnOff(app.Length > 0 && AppKey((string)JsonSerializer.SerializeToNode(Deck.Foreground())?["exe"]) == app);
            case "rec":
            {
                var (code, body) = await Program.Replay.Call("GET", "/api/status");
                if (code >= 300) return None;
                var r = JsonNode.Parse(body)?["recording"]?.ToString().ToLowerInvariant();   // off · on · paused · finishing
                return r switch { "on" or "paused" or "true" => new("on"), "finishing" => new("busy"), "off" or "false" => new("off"), _ => None };
            }
            case "obs_rec" or "obs_stream":
            {
                var n = JsonSerializer.SerializeToNode(await Obs.Live());
                return (bool?)n?["connected"] != true ? None : OnOff((bool?)n["status"]?[kind == "obs_rec" ? "recording" : "streaming"] == true);
            }
            case "http": return await Web(f);
            case "file": return FileState(f);
            default: return None;
        }
    }

    static St OnOff(bool on) => new(on ? "on" : "off");
    static JsonNode Mix() => JsonSerializer.SerializeToNode(Audio.Mixer());
    public static string AppKey(string s)
    {
        s = (s ?? "").Trim().Trim('"').ToLowerInvariant();
        int i = s.LastIndexOfAny(new[] { '\\', '/' }); if (i >= 0) s = s[(i + 1)..];
        return s.EndsWith(".exe") ? s[..^4] : s;
    }

    /// <summary>글자로 가르기: 문제 → 하는 중 → 켜짐 순서로 찾는다. 켜짐 글자를 비웠으면 found 가 답</summary>
    public static St Match(string text, JsonNode f, bool found)
    {
        bool Has(string k) { string w = ((string)f[k] ?? "").Trim(); return w.Length > 0 && text.Contains(w, StringComparison.OrdinalIgnoreCase); }
        if (Has("bad")) return new("bad");
        if (Has("busy")) return new("busy");
        return string.IsNullOrWhiteSpace((string)f["on"]) ? OnOff(found) : OnOff(Has("on"));
    }

    /// <summary>시각 조건: after 부터 before 까지 (22:00 ~ 06:00 처럼 자정을 넘어도 됨)</summary>
    public static St Time(JsonNode f, DateTime now) => OnOff(DeckRules.InTime((string)f["after"], (string)f["before"], now));

    static readonly HttpClient Http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5), RequestHeaderEncodingSelector = (_, _) => Encoding.UTF8 }) { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 1 << 20 };
    static async Task<St> Web(JsonNode f)
    {
        if (!Uri.TryCreate(((string)f["url"] ?? "").Trim(), UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return new("bad", "주소가 올바르지 않습니다");
        using var req = new HttpRequestMessage(HttpMethod.Get, u);
        foreach (var raw in ((string)f["headers"] ?? "").Split('\n')) { int i = raw.IndexOf(':'); if (i > 0) req.Headers.TryAddWithoutValidation(raw[..i].Trim(), raw[(i + 1)..].Trim()); }
        if (!req.Headers.UserAgent.Any()) req.Headers.TryAddWithoutValidation("User-Agent", "TapDeck/" + Program.Version);
        using var res = await Http.SendAsync(req);
        if (!res.IsSuccessStatusCode) return new("bad", "HTTP " + (int)res.StatusCode);
        return Match(await res.Content.ReadAsStringAsync(), f, true);
    }

    /// <summary>파일: 있으면 켜짐. 글자를 적었으면 끝부분 64 KB 에서 찾음 (빌드 기록 · 상태 파일). 네트워크 경로는 읽지 않음</summary>
    public static St FileState(JsonNode f)
    {
        string path = Environment.ExpandEnvironmentVariables(((string)f["path"] ?? "").Trim().Trim('"'));
        if (path.Length == 0 || path.StartsWith(@"\\") || path.StartsWith("//") || !Path.IsPathFullyQualified(path)) return new("bad", "PC 안의 전체 경로를 적으세요");
        if (!File.Exists(path)) return new("off");
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (s.Length > 65536) s.Seek(-65536, SeekOrigin.End);
        var buf = new byte[65536]; int n = s.ReadAtLeast(buf, buf.Length, false);
        return Match(Encoding.UTF8.GetString(buf, 0, n), f, true);
    }
}
