using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;

namespace PcLink;

public static class Program
{
    /// <summary>실행 파일 버전 = 설치 프로그램 · GitHub 릴리스 태그와 같은 번호 (PcLinkHost.csproj 의 Version)</summary>
    public static string Version => UpdateCheck.CurrentText;
    public const string AppName = "TapDeck";
    /// <summary>바로 앞 이름: 자동 시작 · 보내기 메뉴 · 켜져 있는 옛 앱을 이어받음 (설정 폴더는 처음부터 PCLink 라 그대로)</summary>
    public const string OldName = "DeckNow";
    public static string Profile = "";
    public static bool Dev;
    public static HostConfig Cfg;
    public static Auth Auth;
    public static Telemetry Stats;
    public static ScreenStream Screen;
    public static ReplayProxy Replay;
    /// <summary>태블릿에서 ReNow 설치를 요청 → PC 창이 설치 여부를 묻는다</summary>
    public static Deck Deck;
    public static int InputClients;
    public static bool DevLocal;
    public static Action StreamOptionsChanged;
    /// <summary>태블릿이 마지막으로 무언가 요청한 때 (가상 모니터 자동 끄기용)</summary>
    public static DateTime LastActivity = DateTime.UtcNow;
    static System.Threading.Timer _idleTimer;
    static WebApplication _web;

    [STAThread]
    public static int Main(string[] args)
    {
        // 부팅 직후 잠금 화면용: SYSTEM 감시자 · 작업 등록 도우미는 여기서 끝, 에이전트는 표시만 해 두고 계속
        // 옛 이름(DeckNow.exe)으로 켜졌고 옆에 새 exe 가 있으면 그것으로 (이름이 바뀌기 전에 등록한 로그온 작업이 부름). 부팅 작업용 폴더에는 새 이름의 exe 가 없어 그대로 돈다
        if (NowKit.Renamed.Handover(args, AppName, new[] { OldName }, out int done0, args.Length > 0 && (!args[0].StartsWith('-') || new[] { "--startup-task", "--boot-task", "--vdd-install", "--vdd-uninstall", "--wol-setup", "--labs-restore", "--upnp-remove" }.Any(args.Contains)))) return done0;
        var early = BootAgent.HandleEarly(args);
        if (early != null) return early.Value;
        // 제거 프로그램: 실험실이 바꿔 둔 시스템 값(전원 계획 등)을 원래대로 하고 끝 — 창 · 서버 없이
        // + UPnP 로 공유기에 열어 둔 DeckNow 포트 닫기 (--upnp-remove · 같이 올 수 있음)
        if (args.Contains("--labs-restore") || args.Contains("--upnp-remove"))
        {
            int rc = 0;
            if (args.Contains("--labs-restore")) rc |= Labs.RestoreOnly();
            if (args.Contains("--upnp-remove")) rc |= Upnp.RemoveOnly();
            return rc;
        }
        // 가상 모니터 드라이버 설치/제거 (UAC 로 실행된 관리자 하위 프로세스) — 창·서버 없이 끝낸다
        if (args.Contains("--vdd-install") || args.Contains("--vdd-uninstall")) return VirtualDisplay.ElevatedMain(args);
        // Wake-on-LAN 설정 켜기 (UAC 로 실행된 관리자 하위 프로세스)
        if (args.Contains("--wol-setup")) return Wol.ElevatedMain(args);
        // 시작 방식 '관리자 · UAC 없음' 등록/해제 (UAC 로 한 번 실행된 도우미)
        if (args.Length >= 3 && args[0] == "--startup-task") return StartupManager.ElevatedMain(args);
        // 탐색기 '보내기 → TapDeck': 파일을 보낼 파일 폴더로 복사하고 끝 (태블릿 앱 '파일' 탭에 나타남)
        if (args.Length > 0 && args[0] == "--send")
        {
            int sent = Extras.SendToTablet(args.Skip(1));
            int folders = args.Skip(1).Count(Directory.Exists), missed = args.Length - 1 - folders - sent;
            string more = (folders > 0 ? "\n폴더는 보낼 수 없습니다. 압축한 뒤 보내세요." : "") + (missed > 0 ? "\n" + string.Format(I18n.T("{0}개는 복사하지 못했습니다 (다른 프로그램이 쓰는 중이거나 저장 공간이 모자람)."), missed) : "");
            I18n.Box((sent > 0 ? $"{sent}개 파일을 폰/태블릿으로 보낼 준비가 됐습니다.\n폰/태블릿 TapDeck 앱의 '파일' 탭에서 받으세요." : "보낸 파일이 없습니다.") + more, "TapDeck");
            return sent > 0 ? 0 : 1;
        }
        if (Commands.Handle(args) is >= 0 and int code) return code;   // 명령줄 (status · profile list)
        // 다시 시작: 이전 프로세스가 완전히 끝날 때까지 (포트 · 단일 실행 잠금이 풀리도록) 기다린다
        int wi = Array.IndexOf(args, "--wait-pid");
        if (wi >= 0 && wi + 1 < args.Length && int.TryParse(args[wi + 1], out int waitPid))
            try { System.Diagnostics.Process.GetProcessById(waitPid).WaitForExit(15000); } catch { }
        int pi = Array.IndexOf(args, "--profile");
        if (pi >= 0 && pi + 1 < args.Length) Profile = "-" + new string(args[pi + 1].Where(char.IsLetterOrDigit).ToArray());
        if (BootAgent.IsAgent) Profile = "-boot";   // 사용자 DeckNow 와 단일 실행 잠금 · 시작 항목이 겹치지 않게 (설정 폴더는 --config-dir 로 사용자 것)
        else BootAgent.YieldToUser();               // 로그인 직후: 잠금 화면 에이전트가 쓰던 포트를 넘겨받음
        Dev = args.Contains("--dev") && Profile.Length > 0;   // 테스트 프로필에서만
        DevDry.On = Dev && args.Contains("--dev-dry");   // 시험: PC 를 잠그거나 소리를 내지 않고 기록만
        DevLocal = Dev && args.Contains("--dev-local");  // 시험: 이 PC 안에서만 받고 주변 기기에 답하지 않음
        int shi = Array.IndexOf(args, "--shot");
        if (Dev && shi >= 0 && shi + 1 < args.Length)
        {
            DevShots.Dir = args[shi + 1]; NoFirstRunUi = true;
            int thi = Array.IndexOf(args, "--shot-themes");
            if (thi >= 0 && thi + 1 < args.Length) DevShots.Themes = args[thi + 1].Split(',').Select(int.Parse).ToArray();
            DevShots.SubOnly = args.Contains("--shot-sub");
            DevShots.SubQuick = args.Contains("--shot-sub-quick");
            int ssi = Array.IndexOf(args, "--shot-sub-size");
            if (ssi >= 0 && ssi + 1 < args.Length) { var wh = args[ssi + 1].Split('x'); DevShots.SubSize = new System.Drawing.Size(int.Parse(wh[0]), int.Parse(wh[1])); }   // 서브 모니터 화면만 (빠른 확인)
            int pgi = Array.IndexOf(args, "--shot-pages");
            if (pgi >= 0 && pgi + 1 < args.Length) DevShots.PageFilter = args[pgi + 1].Split(',');
        }
        // 일반 권한 인스턴스가 '관리자 · UAC 없음' 작업으로 넘겨 켜진 경우: 그 인스턴스가 끝나길 기다리고, 창을 열고 켜졌으면 창을 연다
        if (Profile.Length == 0 && StartupManager.TakeHandoff(HostConfig.Dir)) args = args.Where(a => a != "--tray").ToArray();
        // 시작 방식 '관리자 (UAC 창)': 관리자가 아니면 UAC 로 다시 실행하고 끝 (취소하면 일반 권한으로 계속)
        if (StartupManager.ElevateIfAsked(args, Environment.ProcessPath)) return 0;
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        // 하나만 실행: 이미 실행 중이면 '열기 · 강제 종료 후 새로 시작 · 닫기' (로그온 자동 시작이 겹치면 조용히 끝)
        I18n.Init(InstanceGuard.LanguageFrom(Path.Combine(HostConfig.Dir, "config.json")));
        if (Dev) InstanceGuard.ParseDev(args);
        if (!InstanceGuard.Acquire("Local\\PcLinkHost" + Profile, new[] { "TapDeck", "DeckNow", "PcLinkHost" }, Profile,
                new[] { "--vdd-install", "--vdd-uninstall", "--wol-setup", "--startup-task", "--send" },
                "TapDeck", I18n.T("TapDeck 이 이미 실행 중입니다"), ShowExisting, args.Contains("--tray"), out var mutex))
            return 0;
        using var _single = mutex;
        BootAgent.AgentStarted();
        BootAgent.RefreshCopy();
        // 시작 방식 '관리자 · UAC 없음' 인데 일반 권한으로 켜짐 (업데이트 뒤 다시 시작 · 다시 시작 · 직접 실행):
        // 등록된 작업으로 관리자 권한 인스턴스를 띄우고 끝 (1.0.3 까지는 일반 권한으로 그냥 켜져 관리자 창을 조작할 수 없었다)
        if (Profile.Length == 0 && !args.Contains("--no-elevate")
            && StartupManager.HandOffToTask(StartupName, StartupManager.ModeFrom(Path.Combine(HostConfig.Dir, "config.json")), HostConfig.Dir, !args.Contains("--tray")))
            return 0;
        // 실행 파일 이름이 PcLinkHost.exe → DeckNow.exe 로 바뀜: 시작 프로그램 · 탐색기 '보내기' 바로가기를 지금 exe 로 고친다
        StartupManager.Repair(StartupName, OldName + Profile, Environment.ProcessPath, StartupArgs);
        if (Profile.Length == 0) StartupManager.AdoptTask(StartupName, Environment.ProcessPath, StartupArgs);
        if (Profile.Length == 0) Extras.RefreshSendTo();
        DeckSamples.Ensure();
        if (!BootAgent.IsAgent) NowKit.Renamed.Settle(AppName, new[] { OldName }, new (string, string)[0], () => Profile.Length > 0 || StartupManager.TaskExists(OldName), m => Log.Write(m), busy: false);   // 단일 실행 잠금을 쥐고 있으므로 옛 이름의 앱은 꺼져 있음
        if (Profile.Length == 0) NowKit.TakeOver.Port(NowKit.PortFile.Folder, "decknow");

        Application.ThreadException += (s, e) => Log.Write("UI 예외: " + e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("치명적 예외: " + e.ExceptionObject);

        Cfg = HostConfig.Load();
        // 관리자 권한으로 켜졌으면 '관리자 · UAC 없음' 작업을 새 방식(일반 권한에서도 실행 가능)으로 다시 등록 — 예전에 등록한 작업도 고쳐진다
        if (Profile.Length == 0 && Cfg.StartupMode == "task" && StartupManager.IsAdmin)
            System.Threading.Tasks.Task.Run(() => StartupManager.RefreshTask(StartupName, Environment.ProcessPath, StartupArgs));
        I18n.Init(Cfg.Language);
        int portArg = Array.IndexOf(args, "--port");
        if (portArg >= 0 && portArg + 1 < args.Length && int.TryParse(args[portArg + 1], out int pp)) Cfg.Port = pp;
        Auth = new Auth(Cfg);
        Replay = new ReplayProxy(Cfg);
        Deck = new Deck(Cfg, Replay);
        Screen = new ScreenStream(Cfg);
        Stats = new Telemetry();
        Resources.Start();
        Task.Run(() => Log.Write("화면 인코더: " + Screen.Encoder));

        try
        {
            try { StartWeb(); }
            // 포트를 다른 DeckNow(다른 프로필 · 다른 폴더) 등이 쓰고 있으면 그 프로세스를 끄고 다시 시작
            catch (Exception ex) when (PortGuard.InUse(ex) && PortGuard.TakeOver(Cfg.Port)) { StartWeb(); }
        }
        catch (Exception ex)
        {
            Log.Write("서버 시작 실패: " + ex);
            I18n.Box($"포트 {Cfg.Port} 를 열지 못했습니다.\n{ex.Message}", "TapDeck", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        if (!DevLocal) Discovery.Start(Cfg);
        Commands.Start();
        // 개발용 (테스트 프로필만): FFmpeg 받기 시험
        if (Dev && args.Contains("--dev-get-ffmpeg")) Task.Run(async () => { try { Log.Write("dev: FFmpeg → " + await FfmpegSetup.Get(null) + " · 인코더 " + Screen.Encoder); } catch (Exception ex) { Log.Write("dev: FFmpeg 실패: " + ex.Message); } });
        Log.Write($"TapDeck 호스트 {Version} 시작 · 포트 {Cfg.Port} · {string.Join(", ", Net.LanIPs())}");

        Nudger.Start();
        if (!BootAgent.IsAgent) Labs.Start();   // 실험실 (켠 것만 동작)
        if (!BootAgent.IsAgent)
        {
            Upnp.Start();   // UPnP 공유기 포트 열기 (켠 때만 · 꺼져 있으면 남은 매핑만 정리)
            AppDomain.CurrentDomain.ProcessExit += (s, e) => Upnp.Stop();   // 강제 종료(Environment.Exit) 때도 닫기
        }
        // 태블릿이 오래 안 쓰면 가상 모니터 끄기
        _idleTimer = new System.Threading.Timer(_ =>
        {
            int min = Cfg.VdIdleOffMinutes;
            if (min <= 0) return;
            if (ScreenStream.ActiveViewers > 0 || InputClients > 0) { LastActivity = DateTime.UtcNow; return; }
            if ((DateTime.UtcNow - LastActivity).TotalMinutes < min || VirtualDisplay.Busy) return;
            if (VirtualDisplay.AttachedCount() == 0) return;
            int n = VirtualDisplay.KillAll($"폰/태블릿이 {min}분 동안 쓰지 않음");
            if (n > 0) Notify(AppName, $"폰/태블릿이 {min}분 동안 쓰지 않아 가상 모니터 {n}개를 껐습니다.");
        }, null, 30_000, 30_000);
        PcLink.UI.Theme.SetFontOverride(Cfg.FontFamily);
        PcLink.UI.Theme.SetFontScale(Cfg.FontSizePercent);
        // ReNow 와 테마 맞추기: 꺼져 있는 동안 ReNow 에서 바꾼 테마를 따라감
        var sync = ThemeSync.Read();
        if (sync.On && PcLink.UI.Theme.All.Any(x => x.Name == PcLink.UI.Theme.Canon(sync.Theme)) && (Cfg.Theme != PcLink.UI.Theme.Canon(sync.Theme) || Cfg.ThemeFollowSystem != sync.Follow))
        { Cfg.Theme = PcLink.UI.Theme.Canon(sync.Theme); Cfg.ThemeFollowSystem = sync.Follow; Cfg.Save(); }
        PcLink.UI.T.Cur = PcLink.UI.Theme.Get(ActiveTheme);
        // Windows 밝은/어두운 모드가 바뀌면 (자동 따라가기 켠 때만) 짝 테마로 바꾼다
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (s, e) =>
        {
            if (e.Category != Microsoft.Win32.UserPreferenceCategory.General || !Cfg.ThemeFollowSystem) return;
            var a = ActiveTheme; if (a != PcLink.UI.T.Cur.Name) ThemeChanged?.Invoke(a);
        };
        using (var g = Graphics.FromHwnd(IntPtr.Zero)) PcLink.UI.T.DpiScale = PcLink.UI.T.SystemScale = g.DpiX / 96f;
        bool fromTray = args.Contains("--tray") && DevShots.Dir == null;
        HostWindow.StartedFromTray = fromTray;
        // DeckNow 마이크: 저장된 모드로 시작 (샷 모드에서는 소리 장치를 건드리지 않음)
        VoiceMix.Changed += Audio.RestartCapture;
        if (DevShots.Dir == null && !DevDry.On) { if (Profile.Length == 0) VoiceMix.NewName(); VoiceMix.Start(); }
        Application.Run(new HostWindow(fromTray && Cfg.StartupView != "window"));
        VoiceMix.Shutdown();
        _idleTimer?.Dispose();
        if (!BootAgent.IsAgent) Labs.Stop();   // 실험실이 바꾼 시스템 값을 원래대로 (다음 시작 때 다시 적용)
        if (!BootAgent.IsAgent) Upnp.Stop();   // 공유기에 연 포트 닫기 (다음 시작 때 다시 엶)
        Resources.Stop();

        FlowRuns.StopAll(); FlowRuns.WaitAll(1500);   // 누르고 있던 키를 뗄 때까지
        try { Cfg.Save(); } catch { }   // 기기의 마지막 연결 시각
        Commands.Stop();
        Discovery.Stop();
        _web.StopAsync().Wait(2000);
        Stats.Dispose();
        return 0;
    }

    /// <summary>UPnP 로 포트를 열어 둔 동안 인터넷(공인 주소)에서 오는 페어링은 거절 — PIN 을 인터넷에서 계속 맞혀 보지 못하게. 페어링은 같은 네트워크에서</summary>
    static bool PairBlocked(HttpContext c)
    {
        if (!Upnp.Enabled || !UpnpMapper.IsPublicClient(c.Connection.RemoteIpAddress)) return false;
        Log.Write($"인터넷에서 온 페어링 요청 거절 ({c.Connection.RemoteIpAddress}) · UPnP 켜짐");
        return true;
    }
    const string PairBlockedText = "인터넷에서는 페어링할 수 없습니다. 폰/태블릿을 PC 와 같은 Wi-Fi 에 연결해 먼저 페어링하세요 (그 뒤에는 밖에서도 연결됩니다)";

    static string TokenOf(HttpContext c)
    {
        string h = c.Request.Headers.Authorization;
        if (!string.IsNullOrEmpty(h) && h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return h[7..].Trim();
        return c.Request.Query["token"];
    }

    static void StartWeb()
    {
        var b = WebApplication.CreateSlimBuilder();
        b.Logging.ClearProviders();
        b.WebHost.UseKestrel(o => { o.Listen(DevLocal ? IPAddress.Loopback : IPAddress.Any, Cfg.Port); o.Limits.MaxRequestBodySize = 16 << 20; });
        b.Services.ConfigureHttpJsonOptions(o => { o.SerializerOptions.Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping; o.SerializerOptions.TypeInfoResolverChain.Insert(0, new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver()); });
        var app = b.Build();
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });

        // 인증: /api/hello, /api/pair 만 공개
        app.Use(async (ctx, next) =>
        {
            var path = ctx.Request.Path.Value ?? "";
            // 실험실 ClaNotiNow: 이 PC 안(127.0.0.1)의 Claude Code 후크 · statusline 은 토큰 없이 받는다
            bool open = path is "/api/hello" or "/api/pair" or "/api/pair/hello" or "/", hook = !open && ClaNotiNowLab.IsLocalHook(ctx);
            // 페어링 없이 받는 주소는 웹 페이지가 부를 수 없게 (PC 에서 연 아무 사이트나 127.0.0.1 로 보낼 수 있음)
            if ((path is "/api/pair" or "/api/pair/hello" || hook) && LiveCalls.FromWebPage(ctx) || hook && !LiveCalls.LoopbackHost(ctx)) { ctx.Response.StatusCode = 403; return; }
            if (!open && !hook)
            {
                var dev = Auth.Check(TokenOf(ctx));
                if (dev == null) { ctx.Response.StatusCode = 401; await ctx.Response.WriteAsJsonAsync(new { error = "페어링이 필요합니다" }); return; }
                ctx.Items["device"] = dev;
                LastActivity = DateTime.UtcNow;
                if (BootAgent.Blocks(path)) { ctx.Response.StatusCode = 403; await ctx.Response.WriteAsJsonAsync(new { error = "로그인하기 전에는 쓸 수 없는 기능입니다" }); return; }
                // PC 에서 꺼 둔 기능은 막는다
                if (Features.Blocked(path, ctx.Request.Method) is { } off)
                {
                    ctx.Response.StatusCode = 403;
                    await ctx.Response.WriteAsJsonAsync(new { error = $"PC 에서 '{off.Label}' 기능을 꺼 두었습니다. PC 의 TapDeck 창 → 기능 허용에서 켤 수 있습니다.", feature = off.Key });
                    return;
                }
            }
            if (ctx.Items["device"] is PairedDevice live) LiveCalls.Add(ctx, live.Id);
            try { await next(); }
            catch (Exception ex) when (!ctx.Response.HasStarted && !ctx.RequestAborted.IsCancellationRequested)
            {
                ctx.Response.StatusCode = ex is BadHttpRequestException bh ? bh.StatusCode : ex is UnauthorizedAccessException ? 403 : ex is ArgumentException or JsonException or FormatException or InvalidOperationException ? 400 : 500;
                await ctx.Response.WriteAsJsonAsync(new { error = ex.Message });
            }
            finally { LiveCalls.Remove(ctx); }
        });

        app.MapGet("/", () => Results.Text($"TapDeck Host {Version} - 폰/태블릿의 TapDeck 앱으로 연결하세요.", "text/plain; charset=utf-8"));
        // 페어링 전에도 답하므로 어댑터 이름은 빼고, 인터넷에서 물으면 PC 이름 · 안쪽 주소도 알려 주지 않는다 (페어링한 앱은 id 로 알아봄)
        app.MapGet("/api/hello", (HttpContext c) => UpnpMapper.IsPublicClient(c.Connection.RemoteIpAddress)
            ? Results.Json(new { app = "PcLinkHost", version = Version, id = Cfg.HostId, name = "PC", port = Cfg.Port, addrs = Array.Empty<object>() })
            : Results.Json(new { app = "PcLinkHost", version = Version, id = Cfg.HostId, name = Cfg.HostName, port = Cfg.Port, addrs = NetAddrs.ForApp().Select(a => new { a.ip, a.kind }) }));
        ClaNotiNowLab.Map(app);   // 실험실: Claude Code 작업 완료 · 질문 · 사용량 알림 (ClaNotiNowLab.cs)

        // 앱에서 이 PC 를 골라 PIN 입력 창을 열었음 → PC 에 알림 (PIN 과 함께). 응답에는 아무 정보도 담지 않는다
        app.MapPost("/api/pair/hello", async (HttpContext c) =>
        {
            JsonNode body = null;
            try { body = await JsonNode.ParseAsync(c.Request.Body); } catch { }
            if (PairBlocked(c)) return Results.Json(new { error = PairBlockedText }, statusCode: 403);
            ConnectAlerts.Intent((string)body?["device"], c.Connection.RemoteIpAddress?.ToString());
            return Results.Json(new { ok = true });
        });

        app.MapPost("/api/pair", async (HttpContext c) =>
        {
            if (PairBlocked(c)) return Results.Json(new { error = PairBlockedText }, statusCode: 403);
            var body = await JsonNode.ParseAsync(c.Request.Body);
            var (ok, token, error) = Auth.Pair((string)body?["pin"], (string)body?["device"]);
            if (!ok) return Results.Json(new { error }, statusCode: 403);
            return Results.Json(new { token, id = Cfg.HostId, name = Cfg.HostName, version = Version, addrs = NetAddrs.ForApp() });
        });

        app.MapGet("/api/info", () =>
        {
            var (vol, muted) = SafeVolume();
            return Results.Json(new
            {
                id = Cfg.HostId, name = Cfg.HostName, version = Version, ips = Net.LanIPs(), port = Cfg.Port,
                monitors = ScreenStream.Monitors(), encoder = Screen.Encoder, ffmpeg = Screen.Ffmpeg != null,
                replayLite = Replay.Available, renow = ReNowSetup.Status(), volume = vol, muted,
                allowPowerOff = Cfg.AllowPowerOff, allowCommands = Cfg.AllowCommands, macs = Extras.Macs(), theme = Cfg.Theme,
                features = Features.All.ToDictionary(f => f.Key, f => Features.On(f.Key))
            });
        });

        app.MapGet("/api/stats", () => Results.Json(Stats.Snapshot));
        if (DevDry.On) app.MapGet("/api/dev/calls", () => Results.Json(DevDry.Calls()));

        // ── 스트림 덱 ──
        // 여러 덱(프리셋): ?profile=이름 (없으면 기본 PC 공용 덱), ?device=기기 이름 (PC 창에 표시), ?create=1 (없으면 기본 덱을 복사해 만듦)
        static Deck DeckOf(HttpContext c)
        {
            string p = c.Request.Query["profile"]; bool make = c.Request.Query["create"] == "1";
            if (make || DeckStore.Exists(DeckStore.Safe(p))) return DeckStore.Get(p, make);
            c.Response.Headers["X-Shared"] = "1";   // 그 프리셋이 지워짐: 약속한 대로 PC 공용 덱을 쓴다
            return Deck;
        }
        app.MapGet("/api/deck", async (HttpContext c) =>
        {
            var d = DeckOf(c);
            DeckStore.Touch(c.Request.Query["device"], d.Profile, c.Connection.RemoteIpAddress?.ToString());
            c.Response.Headers["X-Rev"] = d.Rev.ToString();   // 이 내용의 번호 (다음에 저장할 때 base 로)
            return Results.Text(await d.LiveJson(), "application/json; charset=utf-8");
        });
        app.MapPut("/api/deck", async (HttpContext c) =>
        {
            using var r = new StreamReader(c.Request.Body, Encoding.UTF8);
            var d = DeckOf(c);
            // base: 이 기기가 고치기 시작한 덱의 번호. 그 뒤 다른 곳에서 고친 것은 합친다 (예전 앱은 보내지 않음 = 그대로 바꿈)
            int merged = d.Replace(await r.ReadToEndAsync(), (string)c.Request.Query["device"] ?? (c.Items["device"] as PairedDevice)?.Name, int.TryParse(c.Request.Query["base"], out int b0) ? b0 : null);
            return Results.Json(new { ok = true, rev = d.Rev, merged });
        });
        app.MapPost("/api/deck/run/{id}", async (HttpContext c, string id, string part, int? value, double? fx, double? fy) =>
        {
            var (message, state, revFrom, rev) = await DeckOf(c).RunButton(id, part, value, fx, fy);
            return Results.Json(new { ok = true, message, state, revFrom, rev });
        });
        app.MapGet("/api/deck/rev", (HttpContext c) => Results.Json(new { rev = DeckOf(c).Rev }));
        app.MapGet("/api/deck/value/{id}", async (HttpContext c, string id) => Results.Json(new { value = await DeckOf(c).Value(id) }));
        app.MapGet("/api/deck/slidervalue", async (string target, string app, string channel) =>
            Results.Json(new { value = await Deck.SliderValue(new JsonObject { ["target"] = target ?? "volume", ["app"] = app ?? "", ["channel"] = channel ?? "desktop" }) }));
        app.MapGet("/api/deck/profiles", () => Results.Json(DeckStore.Status()));
        // 폰의 덱 편집: '설치된 프로그램에서 고르기' 목록
        app.MapGet("/api/deck/installed-apps", async () =>
            Results.Json((await InstalledApps.LoadAsync()).Select(a => new { name = a.Name, path = a.Path, store = a.Store })));
        app.MapPost("/api/deck/profiles", (string op, string name, string from, string to) =>
        {
            switch (op)
            {
                case "create": DeckStore.Create(name, from ?? ""); break;
                case "delete": DeckStore.Delete(name); break;
                case "rename": DeckStore.Rename(name, to); break;
                default: throw new ArgumentException("op: create · delete · rename");
            }
            return Results.Json(DeckStore.Status());
        });
        app.MapGet("/api/foreground", () => Results.Json(PcLink.Deck.Foreground()));
        app.MapPost("/api/action", async (HttpContext c) =>
        {
            var a = await JsonNode.ParseAsync(c.Request.Body);
            // key: 이 기기에만 저장한 덱의 버튼 (흐름을 다시 눌러 멈추고, 마지막 결과를 버튼에 보이게)
            string dev = c.Request.Query["device"], key = c.Request.Query["key"];
            return Results.Json(new { ok = true, message = await Deck.Press(string.IsNullOrEmpty(key) ? null : DeckApi.LocalKey(dev, key), a) });
        });
        DeckApi.Map(app, DeckOf);

        // ── 미디어 · 볼륨 · 전원 ──
        app.MapPost("/api/media/{action}", (string action) => { SystemControl.Media(action); return Results.Json(new { ok = true }); });
        app.MapGet("/api/volume", () => { var (l, m) = SystemControl.GetVolume(); return Results.Json(new { level = l, muted = m }); });
        app.MapPost("/api/volume", (int? level, bool? mute) =>
        {
            SystemControl.SetVolume(level, mute);
            var (l, m) = SystemControl.GetVolume();
            return Results.Json(new { level = l, muted = m });
        });
        app.MapPost("/api/power/{action}", (string action) => Results.Json(new { ok = true, message = SystemControl.Power(action, Cfg) }));
        app.MapGet("/api/gaming", () => Results.Json(SystemControl.GamingStatus(Cfg)));
        app.MapPost("/api/gaming/webui", (string page) => { SystemControl.OpenStreamWebUi(page); return Results.Json(new { ok = true }); });

        // ── 화면 ──
        app.MapGet("/api/screen.jpg", (int? monitor, int? w, int? q) => Results.File(ScreenStream.Jpeg(monitor ?? 0, w ?? 960, q ?? 60), "image/jpeg"));
        app.Map("/ws/screen", async (HttpContext c) =>
        {
            if (!c.WebSockets.IsWebSocketRequest) { c.Response.StatusCode = 400; return; }
            using var ws = await c.WebSockets.AcceptWebSocketAsync();
            int I(string k, int d) => int.TryParse(c.Request.Query[k], out int v) ? v : d;
            long.TryParse(c.Request.Query["hwnd"], out long hwnd);
            await Screen.Serve(ws, I("monitor", 0), hwnd, I("w", 1280), I("h", 0), I("fps", 60), I("kbps", 8000), c.RequestAborted);
        });
        app.MapPost("/api/screen/prewarm", (int? w, int? fps, int? kbps, int? seconds) => Results.Json(new { ok = true, monitors = Screen.Prewarm(w ?? 1280, fps ?? 60, kbps ?? 8000, seconds ?? 30) }));
        app.MapGet("/api/screen/hubs", () => Results.Json(ScreenStream.HubStatus()));
        app.MapGet("/api/stream/options", () => Results.Json(Screen.Options()));
        app.MapGet("/api/resources", () => Results.Json(Resources.Status()));
        app.MapPost("/api/resources", async (HttpContext c) =>
        {
            var o = await c.Request.ReadFromJsonAsync<ResourceOptions>() ?? new ResourceOptions();
            Resources.Set(o); ResourcesChanged?.Invoke();
            return Results.Json(Resources.Status());
        });
        app.MapPost("/api/stream/options", async (HttpContext c) =>
        {
            var o = await System.Text.Json.JsonSerializer.DeserializeAsync<StreamOptions>(c.Request.Body, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new StreamOptions();
            Screen.SetOptions(o); StreamOptionsChanged?.Invoke();
            return Results.Json(Screen.Options());
        });
        // PC 모니터 해상도·주사율 (15초 안에 '유지' 안 하면 되돌림)
        app.MapGet("/api/display/modes", (int monitor) => Results.Json(VirtualDisplay.Modes(monitor)));
        app.MapPost("/api/display/mode", (int monitor, int width, int height, int? hz, int? keep) => Results.Json(VirtualDisplay.SetMonitorMode(monitor, width, height, hz ?? 0, keep ?? 15)));
        app.MapPost("/api/display/keep", () => { VirtualDisplay.KeepMode(); return Results.Json(new { ok = true }); });
        app.MapPost("/api/display/revert", () => { VirtualDisplay.RevertMode("폰/태블릿에서 되돌리기"); return Results.Json(new { ok = true }); });
        // 기능 허용 (태블릿은 보기만, 바꾸기는 PC 창에서만)
        app.MapGet("/api/features", () => Results.Json(Features.Status()));
        app.MapGet("/api/windows", () => Results.Json(ScreenStream.Windows()));

        // ── 가상 모니터 (Virtual Display Driver) ──
        app.MapGet("/api/vdisplay", () => Results.Json(VirtualDisplay.Status()));
        app.MapPost("/api/vdisplay/install", async () => Results.Json(new { ok = true, message = await VirtualDisplay.RunElevated(false) }));
        app.MapPost("/api/vdisplay/uninstall", async () => Results.Json(new { ok = true, message = await VirtualDisplay.RunElevated(true) }));
        app.MapPost("/api/vdisplay/add", async (int width, int height, int? hz) => Results.Json(new { ok = true, display = await VirtualDisplay.Add(width, height, hz ?? 60) }));
        app.MapPost("/api/vdisplay/place", (string name, string pos) => { VirtualDisplay.Place(name, pos); return Results.Json(new { ok = true }); });
        app.MapPost("/api/vdisplay/remove", (string name) => { VirtualDisplay.Remove(name); return Results.Json(new { ok = true }); });
        app.MapPost("/api/vdisplay/killall", () => Results.Json(new { ok = true, removed = VirtualDisplay.KillAll("폰/태블릿에서 모두 끄기") }));
        app.MapGet("/api/vdisplay/policy", () => Results.Json(new { offOnExit = Cfg.VdOffOnExit, idleOffMinutes = Cfg.VdIdleOffMinutes }));
        app.MapPost("/api/vdisplay/policy", (bool? offOnExit, int? idleOffMinutes) =>
        {
            if (offOnExit != null) Cfg.VdOffOnExit = offOnExit.Value;
            if (idleOffMinutes != null) Cfg.VdIdleOffMinutes = Math.Clamp(idleOffMinutes.Value, 0, 600);
            Cfg.Save();
            return Results.Json(new { ok = true, offOnExit = Cfg.VdOffOnExit, idleOffMinutes = Cfg.VdIdleOffMinutes });
        });
        app.MapPost("/api/vdisplay/mode", async (string name, int width, int height, int? hz) => Results.Json(new { ok = true, display = await VirtualDisplay.SetMode(name, width, height, hz ?? 60) }));

        // ── 원격 입력 (WebSocket, JSON 한 줄씩) ──
        app.Map("/ws/input", async (HttpContext c) =>
        {
            if (!c.WebSockets.IsWebSocketRequest) { c.Response.StatusCode = 400; return; }
            // 폰이 말없이 사라지면(Wi-Fi 끊김 · 꺼짐) 몇 초 안에 알아차리고, 누르고 있던 키를 뗀다
            using var ws = await c.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { KeepAliveInterval = TimeSpan.FromSeconds(3), KeepAliveTimeout = TimeSpan.FromSeconds(6) });
            Interlocked.Increment(ref InputClients); var held = new HeldInput();
            var buf = new byte[16 * 1024];
            try
            {
                while (ws.State == WebSocketState.Open)
                {
                    var ms = new MemoryStream();
                    WebSocketReceiveResult r;
                    do { r = await ws.ReceiveAsync(buf, c.RequestAborted); ms.Write(buf, 0, r.Count); if (ms.Length > 1 << 20) throw new WebSocketException("too long"); } while (!r.EndOfMessage);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                    if (!Features.On("input")) { await ws.CloseAsync(WebSocketCloseStatus.PolicyViolation, "input disabled", CancellationToken.None); break; }
                    try { HandleInput(held, JsonNode.Parse(Encoding.UTF8.GetString(ms.ToArray()))); }
                    catch (Exception ex) { Log.Write("입력 처리 오류: " + ex.Message); }
                }
            }
            catch (WebSocketException) { }
            catch (OperationCanceledException) { }
            finally { Interlocked.Decrement(ref InputClients); held.Release(); }
        });
        app.MapPost("/api/input/text", async (HttpContext c) => { var n = await JsonNode.ParseAsync(c.Request.Body); Input.Text((string)n?["text"] ?? ""); return Results.Json(new { ok = true }); });
        app.MapPost("/api/input/keys", async (HttpContext c) => { var n = await JsonNode.ParseAsync(c.Request.Body); Input.Combo((string)n?["keys"] ?? ""); return Results.Json(new { ok = true }); });

        // ── 테마 (PC 창) ──
        app.MapGet("/api/theme", () => Results.Json(new { name = Cfg.Theme, active = ActiveTheme, followSystem = Cfg.ThemeFollowSystem, systemDark = PcLink.UI.Theme.SystemDark(), themes = PcLink.UI.Theme.All.Select(t => t.Name), pairs = PcLink.UI.Theme.Pairs.Select(p => new[] { p.light, p.dark }) }));
        app.MapPost("/api/theme", (string? name, bool? follow) =>
        {
            if (name != null) name = PcLink.UI.Theme.Canon(name);   // 예전 태블릿 앱은 '모던 …' 으로 보냄
            if (name != null && !PcLink.UI.Theme.All.Any(t => t.Name == name)) return Results.Json(new { error = "알 수 없는 테마: " + name, themes = PcLink.UI.Theme.All.Select(t => t.Name) }, statusCode: 400);
            if (name != null) Cfg.Theme = name;
            if (follow != null) Cfg.ThemeFollowSystem = follow.Value;
            Cfg.Save(); ThemeSync.Push(Cfg.Theme, Cfg.ThemeFollowSystem); ThemeChanged?.Invoke(ActiveTheme);
            return Results.Json(new { ok = true, name = Cfg.Theme, active = ActiveTheme, followSystem = Cfg.ThemeFollowSystem });
        });

        // ── 믹서 · 소리 ──
        app.MapGet("/api/mixer", () => Results.Json(Audio.Mixer()));
        app.MapPost("/api/mixer/app", (string id, int? volume, int? delta, bool? mute) => Results.Json(new { ok = true, volume = Audio.SetApp(id, volume, delta, mute) }));
        app.MapPost("/api/mixer/master", (int? volume, bool? mute) => { SystemControl.SetVolume(volume, mute); return Results.Json(new { ok = true }); });
        app.MapPost("/api/mixer/mic", (string id, int? volume, bool? mute) => { Audio.SetMic(id, volume, mute); return Results.Json(new { ok = true }); });
        app.MapPost("/api/mixer/default", (string id, bool? capture) => Results.Json(new { ok = true, name = Audio.SetDefault(id, capture == true) }));
        app.MapGet("/api/mixer/icon", (int pid) => { var b = Audio.Icon(pid); return b == null ? Results.NotFound() : Results.File(b, "image/png"); });
        app.Map("/ws/mixer", async (HttpContext c) =>
        {
            if (!c.WebSockets.IsWebSocketRequest) { c.Response.StatusCode = 400; return; }
            using var ws = await c.WebSockets.AcceptWebSocketAsync();
            await Audio.ServeMixer(ws, c.RequestAborted);
        });
        app.Map("/ws/audio", async (HttpContext c) =>
        {
            if (!c.WebSockets.IsWebSocketRequest) { c.Response.StatusCode = 400; return; }
            using var ws = await c.WebSockets.AcceptWebSocketAsync();
            await Audio.ServeAudio(ws, c.RequestAborted);
        });
        app.MapGet("/api/sounds", () => Results.Json(new { folder = Audio.SoundDir, items = Audio.Sounds() }));
        app.MapPost("/api/sounds/play", (string name, int? volume, string device) => Results.Json(new { ok = true, name = Audio.Play(name, volume ?? 100, device) }));
        app.MapPost("/api/sounds/stop", () => Results.Json(new { ok = true, stopped = Audio.StopAll() }));
        // DeckNow 마이크 (가상 케이블 · 마이크 믹스 · 음성 변조 · 태블릿 스피커)
        app.MapGet("/api/voice", () => Results.Json(VoiceMix.Status()));
        app.MapGet("/api/voice/levels", () => Results.Json(VoiceMix.Levels()));
        app.MapPost("/api/voice", async (HttpContext c) => Results.Json(VoiceMix.Apply(await JsonNode.ParseAsync(c.Request.Body))));
        app.MapPost("/api/voice/cable/install", async () => Results.Json(new { ok = true, message = await VoiceMix.Install(), status = VoiceMix.Status() }));
        app.MapPost("/api/voice/cable/uninstall", async () => Results.Json(new { ok = true, message = await VoiceMix.Uninstall(), status = VoiceMix.Status() }));
        app.MapPost("/api/voice/cable/rename", (bool? restore) => Results.Json(new { ok = true, message = VoiceMix.Rename(restore == true), status = VoiceMix.Status() }));
        app.MapPost("/api/voice/defaults/restore", () => Results.Json(new { ok = true, status = VoiceMix.RestoreDefaults() }));

        // ── 클립보드 · 파일 ──
        app.MapGet("/api/clipboard/seq", () => Results.Json(new { seq = Extras.ClipSeq }));
        app.MapGet("/api/clipboard", (string image) => Results.Json(Extras.ClipboardGet(image == "1")));
        app.MapPost("/api/clipboard", async (HttpContext c) => Results.Json(new { ok = true, seq = Extras.ClipboardSet(await JsonNode.ParseAsync(c.Request.Body)) }));
        app.MapPost("/api/files/upload", async (HttpContext c, string name, string folder) =>
        {
            // 파일은 크기 제한 없이 (다른 요청은 16 MB 까지)
            if (c.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } lim) lim.MaxRequestBodySize = null;
            return Results.Json(await Extras.Receive(c.Request.Body, name, folder, c.Request.ContentLength));
        });
        app.MapGet("/api/files", (string box) => Results.Json(new { inbox = Extras.Inbox, outbox = Extras.Outbox, items = Extras.ListFiles(box ?? "outbox") }));
        app.MapGet("/api/files/get", (string box, string name) => Results.File(Extras.FilePath(box ?? "outbox", name), "application/octet-stream", Path.GetFileName(name), enableRangeProcessing: true));
        app.MapPost("/api/files/delete", (string box, string name) => { Extras.Delete(box ?? "outbox", name); return Results.Json(new { ok = true }); });
        app.MapPost("/api/files/open", (string box) => { Extras.OpenFolder(box ?? "inbox"); return Results.Json(new { ok = true }); });
        app.MapPost("/api/files/sendto", () => { Extras.InstallSendTo(); return Results.Json(new { ok = true }); });
        app.MapGet("/api/wol", () => Results.Json(new { macs = Extras.Macs(), status = Wol.Status() }));
        app.MapPost("/api/wol/setup", async (bool? fastStartupOff) => Results.Json(new { ok = true, message = await Wol.RunSetup(fastStartupOff == true), status = Wol.Status() }));

        // ── 지금 재생 · 라이브 타일 · 알림 ──
        app.MapGet("/api/media/now", async () => Results.Json(await Extras.NowPlaying()));
        app.MapGet("/api/media/art", () => Extras.Art is { } b ? Results.File(b, "image/jpeg") : Results.NotFound());
        app.MapGet("/api/live", async () => Results.Json(await Extras.Live()));
        app.MapGet("/api/notifications", (long? since) => Results.Json(Extras.Notifications(since ?? 0)));

        // ── OBS · 매크로 녹화 ──
        app.MapGet("/api/obs", async () => Results.Json(await Obs.Info()));
        app.MapPost("/api/obs/config", (string url, string password) => { if (!string.IsNullOrWhiteSpace(url)) Cfg.ObsUrl = url; if (password != null) Cfg.ObsPassword = password; Cfg.Save(); return Results.Json(new { ok = true }); });
        app.MapPost("/api/macro/record/start", () => { Extras.RecordStart(); return Results.Json(new { ok = true }); });
        app.MapPost("/api/macro/record/stop", () => Results.Json(new { ok = true, steps = Extras.RecordStop() }));

        // ── Now 앱 연동 (NowApps.cs) ──
        app.MapGet("/api/now", () => Results.Json(NowApps.Status()));
        app.MapPost("/api/now/run", async (HttpContext c) =>
        {
            var a = await JsonNode.ParseAsync(c.Request.Body);
            if (DevDry.Skip("now " + a?.ToJsonString())) return Results.Json(new { id = "", title = "dry", done = true, ok = true, output = "dry" });
            return Results.Json((await NowApps.Start(a, TimeSpan.FromSeconds(3))).View());
        });
        app.MapGet("/api/now/job/{id}", (string id) => Results.Json(NowApps.Get(id).View()));
        app.MapPost("/api/now/deckpage", async (HttpContext c, bool? local) =>
        {
            if (local != true) return Results.Json(new { ok = true, added = NowApps.AddDeckPage(DeckOf(c)) });
            var doc = await JsonNode.ParseAsync(c.Request.Body);   // 폰에만 저장한 덱: 받은 덱에 넣어 돌려줌
            int n = NowApps.AddDeckPage(doc);
            return Results.Json(new { ok = true, added = n, deck = doc });
        });

        // ── ReNow 설치 상태 · 실행 · 설치(PC 화면에서 확인받음) ──
        app.MapGet("/api/renow", () => Results.Json(ReNowSetup.Status()));
        app.MapPost("/api/renow/launch", () =>
        {
            try { ReNowSetup.Launch(); return Results.Json(new { ok = true, message = "PC 에서 Rewynd 를 실행했습니다" }); }
            catch (Exception ex) { return Results.Json(new { ok = false, message = ex.Message }); }
        });
        app.MapPost("/api/renow/install", () =>
        {
            // 예전 폰 앱의 'PC 에 설치' 단추: 이제 같이 설치하지 않음
            return Results.Json(new { ok = false, message = "Rewynd 는 따로 설치하는 앱입니다. PC 에서 Rewynd 를 설치하면 자동으로 연결됩니다" });
        });
        // ── ReNow 중계 ──
        // 태블릿 재생용 1280x720·30fps 미리보기 (잘림 없이 검은 띠). POST = 준비만 (오래 걸릴 수 있음), GET = 파일 (구간 이동 가능)
        app.MapPost("/api/replay/clips/{id}/preview", async (HttpContext c, string id) =>
        {
            var path = await ClipPreview.Ensure(id, c.RequestAborted);
            return Results.Json(new { ok = true, width = ClipPreview.Width, height = ClipPreview.Height, fps = ClipPreview.Fps, size = new FileInfo(path).Length });
        });
        app.MapGet("/api/replay/clips/{id}/preview", async (HttpContext c, string id) =>
            Results.File(await ClipPreview.Ensure(id, c.RequestAborted), "video/mp4", enableRangeProcessing: true));
        app.Map("/api/replay/{**rest}", (HttpContext c, string rest) => Replay.Forward(c, rest ?? ""));

        app.StartAsync().GetAwaiter().GetResult();
        _web = app;
    }

    /// <summary>트레이 풍선 알림 (HostWindow 가 연결)</summary>
    public static Action<string, string, Action> Notifier;
    public static Action<string> ThemeChanged;
    public static Action ResourcesChanged;
    /// <summary>시작 방식 등록 이름 · 인자</summary>
    /// <summary>GitHub 저장소: 늘 이 주소 (업데이트 확인 · GitHub 버튼)</summary>
    public const string BuiltInGitHubRepo = UpdateCheck.RepoUrl;
    /// <summary>개발용 스크린샷: 처음 실행이어도 초기 설정 창을 띄우지 않음</summary>
    public static bool NoFirstRunUi;
    public static string GitHubRepo
    {
        get
        {
            return BuiltInGitHubRepo;
        }
    }

    /// <summary>같은 인자로 다시 실행 (창을 띄움 · 이전 프로세스가 끝나면 시작)</summary>
    public static void StartAgain()
    {
        var a = Environment.GetCommandLineArgs().Skip(1).ToList();
        for (int i = a.IndexOf("--wait-pid"); i >= 0; i = a.IndexOf("--wait-pid")) a.RemoveRange(i, Math.Min(2, a.Count - i));
        a.Remove("--tray");
        a.Add("--wait-pid"); a.Add(Environment.ProcessId.ToString());
        var psi = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        foreach (var x in a) psi.ArgumentList.Add(x);
        System.Diagnostics.Process.Start(psi);
    }

    public static string StartupName => AppName + Profile;
    /// <summary>이미 실행 중인 DeckNow 창을 앞으로 (두 번째 실행에서 '열기')</summary>
    public static string ShowEventName => "Local\\TapDeck.Show" + Profile;
    static void ShowExisting()
    {
        try { EventWaitHandle.OpenExisting(ShowEventName).Set(); }
        catch { I18n.Box("실행 중인 TapDeck 을 열지 못했습니다 (관리자 권한으로 실행 중일 수 있음).\n작업 표시줄 오른쪽 트레이 아이콘을 확인하세요.", "TapDeck", MessageBoxButtons.OK, MessageBoxIcon.Information); }
    }
    public static string StartupArgs => "--tray" + (Profile.Length > 1 ? " --profile " + Profile.Substring(1) : "");
    /// <summary>실제로 쓰는 테마: 자동 따라가기가 켜져 있으면 Windows 앱 모드에 맞는 짝 (기본·라이트·모던·리퀴드·오픈소스 의 밝은↔다크)</summary>
    public static string ActiveTheme => Cfg.ThemeFollowSystem ? PcLink.UI.Theme.ForSystem(Cfg.Theme, PcLink.UI.Theme.SystemDark()) : Cfg.Theme;
    public static void Notify(string title, string text, Action onClick = null) { if (DevDry.Skip($"notify {title} | {text}")) return; try { Notifier?.Invoke(title, text, onClick); } catch { } }

    static (int, bool) SafeVolume() { try { return SystemControl.GetVolume(); } catch { return (-1, false); } }

    /// <summary>
    /// 입력 메시지: {t:"m",dx,dy} 상대 이동 · {t:"a",x,y,mon} 절대(0..1) · {t:"b",b:"left|right|middle",a:"click|down|up|double"}
    /// {t:"s",dy,dx} 스크롤(120=한 칸) · {t:"k",keys:"ctrl+c"} · {t:"kd"/"ku",key} · {t:"txt",text}
    /// </summary>
    static void HandleInput(HeldInput held, JsonNode n)
    {
        if (n == null) return;
        switch ((string)n["t"])
        {
            case "m": Input.MoveBy((int)Math.Round((double?)n["dx"] ?? 0), (int)Math.Round((double?)n["dy"] ?? 0)); break;
            case "a":
                var mon = n["win"] != null && (long)n["win"] != 0 ? ScreenStream.WindowRect((long)n["win"])
                        : n["mon"] != null ? ScreenStream.MonitorRect((int)n["mon"]) : (System.Drawing.Rectangle?)null;
                Input.MoveTo((double?)n["x"] ?? 0, (double?)n["y"] ?? 0, mon);
                break;
            case "b": held.Button((string)n["b"] ?? "left", (string)n["a"] ?? "click"); break;
            case "s":
                if (n["dy"] != null) Input.Scroll((int)(double)n["dy"]);
                if (n["dx"] != null) Input.Scroll((int)(double)n["dx"], true);
                break;
            case "k": Input.Combo((string)n["keys"]); break;
            case "kd": held.Key(Input.Known((string)n["key"]), true); break;
            case "ku": held.Key(Input.Known((string)n["key"]), false); break;
            case "txt": Input.Text((string)n["text"] ?? ""); break;
        }
    }
}

/// <summary>UDP 48100 으로 "PCLINK_DISCOVER" 가 오면 호스트 정보를 답한다 (태블릿 앱이 LAN 브로드캐스트로 찾음)</summary>
public static class Discovery
{
    static UdpClient _udp;
    public static void Start(HostConfig cfg)
    {
        try
        {
            _udp = new UdpClient(new IPEndPoint(IPAddress.Any, cfg.DiscoveryPort)) { EnableBroadcast = true };
            Task.Run(async () =>
            {
                while (_udp != null)
                {
                    try
                    {
                        var r = await _udp.ReceiveAsync();
                        if (Encoding.UTF8.GetString(r.Buffer).Trim() != "PCLINK_DISCOVER") continue;
                        var reply = JsonSerializer.SerializeToUtf8Bytes(new { app = "PcLinkHost", id = cfg.HostId, name = cfg.HostName, port = cfg.Port, version = Program.Version });
                        await _udp.SendAsync(reply, reply.Length, r.RemoteEndPoint);
                    }
                    catch (ObjectDisposedException) { break; }
                    catch (Exception ex) { Log.Write("검색 응답 오류: " + ex.Message); await Task.Delay(500); }
                }
            });
        }
        catch (Exception ex) { Log.Write($"검색 포트 {cfg.DiscoveryPort} 열기 실패: " + ex.Message); }
    }
    public static void Stop() { try { _udp?.Dispose(); } catch { } _udp = null; }
}
