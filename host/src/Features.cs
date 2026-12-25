namespace PcLink;

/// <summary>
/// PC 에서 태블릿이 쓸 수 있는 기능을 켜고 끈다. 꺼 둔 기능의 API·WebSocket 은 403 으로 막힌다.
/// (전원·명령 실행은 예전 설정 AllowPowerOff / AllowCommands 를 그대로 쓴다)
/// </summary>
public static class Features
{
    public sealed record Feature(string Key, string Label, string Desc, string[] Paths, bool Default = true);

    public static readonly Feature[] All =
    {
        new("screen",   "화면 보기",          "미니 모니터·작은 창·여러 모니터 보기", new[] { "/ws/screen", "/api/screen", "/api/windows" }),
        new("input",    "화면 조작",          "폰/태블릿에서 PC 마우스·키보드 조작 (터치로 PC 조작, 키 막대, 글자 보내기)", new[] { "/ws/input", "/api/input" }),
        new("audio",    "PC 소리 듣기",       "PC 에서 나는 소리를 폰/태블릿으로 보냄", new[] { "/ws/audio" }),
        new("mixer",    "볼륨·믹서",          "전체·앱별 볼륨, 출력 장치 바꾸기", new[] { "/api/mixer", "/api/volume:POST" }),
        new("media",    "미디어 조작",        "재생·일시정지·다음 곡, 지금 재생 중 정보", new[] { "/api/media" }),
        new("deck",     "덱 버튼 실행",       "덱 버튼·단축키·앱 실행 동작", new[] { "/api/deck/run", "/api/deck/states", "/api/action" }),
        new("now",      "Now 앱 조작",        "이 PC 의 Now 앱 열기 · 정해 둔 동작 실행", new[] { "/api/now/run" }),
        new("files",    "파일 주고받기",      "폰/태블릿 ↔ PC 파일 보내기·받기", new[] { "/api/files" }),
        new("clipboard","클립보드",           "복사한 글·사진 주고받기", new[] { "/api/clipboard" }),
        new("display",  "해상도·가상 모니터", "PC 모니터 해상도 바꾸기, 가상 모니터 추가·끄기", new[] { "/api/vdisplay", "/api/display" }),
        new("stream",   "스트리밍 설정 변경", "폰/태블릿에서 PC 인코더·화질 설정 바꾸기", new[] { "/api/stream/options:POST" }),
        new("sounds",   "사운드보드",         "PC 에서 효과음 재생", new[] { "/api/sounds" }),
        new("voice",    "TapDeck 마이크",     "가상 케이블 · 마이크 고르기 · 음성 변조 · 폰/태블릿을 PC 스피커로", new[] { "/api/voice" }),
        new("obs",      "OBS 조작",           "녹화·방송·장면 전환", new[] { "/api/obs" }),
        new("macro",    "매크로 녹화",        "PC 키보드·마우스 입력 녹화", new[] { "/api/macro" }),
        new("notify",   "알림 보기",          "PC 알림을 폰/태블릿에 표시", new[] { "/api/notifications" }),
        new("theme",    "PC 테마 바꾸기",     "폰/태블릿에서 PC 창 테마 적용", new[] { "/api/theme:POST" }),
    };

    public static bool On(string key)
    {
        var f = All.FirstOrDefault(x => x.Key == key);
        if (f == null) return true;
        return Program.Cfg.Features != null && Program.Cfg.Features.TryGetValue(key, out bool v) ? v : f.Default;
    }

    public static void Set(string key, bool on)
    {
        if (All.All(x => x.Key != key)) throw new ArgumentException("알 수 없는 기능: " + key);
        Program.Cfg.Features ??= new();
        Program.Cfg.Features[key] = on;
        Program.Cfg.Save();
        Log.Write($"기능 {(on ? "켬" : "끔")}: {All.First(x => x.Key == key).Label}");
        if (!on) LiveCalls.DropBlocked();
        if (key == "screen" && !on) ScreenStream.StopAll("PC 에서 화면 보기를 껐습니다");
        Changed?.Invoke();
    }

    public static event Action Changed;

    /// <summary>요청 경로가 꺼진 기능이면 그 기능을, 아니면 null</summary>
    public static Feature Blocked(string path, string method)
    {
        foreach (var f in All)
        {
            if (On(f.Key)) continue;
            foreach (var p in f.Paths)
            {
                var (pp, m) = p.Contains(':') ? (p[..p.IndexOf(':')], p[(p.IndexOf(':') + 1)..]) : (p, null);
                if (m != null && !string.Equals(m, method, StringComparison.OrdinalIgnoreCase)) continue;
                if (path.Equals(pp, StringComparison.OrdinalIgnoreCase) || path.StartsWith(pp + "/", StringComparison.OrdinalIgnoreCase) || path.StartsWith(pp + ".", StringComparison.OrdinalIgnoreCase))
                    return f;
            }
        }
        return null;
    }

    public static object Status() => new
    {
        features = All.Select(f => new { key = f.Key, label = f.Label, desc = f.Desc, on = On(f.Key) }),
        allowPowerOff = Program.Cfg.AllowPowerOff,
        allowCommands = Program.Cfg.AllowCommands
    };
}
