namespace PcLink;

/// <summary>
/// 개발용 '실행하지 않기' (테스트 프로필 + --dev --dev-dry 일 때만).
/// 시계 · 태블릿 앱을 시험할 때 PC 를 잠그거나 볼륨을 바꾸거나 소리를 내지 않고, 무엇을 하려 했는지만 기록한다.
/// GET /api/dev/calls 로 기록을 본다.
/// </summary>
public static class DevDry
{
    public static bool On;
    static readonly List<string> _calls = new();
    public static int Volume = 40;
    public static bool Muted;

    /// <summary>켜져 있으면 기록하고 true (호출한 쪽은 실제 동작을 건너뛴다)</summary>
    public static bool Skip(string what)
    {
        if (!On) return false;
        lock (_calls) { _calls.Add(DateTime.Now.ToString("HH:mm:ss.fff") + " " + what); if (_calls.Count > 200) _calls.RemoveAt(0); }
        Log.Write("dev-dry: " + what);
        return true;
    }

    static readonly Dictionary<string, bool> _states = new();
    /// <summary>시험용 상태 (mic · app_mute:discord …). 정하지 않은 것은 null = 실제로 확인. PC 소리 꺼짐 · 마이크는 늘 가짜</summary>
    public static bool? State(string kind, string app)
    {
        lock (_states) return _states.TryGetValue(kind + (string.IsNullOrEmpty(app) ? "" : ":" + app), out bool v) ? v : kind == "mic" ? true : kind is "app_mute" or "rec" or "obs_rec" or "obs_stream" ? false : null;
    }
    public static void SetState(string key, bool on) { lock (_states) _states[key] = on; }
    /// <summary>버튼 동작이 상태를 바꾼 것처럼</summary>
    public static void Acted(System.Text.Json.Nodes.JsonNode a)
    {
        string type = (string)a["type"], key = type switch { "mic" => "mic", "app_volume" when a["mute"] != null => "app_mute:" + StateWatch.AppKey((string)a["app"]), "replay" when (string)a["op"] == "record" => "rec", "obs" when (string)a["action"] is "record" => "obs_rec", "obs" when (string)a["action"] is "stream" => "obs_stream", _ => null };
        if (type == "volume" && a["mute"] != null) Muted = !Muted;
        if (key == null) return;
        var p = key.Split(':'); bool cur = State(p[0], p.Length > 1 ? p[1] : "") ?? false;
        string mute = (string)a["mute"];
        SetState(key, mute is "on" or "off" && type is "mic" or "app_volume" ? (mute == "on") != (type == "mic") : !cur);
    }

    public static void SetVolume(int? level, bool? mute)
    {
        if (level.HasValue) Volume = Math.Clamp(level.Value, 0, 100);
        if (mute.HasValue) Muted = mute.Value;
        Skip($"volume level={level?.ToString() ?? "-"} mute={mute?.ToString() ?? "-"}");
    }

    /// <summary>스크린샷 · 시험용 '지금 재생' (사용자가 듣는 곡을 보이지 않음). 재생/일시정지 · 다음 곡에 반응</summary>
    public static bool Playing = true;
    static int _track;
    static readonly string[] Tracks = { "Midnight Drive", "Coffee Break", "Pixel Rain" };
    public static object NowPlaying() => new { active = true, title = Tracks[_track % Tracks.Length], artist = "TapDeck Radio", album = "Test", app = "Spotify", playing = Playing, positionSec = 42, durationSec = 180, art = false, artRev = 0 };
    public static void Media(string action)
    {
        if (action is "playpause" or "play" or "pause") Playing = !Playing;
        else if (action == "next") _track++;
        else if (action is "prev" or "previous") _track = Math.Max(0, _track - 1);
    }

    public static List<string> Calls() { lock (_calls) return _calls.ToList(); }

    /// <summary>스크린샷 · 시험용 소리 목록 (사용자의 실제 사운드 폴더를 보이지 않음)</summary>
    public static List<object> FakeSounds() => new[] { "airhorn.mp3", "applause.wav", "drum-roll.mp3", "laugh.ogg", "wow.mp3" }
        .Select(n => (object)new { name = n, size = 48_000 }).ToList();
}
