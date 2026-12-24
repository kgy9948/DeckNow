// 명령줄: DeckNow.exe status | profile list  (--json 이면 한 줄 JSON). 켜져 있는 DeckNow 에게 묻고 창 없이 끝남
//   기기 이름은 개수와 나란히 (읽는 쪽이 이름 없이 개수만 보여 줄 수 있게). 주소 · 토큰은 알려 주지 않음
// 포트 알림: 다른 앱이 이 PC 의 포트가 무엇인지 알 수 있게 (NowKit/PORTS.md)
using NamuLabs;
using NowKit;

namespace PcLink;

static class Commands
{
    static string PipeApp => "TapDeck" + Program.Profile;

    public static int Handle(string[] args)
    {
        if (!CmdPipe.IsCommand(args, "status", "profile")) return -1;
        var a = args.ToList(); int i = a.IndexOf("--profile");
        if (i > 0 && i + 1 < a.Count) { Program.Profile = "-" + new string(a[i + 1].Where(char.IsLetterOrDigit).ToArray()); a.RemoveRange(i, 2); }
        I18n.Init(InstanceGuard.LanguageFrom(Path.Combine(HostConfig.Dir, "config.json")));
        return CmdPipe.Run(PipeApp, a.ToArray(), Program.Version, !I18n.En, 8000, "TapDeck");
    }

    public static void Start()
    {
        if (BootAgent.IsAgent) return;   // 잠금 화면 에이전트(SYSTEM)는 사용자 폴더에 쓰지 않음
        CmdPipe.Serve(PipeApp, Answer, Log.Write);
        if (Program.DevLocal) PortFile.UseFolder(Path.Combine(HostConfig.Dir, "ports"));   // 시험용
        PortFile.Write(new PortApp
        {
            Id = "tapdeck", Name = "TapDeck", Version = Program.Version,
            Ports =
            {
                new PortInfo { Port = Program.Cfg.Port, Purpose = "폰 · 태블릿 연결", PurposeEn = "Phone and tablet connection" },
                new PortInfo { Port = Program.Cfg.DiscoveryPort, Proto = "udp", Purpose = "주변 기기 찾기", PurposeEn = "Find nearby devices" }
            }
        });
    }
    public static void Stop() { if (BootAgent.IsAgent) return; CmdPipe.Stop(); PortFile.Remove("tapdeck"); }

    static Dictionary<string, object> Answer(string[] a)
    {
        var devs = DeckStore.Devices();
        switch (string.Join(" ", a))
        {
            case "status":
                var last = devs.OrderByDescending(d => d.At).FirstOrDefault();   // 프리셋은 기기마다 고름: 가장 최근에 쓴 기기의 것
                return CmdPipe.Ok("version", Program.Version, "running", true, "devices", devs.Count, "names", devs.Select(d => d.Device).ToList(),
                    "profile", last == null ? null : I18n.T(DeckStore.Label(last.Profile)), "paired", Program.Cfg.Devices.Count,
                    "screenViewers", ScreenStream.ActiveViewers, "inputs", Program.InputClients, "port", Program.Cfg.Port);
            case "profile list":
                var names = DeckStore.Names();
                return CmdPipe.Ok("count", names.Count, "list", names.Select(n => new Dictionary<string, object> { ["id"] = n, ["label"] = I18n.T(DeckStore.Label(n)), ["devices"] = devs.Count(d => d.Profile.Equals(n, StringComparison.OrdinalIgnoreCase)) }).ToList());
        }
        return null;
    }
}
