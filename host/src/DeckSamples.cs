namespace PcLink;

/// <summary>
/// 예시 덱 프리셋: 크게 보기(행 수를 정해 화면을 꽉 채움) · 다이얼 · 슬라이더 · 두·세 번 누르기 · 길게 누르기를 응용.
/// 처음 한 번만 decks\ 에 만든다 (.samples-v1 표시 파일). 지운 예시는 다시 생기지 않는다.
/// "preferBig": true 인 프리셋을 태블릿에서 고르면 크게 보기로 바뀐다.
/// </summary>
public static class DeckSamples
{
    const string Marker = ".samples-v1";

    public static void Ensure()
    {
        try
        {
            string dir = Path.Combine(HostConfig.Dir, "decks");
            Directory.CreateDirectory(dir);
            string marker = Path.Combine(dir, Marker);
            if (File.Exists(marker)) return;
            int n = 0;
            foreach (var (name, json) in All)
            {
                string path = DeckStore.PathOf(name);
                if (File.Exists(path)) continue;
                File.WriteAllText(path, json.Trim());
                n++;
            }
            File.WriteAllText(marker, DateTime.Now.ToString("s"));
            if (n > 0) Log.Write($"예시 덱 프리셋 {n}개를 만들었습니다");
        }
        catch (Exception e) { Log.Write("예시 덱 만들기 실패: " + e.Message); }
    }

    static readonly (string name, string json)[] All =
    {
        ("예시 · 게임", """
{
  "columns": 5, "rows": 3, "labelSize": 14, "gap": 10, "radius": 20, "tapMs": 280, "longMs": 450, "dialDeg": 24, "preferBig": true,
  "pages": [
    { "id": "g", "name": "게임", "buttons": [
      { "id": "g1", "label": "리플레이 저장", "icon": "replay", "color": "#E5484D",
        "action": { "type": "replay", "op": "save" },
        "doubleAction": { "type": "replay", "op": "short", "seconds": 15 },
        "tripleAction": { "type": "replay", "op": "short", "seconds": 60 },
        "longAction": { "type": "replay", "op": "toggle" } },
      { "id": "g2", "kind": "toggle", "label": "마이크", "onLabel": "마이크 꺼짐", "icon": "micon", "onIcon": "mic", "color": "#3DD68C", "onColor": "#E5484D",
        "action": { "type": "mic", "mute": "on" }, "offAction": { "type": "mic", "mute": "off" } },
      { "id": "g3", "label": "디스코드 마이크", "icon": "discord", "color": "#5865F2",
        "action": { "type": "hotkey", "keys": "ctrl+shift+m" }, "longAction": { "type": "hotkey", "keys": "ctrl+shift+d" } },
      { "id": "g4", "label": "스크린샷", "icon": "screenshot", "color": "#3E63DD",
        "action": { "type": "hotkey", "keys": "win+shift+s" }, "doubleAction": { "type": "hotkey", "keys": "win+printscreen" } },
      { "id": "g5", "kind": "slider", "label": "게임 녹음", "icon": "record", "color": "#AB4ABA",
        "slider": { "target": "renow", "channel": "desktop", "vertical": true } },
      { "id": "g6", "kind": "dial", "label": "PC 볼륨", "icon": "speaker", "color": "#12A594",
        "left": { "type": "volume", "delta": -2 }, "right": { "type": "volume", "delta": 2 }, "press": { "type": "volume", "mute": "toggle" } },
      { "id": "g7", "kind": "dial", "label": "디스코드 볼륨", "icon": "headset", "color": "#5865F2",
        "left": { "type": "app_volume", "app": "discord", "delta": -5 }, "right": { "type": "app_volume", "app": "discord", "delta": 5 }, "press": { "type": "app_volume", "app": "discord", "mute": "toggle" } },
      { "id": "g8", "label": "출력 장치 바꾸기", "icon": "headset", "color": "#F76B15",
        "action": { "type": "audio_device", "device": "next" } },
      { "id": "g9", "label": "작업 관리자", "icon": "cpu", "color": "#6E56CF",
        "action": { "type": "hotkey", "keys": "ctrl+shift+esc" }, "longAction": { "type": "hotkey", "keys": "win+g" } },
      { "id": "g10", "kind": "slider", "label": "녹음 마이크", "icon": "micon", "color": "#AB4ABA",
        "slider": { "target": "renow", "channel": "mic", "vertical": true } },
      { "id": "g11", "label": "재생/일시정지", "icon": "play", "color": "#0D9488",
        "action": { "type": "media", "action": "playpause" }, "doubleAction": { "type": "media", "action": "next" }, "tripleAction": { "type": "media", "action": "prev" } },
      { "id": "g12", "label": "클립 폴더", "icon": "folderopen", "color": "#8E8C99",
        "action": { "type": "launch", "path": "explorer.exe", "args": "shell:My Video" } },
      { "id": "g13", "label": "바탕 화면", "icon": "desktop", "color": "#8E8C99",
        "action": { "type": "hotkey", "keys": "win+d" }, "longAction": { "type": "power", "action": "lock" } },
      { "id": "g14", "label": "디스코드", "icon": "discord", "color": "#5865F2", "action": { "type": "url", "url": "discord://" } },
      { "id": "g15", "kind": "slider", "label": "마이크 볼륨", "icon": "micon", "color": "#3DD68C",
        "slider": { "target": "mic", "vertical": true } }
    ]}
  ]
}
"""),
        ("예시 · 방송", """
{
  "columns": 4, "rows": 3, "labelSize": 15, "gap": 12, "radius": 22, "tapMs": 300, "longMs": 550, "dialDeg": 30, "preferBig": true,
  "pages": [
    { "id": "s", "name": "방송", "buttons": [
      { "id": "s1", "kind": "toggle", "label": "방송 시작", "onLabel": "방송 중", "icon": "live", "color": "#6E56CF", "onColor": "#E5484D",
        "action": { "type": "obs", "action": "stream", "state": "on" }, "offAction": { "type": "obs", "action": "stream", "state": "off" } },
      { "id": "s2", "kind": "toggle", "label": "녹화", "onLabel": "녹화 중", "icon": "record", "color": "#6E56CF", "onColor": "#E5484D",
        "action": { "type": "obs", "action": "record", "state": "on" }, "offAction": { "type": "obs", "action": "record", "state": "off" },
        "longAction": { "type": "obs", "action": "pause" } },
      { "id": "s3", "label": "하이라이트", "icon": "star", "color": "#F5A524",
        "action": { "type": "replay", "op": "save" }, "doubleAction": { "type": "obs", "action": "replay_save" } },
      { "id": "s4", "kind": "slider", "label": "마이크", "icon": "micon", "color": "#3DD68C",
        "slider": { "target": "mic", "vertical": true } },
      { "id": "s5", "label": "장면: 게임", "icon": "game", "color": "#3E63DD", "action": { "type": "obs", "action": "scene", "scene": "게임" } },
      { "id": "s6", "label": "장면: 대기", "icon": "clock", "color": "#3E63DD", "action": { "type": "obs", "action": "scene", "scene": "대기" },
        "doubleAction": { "type": "obs", "action": "scene", "scene": "끝" } },
      { "id": "s7", "kind": "toggle", "label": "마이크 끄기", "onLabel": "마이크 꺼짐", "icon": "mic", "color": "#12A594", "onColor": "#E5484D",
        "action": { "type": "obs", "action": "mute", "input": "마이크", "state": "on" }, "offAction": { "type": "obs", "action": "mute", "input": "마이크", "state": "off" } },
      { "id": "s8", "kind": "slider", "label": "PC 볼륨", "icon": "speaker", "color": "#12A594",
        "slider": { "target": "volume", "vertical": true } },
      { "id": "s9", "label": "채팅 인사", "icon": "chat", "color": "#AB4ABA",
        "action": { "type": "macro", "steps": [ { "type": "text", "text": "어서오세요~ 반가워요!" }, { "type": "delay", "ms": 120 }, { "type": "key", "key": "enter" } ] },
        "doubleAction": { "type": "macro", "steps": [ { "type": "text", "text": "구독·좋아요 감사합니다!" }, { "type": "delay", "ms": 120 }, { "type": "key", "key": "enter" } ] } },
      { "id": "s10", "label": "가상 카메라", "icon": "camera", "color": "#8E8C99", "action": { "type": "obs", "action": "virtualcam" } },
      { "id": "s11", "kind": "dial", "label": "음악 볼륨", "icon": "music", "color": "#1DB954",
        "left": { "type": "app_volume", "app": "spotify", "delta": -5 }, "right": { "type": "app_volume", "app": "spotify", "delta": 5 },
        "press": { "type": "media", "action": "playpause" } },
      { "id": "s12", "kind": "slider", "label": "게임 녹음", "icon": "record", "color": "#AB4ABA",
        "slider": { "target": "renow", "channel": "desktop", "vertical": true } }
    ]}
  ]
}
"""),
        ("예시 · 음악", """
{
  "columns": 4, "rows": 2, "labelSize": 16, "gap": 14, "radius": 28, "tapMs": 320, "longMs": 500, "dialDeg": 20, "preferBig": true,
  "pages": [
    { "id": "m", "name": "음악", "buttons": [
      { "id": "m1", "kind": "dial", "label": "볼륨", "icon": "speaker", "color": "#12A594",
        "left": { "type": "volume", "delta": -2 }, "right": { "type": "volume", "delta": 2 }, "press": { "type": "volume", "mute": "toggle" } },
      { "id": "m2", "label": "재생 · 일시정지", "icon": "play", "color": "#1DB954",
        "action": { "type": "media", "action": "playpause" }, "doubleAction": { "type": "media", "action": "next" }, "tripleAction": { "type": "media", "action": "prev" },
        "longAction": { "type": "launch", "path": "spotify:" } },
      { "id": "m3", "kind": "slider", "label": "스포티파이", "icon": "spotify", "color": "#1DB954",
        "slider": { "target": "app", "app": "spotify", "vertical": true } },
      { "id": "m4", "kind": "dial", "label": "곡 넘기기", "icon": "music", "color": "#0D9488",
        "left": { "type": "media", "action": "prev" }, "right": { "type": "media", "action": "next" }, "press": { "type": "media", "action": "playpause" } },
      { "id": "m5", "label": "이전 곡", "icon": "prev", "color": "#0D9488", "action": { "type": "media", "action": "prev" } },
      { "id": "m6", "label": "다음 곡", "icon": "next", "color": "#0D9488", "action": { "type": "media", "action": "next" } },
      { "id": "m7", "kind": "slider", "label": "유튜브(브라우저)", "icon": "youtube", "color": "#E5484D",
        "slider": { "target": "app", "app": "chrome", "vertical": true } },
      { "id": "m8", "label": "출력 장치", "icon": "headset", "color": "#F76B15",
        "action": { "type": "audio_device", "device": "next" }, "longAction": { "type": "volume", "mute": "toggle" } }
    ]}
  ]
}
"""),
        ("예시 · 작업", """
{
  "columns": 5, "rows": 3, "labelSize": 13, "gap": 10, "radius": 16, "tapMs": 260, "longMs": 450, "dialDeg": 22, "preferBig": true,
  "pages": [
    { "id": "w", "name": "작업", "buttons": [
      { "id": "w1", "label": "복사 · 붙여넣기", "icon": "copy", "color": "#3E63DD",
        "action": { "type": "hotkey", "keys": "ctrl+c" }, "doubleAction": { "type": "hotkey", "keys": "ctrl+v" }, "longAction": { "type": "hotkey", "keys": "ctrl+x" } },
      { "id": "w2", "kind": "dial", "label": "되돌리기 · 다시", "icon": "undo", "color": "#3E63DD",
        "left": { "type": "hotkey", "keys": "ctrl+z" }, "right": { "type": "hotkey", "keys": "ctrl+y" }, "press": { "type": "hotkey", "keys": "ctrl+s" } },
      { "id": "w3", "kind": "dial", "label": "가상 데스크톱", "icon": "desktop", "color": "#6E56CF",
        "left": { "type": "hotkey", "keys": "win+ctrl+left" }, "right": { "type": "hotkey", "keys": "win+ctrl+right" }, "press": { "type": "hotkey", "keys": "win+tab" } },
      { "id": "w4", "kind": "dial", "label": "창 전환", "icon": "windows", "color": "#6E56CF",
        "left": { "type": "hotkey", "keys": "alt+shift+tab" }, "right": { "type": "hotkey", "keys": "alt+tab" }, "press": { "type": "hotkey", "keys": "win+d" } },
      { "id": "w5", "label": "화면 캡처", "icon": "screenshot", "color": "#F76B15",
        "action": { "type": "hotkey", "keys": "win+shift+s" }, "doubleAction": { "type": "hotkey", "keys": "win+shift+r" } },
      { "id": "w6", "label": "창 왼쪽 · 오른쪽", "icon": "left", "color": "#0D9488",
        "action": { "type": "hotkey", "keys": "win+left" }, "doubleAction": { "type": "hotkey", "keys": "win+right" }, "longAction": { "type": "hotkey", "keys": "win+up" } },
      { "id": "w7", "kind": "slider", "label": "스크롤", "icon": "down", "color": "#0D9488",
        "slider": { "target": "steps", "vertical": true }, "left": { "type": "key", "key": "pagedown" }, "right": { "type": "key", "key": "pageup" } },
      { "id": "w8", "kind": "slider", "label": "확대 · 축소", "icon": "zoomin", "color": "#0D9488",
        "slider": { "target": "steps", "vertical": false }, "left": { "type": "hotkey", "keys": "ctrl+minus" }, "right": { "type": "hotkey", "keys": "ctrl+plus" } },
      { "id": "w9", "label": "탐색기", "icon": "folder", "color": "#F5D90A", "textColor": "#1B1B1B",
        "action": { "type": "hotkey", "keys": "win+e" }, "doubleAction": { "type": "open_folder", "box": "inbox" } },
      { "id": "w10", "label": "이메일 서명", "icon": "mail", "color": "#AB4ABA",
        "action": { "type": "macro", "steps": [ { "type": "text", "text": "감사합니다.\n좋은 하루 보내세요!" } ] } },
      { "id": "w11", "label": "검색", "icon": "search", "color": "#8E8C99", "action": { "type": "hotkey", "keys": "win+s" } },
      { "id": "w12", "label": "터미널", "icon": "terminal", "color": "#1B1B1B", "action": { "type": "launch", "path": "wt.exe" } },
      { "id": "w13", "label": "계산기", "icon": "calc", "color": "#8E8C99", "action": { "type": "launch", "path": "calc.exe" } },
      { "id": "w14", "label": "집중 (방해 금지)", "icon": "eyeoff", "color": "#8E8C99", "action": { "type": "hotkey", "keys": "win+n" } },
      { "id": "w15", "label": "PC 잠금", "icon": "lock", "color": "#E5484D",
        "action": { "type": "power", "action": "lock" }, "longAction": { "type": "power", "action": "sleep" } }
    ]}
  ]
}
"""),
        ("예시 · 편집 (다이얼)", """
{
  "columns": 4, "rows": 3, "labelSize": 14, "gap": 12, "radius": 24, "tapMs": 280, "longMs": 480, "dialDeg": 15, "preferBig": true,
  "pages": [
    { "id": "e", "name": "편집", "buttons": [
      { "id": "e1", "kind": "dial", "label": "타임라인 (프레임)", "icon": "left", "color": "#3E63DD",
        "left": { "type": "key", "key": "left" }, "right": { "type": "key", "key": "right" }, "press": { "type": "key", "key": "space" } },
      { "id": "e2", "kind": "dial", "label": "확대 · 축소", "icon": "zoomin", "color": "#3E63DD",
        "left": { "type": "hotkey", "keys": "ctrl+minus" }, "right": { "type": "hotkey", "keys": "ctrl+plus" }, "press": { "type": "hotkey", "keys": "ctrl+0" } },
      { "id": "e3", "kind": "dial", "label": "브러시 크기", "icon": "edit", "color": "#AB4ABA",
        "left": { "type": "key", "key": "[" }, "right": { "type": "key", "key": "]" }, "press": { "type": "key", "key": "b" } },
      { "id": "e4", "kind": "dial", "label": "되돌리기 · 다시", "icon": "undo", "color": "#AB4ABA",
        "left": { "type": "hotkey", "keys": "ctrl+z" }, "right": { "type": "hotkey", "keys": "ctrl+shift+z" }, "press": { "type": "hotkey", "keys": "ctrl+s" } },
      { "id": "e5", "label": "자르기", "icon": "cut", "color": "#F76B15",
        "action": { "type": "hotkey", "keys": "ctrl+k" }, "doubleAction": { "type": "hotkey", "keys": "ctrl+shift+k" } },
      { "id": "e6", "label": "재생 · 정지", "icon": "play", "color": "#0D9488",
        "action": { "type": "key", "key": "space" }, "doubleAction": { "type": "key", "key": "home" }, "tripleAction": { "type": "key", "key": "end" } },
      { "id": "e7", "label": "시작점 · 끝점", "icon": "flag", "color": "#0D9488",
        "action": { "type": "key", "key": "i" }, "doubleAction": { "type": "key", "key": "o" } },
      { "id": "e8", "kind": "slider", "label": "스크롤", "icon": "down", "color": "#8E8C99",
        "slider": { "target": "steps", "vertical": true }, "left": { "type": "key", "key": "down" }, "right": { "type": "key", "key": "up" } },
      { "id": "e9", "label": "저장", "icon": "save", "color": "#3DD68C",
        "action": { "type": "hotkey", "keys": "ctrl+s" }, "longAction": { "type": "hotkey", "keys": "ctrl+shift+s" } },
      { "id": "e10", "label": "내보내기", "icon": "upload", "color": "#3DD68C", "action": { "type": "hotkey", "keys": "ctrl+m" } },
      { "id": "e11", "label": "손 · 이동", "icon": "mouse", "color": "#8E8C99",
        "action": { "type": "key", "key": "h" }, "doubleAction": { "type": "key", "key": "v" } },
      { "id": "e12", "kind": "slider", "label": "PC 볼륨", "icon": "speaker", "color": "#12A594",
        "slider": { "target": "volume", "vertical": true } }
    ]}
  ]
}
""")
    };
}
