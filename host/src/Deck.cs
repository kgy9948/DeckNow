using Microsoft.AspNetCore.Http;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PcLink;

/// <summary>
/// 스트림 덱: 페이지 → 버튼 → 동작. 설정은 %APPDATA%\PCLink\deck.json (태블릿에서 편집 가능).
/// 동작 종류: hotkey, text, key, launch, url, http(웹 요청), window(창 제어), media, volume, power, replay, macro(여러 단계 + delay), command(PC에서 허용했을 때만), page(태블릿)
/// now(Now 앱: app · op · 동작마다 정해진 칸 — NowApps.cs)
/// 덱: columns, rows(0=스크롤), labelSize, gap, radius, background, autoSwitch
/// 페이지: id, name, hidden(폴더 전용), apps["chrome.exe"](앞 창이 이 프로그램이면 자동 전환), background
/// 버튼: id, label, icon, image(data URL), color, textColor, labelSize, hideLabel, kind(button|toggle|dial|slider|folder|empty),
///       action, longAction, doubleAction, tripleAction, offAction·onLabel·onIcon·onColor·state(toggle), left·right·press(dial),
///       slider{target: volume|app|mic|steps, app, vertical} + left·right(steps), page(folder)
/// 덱: tapMs(두 번·세 번 누르기 간격), longMs(길게 누르기 시간), rules · rulesOn(상황 덱 — DeckRules.cs)
/// 버튼: stateFrom(실제 상태 — StateWatch.cs · onLabel·onIcon·onColor 는 켜졌을 때 모양), piece(화면 조각 — DeckPiece.cs)
/// macro 의 단계에 wait · if · repeat · stop 을 넣으면 '흐름' (DeckFlow.cs)
/// 프리셋(여러 덱): 기본 = deck.json (PC 공용), 그 외 = decks\이름.json. 기기마다 어떤 프리셋을 쓸지 태블릿에서 고른다 (DeckStore)
/// </summary>
public sealed class Deck
{
    readonly HostConfig _cfg;
    readonly ReplayProxy _replay;
    readonly string FilePath;
    /// <summary>프리셋 이름 ("" = 기본 PC 공용 덱)</summary>
    public readonly string Profile;
    readonly object _lock = new();
    JsonNode _doc;

    public Deck(HostConfig cfg, ReplayProxy replay, string profile = "", string initialJson = null)
    {
        _cfg = cfg; _replay = replay; Profile = profile ?? ""; FilePath = DeckStore.PathOf(Profile);
        if (initialJson != null && !File.Exists(FilePath)) { Directory.CreateDirectory(Path.GetDirectoryName(FilePath)); SafeFile.Write(FilePath, initialJson); }
        var (doc, from) = SafeFile.Read(FilePath, s => DeckCheck.Clean(JsonNode.Parse(s))); _doc = doc;
        if (from is not (SafeFile.From.Ok or SafeFile.From.None))
        {
            // 덱 파일이 깨짐: 바로 앞에 저장한 것 → 편집 기록의 마지막 덱 → (둘 다 없으면) 기본 덱
            if (_doc == null) try { _doc = History.Next() is { } h ? DeckCheck.Clean(History.Deck(h.Id)) : null; } catch { }
            Log.Write($"덱 '{DeckStore.Label(Profile)}' 파일을 읽지 못함 ({from}) → {(_doc != null ? "남겨 둔 덱을 씀" : "기본 덱을 씀")}");
            if (from != SafeFile.From.Locked)
            {
                HostConfig.Repaired ??= _doc != null ? "덱 파일이 깨져 있어 따로 남겨 둔 덱을 썼습니다. 마지막에 고친 것이 빠졌는지 확인해 주세요." : "덱 파일을 읽을 수 없어 기본 덱으로 시작합니다. 읽지 못한 파일은 설정 폴더에 남겨 두었습니다.";
                _doc ??= JsonNode.Parse(DefaultDeck); Save();
            }
        }
        if (_doc == null) { _doc = JsonNode.Parse(DefaultDeck); if (from != SafeFile.From.Locked) Save(); }
    }

    public string Json { get { lock (_lock) return _doc.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }); } }

    /// <summary>편집 기록 (되돌리기 · 비교)</summary>
    public DeckHistory History => new(DeckStore.HistoryDir(Profile));

    /// <summary>
    /// 덱 바꾸기. baseRev = 고치기 시작한 덱의 번호, from = 그 덱: 그 뒤에 다른 곳(PC 편집 창 · 다른 기기)에서 고친 것이 있으면 덮지 않고 합친다.
    /// 돌려주는 값: 다른 곳에서 고친 것 가운데 합쳐 넣은 개수. 켜기/끄기의 지금 상태는 늘 PC 의 것
    /// </summary>
    public int Replace(string json, string by = "PC", int? baseRev = null, JsonNode from = null)
    {
        JsonNode n = DeckCheck.Clean(JsonNode.Parse(json)); int taken = 0;
        lock (_lock)
        {
            from ??= baseRev is int r ? _past.FirstOrDefault(p => p.last >= r).doc : null;
            if (from != null) (n, taken) = DeckCheck.Merge(from, n, _doc);
            n = DeckDiff.KeepStates(n, _doc);
            try { History.Edited(_doc, n, by); } catch (Exception ex) { Log.Write("덱 기록 실패: " + ex.Message); }   // 기록을 못 남겨도 저장은 한다
            Swap(n);
        }
        return taken;
    }

    /// <summary>편집으로 바뀌기 전의 덱들과 그 덱의 마지막 번호 (최근 12개): 늦게 저장하는 쪽이 무엇에서 시작했는지 알려고</summary>
    readonly List<(int last, JsonNode doc)> _past = new();
    /// <summary>편집할 때마다 1씩 (버튼을 눌러 켜짐/꺼짐만 바뀐 것은 세지 않음)</summary>
    public int Edits { get; private set; }
    void Swap(JsonNode n) { _past.Add((Rev, _doc)); if (_past.Count > 12) _past.RemoveAt(0); _doc = n; Edits++; Save(); }

    /// <summary>한 번에 되돌리기 (redo = 다시 하기). 돌려주는 값: 되돌린 편집 이름, 없으면 null</summary>
    public string Undo(bool redo = false)
    {
        lock (_lock)
        {
            if (History.Step(_doc, redo) is not { } r) return null;
            Swap(r.deck); return r.text;
        }
    }

    /// <summary>기록 한 곳으로 모두(key 비움) 또는 하나만 되돌리기 — 이것도 편집이라 다시 되돌릴 수 있다</summary>
    public void Restore(JsonNode old, string key, string by)
    {
        JsonNode n; lock (_lock) n = string.IsNullOrEmpty(key) ? DeckDiff.KeepStates(old, _doc) : DeckDiff.Take(old, _doc, key);
        Replace(n.ToJsonString(), by);
    }

    /// <summary>덱 JSON. 상태 그림이 있는 켜기/끄기 버튼은 실제 상태를 넣어 준다 (예전 앱 · 시계도 맞는 그림을 보게)</summary>
    public async Task<string> LiveJson()
    {
        string json = Json;
        if (!json.Contains("\"stateFrom\"")) return json;
        var d = JsonNode.Parse(json); bool any = false;
        foreach (var p in d["pages"].AsArray()) foreach (var b in p?["buttons"] as JsonArray ?? new JsonArray())
        {
            if ((string)b?["kind"] != "toggle" || b["stateFrom"] == null || StateWatch.Kind(b["stateFrom"]) == "http") continue;
            var s = (await StateWatch.Check(b["stateFrom"], Key((string)b["id"]))).S;
            if (s is "on" or "off") { b["state"] = s == "on"; any = true; }
        }
        return any ? d.ToJsonString() : json;
    }

    public string Key(string id) => Profile + "|" + id;

    /// <summary>바뀔 때마다 1씩 (태블릿이 가볍게 확인)</summary>
    public int Rev { get; private set; } = (int)(DateTime.UtcNow - new DateTime(2026, 1, 1)).TotalSeconds;   // 다시 켜도 전에 알려 준 번호와 겹치지 않게

    void Save() { lock (_lock) { Rev++; SafeFile.Write(FilePath, _doc.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping })); } }

    /// <summary>
    /// 버튼 실행. part: main(기본) · long(길게) · left/right/press(다이얼).
    /// toggle 버튼은 켜짐/꺼짐 상태를 PC에 저장하고 켤 때 action, 끌 때 offAction 을 실행한다.
    /// </summary>
    public async Task<(string message, bool? state, int revFrom, int rev)> RunButton(string id, string part, int? value = null, double? fx = null, double? fy = null)
    {
        JsonNode action; string kind; bool on;
        // 상태 그림이 있는 켜기/끄기: 저장해 둔 상태가 아니라 실제 상태를 보고 켤지 끌지 정한다
        bool? real = null; JsonNode look;
        lock (_lock) { var b = FindLive(id); look = (string)b?["kind"] == "toggle" && (part ?? "main") == "main" ? b["stateFrom"]?.DeepClone() : null; }
        if (look != null && StateWatch.Kind(look) != "run") real = (await StateWatch.Check(look, Key(id), fresh: true)).S switch { "on" => true, "off" => false, _ => null };
        lock (_lock)
        {
            var b = FindLive(id) ?? throw new ArgumentException("버튼 없음: " + id);
            kind = (string)b["kind"] ?? "button";
            on = real ?? (bool?)b["state"] ?? false;
            action = (part ?? "main") switch
            {
                "long" => b["longAction"],
                "double" => b["doubleAction"],
                "triple" => b["tripleAction"],
                "set" => SliderAction(b, value ?? 0),
                "left" => b["left"],
                "right" => b["right"],
                "press" => b["press"] ?? b["action"],
                _ => kind == "toggle" && on ? (b["offAction"] ?? b["action"]) : b["action"]
            };
            action = action?.DeepClone();
            if ((string)action?["type"] == "piece" && b["piece"] != null) { action["piece"] = b["piece"].DeepClone(); action["fx"] = fx ?? 0.5; action["fy"] = fy ?? 0.5; }
        }
        if (action == null)
        {
            string what = (part ?? "main") switch { "long" => "길게 누르기", "double" => "두 번 누르기", "triple" => "세 번 누르기", "left" => "왼쪽", "right" => "오른쪽", "press" => "가운데 누르기", "set" => "슬라이더 대상", _ => "누르기" };
            throw new ArgumentException($"'{what}' 동작이 설정되지 않았습니다. 편집에서 먼저 설정하세요");
        }
        string msg = await Press(Key(id) + ((part ?? "main") == "main" ? "" : "/" + part), action);
        if (kind == "toggle" && (part ?? "main") == "main")
        {
            int from, to;
            lock (_lock) { from = Rev; var b = FindLive(id); if (b != null) { b["state"] = !on; Save(); } to = Rev; }
            return (msg, !on, from, to);   // 태블릿이 자기 변경 때문에 덱을 다시 읽지 않도록
        }
        return (msg, null, Rev, Rev);
    }

    /// <summary>버튼을 눌러 실행: 흐름이면 뒤에서 이어지고 다시 누르면 멈춘다 (key = 어느 버튼인지)</summary>
    public async Task<string> Press(string key, JsonNode action)
    {
        try
        {
            if (FlowRun.IsFlow(action)) return await FlowRuns.Press(key, action, (a, ct) => Run(a, 0, ct));
            if ((string)action?["type"] != "macro" || key == null) return await Run(action);
            // 같은 매크로를 빠르게 두 번 누르면 글자가 섞이지 않게 차례로
            var one = _turns.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
            await one.WaitAsync(); try { return await Run(action); } finally { one.Release(); }
        }
        finally { StateWatch.Forget(); }
    }
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim> _turns = new();

    /// <summary>슬라이더 값(0~100) → 동작</summary>
    static JsonNode SliderAction(JsonNode b, int v)
    {
        v = Math.Clamp(v, 0, 100);
        var s = b["slider"];
        return ((string)s?["target"] ?? "volume") switch
        {
            "app" => new JsonObject { ["type"] = "app_volume", ["app"] = (string)s?["app"] ?? "", ["level"] = v },
            "mic" => new JsonObject { ["type"] = "mic", ["level"] = v },
            "renow" => new JsonObject { ["type"] = "renow_mixer", ["channel"] = (string)s?["channel"] ?? "desktop", ["level"] = v * 2 },   // 슬라이더 100 = 녹음 200%
            "steps" => null,   // 단계 방식은 태블릿이 left/right 를 보낸다
            _ => new JsonObject { ["type"] = "volume", ["level"] = v }
        };
    }

    /// <summary>슬라이더가 지금 PC 값을 보여 주도록 (볼륨·앱 볼륨·마이크). 모르면 null</summary>
    public async Task<int?> Value(string id)
    {
        JsonNode s;
        lock (_lock) s = FindLive(id)?["slider"]?.DeepClone();
        return await SliderValue(s);
    }

    /// <summary>슬라이더 설정(target · app · channel)으로 지금 값 (태블릿에만 저장한 덱도 쓸 수 있게)</summary>
    public async Task<int?> SliderValue(JsonNode s)
    {
        string target = (string)s?["target"] ?? "volume";
        try
        {
            if (target == "volume") return SystemControl.GetVolume().level;
            if (target == "renow")
            {
                var (code, body) = await _replay.Call("GET", "/api/mixer");
                if (code >= 400) return null;
                string ch = (string)s?["channel"] ?? "desktop";
                var c = (JsonNode.Parse(body)?["channels"] as JsonArray)?.FirstOrDefault(x => (string)x?["id"] == ch);
                return c == null ? null : (int?)c["volume"] / 2;
            }
            var mix = JsonSerializer.SerializeToNode(Audio.Mixer());
            if (target == "mic") return (int?)(mix?["mics"] as JsonArray)?.FirstOrDefault(x => (bool?)x?["default"] == true)?["volume"];
            if (target == "app")
            {
                string app = ((string)s?["app"] ?? "").ToLowerInvariant().Replace(".exe", "");
                return (int?)(mix?["apps"] as JsonArray)?.FirstOrDefault(x => (string)x?["id"] == app)?["volume"];
            }
        }
        catch { }
        return null;
    }

    JsonNode FindLive(string id)
    {
        foreach (var page in _doc["pages"].AsArray())
            foreach (var b in page["buttons"]?.AsArray() ?? new JsonArray())
                if (b != null && (string)b["id"] == id) return b;
        return null;
    }

    /// <summary>지금 앞에 있는 창의 프로그램 (자동 페이지 전환용)</summary>
    public static object Foreground()
    {
        IntPtr h = GetForegroundWindow();
        if (h == IntPtr.Zero) return new { exe = "", title = "" };
        GetWindowThreadProcessId(h, out uint pid);
        string exe = "";
        try { using var p = Process.GetProcessById((int)pid); exe = p.ProcessName + ".exe"; } catch { }
        var sb = new System.Text.StringBuilder(256);
        GetWindowTextW(h, sb, sb.Capacity);
        return new { exe, title = sb.ToString() };
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, System.Text.StringBuilder sb, int max);

    public JsonNode FindButton(string id)
    {
        lock (_lock)
            foreach (var page in _doc["pages"].AsArray())
                foreach (var b in page["buttons"]?.AsArray() ?? new JsonArray())
                    if ((string)b?["id"] == id) return b.DeepClone();
        return null;
    }

    public async Task<string> Run(JsonNode action, int depth = 0, CancellationToken stop = default)
    {
        if (action == null) throw new ArgumentException("동작이 없습니다");
        if (depth > 4) throw new InvalidOperationException("매크로가 너무 깊게 중첩되었습니다");
        string type = (string)action["type"] ?? "";
        // 로그인 전 잠금 화면에서는 SYSTEM 으로 돌고 있다: 키 · 소리 · 전원만, 프로그램은 켜지 않는다
        if (BootAgent.IsAgent && type is ("launch" or "launch_multi" or "url" or "command" or "now" or "open_folder" or "http" or "window")) throw new UnauthorizedAccessException("로그인하기 전에는 프로그램을 켜거나 명령을 실행할 수 없습니다. 로그인한 뒤 다시 누르세요");
        if (depth == 0 && type != "command" && FlowRun.IsFlow(action)) return await FlowRuns.Press(null, action, (a, ct) => Run(a, 0, ct));
        if (type == "hotkey") Input.Parse((string)action["keys"]); else if (type == "key") Input.Known((string)action["key"]);
        if (type is not ("macro" or "page" or "delay") && DevDry.Skip("action " + action.ToJsonString())) { DevDry.Acted(action); return "dry: " + type; }
        switch (type)
        {
            case "hotkey": Input.Combo((string)action["keys"]); return "단축키 " + action["keys"];
            case "text": Input.Text((string)action["text"] ?? ""); return "글자 입력";
            case "key": { var vk = Input.Known((string)action["key"]); if ((string)action["state"] == "down") Input.KeyDown(vk); else if ((string)action["state"] == "up") Input.KeyUp(vk); else Input.KeyPress(vk); return "키"; }
            case "launch":
            {
                var psi = LaunchInfo(action); Open(psi);
                return "실행: " + ((string)action["name"] ?? Path.GetFileName(psi.FileName));
            }
            case "launch_multi":
            {
                // 여러 프로그램을 한꺼번에 실행. 하나가 실패해도 나머지는 그대로 실행한다.
                var apps = (action["apps"]?.AsArray() ?? new JsonArray()).Where(x => !string.IsNullOrWhiteSpace((string)x?["path"])).ToList();
                if (apps.Count == 0) throw new ArgumentException("실행할 프로그램이 없습니다");
                var jobs = apps.Select(app => Task.Run(() =>
                {
                    string p = Environment.ExpandEnvironmentVariables(((string)app["path"]).Trim());
                    try { Open(LaunchInfo(app)); return (name: (string)app["name"] ?? Path.GetFileName(p), err: (string)null); }
                    catch (Exception ex) { return (name: (string)app["name"] ?? Path.GetFileName(p), err: ex.Message); }
                })).ToArray();
                var res = await Task.WhenAll(jobs);
                var bad = res.Where(r => r.err != null).ToList();
                if (bad.Count == res.Length) throw new InvalidOperationException("실행 실패: " + string.Join(", ", bad.Select(r => r.name + " (" + r.err + ")")));
                string msg = $"{res.Length - bad.Count}개 실행: " + string.Join(", ", res.Where(r => r.err == null).Select(r => r.name));
                return bad.Count == 0 ? msg : msg + " · 실패: " + string.Join(", ", bad.Select(r => r.name));
            }
            case "url":
            {
                string url = WebAddress((string)action["url"]);
                if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https" && u.Scheme != "steam" && u.Scheme != "discord" && u.Scheme != "spotify"))
                    throw new ArgumentException("열 수 없는 주소: " + url);
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                return "열기: " + u.Host;
            }
            case "media": SystemControl.Media((string)action["action"]); return "미디어";
            case "volume":
            {
                var (lvl, _) = SystemControl.GetVolume();
                int? set = action["level"] != null ? (int)action["level"] : action["delta"] != null ? lvl + (int)action["delta"] : null;
                bool? mute = (string)action["mute"] switch { "toggle" => !SystemControl.GetVolume().muted, "on" => true, "off" => false, _ => null };
                SystemControl.SetVolume(set, mute);
                return "볼륨 " + SystemControl.GetVolume().level;
            }
            case "power": return SystemControl.Power((string)action["action"], _cfg);
            case "replay":
            {
                string op = (string)action["op"] ?? "save";
                string path = op switch
                {
                    "short" => "/api/save?seconds=" + ((int?)action["seconds"] ?? 15),
                    "toggle" => "/api/buffer?action=toggle",
                    "record" => "/api/record?action=toggle",            // 녹화 시작/정지 (ReNow 1.1.8+)
                    "record_pause" => "/api/record?action=pausetoggle", // 녹화 일시정지/다시 시작
                    "save" => "/api/save",
                    _ => throw new ArgumentException("알 수 없는 리플레이 동작: " + op)
                };
                var (code, body) = await _replay.Call("POST", path);
                if (code == 404 && op.StartsWith("record")) throw new InvalidOperationException("Rewynd 를 1.1.8 이상으로 업데이트하면 녹화를 쓸 수 있습니다");
                if (code >= 400) throw new InvalidOperationException("Rewynd: " + body);
                return op switch { "toggle" => "리플레이 버퍼 전환", "record" => "녹화 시작/정지", "record_pause" => "녹화 일시정지/다시 시작", _ => "리플레이 저장" };
            }
            case "page": return "페이지";   // 페이지 이동은 태블릿에서 처리
            case "delay": await Task.Delay(Math.Clamp((int?)action["ms"] ?? 100, 0, 3_600_000), stop); return "대기";
            case "macro":
            {
                int n = 0; var held = new HashSet<string>();
                try
                {
                    foreach (var step in action["steps"]?.AsArray() ?? new JsonArray())
                    {
                        if (step == null) continue;
                        string k = (string)step["type"] == "key" ? step["key"]?.ToString() : null, st = k == null ? null : (string)step["state"];
                        if (st == "down") held.Add(k);
                        await Run(step, depth + 1, stop); n++;
                        if (st == "up") held.Remove(k);
                    }
                }
                // 중간 단계에서 멈췄으면 누르고 있던 키를 떼어 준다
                catch { foreach (var k in held) try { await Run(new JsonObject { ["type"] = "key", ["key"] = k, ["state"] = "up" }, depth + 1); } catch { } throw; }
                return $"매크로 {n}단계";
            }
            case "sound": return "소리: " + Audio.Play((string)action["file"], (int?)action["volume"] ?? 100, (string)action["device"]);
            case "sound_stop": Audio.StopAll(); return "소리 멈춤";
            case "app_volume":
            {
                bool? am = (string)action["mute"] switch { "on" => true, "off" => false, _ => null };
                if ((string)action["mute"] == "toggle")
                {
                    var apps = System.Text.Json.JsonSerializer.SerializeToNode(Audio.Mixer())?["apps"] as System.Text.Json.Nodes.JsonArray;
                    var cur = apps?.FirstOrDefault(x => (string)x?["id"] == ((string)action["app"] ?? "").ToLowerInvariant().Replace(".exe", ""));
                    am = !((bool?)cur?["muted"] ?? false);
                }
                int v = Audio.SetApp((string)action["app"], (int?)action["level"], (int?)action["delta"], am);
                return $"{action["app"]} 볼륨 {v}";
            }
            case "audio_device": return "출력 장치: " + Audio.SetDefault((string)action["device"] ?? "next", (bool?)action["capture"] == true);
            case "mic" when action["level"] != null:
                Audio.SetMic(null, Math.Clamp((int)action["level"], 0, 100), null);
                return "마이크 볼륨 " + action["level"];
            case "mic":
            {
                bool? mute = (string)action["mute"] switch { "on" => true, "off" => false, _ => null };
                if ((string)action["mute"] == "toggle" || mute == null)
                {
                    var mics = System.Text.Json.JsonSerializer.SerializeToNode(Audio.Mixer())?["mics"] as System.Text.Json.Nodes.JsonArray;
                    var def = mics?.FirstOrDefault(x => (bool?)x?["default"] == true);
                    mute = !((bool?)def?["muted"] ?? false);
                }
                Audio.SetMic(null, null, mute);
                return mute == true ? "마이크 꺼짐" : "마이크 켜짐";
            }
            case "obs": return await Obs.Run(action);
            case "now": return await NowApps.Run(action);
            case "renow_mixer":
            {
                // ReNow 녹음 믹서: channel(desktop · mic · app:이름), level(0~200) 또는 delta, mute(toggle · on · off)
                string ch = (string)action["channel"] ?? "desktop";
                string q = "id=" + Uri.EscapeDataString(ch);
                if (action["level"] != null) q += "&volume=" + Math.Clamp((int)action["level"], 0, 200);
                else if (action["delta"] != null)
                {
                    var (gc, gb) = await _replay.Call("GET", "/api/mixer");
                    if (gc >= 400) throw new InvalidOperationException("Rewynd: " + gb);
                    int cur = (int?)(JsonNode.Parse(gb)?["channels"] as JsonArray)?.FirstOrDefault(x => (string)x?["id"] == ch)?["volume"] ?? 100;
                    q += "&volume=" + Math.Clamp(cur + (int)action["delta"], 0, 200);
                }
                string mu = (string)action["mute"];
                if (mu is "toggle") q += "&mute=toggle"; else if (mu is "on") q += "&mute=1"; else if (mu is "off") q += "&mute=0";
                var (code, body) = await _replay.Call("POST", "/api/mixer?" + q);
                if (code >= 400) throw new InvalidOperationException("Rewynd: " + body);
                return "Rewynd 믹서: " + (ch == "mic" ? "마이크" : ch == "desktop" ? "시스템 소리" : ch);
            }
            case "clipboard_text": Extras.ClipboardSet(new System.Text.Json.Nodes.JsonObject { ["type"] = "text", ["text"] = (string)action["text"] ?? "" }); return "클립보드에 넣음";
            case "open_folder": Extras.OpenFolder((string)action["box"] ?? "inbox"); return "폴더 열기";
            case "http": return await WebRequest(action);
            case "window": return WindowControl.Run(action);
            case "command":
            {
                if (!_cfg.AllowCommands) throw new UnauthorizedAccessException("PC에서 '명령 실행' 동작이 꺼져 있습니다 (TapDeck 창 → 설정)");
                var cp = Process.Start(new ProcessStartInfo("cmd.exe", "/s /c \"" + (string)action["cmd"] + "\"") { CreateNoWindow = true, UseShellExecute = false });
                if (action["wait"]?.ToString() is not ("true" or "True")) return "명령 실행";
                // 끝날 때까지: 멈추면 띄운 명령도 끝내고, 0 이 아닌 코드면 실패로
                using (cp)
                {
                    try { await cp.WaitForExitAsync(stop); } catch (OperationCanceledException) { try { cp.Kill(true); } catch { } throw; }
                    return cp.ExitCode == 0 ? "명령 끝" : throw new InvalidOperationException($"명령이 실패했습니다 (코드 {cp.ExitCode})");
                }
            }
            case "piece": return await DeckPiece.Click(action["piece"], (double?)action["fx"] ?? 0.5, (double?)action["fy"] ?? 0.5);
            default: throw new ArgumentException("알 수 없는 동작: " + type);
        }
    }

    /// <summary>프로그램 실행 준비. 탐색기의 '경로로 복사' 처럼 따옴표가 붙은 경로도 받고, 작업 폴더를 비우면 그 프로그램의 폴더에서 켠다 (탐색기에서 두 번 누른 것과 같게)</summary>
    public static ProcessStartInfo LaunchInfo(JsonNode a)
    {
        string path = Environment.ExpandEnvironmentVariables((string)a["path"] ?? "").Trim(), args = ((string)a["args"] ?? "").Trim(), cwd = Environment.ExpandEnvironmentVariables((string)a["cwd"] ?? "").Trim().Trim('"');
        if (path.StartsWith('"')) { int q = path.IndexOf('"', 1); if (q > 0) { args = (path[(q + 1)..].Trim() + " " + args).Trim(); path = path[1..q]; } else path = path.Trim('"'); }
        path = path.Trim();
        if (path.Length == 0) throw new ArgumentException("실행할 프로그램 경로가 비어 있습니다. 편집에서 적어 주세요");
        if (cwd.Length > 0 && !Directory.Exists(cwd)) throw new DirectoryNotFoundException("작업 폴더가 없습니다: " + cwd);
        if (cwd.Length == 0) try { if (Path.IsPathFullyQualified(path) && File.Exists(path)) cwd = Path.GetDirectoryName(path); } catch { }
        if (cwd.Length == 0) cwd = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);   // TapDeck 폴더를 붙잡고 있지 않게
        return new ProcessStartInfo(path, args) { UseShellExecute = true, WorkingDirectory = cwd };
    }

    /// <summary>켜기. 못 켜면 .NET 의 긴 영어 문장 대신 무엇을 왜 못 켰는지만</summary>
    static void Open(ProcessStartInfo psi)
    {
        try { Process.Start(psi)?.Dispose(); }
        catch (System.ComponentModel.Win32Exception w) { string n = Path.GetFileName(psi.FileName); throw new InvalidOperationException($"'{(n.Length > 0 ? n : psi.FileName)}' 을(를) 켜지 못했습니다: {new System.ComponentModel.Win32Exception(w.NativeErrorCode).Message}"); }
    }

    /// <summary>"youtube.com" 처럼 앞을 빼고 적은 주소</summary>
    public static string WebAddress(string s)
    {
        s = (s ?? "").Trim().Trim('"');
        return System.Text.RegularExpressions.Regex.IsMatch(s, @"^(localhost|[\w\-]+(\.[\w\-]+)+)(:\d{1,5})?([/?#]|$)") ? "https://" + s : s;
    }

    static readonly HttpClient Http = new(new SocketsHttpHandler { RequestHeaderEncodingSelector = (_, _) => System.Text.Encoding.UTF8 }) { Timeout = TimeSpan.FromSeconds(10) };   // 헤더 값에 한글이 있어도 보냄

    /// <summary>
    /// 웹 요청 (웹훅): Home Assistant · IFTTT · Discord 웹훅 · 스마트 전구 같은 HTTP API 부르기.
    /// method(GET · POST · PUT · PATCH · DELETE · HEAD) · url · body(선택) · contentType(비우면 { [ 로 시작하면 JSON) · headers('이름: 값' 한 줄에 하나)
    /// </summary>
    static async Task<string> WebRequest(JsonNode a)
    {
        string url = ((string)a["url"] ?? "").Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https")) throw new ArgumentException("http:// 또는 https:// 로 시작하는 주소가 필요합니다: " + url);
        string method = ((string)a["method"] ?? "GET").Trim().ToUpperInvariant();
        if (method.Length == 0) method = "GET";
        if (method is not ("GET" or "POST" or "PUT" or "PATCH" or "DELETE" or "HEAD")) throw new ArgumentException("지원하지 않는 방식: " + method);
        using var req = new HttpRequestMessage(new HttpMethod(method), u);
        string body = (string)a["body"] ?? "";
        if (body.Length > 0 && method is not ("GET" or "HEAD"))
        {
            string ct = ((string)a["contentType"] ?? "").Trim();
            if (ct.Length == 0) ct = body.TrimStart().StartsWith('{') || body.TrimStart().StartsWith('[') ? "application/json" : "text/plain";
            req.Content = new StringContent(body, System.Text.Encoding.UTF8);
            req.Content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse(ct.Contains("charset", StringComparison.OrdinalIgnoreCase) ? ct : ct + "; charset=utf-8");
        }
        foreach (var raw in ((string)a["headers"] ?? "").Split('\n'))
        {
            int i = raw.IndexOf(':');
            if (i <= 0) continue;
            string k = raw[..i].Trim(), v = raw[(i + 1)..].Trim();
            if (k.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)) continue;   // 위 contentType 칸으로
            if (!req.Headers.TryAddWithoutValidation(k, v)) req.Content?.Headers.TryAddWithoutValidation(k, v);
        }
        if (!req.Headers.UserAgent.Any()) req.Headers.TryAddWithoutValidation("User-Agent", "TapDeck/" + Program.Version);
        using var res = await Http.SendAsync(req);
        string text = "";
        try { text = await res.Content.ReadAsStringAsync(); } catch { }
        text = string.Join(' ', text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length > 80) text = text[..80] + "…";
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"HTTP {(int)res.StatusCode} {res.ReasonPhrase}" + (text.Length > 0 ? ": " + text : ""));
        return $"HTTP {(int)res.StatusCode}" + (text.Length > 0 ? " · " + text : "");
    }

    const string DefaultDeck = """
    {
      "columns": 5,
      "pages": [
        { "id": "main", "name": "기본", "buttons": [
          { "id": "b1", "label": "리플레이 저장", "icon": "replay", "color": "#E5484D", "action": { "type": "replay", "op": "save" } },
          { "id": "b2", "label": "최근 15초", "icon": "timer", "color": "#E5484D", "action": { "type": "replay", "op": "short", "seconds": 15 } },
          { "id": "b3", "label": "스크린샷", "icon": "screenshot", "color": "#3E63DD", "action": { "type": "hotkey", "keys": "win+shift+s" } },
          { "id": "b4", "label": "작업 관리자", "icon": "monitor", "color": "#6E56CF", "action": { "type": "hotkey", "keys": "ctrl+shift+esc" } },
          { "id": "b5", "label": "바탕 화면", "icon": "desktop", "color": "#6E56CF", "action": { "type": "hotkey", "keys": "win+d" } },
          { "id": "b6", "label": "이전 곡", "icon": "prev", "color": "#12A594", "action": { "type": "media", "action": "prev" } },
          { "id": "b7", "label": "재생/일시정지", "icon": "play", "color": "#12A594", "action": { "type": "media", "action": "playpause" } },
          { "id": "b8", "label": "다음 곡", "icon": "next", "color": "#12A594", "action": { "type": "media", "action": "next" } },
          { "id": "b9", "label": "음소거", "icon": "mute", "color": "#12A594", "action": { "type": "volume", "mute": "toggle" } },
          { "id": "b10", "label": "디스코드 마이크", "icon": "mic", "color": "#5865F2", "action": { "type": "hotkey", "keys": "ctrl+shift+m" } },
          { "id": "b11", "label": "계산기", "icon": "calc", "color": "#8E8C99", "action": { "type": "launch", "path": "calc.exe" } },
          { "id": "b12", "label": "유튜브", "icon": "web", "color": "#8E8C99", "action": { "type": "url", "url": "https://www.youtube.com" } },
          { "id": "b13", "label": "복사", "icon": "copy", "color": "#8E8C99", "action": { "type": "hotkey", "keys": "ctrl+c" } },
          { "id": "b14", "label": "붙여넣기", "icon": "paste", "color": "#8E8C99", "action": { "type": "hotkey", "keys": "ctrl+v" } },
          { "id": "b15", "label": "PC 잠금", "icon": "lock", "color": "#F76B15", "action": { "type": "power", "action": "lock" } }
        ]},
        { "id": "work", "name": "작업", "buttons": [
          { "id": "w1", "label": "창 전환", "icon": "windows", "color": "#3E63DD", "action": { "type": "hotkey", "keys": "alt+tab" } },
          { "id": "w2", "label": "새 데스크톱", "icon": "desktop", "color": "#3E63DD", "action": { "type": "hotkey", "keys": "win+ctrl+d" } },
          { "id": "w3", "label": "왼쪽 데스크톱", "icon": "prev", "color": "#3E63DD", "action": { "type": "hotkey", "keys": "win+ctrl+left" } },
          { "id": "w4", "label": "오른쪽 데스크톱", "icon": "next", "color": "#3E63DD", "action": { "type": "hotkey", "keys": "win+ctrl+right" } },
          { "id": "w5", "label": "실행 취소", "icon": "undo", "color": "#8E8C99", "action": { "type": "hotkey", "keys": "ctrl+z" } },
          { "id": "w6", "label": "저장", "icon": "save", "color": "#8E8C99", "action": { "type": "hotkey", "keys": "ctrl+s" } },
          { "id": "w7", "label": "인사 매크로", "icon": "macro", "color": "#AB4ABA", "action": { "type": "macro", "steps": [
              { "type": "text", "text": "안녕하세요! " }, { "type": "delay", "ms": 150 }, { "type": "key", "key": "enter" } ] } },
          { "id": "w8", "label": "탐색기", "icon": "folder", "color": "#F5D90A", "action": { "type": "hotkey", "keys": "win+e" } },
          { "id": "w9", "label": "볼륨 -10", "icon": "voldown", "color": "#12A594", "action": { "type": "volume", "delta": -10 } },
          { "id": "w10", "label": "볼륨 +10", "icon": "volup", "color": "#12A594", "action": { "type": "volume", "delta": 10 } }
        ]}
      ]
    }
    """;
}

/// <summary>
/// 여러 덱(프리셋). 기본("") = deck.json = PC 공용. 그 외는 decks\이름.json.
/// 태블릿은 ?profile=이름&device=기기이름 으로 부르고, 어떤 기기가 어떤 프리셋을 쓰는지 PC 창에 보여 준다.
/// </summary>
public static class DeckStore
{
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Deck> _decks = new(StringComparer.OrdinalIgnoreCase);
    public sealed record Seen(string Device, string Profile, string Ip, DateTime At);
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Seen> _devices = new(StringComparer.OrdinalIgnoreCase);
    public static event Action Changed;
    static string Dir => Path.Combine(HostConfig.Dir, "decks");
    public static string HistoryDir(string profile) => string.IsNullOrEmpty(profile) ? Path.Combine(HostConfig.Dir, "history", "deck") : Path.Combine(HostConfig.Dir, "history", "decks", Safe(profile));
    public static string PathOf(string profile) => string.IsNullOrEmpty(profile) ? Path.Combine(HostConfig.Dir, "deck.json") : Path.Combine(Dir, Safe(profile) + ".json");
    /// <summary>파일 이름으로 쓸 수 있게 (한글·공백 허용, 40자)</summary>
    public static string Safe(string name)
    {
        var bad = Path.GetInvalidFileNameChars();
        string s = new string((name ?? "").Where(c => !bad.Contains(c)).ToArray()).Trim();
        if (s.Length > 40) s = s[..(char.IsHighSurrogate(s[39]) ? 39 : 40)];
        s = s.TrimEnd('.', ' ');
        // Windows 가 장치 이름으로 쓰는 말(CON · NUL · COM1 …)로는 파일을 만들 수 없음
        return System.Text.RegularExpressions.Regex.IsMatch(s, @"^(con|prn|aux|nul|com\d|lpt\d)(\..*)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ? "_" + s : s;
    }
    public static string Label(string profile) => string.IsNullOrEmpty(profile) ? "PC 공용 (기본)" : profile;
    public static bool Exists(string profile) => string.IsNullOrEmpty(profile) || File.Exists(PathOf(profile));
    public static List<string> Names()
    {
        var list = new List<string> { "" };
        try { if (Directory.Exists(Dir)) list.AddRange(Directory.GetFiles(Dir, "*.json").Select(Path.GetFileNameWithoutExtension).OrderBy(x => x)); } catch { }
        return list;
    }
    /// <summary>프리셋 열기. create 면 없을 때 기본 덱을 복사해 만든다</summary>
    public static Deck Get(string profile, bool create = false)
    {
        profile = Safe(profile);
        if (profile.Length == 0) return Program.Deck;
        if (!Exists(profile))
        {
            if (!create) throw new KeyNotFoundException("덱 프리셋이 없습니다: " + profile);
            return Create(profile, "");
        }
        return _decks.GetOrAdd(profile, p => new Deck(Program.Cfg, Program.Replay, p));
    }
    public static Deck Create(string name, string from)
    {
        name = Safe(name);
        if (name.Length == 0) throw new ArgumentException("이름을 적으세요");
        if (Exists(name)) throw new ArgumentException("이미 있는 이름입니다: " + name);
        var src = Get(from ?? "");
        var d = _decks.GetOrAdd(name, p => new Deck(Program.Cfg, Program.Replay, p, src.Json));
        Log.Write($"덱 프리셋 만듦: {name} ({Label(from)} 복사)"); Changed?.Invoke();
        return d;
    }
    public static void Delete(string name)
    {
        name = Safe(name);
        if (name.Length == 0) throw new ArgumentException("기본 덱은 지울 수 없습니다");
        _decks.TryRemove(name, out _);
        File.Delete(PathOf(name)); try { File.Delete(PathOf(name) + ".bak"); } catch { }   // 지우지 못했으면 지웠다고 하지 않는다
        if (Program.Cfg.SubMonitor?.DeckProfile?.Equals(name, StringComparison.OrdinalIgnoreCase) == true) { Program.Cfg.SubMonitor.DeckProfile = ""; Program.Cfg.Save(); }
        new DeckHistory(HistoryDir(name)).Remove();
        Log.Write("덱 프리셋 지움: " + name); Changed?.Invoke();
    }
    public static void Rename(string name, string to)
    {
        name = Safe(name); to = Safe(to);
        if (name.Length == 0 || to.Length == 0) throw new ArgumentException("기본 덱은 이름을 바꿀 수 없습니다");
        bool same = name.Equals(to, StringComparison.OrdinalIgnoreCase);   // 대소문자만 바꿈
        if (!same && Exists(to)) throw new ArgumentException("이미 있는 이름입니다: " + to);
        _decks.TryRemove(name, out _);
        File.Move(PathOf(name), PathOf(to)); try { if (File.Exists(PathOf(name) + ".bak")) File.Move(PathOf(name) + ".bak", PathOf(to) + ".bak", true); } catch { }
        if (!same) DeckHistory.Move(HistoryDir(name), HistoryDir(to));
        if (Program.Cfg.SubMonitor?.DeckProfile?.Equals(name, StringComparison.OrdinalIgnoreCase) == true) { Program.Cfg.SubMonitor.DeckProfile = to; Program.Cfg.Save(); }
        Changed?.Invoke();
    }
    /// <summary>태블릿이 덱을 읽을 때 기록 (PC 창의 '연결된 덱 기기')</summary>
    public static void Touch(string device, string profile, string ip)
    {
        if (string.IsNullOrWhiteSpace(device)) return;
        device = device.Trim(); if (device.Length > 60) device = device[..60];
        bool changed = !_devices.TryGetValue(device, out var old) || old.Profile != (profile ?? "");
        _devices[device] = new Seen(device, profile ?? "", ip, DateTime.UtcNow);
        if (changed) Changed?.Invoke();
    }
    /// <summary>최근 10분 안에 덱을 쓴 기기</summary>
    public static List<Seen> Devices() => _devices.Values.Where(d => (DateTime.UtcNow - d.At).TotalMinutes < 10).OrderBy(d => d.Device).ToList();
    public static object Status()
    {
        var devs = Devices();
        return new
        {
            profiles = Names().Select(n =>
            {
                int pages = 0, buttons = 0;
                try { var doc = JsonNode.Parse(Get(n).Json); pages = doc["pages"]?.AsArray().Count ?? 0; buttons = doc["pages"]?.AsArray().Sum(p => p?["buttons"]?.AsArray().Count ?? 0) ?? 0; } catch { }
                return new { name = n, label = Label(n), pages, buttons, devices = devs.Where(d => d.Profile.Equals(n, StringComparison.OrdinalIgnoreCase)).Select(d => d.Device).ToList() };
            }).ToList(),
            devices = devs.Select(d => new { name = d.Device, profile = d.Profile, label = Label(d.Profile), ip = d.Ip, seconds = (int)(DateTime.UtcNow - d.At).TotalSeconds }).ToList()
        };
    }
}

/// <summary>ReNow 로컬 API(localhost:48200) 중계. 키는 ReNow 가 쓴 api.json 에서 읽는다 (옛 이름 ReplayLite 폴더도 찾음)</summary>
public sealed class ReplayProxy
{
    readonly HostConfig _cfg;
    readonly HttpClient _http = new(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromMinutes(10) };
    public ReplayProxy(HostConfig cfg) { _cfg = cfg; }

    public (int port, string key, string file) Endpoint()
    {
        var candidates = new List<string>();
        if (!string.IsNullOrEmpty(_cfg.ReplayLiteApiFile)) candidates.Add(_cfg.ReplayLiteApiFile);
        else if (Program.DevLocal) return (0, null, null);   // 시험하는 동안 쓰고 있는 Rewynd 를 건드리지 않게
        string ad = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        // 실행 중인 것만 쓴다 (pid 확인). 새 이름 ReNow 먼저, --profile 로 실행한 것 · 옛 이름 ReplayLite 도 (가장 최근 것부터)
        foreach (var brand in new[] { "Rewynd", "ReNow", "ReplayLite" })
        {
            candidates.Add(Path.Combine(ad, brand, "api.json"));
            try { candidates.AddRange(Directory.GetDirectories(ad, brand + "-*").Select(d => Path.Combine(d, "api.json")).Where(File.Exists).OrderByDescending(File.GetLastWriteTime)); } catch { }
        }
        foreach (var f in candidates)
        {
            try
            {
                if (!File.Exists(f)) continue;
                var n = JsonNode.Parse(File.ReadAllText(f).TrimStart('﻿'));
                int pid = (int?)n["pid"] ?? 0;
                if (pid > 0) { try { Process.GetProcessById(pid).Dispose(); } catch { continue; } }   // 오래된 파일
                return ((int?)n["port"] ?? 48200, (string)n["key"], f);
            }
            catch { }
        }
        return (0, null, null);
    }

    public bool Available => Endpoint().port > 0;

    public async Task<(int code, string body)> Call(string method, string pathAndQuery, string body = null)
    {
        var (port, key, _) = Endpoint();
        if (port == 0) return (503, "{\"error\":\"Rewynd 감지 안됨 (PC 에서 Rewynd 가 실행 중이 아닙니다)\"}");
        using var req = new HttpRequestMessage(new HttpMethod(method), $"http://127.0.0.1:{port}{pathAndQuery}");
        req.Headers.Add("X-Api-Key", key);
        req.Content = new StringContent(body ?? "", System.Text.Encoding.UTF8, "application/json");
        try
        {
            using var res = await _http.SendAsync(req);
            return ((int)res.StatusCode, await res.Content.ReadAsStringAsync());
        }
        catch (Exception ex) { return (502, JsonSerializer.Serialize(new { error = "Rewynd 연결 실패: " + ex.Message })); }
    }

    /// <summary>요청을 그대로 넘기고 응답(영상 파일 Range 포함)을 스트리밍</summary>
    public async Task Forward(Microsoft.AspNetCore.Http.HttpContext ctx, string rest)
    {
        var (port, key, _) = Endpoint();
        if (port == 0) { ctx.Response.StatusCode = 503; await ctx.Response.WriteAsJsonAsync(new { error = "Rewynd 감지 안됨 (PC 에서 Rewynd 가 실행 중이 아닙니다)" }); return; }
        var url = $"http://127.0.0.1:{port}/api/{rest}{ctx.Request.QueryString}";
        using var req = new HttpRequestMessage(new HttpMethod(ctx.Request.Method), url);
        req.Headers.Add("X-Api-Key", key);
        if (ctx.Request.Headers.TryGetValue("Range", out var range)) req.Headers.TryAddWithoutValidation("Range", (string)range);
        if (ctx.Request.Method is "POST" or "PUT" or "PATCH")
        {
            var ms = new MemoryStream();
            await ctx.Request.Body.CopyToAsync(ms);
            req.Content = new ByteArrayContent(ms.ToArray());
            req.Content.Headers.TryAddWithoutValidation("Content-Type", ctx.Request.ContentType ?? "application/json");
        }
        try
        {
            using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ctx.RequestAborted);
            ctx.Response.StatusCode = (int)res.StatusCode;
            foreach (var h in new[] { "Content-Type", "Content-Length", "Content-Range", "Accept-Ranges", "Content-Disposition" })
            {
                if (res.Content.Headers.TryGetValues(h, out var v) || res.Headers.TryGetValues(h, out v)) ctx.Response.Headers[h] = string.Join(",", v);
            }
            if (ctx.Request.Method != "HEAD") await res.Content.CopyToAsync(ctx.Response.Body, ctx.RequestAborted);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!ctx.Response.HasStarted) { ctx.Response.StatusCode = 502; await ctx.Response.WriteAsJsonAsync(new { error = "Rewynd 연결 실패: " + ex.Message }); }
        }
    }
}
