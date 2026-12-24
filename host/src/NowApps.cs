using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace PcLink;

/// <summary>
/// Now 앱 연동: 이 PC 에 설치된 Now 시리즈 앱을 찾아 열고, 앱마다 정해 둔 동작만 부른다.
/// 앱의 명령줄(앱.com · 앱.exe)을 셸 없이 인자 목록으로 부르므로 '명령 실행 허용' 과 상관없이 쓸 수 있다.
/// ReNow 는 명령줄 대신 로컬 API(ReplayProxy)를 쓴다.
/// 덱 동작: { "type": "now", "app": "AlarmNow", "op": "in", "min": "10", "label": "라면" }
/// 목록에 없는 새 Now 앱도 설치 목록의 게시자(NAMU.LABS)로 찾아 '열기 · 창 앞으로 · 최소화 · 닫기' 를 바로 쓸 수 있고,
/// 앱 폴더에 decknow.json 을 두면 그 앱의 동작도 나온다 (NowManifest.cs · 형식은 README).
/// </summary>
public static class NowApps
{
    public sealed record Param(string Key, string Label, string Hint = "", bool Optional = false);
    /// <param name="Args">값 읽기 함수 → 명령줄 인자. null = 앱 열기</param>
    /// <param name="Admin">관리자 권한이 필요한 명령 (DeckNow 가 일반 권한이면 PC 에 UAC 창이 뜸)</param>
    /// <param name="Confirm">폰 · PC 의 'Now 앱' 화면에서 누를 때 한 번 더 물어봄</param>
    /// <param name="Resident">앱이 켜져 있어야 효과가 있는 명령: 꺼져 있으면 알림 영역으로 켬</param>
    /// <param name="CwdOf">이 칸에 적은 파일이 있는 폴더에서 실행 (결과가 그 옆에 생기게)</param>
    /// <param name="Show">결과 글을 보는 명령 (목록 · 상태)</param>
    /// <param name="Win">명령줄 대신 DeckNow 가 직접 하는 일: front · minimize · close · mute (앱이 켜져 있을 때만)</param>
    /// <param name="Gui">창을 여는 명령: 앱이 끝나기를 기다리지 않음</param>
    public sealed record Op(string Id, string Label, string Icon, Func<Func<string, string>, string[]> Args = null, Param[] Params = null,
        bool Admin = false, bool Confirm = false, bool Resident = false, bool Show = false, string Api = null, string CwdOf = null,
        string Win = null, bool Gui = false);
    public sealed record App(string Id, string Desc, string Color, string Icon, Op[] Ops, string Repo = null, string Cli = null, Quick Quick = null, bool Front = false);
    // Front: 두 번 켜면 창이 하나 더 생기거나 앞으로 나오지 않는 앱 (게임) → 켜져 있으면 '열기' 가 그 창을 앞으로 가져옴
    /// <summary>덱 페이지를 만들 때 이 앱 버튼의 기본 동작 (없으면 칸을 채울 필요 없는 첫 동작)</summary>
    public sealed record Quick(string Op, string Label, string Key, string Value);

    static readonly Op Open = new("open", "열기", "apps");
    /// <summary>모든 Now 앱에 있는 창 동작 (덱 편집기 · 켜져 있는 앱의 카드에 나옴)</summary>
    static readonly Op[] Common =
    {
        new("win_front", "창 앞으로", "up", Win: "front"),
        new("win_min", "창 최소화", "down", Win: "minimize"),
        new("win_close", "앱 창 닫기", "close", Win: "close"),
    };
    static readonly Op Mute = new("mute", "음소거 켜기/끄기", "mute", Win: "mute");
    static Func<Func<string, string>, string[]> A(params string[] a) => _ => a;
    static Param[] P(params Param[] p) => p;
    static string[] Opt(string value, params string[] whenSet) => string.IsNullOrEmpty(value) ? Array.Empty<string>() : whenSet;

    public static readonly App[] All =
    {
        new("ReNow", "리플레이 녹화", "#CF2B4E", "replay", new[]
        {
            new Op("save", "리플레이 저장", "replay", Api: "/api/save"),
            new Op("short", "최근 N초 저장", "timer", Params: P(new Param("seconds", "초", "15")), Api: "/api/save?seconds={seconds}"),
            new Op("rec_start", "녹화 시작", "record", Api: "/api/record?action=start"),
            new Op("rec_pause", "녹화 일시정지 · 이어서", "pause", Api: "/api/record?action=pausetoggle"),
            new Op("rec_stop", "녹화 종료", "stop", Api: "/api/record?action=stop"),
            new Op("shot", "스크린샷", "screenshot", Api: "/api/screenshot"),
            new Op("buffer", "버퍼 켜기/끄기", "toggle", Api: "/api/buffer?action=toggle"),
        }),
        new("AlarmNow", "알람 · 타이머", "#8A35BF", "alarm", new[]
        {
            new Op("in", "빠른 알람 (N분 뒤)", "timer", v => new[] { "in", v("min") }.Concat(Opt(v("label"), v("label"))).ToArray(), P(new Param("min", "분", "10"), new Param("label", "이름 (선택)", "라면", true)), Resident: true),
            new Op("add", "알람 추가", "add", v => new[] { "add", v("time") }.Concat(Opt(v("label"), v("label"))).Concat(Opt(v("days"), "--days", v("days"))).ToArray(),
                P(new Param("time", "시각 (HH:MM)", "07:30"), new Param("label", "이름 (선택)", "", true), new Param("days", "요일 (1=월 … 7=일, 비우면 한 번)", "12345", true)), Resident: true),
            new Op("next", "다음 알람 보기", "clock", A("next"), Show: true),
            new Op("list", "알람 목록", "list", A("list"), Show: true),
            new Op("skip", "다음 알람 한 번 건너뛰기", "next", A("skip"), Resident: true),
            new Op("unskip", "건너뛰기 되돌리기", "undo", A("unskip"), Resident: true),
        }, Quick: new Quick("in", "10분 뒤 알람", "min", "10")),
        new("PlayNow", "콘솔 홈 · 원격 플레이", "#B62779", "game", new[]
        {
            new Op("home", "콘솔 홈", "home", A("home")),
            new Op("guide", "가이드 메뉴", "list", A("guide")),
            new Op("keyboard", "화상 키보드", "keyboard", A("keyboard")),
            new Op("hide", "콘솔 화면 닫기", "close", A("hide")),
            new Op("res", "해상도 바꾸기", "display", v => new[] { "res", v("size") }, P(new Param("size", "해상도 (가로x세로@Hz)", "1920x1080@60"))),
            new Op("res_restore", "해상도 원래대로", "undo", A("res", "restore")),
            new Op("disconnect", "스트리밍 끊기", "stream", A("disconnect")),
            new Op("status", "상태 보기", "chart", A("status"), Show: true),
            new Op("games", "게임 목록", "list", A("games"), Show: true),
        }),
        new("ControlNow", "게임 컨트롤러로 PC 조작", "#5146C4", "game", new[]
        {
            new Op("macro", "매크로 실행", "macro", v => new[] { "run", "macro:" + v("name") }, P(new Param("name", "매크로 이름", "인사"))),
            new Op("status", "컨트롤러 · 배터리", "battery", A("status"), Show: true),
            new Op("macros", "매크로 목록", "list", A("macros"), Show: true),
        }),
        new("ShareNow", "기기끼리 파일 보내기", "#3647C9", "share", new[]
        {
            new Op("list", "주변 기기", "wifi", A("list"), Show: true),
            new Op("send", "파일 보내기", "upload", v => new[] { "send", v("path"), "--to", v("to") }, P(new Param("path", "파일 · 폴더", @"D:\사진\a.jpg"), new Param("to", "받을 기기 이름", "Galaxy S24"))),
            new Op("text", "글 · 링크 보내기", "chat", v => new[] { "text", v("text"), "--to", v("to") }, P(new Param("text", "보낼 글"), new Param("to", "받을 기기 이름", "Galaxy S24"))),
            new Op("clip", "클립보드 보내기", "paste", v => new[] { "clip", "--to", v("to") }, P(new Param("to", "받을 기기 이름", "Galaxy S24"))),
        }, Cli: "sharenow-cli.exe"),
        new("RemoteNow", "원격 데스크톱", "#6B3FD4", "display", Array.Empty<Op>()),
        new("MemNow", "메모리 정보 · 정리", "#0B7470", "memory", new[]
        {
            new Op("clean", "메모리 정리", "refresh", A("clean", "-y"), Admin: true),
            new Op("clean_all", "메모리 모두 정리", "fire", A("clean", "--all", "-y"), Admin: true),
            new Op("trim", "앱 메모리 비우기", "remove", v => new[] { "trim", v("name") }, P(new Param("name", "앱 (실행 파일 이름)", "chrome"))),
            new Op("status", "메모리 상태", "chart", A("status"), Show: true),
            new Op("top", "많이 쓰는 앱", "list", A("top", "--n", "10"), Show: true),
        }),
        new("GOptiNow", "게임 최적화", "#147A52", "rocket", new[]
        {
            new Op("clean", "메모리 정리", "refresh", A("clean", "-y"), Admin: true),
            new Op("status", "최적화 상태", "chart", A("status"), Show: true),
            new Op("top", "많이 쓰는 앱", "list", A("top", "--n", "10"), Show: true),
            new Op("sessions", "게임 기록", "game", A("sessions", "--n", "10"), Show: true),
        }),
        new("StoraNow", "저장 공간 정리", "#2C7A2E", "storage", new[]
        {
            new Op("drives", "드라이브 사용량", "chart", A("drives"), Show: true),
            new Op("junk", "정크 검사", "search", A("junk"), Show: true),
            new Op("junk_clean", "정크 정리", "delete", A("junk", "--clean", "-y"), Confirm: true, Show: true),
        }),
        new("NetNow", "방화벽 · 포트", "#3647C9", "shield", new[]
        {
            new Op("status", "방화벽 상태", "shield", A("status"), Show: true),
            new Op("ports", "받는 중인 포트", "list", A("ports", "--listen"), Show: true),
            new Op("rule_on", "방화벽 규칙 켜기", "check", v => new[] { "enable", v("rule") }, P(new Param("rule", "규칙 이름")), Admin: true),
            new Op("rule_off", "방화벽 규칙 끄기", "close", v => new[] { "disable", v("rule") }, P(new Param("rule", "규칙 이름")), Admin: true),
        }),
        new("MapNow", "빠른 파일 복사", "#0A6FB8", "copy", new[]
        {
            new Op("copy", "폴더로 복사", "copy", v => new[] { "copy", v("src"), v("dst"), "--skip" }, P(new Param("src", "원본 (파일 · 폴더)", @"D:\사진"), new Param("dst", "대상 폴더", @"E:\백업"))),
            new Op("backup", "바뀐 것만 백업", "save", v => new[] { "copy", v("src"), v("dst"), "--changed" }, P(new Param("src", "원본 (파일 · 폴더)", @"D:\사진"), new Param("dst", "대상 폴더", @"E:\백업"))),
            new Op("devices", "USB · 휴대폰 목록", "phone", A("devices"), Show: true),
        }),
        new("ZipNow", "압축 · 풀기", "#1F5BD8", "folder", new[]
        {
            new Op("zip", "ZIP 으로 압축", "folder", v => new[] { "a", NewZip(v("src")), v("src") }, P(new Param("src", "파일 · 폴더", @"D:\문서"))),
            new Op("unzip", "압축 풀기", "folderopen", v => new[] { "x", v("file"), "--rename" }, P(new Param("file", "압축 파일", @"D:\받은파일.zip")), CwdOf: "file"),
        }),
        new("QSetNow", "새 PC 준비", "#0B7470", "settings", new[]
        {
            new Op("startup", "시작 프로그램 보기", "list", A("startup", "list"), Show: true),
            new Op("startup_on", "시작 프로그램 켜기", "check", v => new[] { "startup", "on", v("name") }, P(new Param("name", "이름", "Discord"))),
            new Op("startup_off", "시작 프로그램 끄기", "close", v => new[] { "startup", "off", v("name") }, P(new Param("name", "이름", "Discord"))),
            new Op("updates", "Windows 업데이트 확인", "download", A("updates"), Show: true),
        }),
        new("ServerNow", "파일 서버", "#4D5F94", "cloud", new[]
        {
            new Op("status", "서버 상태 · 주소", "chart", A("status"), Show: true),
            new Op("log", "최근 활동", "list", A("log", "-n", "20"), Show: true),
            new Op("links", "공유 링크", "link", A("links"), Show: true),
        }),
        new("ClientNow", "파일 전송 (SFTP · FTP · WebDAV)", "#1F95E8", "upload", new[]
        {
            new Op("discover", "ServerNow 찾기", "search", A("discover"), Show: true),
            new Op("sites", "사이트 목록", "list", A("sites"), Show: true),
            new Op("put", "올리기", "upload", v => new[] { "put", v("site"), v("path"), "--newer" }.Concat(Opt(v("to"), "--to", v("to"))).ToArray(), P(new Param("site", "사이트 이름"), new Param("path", "PC 의 파일 · 폴더", @"D:\문서"), new Param("to", "서버 폴더 (선택)", "/backup", true))),
            new Op("get", "받기", "download", v => new[] { "get", v("site"), v("path"), "--newer" }.Concat(Opt(v("to"), "--to", v("to"))).ToArray(), P(new Param("site", "사이트 이름"), new Param("path", "서버의 파일 · 폴더", "/photos"), new Param("to", "PC 폴더 (선택)", @"D:\받은 파일", true))),
        }, Repo: "ServerNow"),
        new("NoVRC", "VRChat 막기", "#E03A4A", "shield", new[]
        {
            new Op("kill", "VRChat 끄기", "stop", A("kill")),
            new Op("guard_on", "가드 켜기", "shield", A("guard", "on"), Resident: true),
            new Op("guard_off", "가드 끄기", "unlock", A("guard", "off")),
            new Op("pause", "N분 동안 허용", "timer", v => new[] { "pause", v("min") }, P(new Param("min", "분", "60"))),
            new Op("resume", "다시 막기", "lock", A("resume"), Resident: true),
            new Op("status", "상태 보기", "chart", A("status"), Show: true),
        }),
        new("ClaNotiNow", "Claude Code 알림", "#2C7A2E", "bolt", new[] { new Op("test", "시험 알림 보내기", "bolt", A("test")) }),
        new("LauncherNow", "Now 앱 설치 · 업데이트", "#147A52", "rocket", new[]
        {
            new Op("list", "버전 · 업데이트 확인", "list", A("list"), Show: true),
            new Op("update", "Now 앱 모두 업데이트", "download", A("update", "--all", "-y"), Confirm: true),
            new Op("scan", "Now 앱 찾기 · 중복 검사", "search", A("scan"), Show: true),
        }),
        new("DNCNow", "영상 · 음원 받기와 변환", "#D1364A", "download", new[]
        {
            new Op("clip_video", "복사한 링크를 영상으로 받기", "download", _ => new[] { "get", ClipLink(), "-o", Downloads("DropIn") }),
            new Op("clip_audio", "복사한 링크를 음원으로 받기", "music", _ => new[] { "get", ClipLink(), "-a", "mp3", "-o", Downloads("DropIn") }),
            new Op("video", "영상 받기", "download", v => new[] { "get", v("url"), "-o", Or(v("dir"), Downloads("DropIn")) }.Concat(Opt(v("res"), "--res", v("res"))).ToArray(),
                P(new Param("url", "링크", "https://"), new Param("res", "화질 (선택)", "1080", true), new Param("dir", "저장 폴더 (선택)", @"D:\받은 영상", true))),
            new Op("audio", "음원 받기", "music", v => new[] { "get", v("url"), "-a", Or(v("fmt"), "mp3"), "-o", Or(v("dir"), Downloads("DropIn")) },
                P(new Param("url", "링크", "https://"), new Param("fmt", "형식 (선택)", "mp3", true), new Param("dir", "저장 폴더 (선택)", @"D:\음악", true))),
            new Op("convert", "파일 변환", "refresh", v => new[] { "convert", v("file"), "-f", v("fmt") }, P(new Param("file", "파일", @"D:\노래.flac"), new Param("fmt", "바꿀 형식", "mp3"))),
            new Op("info", "링크 정보 보기", "search", v => new[] { "info", v("url") }, P(new Param("url", "링크", "https://")), Show: true),
            new Op("tools", "받기 도구 업데이트", "settings", A("tools", "update"), Show: true),
        }, Quick: new Quick("clip_video", "링크 받기", null, null)),
        new("EditNow", "영상 편집기", "#B62779", "cut", new[]
        {
            new Op("file", "영상 · 프로젝트 열기", "folderopen", v => new[] { FileOf(v("file")) }, P(new Param("file", "영상 · 프로젝트 파일", @"D:\영상\a.mp4")), Gui: true),
            new Op("cut", "잘라서 새 파일로", "cut", v => new[] { "cut", v("file"), "--from", v("from"), "--to", v("to"), "-o", Beside(v("file"), " cut", null) },
                P(new Param("file", "영상 파일", @"D:\영상\a.mp4"), new Param("from", "시작 (분:초)", "0:10"), new Param("to", "끝 (분:초)", "0:20"))),
            new Op("join", "두 영상 잇기", "add", v => new[] { "join", v("a"), v("b"), "-o", Beside(v("a"), " join", null) },
                P(new Param("a", "앞 영상", @"D:\영상\a.mp4"), new Param("b", "뒤 영상", @"D:\영상\b.mp4"))),
            new Op("captions", "말소리를 자막 파일로", "chat", v => new[] { "captions", v("file"), "-o", Beside(v("file"), "", ".srt") }, P(new Param("file", "영상 파일", @"D:\영상\a.mp4"))),
            new Op("info", "영상 정보 보기", "search", v => new[] { "info", v("file") }, P(new Param("file", "영상 파일", @"D:\영상\a.mp4")), Show: true),
        }),
        new("StackNow", "낙하 블록 퍼즐", "#C74B0A", "game", new[] { Mute }, Front: true),
        new("PinbNow", "밤 장터 핀볼", "#BE3B1F", "game", new[] { Mute }, Front: true),
        // 소리가 WebView2 프로세스에서 나와 앱 이름으로는 음소거할 수 없음
        new("RhythmNow", "리듬 게임", "#BE3B1F", "music", Array.Empty<Op>(), Front: true),
        new("ShootNow", "1인칭 슈팅 게임", "#B25406", "game", new[] { Mute }, Front: true),
        new("HarborNow", "등대로 배를 인도하는 게임", "#C74B0A", "game", new[] { Mute }, Front: true),
    };

    static string Or(string v, string d) => string.IsNullOrEmpty(v) ? d : v;
    static string FileOf(string f) => File.Exists(f) && Path.IsPathFullyQualified(f) ? f : throw new FileNotFoundException("파일이 없습니다: " + f);
    /// <summary>다운로드 폴더 아래 (탐색기에서 옮긴 위치를 따름). 앱의 기본 저장 위치와 같은 곳</summary>
    static string Downloads(string sub)
    {
        string d = null;
        try { d = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders", "{374DE290-123F-4565-9164-39C4925E467B}", null) as string; } catch { }
        if (string.IsNullOrEmpty(d)) d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        return Path.Combine(d, sub);   // 폴더는 앱이 만듦
    }
    /// <summary>PC 클립보드의 첫 링크</summary>
    static string ClipLink()
    {
        var m = System.Text.RegularExpressions.Regex.Match(Extras.ClipboardText() ?? "", @"https?://[^\s""'<>]+");
        return m.Success ? m.Value : throw new InvalidOperationException("PC 에 복사해 둔 링크가 없습니다. 링크를 복사한 뒤 다시 누르세요");
    }
    /// <summary>원본 옆의 새 파일 이름 (있는 파일은 덮지 않음). ext = null 이면 원본과 같은 형식</summary>
    internal static string Beside(string file, string suffix, string ext)
    {
        FileOf(file);
        string b = Path.Combine(Path.GetDirectoryName(file), Path.GetFileNameWithoutExtension(file) + suffix), e = ext ?? Path.GetExtension(file), o = b + e;
        for (int i = 2; File.Exists(o); i++) o = $"{b} ({i}){e}";
        return o;
    }

    static string NewZip(string src)
    {
        string p = src.TrimEnd('\\', '/'), z = p + ".zip";
        for (int i = 2; File.Exists(z); i++) z = $"{p} ({i}).zip";
        return z;
    }

    // ── 찾기 ──
    public sealed record Found(string Id, string Name, string Exe, string Version, bool Running);
    static readonly string[] Self = { "TapDeck", "DeckNow" };
    /// <summary>2026-12 에 바뀐 앱 이름: 옛 이름 → 새 이름 (= 새 exe 이름). Id 는 옛 이름 그대로 둠 (덱에 저장된 버튼과 폰 앱이 이 이름으로 부름). 아직 업데이트하지 않은 옛 이름의 앱도 찾음</summary>
    static readonly Dictionary<string, string> NewNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["LauncherNow"] = "NowDock", ["ReNow"] = "Rewynd", ["DeckNow"] = "TapDeck", ["EditNow"] = "CutSmith",
        ["DNCNow"] = "DropIn", ["StoraNow"] = "SpaceUp", ["MemNow"] = "MemUp", ["NetNow"] = "FireGuard",
        ["QSetNow"] = "QuickSup", ["ControlNow"] = "GripOn", ["GOptiNow"] = "GameSup", ["ZipNow"] = "PackRat",
        ["MapNow"] = "SwiftHaul", ["SNCNow"] = "SyncPier", ["ShareNow"] = "PassOver", ["RemoteNow"] = "FarHand",
        ["ClaNotiNow"] = "PingMen", ["AlarmNow"] = "WakeMesh", ["PlayNow"] = "CouchOn", ["PlayNowStream"] = "CouchOnStream",
        ["PinbNow"] = "JustPin", ["StackNow"] = "JustStack", ["RhythmNow"] = "RhyMiX", ["ShootNow"] = "JustShoot",
        ["HarborNow"] = "JustHarbor"
    };
    /// <summary>보여 줄 이름</summary>
    public static string NameOf(string id) => id != null && NewNames.TryGetValue(id, out var n) ? n == "CouchOnStream" ? "CouchOn Stream" : n : id;
    /// <summary>실행 파일 이름들 (새 이름 먼저)</summary>
    static string[] ExeNames(string id) => NewNames.TryGetValue(id, out var n) ? new[] { n, id } : new[] { id };
    /// <summary>켜져 있는 쪽의 프로세스 이름</summary>
    static string Proc(string id) { foreach (var n in ExeNames(id)) { var ps = Process.GetProcessesByName(n); foreach (var p in ps) p.Dispose(); if (ps.Length > 0) return n; } return id; }

    /// <summary>설치 목록(프로그램 추가/제거)의 Now 앱: 키 → (폴더, 버전, 게시자)</summary>
    static Dictionary<string, (string dir, string ver, string pub)> Installed()
    {
        var d = new Dictionary<string, (string, string, string)>(StringComparer.OrdinalIgnoreCase);
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            try
            {
                using var bk = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
                using var un = bk.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
                foreach (var n in un?.GetSubKeyNames() ?? Array.Empty<string>())
                {
                    if (d.ContainsKey(n) || Self.Contains(n)) continue;
                    using var k = un.OpenSubKey(n);
                    string pub = k?.GetValue("Publisher") as string;
                    if (pub != "NAMU.LABS" && !Known(n)) continue;
                    // 옛 설치 기록만 남은 폴더는 건너뜀 (사용자용 · 전체용 기록이 둘 다 있을 때 파일이 있는 쪽을 씀)
                    if (k.GetValue("InstallLocation") is string dir && dir.Length > 0 && File.Exists(Path.Combine(dir.Trim('"'), n + ".exe"))) d[n] = (dir.Trim('"'), k.GetValue("DisplayVersion") as string, pub);
                }
            }
            catch { }
        return d;
    }

    static bool Known(string exeName) => All.Any(a => ExeNames(a.Id).Contains(exeName, StringComparer.OrdinalIgnoreCase));

    static (string exe, bool running) Process_(string id)
    {
        bool any = false; string exe = null;
        foreach (var p in ExeNames(id).SelectMany(Process.GetProcessesByName))
            using (p) { any = true; try { exe ??= p.MainModule?.FileName; } catch { } }   // 관리자 권한으로 켠 앱은 경로를 못 읽음
        return (exe, any);
    }

    static Found Locate(string id, Dictionary<string, (string dir, string ver, string pub)> inst)
    {
        var (exe, running) = Process_(id);
        string ver = null;
        foreach (var name in ExeNames(id))
            if (ver == null && inst.TryGetValue(name, out var i))
            {
                string f = Path.Combine(i.dir, name + ".exe");
                if (File.Exists(f)) { exe = f; ver = i.ver; }
            }
        // 설치하지 않고 쓰는 앱: 한 번이라도 켜져 있을 때 본 위치를 기억
        if (exe != null && ver == null) Remember(id, exe);
        if (exe == null && Program.Cfg.NowAppPaths.TryGetValue(id, out var saved) && File.Exists(saved)) exe = saved;
        if (exe == null) return null;
        if (ver == null) try { ver = FileVersionInfo.GetVersionInfo(exe).ProductVersion?.Split('+')[0]; } catch { }
        return new Found(id, NameOf(id), exe, ver, running);
    }

    static void Remember(string id, string exe)
    {
        lock (Program.Cfg.NowAppPaths)
        {
            if (Program.Cfg.NowAppPaths.TryGetValue(id, out var old) && old == exe) return;
            Program.Cfg.NowAppPaths[id] = exe;
        }
        Program.Cfg.Save();
    }

    public static Found Find(string id) => Locate(id, Installed());

    /// <summary>알려진 앱 (설치 안 됨 포함) + 새로 나온 Now 앱</summary>
    public static List<(App app, Found found)> Scan()
    {
        var inst = Installed();
        var list = All.Select(a => { var f = Locate(a.Id, inst); return (NowManifest.Merge(a, f?.Exe), f); }).ToList();
        foreach (var n in inst.Keys.Where(n => !Known(n)).OrderBy(n => n))
            if (Locate(n, inst) is { } f) list.Add((NowManifest.Merge(new App(n, "Now 앱", "#6E56CF", "apps", Array.Empty<Op>()), f.Exe), f));
        lock (Seen) foreach (var (a, _) in list) Seen[a.Id] = a;
        return list;
    }

    /// <summary>마지막으로 찾은 앱 (decknow.json 동작 포함) — 덱 버튼 설명에 씀</summary>
    static readonly Dictionary<string, App> Seen = new(StringComparer.OrdinalIgnoreCase);

    public static IEnumerable<Op> OpsFor(App a) => new[] { Open }.Concat(a.Ops).Concat(Common);

    public static object Status() => new
    {
        apps = Scan().Select(x => new
        {
            id = x.app.Id, name = NameOf(x.app.Id), desc = x.app.Desc, color = x.app.Color, icon = x.app.Icon,
            installed = x.found != null, running = x.found?.Running == true, version = x.found?.Version,
            site = Site(x.app), en = NowManifest.English(x.app.Id),
            ops = OpsFor(x.app).Select(o => new
            {
                id = o.Id, label = o.Label, icon = o.Icon, confirm = o.Confirm, show = o.Show, admin = o.Admin && !Elevated, live = o.Win != null,
                @params = (o.Params ?? Array.Empty<Param>()).Select(p => new { key = p.Key, label = p.Label, hint = p.Hint, optional = p.Optional })
            })
        })
    };

    public static string Site(App a) => "https://kgy9948.github.io/" + (a.Repo ?? (NewNames.TryGetValue(a.Id, out var n) ? n : a.Id)) + "/";
    public static App AppOf(string id)
    {
        lock (Seen) if (id != null && Seen.TryGetValue(id, out var s)) return s;
        return All.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
    }
    public static Op OpOf(string app, string op) => string.IsNullOrEmpty(op) || op == "open" ? Open : (AppOf(app)?.Ops ?? Array.Empty<Op>()).Concat(Common).FirstOrDefault(o => o.Id == op);
    public static string Summary(JsonNode a) => NameOf((string)a?["app"]) + " · " + (OpOf((string)a?["app"], (string)a?["op"])?.Label ?? (string)a?["op"]);

    static bool Elevated { get; } = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);

    // ── 실행 ──
    public sealed class Job
    {
        public string Id = Guid.NewGuid().ToString("N"), Title, Output = "";
        public bool Done, Ok; public DateTime At = DateTime.UtcNow;
        internal Task Work;
        public object View() => new { id = Id, title = Title, done = Done, ok = Ok, output = Output };
    }
    static readonly ConcurrentDictionary<string, Job> Jobs = new();
    public static Job Get(string id) => Jobs.TryGetValue(id ?? "", out var j) ? j : throw new KeyNotFoundException("작업이 없습니다");

    /// <summary>동작 시작. 오래 걸리면 wait 뒤에 끝나지 않은 채로 돌려주고 뒤에서 계속한다</summary>
    public static async Task<Job> Start(JsonNode action, TimeSpan wait)
    {
        if (!Features.On("now")) throw new UnauthorizedAccessException("PC에서 'Now 앱 조작' 기능이 꺼져 있습니다 (TapDeck 창 → 기능 · 권한)");
        string id = (string)action["app"] ?? "", opId = (string)action["op"] ?? "open";
        var found = Scan().FirstOrDefault(x => x.app.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (found.app == null) throw new ArgumentException("알 수 없는 Now 앱: " + id);
        var app = found.app;
        var op = OpsFor(app).FirstOrDefault(o => o.Id == opId) ?? throw new ArgumentException($"{NameOf(app.Id)} 에 없는 동작: {opId}");
        if (found.found == null) throw new InvalidOperationException($"{NameOf(app.Id)} 이(가) 이 PC 에 설치되어 있지 않습니다");

        var vals = new Dictionary<string, string>();
        foreach (var p in op.Params ?? Array.Empty<Param>())
        {
            string v = (action[p.Key]?.ToString() ?? "").Trim();
            if (v.Length == 0 && !p.Optional) throw new ArgumentException($"'{p.Label}' 칸을 채우세요");
            if (v.StartsWith('-')) throw new ArgumentException($"'{p.Label}' 은(는) - 로 시작할 수 없습니다");   // 값이 옵션으로 읽히지 않게
            vals[p.Key] = v;
        }
        var job = new Job { Title = NameOf(app.Id) + " · " + op.Label };
        foreach (var old in Jobs.Values.Where(j => j.Done && (DateTime.UtcNow - j.At).TotalMinutes > 10)) Jobs.TryRemove(old.Id, out _);
        Jobs[job.Id] = job;
        job.Work = Task.Run(async () =>
        {
            try { job.Output = await Exec(app, op, found.found, k => vals.GetValueOrDefault(k, "")); job.Ok = true; }
            catch (Exception ex) { job.Output = ex.Message; }
            job.At = DateTime.UtcNow; job.Done = true;
            Log.Write($"Now 앱: {job.Title} → {(job.Ok ? "완료" : "실패: " + FirstLine(job.Output))}");
        });
        await Task.WhenAny(job.Work, Task.Delay(wait));
        return job;
    }

    /// <summary>덱 버튼에서: 한 줄 결과. 8초 안에 끝나지 않으면 뒤에서 계속하고, 끝나면 PC 알림으로 알림</summary>
    public static async Task<string> Run(JsonNode action)
    {
        var j = await Start(action, TimeSpan.FromSeconds(8));
        if (!j.Done)
        {
            _ = j.Work.ContinueWith(_ => Program.Notifier?.Invoke(j.Title, j.Ok ? "완료" : FirstLine(j.Output), null));
            return j.Title + ": 계속 실행 중";
        }
        if (!j.Ok) throw new InvalidOperationException(j.Title + ": " + FirstLine(j.Output));
        string s = string.Join(" · ", j.Output.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).Take(3));
        if (s.Length > 140) s = s[..140] + "…";
        return s.Length == 0 ? j.Title : j.Title + ": " + s;
    }

    static string FirstLine(string s) => (s ?? "").Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0) ?? "";

    static async Task<string> Exec(App app, Op op, Found f, Func<string, string> v)
    {
        if (op.Api != null)
        {
            string path = op.Api;
            foreach (var p in op.Params ?? Array.Empty<Param>()) path = path.Replace("{" + p.Key + "}", Uri.EscapeDataString(v(p.Key)));
            var (code, body) = await Program.Replay.Call("POST", path);
            JsonNode n = null; try { n = JsonNode.Parse(body); } catch { }
            string msg = (string)n?["message"] ?? (string)n?["error"];
            if (code >= 400) throw new InvalidOperationException(msg ?? body);
            return msg ?? "";
        }
        if (op.Win != null)
        {
            if (!Process_(app.Id).running) throw new InvalidOperationException(NameOf(app.Id) + " 이(가) 켜져 있지 않습니다");
            if (op.Win == "mute") return Audio.ToggleApp(Proc(app.Id)) ? "앱 소리 꺼짐" : "앱 소리 켜짐";
            WindowControl.AppWindow(Proc(app.Id), op.Win);
            return "";
        }
        if (op.Args == null)
        {
            if (app.Front && f.Running && WindowControl.TryFront(Proc(app.Id))) return "";
            Process.Start(new ProcessStartInfo(f.Exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(f.Exe) })?.Dispose();
            return "";
        }
        string dir = Path.GetDirectoryName(f.Exe);
        string cli = app.Cli != null ? Path.Combine(dir, app.Cli) : Path.Combine(dir, Path.GetFileNameWithoutExtension(f.Exe) + ".com");
        if (!File.Exists(cli)) cli = app.Cli == null ? f.Exe : throw new FileNotFoundException($"{app.Cli} 가 없습니다. {NameOf(app.Id)} 앱을 새 버전으로 다시 설치하세요");
        bool runas = op.Admin && !Elevated;
        string cwd = dir;
        if (op.CwdOf != null)
        {
            string file = v(op.CwdOf);
            if (!File.Exists(file) || !Path.IsPathFullyQualified(file)) throw new FileNotFoundException("파일이 없습니다: " + file);
            cwd = Path.GetDirectoryName(file);
        }
        var psi = new ProcessStartInfo(cli) { WorkingDirectory = cwd };
        foreach (var a in op.Args(v)) psi.ArgumentList.Add(a);
        if (op.Gui) { psi.FileName = f.Exe; psi.UseShellExecute = true; Process.Start(psi)?.Dispose(); return ""; }
        if (runas) { psi.FileName = f.Exe; psi.UseShellExecute = true; psi.Verb = "runas"; psi.WindowStyle = ProcessWindowStyle.Hidden; }   // 출력은 읽을 수 없음
        else
        {
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = psi.RedirectStandardError = psi.RedirectStandardInput = true;
            psi.StandardOutputEncoding = psi.StandardErrorEncoding = Encoding.UTF8;
        }
        Process proc;
        try { proc = Process.Start(psi); }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { throw new InvalidOperationException("PC 에서 관리자 권한을 허용하지 않았습니다"); }
        using (proc)
        {
            string outp = "", err = "";
            if (!runas)
            {
                proc.StandardInput.Close();   // 물어보는 명령이 기다리며 멈추지 않게
                var so = Read(proc.StandardOutput); var se = Read(proc.StandardError);
                await proc.WaitForExitAsync();
                // 앱이 창을 새로 띄우면(PlayNow 홈 등) 그 앱이 출력 통로를 물려받아 닫히지 않음 → 조금만 더 기다림
                await Task.WhenAny(Task.WhenAll(so.done, se.done), Task.Delay(700));
                lock (so.text) outp = so.text.ToString().Trim();
                lock (se.text) err = se.text.ToString().Trim();
            }
            else await proc.WaitForExitAsync();
            if (proc.ExitCode != 0) throw new InvalidOperationException(err.Length > 0 ? err : outp.Length > 0 ? outp : $"실패 (코드 {proc.ExitCode})");
            if (op.Resident && !Process_(app.Id).running)
                Process.Start(new ProcessStartInfo(f.Exe, "--tray") { UseShellExecute = true, WorkingDirectory = dir })?.Dispose();
            return outp.Length > 0 ? outp : err;
        }
    }

    static (StringBuilder text, Task done) Read(StreamReader r)
    {
        var sb = new StringBuilder();
        return (sb, Task.Run(async () =>
        {
            var buf = new char[4096]; int n;
            try { while ((n = await r.ReadAsync(buf)) > 0) lock (sb) if (sb.Length < 60_000) sb.Append(buf, 0, n); } catch { }
        }));
    }

    // ── 덱 페이지 ──
    /// <summary>설치된 Now 앱 버튼을 'Now 앱' 페이지로 넣는다. 이미 있으면 없는 앱만 더하고 고친 버튼은 그대로 둔다. 돌려주는 값: 더한 버튼 수</summary>
    public static int AddDeckPage(Deck deck)
    {
        var doc = JsonNode.Parse(deck.Json);
        int n = AddDeckPage(doc);
        if (n > 0) deck.Replace(doc.ToJsonString());
        return n;
    }

    /// <summary>덱 JSON 에 직접 (폰에만 저장한 덱)</summary>
    public static int AddDeckPage(JsonNode doc)
    {
        if (doc?["pages"] is not JsonArray) throw new ArgumentException("pages 배열이 필요합니다 (페이지 1개 이상)");
        var pages = doc["pages"].AsArray();
        var page = pages.FirstOrDefault(p => (string)p?["id"] == "nowapps") as JsonObject;
        if (page == null) { page = new JsonObject { ["id"] = "nowapps", ["name"] = "Now 앱", ["buttons"] = new JsonArray() }; pages.Add(page); }
        if (page["buttons"] is not JsonArray btns) page["buttons"] = btns = new JsonArray();
        int n = 0;
        foreach (var (app, found) in Scan())
        {
            if (found == null || btns.Any(b => (string)b?["action"]?["app"] == app.Id && (string)b["action"]["type"] == "now")) continue;
            // 누르기 = 칸을 채울 필요 없는 첫 동작 (없으면 열기) · 길게 = 열기
            var main = app.Quick is { } q ? app.Ops.First(o => o.Id == q.Op) : app.Ops.FirstOrDefault(o => o.Params == null && !o.Confirm && !o.Show && o.Win == null) ?? Open;
            var b = new JsonObject
            {
                ["id"] = "now_" + app.Id.ToLowerInvariant(), ["label"] = main == Open ? NameOf(app.Id) : NameOf(app.Id) + "\n" + (app.Quick?.Label ?? main.Label), ["icon"] = main == Open ? app.Icon : main.Icon, ["color"] = app.Color,
                ["action"] = new JsonObject { ["type"] = "now", ["app"] = app.Id, ["op"] = main.Id }
            };
            if (app.Quick?.Key != null) b["action"][app.Quick.Key] = app.Quick.Value;
            if (main != Open) b["longAction"] = new JsonObject { ["type"] = "now", ["app"] = app.Id, ["op"] = "open" };
            btns.Add(b); n++;
        }
        return n;
    }
}
