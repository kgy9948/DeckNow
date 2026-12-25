using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace PcLink;

/// <summary>
/// OBS Studio 연동 (obs-websocket 5.x, OBS 28 이상 기본 포함).
/// OBS → 도구 → WebSocket 서버 설정 에서 서버를 켜고, 비밀번호를 DeckNow 에 넣으면 된다.
/// </summary>
public static class Obs
{
    static ClientWebSocket _ws;
    static readonly SemaphoreSlim _connLock = new(1, 1);
    static readonly Dictionary<string, TaskCompletionSource<JsonNode>> _pending = new();
    static int _seq;
    public static bool Connected => _ws?.State == WebSocketState.Open;
    public static string LastError { get; private set; }
    static object _status; static DateTime _statusAt;
    public static object Status { get { if ((DateTime.UtcNow - _statusAt).TotalSeconds > 1.5) { _statusAt = DateTime.UtcNow; _ = RefreshStatus(); } return _status; } }

    static async Task Ensure()
    {
        if (Connected) return;
        await _connLock.WaitAsync();
        try
        {
            if (Connected) return;
            _ws?.Dispose();
            var ws = new ClientWebSocket();
            using var cts = new CancellationTokenSource(3000);
            try { await ws.ConnectAsync(new Uri(Program.Cfg.ObsUrl), cts.Token); }
            catch (Exception ex) { LastError = "OBS 에 연결하지 못했습니다. OBS 를 켜고 도구 → WebSocket 서버 설정에서 서버를 켜세요. (" + ex.Message + ")"; throw new InvalidOperationException(LastError); }
            var hello = await ReadMessage(ws, cts.Token);
            var d = hello?["d"];
            var ident = new JsonObject { ["rpcVersion"] = 1, ["eventSubscriptions"] = 0 };
            var auth = d?["authentication"];
            if (auth != null)
            {
                string pw = Program.Cfg.ObsPassword ?? "";
                if (pw.Length == 0) { LastError = "OBS 에 비밀번호가 걸려 있습니다. TapDeck 호스트 설정에 OBS 비밀번호를 넣으세요."; ws.Dispose(); throw new InvalidOperationException(LastError); }
                string secret = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(pw + (string)auth["salt"])));
                ident["authentication"] = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret + (string)auth["challenge"])));
            }
            await Send(ws, new JsonObject { ["op"] = 1, ["d"] = ident });
            var identified = await ReadMessage(ws, cts.Token);
            if ((int?)identified?["op"] != 2) { LastError = "OBS 인증 실패 (비밀번호 확인)"; ws.Dispose(); throw new InvalidOperationException(LastError); }
            _ws = ws; LastError = null;
            Log.Write("OBS 연결됨");
            _ = Task.Run(() => Loop(ws));
        }
        finally { _connLock.Release(); }
    }

    static async Task Send(ClientWebSocket ws, JsonNode n) =>
        await ws.SendAsync(Encoding.UTF8.GetBytes(n.ToJsonString()), WebSocketMessageType.Text, true, CancellationToken.None);

    static async Task<JsonNode> ReadMessage(ClientWebSocket ws, CancellationToken ct)
    {
        var buf = new byte[64 * 1024]; var ms = new MemoryStream();
        WebSocketReceiveResult r;
        do { r = await ws.ReceiveAsync(buf, ct); if (r.MessageType == WebSocketMessageType.Close) return null; ms.Write(buf, 0, r.Count); } while (!r.EndOfMessage);
        return JsonNode.Parse(ms.ToArray());
    }

    static async Task Loop(ClientWebSocket ws)
    {
        try
        {
            while (ws.State == WebSocketState.Open)
            {
                var m = await ReadMessage(ws, CancellationToken.None);
                if (m == null) break;
                if ((int?)m["op"] != 7) continue;
                string id = (string)m["d"]?["requestId"];
                TaskCompletionSource<JsonNode> tcs;
                lock (_pending) { _pending.Remove(id, out tcs); }
                tcs?.TrySetResult(m["d"]);
            }
        }
        catch { }
        lock (_pending) { foreach (var t in _pending.Values) t.TrySetException(new InvalidOperationException("OBS 연결이 끊겼습니다")); _pending.Clear(); }
        Log.Write("OBS 연결 끊김");
    }

    public static async Task<JsonNode> Request(string type, JsonObject data = null)
    {
        await Ensure();
        string id = "d" + Interlocked.Increment(ref _seq);
        var tcs = new TaskCompletionSource<JsonNode>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_pending) _pending[id] = tcs;
        await Send(_ws, new JsonObject { ["op"] = 6, ["d"] = new JsonObject { ["requestType"] = type, ["requestId"] = id, ["requestData"] = data ?? new JsonObject() } });
        var done = await Task.WhenAny(tcs.Task, Task.Delay(4000));
        if (done != tcs.Task) { lock (_pending) _pending.Remove(id); throw new TimeoutException("OBS 응답 없음: " + type); }
        var d = tcs.Task.Result;
        if ((bool?)d?["requestStatus"]?["result"] != true) throw new InvalidOperationException($"OBS: {type} 실패 - {(string)d?["requestStatus"]?["comment"]}");
        return d["responseData"] ?? new JsonObject();
    }

    static async Task RefreshStatus()
    {
        try
        {
            if (!Connected) return;
            var scenes = await Request("GetSceneList");
            var rec = await Request("GetRecordStatus");
            var str = await Request("GetStreamStatus");
            bool? replay = null; try { replay = (bool?)(await Request("GetReplayBufferStatus"))["outputActive"]; } catch { }
            _status = new
            {
                scene = (string)scenes["currentProgramSceneName"],
                scenes = (scenes["scenes"] as JsonArray)?.Select(s => (string)s["sceneName"]).Reverse().ToList(),
                recording = (bool?)rec["outputActive"] ?? false, recordTime = (string)rec["outputTimecode"],
                streaming = (bool?)str["outputActive"] ?? false, streamTime = (string)str["outputTimecode"],
                replayBuffer = replay
            };
        }
        catch { }
    }

    /// <summary>버튼 상태용: 녹화 · 방송 중인지만. OBS 가 켜져 있지 않으면 연결해 보지 않는다</summary>
    public static async Task<object> Live()
    {
        var ps = System.Diagnostics.Process.GetProcessesByName("obs64"); foreach (var p in ps) p.Dispose();
        if (!Connected && ps.Length == 0) return new { connected = false };
        await Ensure(); await RefreshStatus();
        return new { connected = true, status = _status };
    }

    /// <summary>앱 OBS 화면용: 연결 + 장면/입력 목록</summary>
    public static async Task<object> Info()
    {
        try
        {
            await Ensure();
            await RefreshStatus();
            var inputs = await Request("GetInputList");
            var list = new List<object>();
            foreach (var i in (inputs["inputs"] as JsonArray) ?? new JsonArray())
            {
                string name = (string)i["inputName"];
                bool? muted = null; try { muted = (bool?)(await Request("GetInputMute", new JsonObject { ["inputName"] = name }))["inputMuted"]; } catch { }
                if (muted != null) list.Add(new { name, muted });
            }
            return new { connected = true, status = _status, inputs = list };
        }
        catch (Exception ex) { return new { connected = false, error = ex.Message }; }
    }

    /// <summary>덱 동작 {type:"obs", action:"scene|record|stream|mute|source|replay_save|replay|virtualcam", scene, input, source, state:"toggle|on|off"}</summary>
    public static async Task<string> Run(JsonNode a)
    {
        string action = (string)a["action"] ?? "record";
        string state = (string)a["state"] ?? "toggle";
        string Out(string start, string stop, string toggle) => state == "on" ? start : state == "off" ? stop : toggle;
        switch (action)
        {
            case "scene":
                await Request("SetCurrentProgramScene", new JsonObject { ["sceneName"] = (string)a["scene"] });
                return "OBS 장면: " + a["scene"];
            case "record": await Request(Out("StartRecord", "StopRecord", "ToggleRecord")); return "OBS 녹화";
            case "pause": await Request("ToggleRecordPause"); return "OBS 녹화 일시정지";
            case "stream": await Request(Out("StartStream", "StopStream", "ToggleStream")); return "OBS 방송";
            case "replay": await Request(Out("StartReplayBuffer", "StopReplayBuffer", "ToggleReplayBuffer")); return "OBS 리플레이 버퍼";
            case "replay_save": await Request("SaveReplayBuffer"); return "OBS 리플레이 저장";
            case "virtualcam": await Request(Out("StartVirtualCam", "StopVirtualCam", "ToggleVirtualCam")); return "OBS 가상 카메라";
            case "mute":
            {
                string input = (string)a["input"];
                if (state == "toggle") await Request("ToggleInputMute", new JsonObject { ["inputName"] = input });
                else await Request("SetInputMute", new JsonObject { ["inputName"] = input, ["inputMuted"] = state == "on" });
                return "OBS 음소거: " + input;
            }
            case "source":
            {
                string scene = (string)a["scene"];
                if (string.IsNullOrEmpty(scene)) scene = (string)(await Request("GetCurrentProgramScene"))["currentProgramSceneName"];
                var id = (int)(await Request("GetSceneItemId", new JsonObject { ["sceneName"] = scene, ["sourceName"] = (string)a["source"] }))["sceneItemId"];
                bool cur = (bool)(await Request("GetSceneItemEnabled", new JsonObject { ["sceneName"] = scene, ["sceneItemId"] = id }))["sceneItemEnabled"];
                bool next = state == "on" || (state == "toggle" && !cur);
                await Request("SetSceneItemEnabled", new JsonObject { ["sceneName"] = scene, ["sceneItemId"] = id, ["sceneItemEnabled"] = next });
                return $"OBS 소스 {(next ? "보이기" : "숨기기")}: {a["source"]}";
            }
            default: throw new ArgumentException("알 수 없는 OBS 동작: " + action);
        }
    }
}
