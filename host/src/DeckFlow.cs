using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;

namespace PcLink;

/// <summary>
/// 흐름 = 매크로의 단계에 기다리기 · 조건 · 반복을 더한 것 (동작 종류는 그대로 macro 라서 예전 매크로와 예전 앱이 만든 덱이 그대로 쓰인다).
///   { type:"wait", from:{kind…}, is:"on", sec:30, fail:"stop|go" }   그 상태가 될 때까지 (넘으면 멈추기 · 그냥 계속)
///   { type:"if", from, is, then:[…], else:[…] }
///   { type:"repeat", times:3, steps:[…] }  ·  { type:"repeat", from, is, times:최대, steps:[…] } (그 상태인 동안)
///   { type:"stop", text }                 여기서 끝
/// 나머지 단계는 보통 동작. 실행 · 상태 확인은 밖에서 넣어 준다 (시험에서는 가짜로).
/// </summary>
public sealed class FlowRun
{
    public sealed record Trace(string At, string Text, bool Ok, int Ms);
    public string Id = Guid.NewGuid().ToString("N")[..10], Key = "";
    /// <summary>running · paused(한 단계씩: 다음을 기다림) · ok · bad · stopped</summary>
    public string State { get; private set; } = "running";
    public string Message { get; private set; } = "";
    /// <summary>지금(또는 다음) 단계의 자리: "0" · "2.then.1" · "3.steps.0"</summary>
    public string At { get; private set; } = "";
    public readonly DateTime Started = DateTime.UtcNow;
    public DateTime Touched = DateTime.UtcNow, Ended;
    readonly List<Trace> _trace = new();
    readonly CancellationTokenSource _cts = new();
    readonly SemaphoreSlim _gate = new(0);
    volatile bool _stepping;
    int _steps;
    readonly HashSet<string> _held = new();   // 누르고 있는 키: 중간에 멈추면 떼어 준다

    readonly Func<JsonNode, CancellationToken, Task<string>> _run;
    readonly Func<JsonNode, Task<string>> _check;
    const int MaxSteps = 20000, MaxDepth = 12;

    public FlowRun(Func<JsonNode, CancellationToken, Task<string>> run, Func<JsonNode, Task<string>> check, bool stepping = false) { _run = run; _check = check; _stepping = stepping; }

    public bool Alive => State is "running" or "paused";
    public CancellationToken Token => _cts.Token;
    public Task Done { get; private set; } = Task.CompletedTask;

    sealed class StopFlow : Exception { public StopFlow(string m) : base(m) { } }

    public FlowRun Start(JsonArray steps)
    {
        steps = steps?.DeepClone().AsArray() ?? new JsonArray();
        Done = Task.Run(async () =>
        {
            string end = "ok";
            try { await Steps(steps, "", 0); Message = $"흐름 끝 · {_steps}단계"; }
            catch (StopFlow s) { Message = s.Message.Length > 0 ? s.Message : "흐름 끝"; }
            catch (OperationCanceledException) { end = "stopped"; Message = "흐름을 멈췄습니다"; }
            catch (Exception ex) { end = "bad"; Message = ex.Message; }
            foreach (var k in _held.ToList()) try { await _run(new JsonObject { ["type"] = "key", ["key"] = k, ["state"] = "up" }, CancellationToken.None); } catch { }
            Ended = Touched = DateTime.UtcNow; State = end;
        });
        return this;
    }

    public void Stop() { try { _cts.Cancel(); } catch { } }
    /// <summary>한 단계씩: 다음 단계 하나</summary>
    public void Next() { Touched = DateTime.UtcNow; if (State == "paused" && _gate.CurrentCount == 0) _gate.Release(); }
    /// <summary>한 단계씩: 나머지는 이어서</summary>
    public void Go() { _stepping = false; Next(); }

    async Task Steps(JsonArray list, string at, int depth)
    {
        if (depth > MaxDepth) throw new InvalidOperationException("매크로가 너무 깊게 중첩되었습니다");
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] is not JsonObject s) continue;
            _cts.Token.ThrowIfCancellationRequested();
            if (++_steps > MaxSteps) throw new InvalidOperationException("흐름이 너무 깁니다 (2만 단계)");
            string here = at + i;
            At = here;
            if (_stepping) { State = "paused"; await _gate.WaitAsync(_cts.Token); State = "running"; }
            var t = Stopwatch.StartNew();
            void Say(string text, bool ok = true) { lock (_trace) { _trace.Add(new(here, text, ok, (int)t.ElapsedMilliseconds)); if (_trace.Count > 300) _trace.RemoveAt(0); } }
            try
            {
                switch ((string)s["type"])
                {
                    case "delay": { int ms = Math.Clamp(Int(s["ms"], 100), 0, 3_600_000); await Task.Delay(ms, _cts.Token); Say($"{Sec(ms)}초 기다림"); break; }
                    case "stop": Say("여기서 끝"); throw new StopFlow((string)s["text"] ?? "");
                    case "if":
                    {
                        var (yes, now) = await Is(s);
                        Say((yes ? "맞으면 쪽으로" : "아니면 쪽으로") + " · 지금 " + Word(now));
                        if ((yes ? s["then"] : s["else"]) is JsonArray sub) await Steps(sub, here + (yes ? ".then." : ".else."), depth + 1);
                        break;
                    }
                    case "wait":
                    {
                        int sec = Math.Clamp(Int(s["sec"], 30), 1, 3600);
                        while (true)
                        {
                            var (yes, now) = await Is(s);
                            if (yes) { Say("됐음 · " + Word(now)); break; }
                            if (t.Elapsed.TotalSeconds >= sec)
                            {
                                if ((string)s["fail"] == "go") { Say($"{sec}초 안에 안 됨 · 그냥 계속", false); break; }
                                throw new TimeoutException($"{sec}초 안에 바라던 상태가 되지 않았습니다 (지금 {Word(now)})");
                            }
                            await Task.Delay(250, _cts.Token);
                        }
                        break;
                    }
                    case "repeat":
                    {
                        bool cond = StateKind(s["from"]).Length > 0;
                        int times = Math.Clamp(Int(s["times"], cond ? 1000 : 2), 1, 1000), n = 0;
                        for (; n < times; n++)
                        {
                            if (cond && !(await Is(s)).yes) break;
                            var t0 = Stopwatch.StartNew();
                            if (s["steps"] is JsonArray sub) await Steps(sub, here + ".steps.", depth + 1);
                            if (cond && t0.ElapsedMilliseconds < 50) await Task.Delay(50, _cts.Token);   // 빈 반복이 PC 를 붙잡지 않게
                        }
                        Say($"{n}번 반복함");
                        break;
                    }
                    case "macro": if (s["steps"] is JsonArray inner) await Steps(inner, here + ".steps.", depth + 1); break;
                    default:
                    {
                        string key = (string)s["type"] == "key" ? s["key"]?.ToString() : null, st = (string)s["state"];
                        if (key != null && st == "down") _held.Add(key);
                        Say(await _run(s, _cts.Token) ?? "");
                        if (key != null && st == "up") _held.Remove(key);
                        break;
                    }
                }
            }
            catch (Exception ex) when (ex is not StopFlow and not OperationCanceledException)
            {
                // 안쪽 단계의 오류는 그 단계에만 적는다
                if (At == here || !AnyBadUnder(here)) Say(ex.Message, false);
                throw;
            }
        }
    }
    bool AnyBadUnder(string here) { lock (_trace) return _trace.Any(x => !x.Ok && x.At.StartsWith(here + ".")); }

    async Task<(bool yes, string now)> Is(JsonObject s)
    {
        string now = await _check(s["from"]?.DeepClone()), want = (string)s["is"] ?? "on";
        // '꺼짐' 은 모름과 다르다: 확인하지 못했으면 어느 쪽도 아님
        return (want == "not_busy" ? now is "on" or "off" or "bad" : now == want, now);
    }

    static string StateKind(JsonNode n) => (n as JsonObject)?["kind"]?.ToString() ?? "";
    static int Int(JsonNode n, int def) => int.TryParse(n?.ToString(), out int v) ? v : def;
    static string Sec(int ms) => (ms / 1000.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
    public static string Word(string s) => s switch { "on" => "맞음", "off" => "아님", "busy" => "하는 중", "bad" => "문제", _ => "모름" };

    /// <summary>기다리기 · 조건 · 반복이 있거나 끝날 때까지 기다리는 명령이면 '흐름' (다시 누르면 멈추고, 오래 걸려도 뒤에서 이어짐). 아니면 예전 매크로처럼</summary>
    public static bool IsFlow(JsonNode a)
    {
        string t = (string)(a as JsonObject)?["type"] ?? "";
        if (t is "wait" or "if" or "repeat" or "stop") return true;
        // 2초 넘게 기다리는 매크로도 뒤에서 이어지고 다시 누르면 멈추게
        if (t == "macro" && Waits(a) > 2000) return true;
        if (t == "command") return a["wait"] is JsonValue v && v.TryGetValue(out bool w) && w;
        return t == "macro" && a["steps"] is JsonArray l && l.Any(IsFlow);
    }

    static long Waits(JsonNode a) => (a?["steps"] as JsonArray)?.Sum(s => (s as JsonObject)?["type"]?.ToString() switch { "delay" => Math.Clamp(Int(s["ms"], 100), 0, 3_600_000), "macro" => Waits(s), _ => 0L }) ?? 0;

    public object View()
    {
        List<Trace> tr; lock (_trace) tr = _trace.ToList();
        return new { id = Id, state = State, at = At, message = Message, steps = _steps, seconds = (int)((Alive ? DateTime.UtcNow : Ended) - Started).TotalSeconds, trace = tr.Select(x => new { at = x.At, text = x.Text, ok = x.Ok, ms = x.Ms }) };
    }
}

/// <summary>돌고 있는 흐름과 버튼마다의 마지막 결과 (버튼 상태 'run')</summary>
public static class FlowRuns
{
    static readonly ConcurrentDictionary<string, FlowRun> _byKey = new(), _byId = new();

    /// <summary>버튼을 누름: 돌고 있으면 멈추고, 아니면 시작. 금방 끝나면 결과를, 아니면 '실행 중' 을 돌려준다</summary>
    public static async Task<string> Press(string key, JsonNode action, Func<JsonNode, CancellationToken, Task<string>> run)
    {
        key = string.IsNullOrEmpty(key) ? "-" + Guid.NewGuid().ToString("N") : key;
        FlowRun f, old;
        lock (_byKey)   // 거의 동시에 두 번 눌러도 둘이 같이 돌지 않게
        {
            if (!(_byKey.TryGetValue(key, out old) && old.Alive)) { old = null; f = Make(run, key, false); _byKey[key] = _byId[f.Id] = f; } else f = null;
        }
        if (old != null) { old.Stop(); await Task.WhenAny(old.Done, Task.Delay(1500)); return "흐름을 멈췄습니다"; }
        f.Start((string)action["type"] == "macro" ? action["steps"] as JsonArray : new JsonArray(action.DeepClone()));
        await Task.WhenAny(f.Done, Task.Delay(2500));
        Sweep();
        if (f.Alive) return "흐름 실행 중 · 다시 누르면 멈춥니다";
        if (f.State == "bad") throw new InvalidOperationException(f.Message);
        return f.Message;
    }

    /// <summary>한 단계씩 시험 (편집 창)</summary>
    public static FlowRun Test(JsonArray steps, Func<JsonNode, CancellationToken, Task<string>> run)
    {
        Sweep();
        var f = Make(run, "", true); _byId[f.Id] = f;
        return f.Start(steps);
    }
    static FlowRun Make(Func<JsonNode, CancellationToken, Task<string>> run, string key, bool step) =>
        new(run, async from => (await StateWatch.Check(from, key, fresh: true)).S, step) { Key = key };

    public static FlowRun Get(string id) => id != null && _byId.TryGetValue(id, out var f) ? f : throw new KeyNotFoundException("끝났거나 없는 흐름입니다");
    public static void StopAll() { foreach (var f in _byId.Values) f.Stop(); }
    public static void WaitAll(int ms) { try { Task.WaitAll(_byId.Values.Select(f => f.Done).ToArray(), ms); } catch { } }
    /// <summary>돌고 있는 버튼 (화면에 고리로 보임)</summary>
    public static bool Running(string key) => key != null && _byKey.TryGetValue(key, out var f) && f.Alive;

    public static StateWatch.St LastOf(string key)
    {
        if (key == null || !_byKey.TryGetValue(key, out var f)) return new("off");
        return f.State switch { "running" or "paused" => new("busy"), "ok" => new("on"), "bad" => new("bad", f.Message), _ => new("off") };
    }

    /// <summary>10분 넘게 두고 간 '한 단계씩' 은 멈추고, 끝난 것은 버튼마다 마지막 하나만 남긴다</summary>
    static void Sweep()
    {
        foreach (var (id, f) in _byId)
        {
            if (f.State == "paused" && (DateTime.UtcNow - f.Touched).TotalMinutes > 10) f.Stop();
            if (!f.Alive && (DateTime.UtcNow - f.Touched).TotalMinutes > 5) _byId.TryRemove(id, out _);
        }
        if (_byKey.Count > 500) foreach (var (k, f) in _byKey) if (!f.Alive) _byKey.TryRemove(k, out _);
    }
}
