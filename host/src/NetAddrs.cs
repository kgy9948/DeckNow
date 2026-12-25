using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace PcLink;

/// <summary>
/// 이 PC 에 접속할 수 있는 IPv4 주소들 (공유기 LAN · Tailscale/ZeroTier 같은 VPN).
/// 태블릿 앱이 저장해 두었다가, 지금 주소로 안 되면 다른 주소로 자동 전환한다 (집 밖에서는 VPN 주소).
/// </summary>
public static class NetAddrs
{
    public sealed record Addr(string ip, string kind, string name);

    static readonly string[] VpnWords = { "Tailscale", "ZeroTier", "WireGuard", "Hamachi", "OpenVPN", "TAP-Windows", "Radmin", "NetBird", "Twingate" };

    /// <summary>100.64.0.0/10 (CGNAT — Tailscale 기본 대역)</summary>
    static bool IsCgnat(IPAddress a) { var b = a.GetAddressBytes(); return b[0] == 100 && (b[1] & 0xC0) == 64; }

    public static List<Addr> All()
    {
        if (Program.DevLocal) return new() { new("192.168.0.10", "lan", "Ethernet"), new("100.64.0.10", "vpn", "Tailscale") };   // 시험 · 스크린샷에 진짜 주소가 나오지 않게
        var list = new List<Addr>();
        try
        {
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                bool vpnName = VpnWords.Any(w => n.Description.Contains(w, StringComparison.OrdinalIgnoreCase) || n.Name.Contains(w, StringComparison.OrdinalIgnoreCase));
                // Hyper-V · WSL · VirtualBox 같은 PC 안쪽 가상 어댑터는 태블릿이 닿을 수 없음
                if (!vpnName && (n.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase) || n.Description.Contains("VirtualBox", StringComparison.OrdinalIgnoreCase)
                                 || n.Description.Contains("VMware", StringComparison.OrdinalIgnoreCase) || n.Name.StartsWith("vEthernet", StringComparison.OrdinalIgnoreCase))) continue;
                foreach (var u in n.GetIPProperties().UnicastAddresses)
                {
                    var a = u.Address;
                    if (a.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(a)) continue;
                    var b = a.GetAddressBytes();
                    if (b[0] == 169 && b[1] == 254) continue;   // 자동 할당(연결 안 됨)
                    bool vpn = vpnName || IsCgnat(a) || n.NetworkInterfaceType is NetworkInterfaceType.Ppp or NetworkInterfaceType.Tunnel;
                    list.Add(new Addr(a.ToString(), vpn ? "vpn" : "lan", n.Name));
                }
            }
        }
        catch { }
        // LAN 먼저 (기본 게이트웨이가 있는 어댑터가 앞)
        return list.OrderBy(x => x.kind == "lan" ? 0 : 1).ToList();
    }

    /// <summary>
    /// 폰 · 태블릿에 알려 줄 주소: All() + UPnP 로 공유기 포트를 열어 둔 동안은 공유기 바깥 주소 (kind "wan").
    /// 앱은 LAN → VPN → 나머지 순으로 시도하므로 집에서는 그대로 LAN, 밖에서는 바깥 주소로 바뀐다.
    /// </summary>
    public static List<Addr> ForApp()
    {
        var list = All();
        string wan = Upnp.ActiveExternalIp;
        if (wan != null && !list.Any(a => a.ip == wan)) list.Add(new Addr(wan, "wan", "UPnP"));
        return list;
    }

    /// <summary>Tailscale 등 VPN 주소 (없으면 null)</summary>
    public static string Vpn => All().FirstOrDefault(x => x.kind == "vpn")?.ip;
}
