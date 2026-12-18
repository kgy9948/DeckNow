using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security;
using System.Text;
using System.Xml.Linq;

namespace PcLink;

/// <summary>
/// UPnP IGD (공유기) 포트 열기의 바탕: SSDP 로 공유기 찾기 · 설명 XML 읽기 · SOAP (AddPortMapping · DeletePortMapping ·
/// GetSpecificPortMappingEntry · GetExternalIPAddress) · 매핑 규칙 (UpnpMapper).
/// 화면 · 설정 · Program 에 기대지 않는다 (가짜 공유기로 따로 시험할 수 있게). 켜고 끄기 · 주기적 갱신은 Upnp.cs.
/// </summary>
public sealed record UpnpMapping(int ExternalPort, string Protocol, int InternalPort, string InternalClient, bool Enabled, string Description, int LeaseSeconds);

public sealed class UpnpException : Exception
{
    /// <summary>UPnP 오류 번호 (714 매핑 없음 · 718 다른 매핑과 겹침 · 725 기한 없는 매핑만 · 0 = 통신 오류)</summary>
    public int Code { get; }
    public UpnpException(int code, string message) : base(message) { Code = code; }
}

/// <summary>공유기 한 대 (WANIPConnection / WANPPPConnection 서비스)</summary>
public interface IUpnpGateway
{
    /// <summary>화면에 보일 공유기 이름</summary>
    string Name { get; }
    /// <summary>이 PC 가 공유기에 닿는 주소 (매핑의 내부 주소)</summary>
    string LocalIp { get; }
    string ExternalIp();
    /// <summary>외부 포트의 매핑 (없으면 null · 공유기가 이 기능을 모르면 UpnpException)</summary>
    UpnpMapping Get(int externalPort, string protocol);
    void Add(UpnpMapping m);
    void Delete(int externalPort, string protocol);
}

/// <summary>한 번 맞춰 본 결과</summary>
public sealed class UpnpResult
{
    public List<UpnpMapping> Mapped { get; } = new();
    public List<string> Errors { get; } = new();
    /// <summary>공유기가 기한 없는 매핑만 받아 기한 0 으로 열었음</summary>
    public bool Permanent { get; set; }
    public bool Ok => Errors.Count == 0;
}

/// <summary>매핑 규칙 — 다른 기기의 매핑은 절대 덮거나 지우지 않는다</summary>
public static class UpnpMapper
{
    public const string Tcp = "TCP";

    /// <summary>
    /// 포트들을 이 PC 로 열거나 기한을 늘린다. ourClients: 예전에 DeckNow 가 이 PC 로 열었던 내부 주소 (DHCP 로 주소가 바뀐 경우 옛 매핑을 바꿔 씀).
    /// </summary>
    public static UpnpResult Ensure(IUpnpGateway gw, IEnumerable<int> ports, string desc, int lease, ICollection<string> ourClients)
    {
        var r = new UpnpResult();
        string me = gw.LocalIp;
        foreach (int port in ports.Distinct())
        {
            UpnpMapping cur = null;
            try { cur = gw.Get(port, Tcp); }
            catch (UpnpException) { }   // 조회를 모르는 공유기: 바로 Add (겹치면 718 로 거절됨)
            if (cur != null && !(cur.InternalClient == me && cur.InternalPort == port))
            {
                bool ours = cur.Description == desc && (ourClients?.Contains(cur.InternalClient) == true || cur.InternalClient == me);
                if (!ours)
                {
                    r.Errors.Add($"공유기의 외부 포트 {port} 를 다른 기기({cur.InternalClient}:{cur.InternalPort} · '{cur.Description}')가 이미 쓰고 있어 열지 않았습니다");
                    continue;
                }
                // 예전 주소로 열어 둔 DeckNow 매핑 → 지우고 지금 주소로
                try { gw.Delete(port, Tcp); } catch (UpnpException ex) when (ex.Code == 714) { }
            }
            var m = new UpnpMapping(port, Tcp, port, me, true, desc, r.Permanent ? 0 : lease);
            try { gw.Add(m); }
            catch (UpnpException ex) when (ex.Code == 725 && m.LeaseSeconds != 0)
            {
                // IGD v1 일부: 기한 없는 매핑만 받음
                m = m with { LeaseSeconds = 0 };
                try { gw.Add(m); r.Permanent = true; }
                catch (UpnpException ex2) { r.Errors.Add(AddError(port, ex2)); continue; }
            }
            catch (UpnpException ex) { r.Errors.Add(AddError(port, ex)); continue; }
            r.Mapped.Add(m);
        }
        return r;
    }

    static string AddError(int port, UpnpException ex) => ex.Code switch
    {
        718 => $"공유기의 외부 포트 {port} 를 다른 매핑이 쓰고 있어 열지 못했습니다",
        606 or 401 => $"공유기가 포트 {port} 열기를 거절했습니다 (공유기 설정에서 UPnP 가 읽기 전용이거나 꺼져 있음)",
        _ => $"포트 {port} 를 열지 못했습니다: {ex.Message}"
    };

    /// <summary>DeckNow 가 연 매핑만 지운다 (설명이 같고 내부 주소가 이 PC · 예전 이 PC 주소일 때). 돌려주는 값: 지운 개수</summary>
    public static int Remove(IUpnpGateway gw, IEnumerable<int> ports, string desc, ICollection<string> ourClients, List<string> errors = null)
    {
        int n = 0;
        string me = gw.LocalIp;
        foreach (int port in ports.Distinct())
        {
            UpnpMapping cur;
            try { cur = gw.Get(port, Tcp); }
            catch (UpnpException ex)
            {
                // 조회를 모르는 공유기: 우리가 열었다고 적어 둔 포트만 지운다 (ourClients 가 있으면 = 기록이 있음)
                if (ourClients == null || ourClients.Count == 0) { errors?.Add($"포트 {port}: {ex.Message}"); continue; }
                cur = new UpnpMapping(port, Tcp, port, me, true, desc, 0);
            }
            if (cur == null) continue;
            bool ours = cur.Description == desc && (cur.InternalClient == me || ourClients?.Contains(cur.InternalClient) == true);
            if (!ours) continue;   // 다른 기기 · 다른 프로그램의 매핑은 그대로
            try { gw.Delete(port, Tcp); n++; }
            catch (UpnpException ex) when (ex.Code == 714) { }
            catch (UpnpException ex) { errors?.Add($"포트 {port}: {ex.Message}"); }
        }
        return n;
    }

    /// <summary>공유기 바깥 주소가 사설 · CGNAT 대역 (이중 공유기 · 통신사 공유 IP → 인터넷에서 닿지 않음)</summary>
    public static bool IsPrivate(string ip)
    {
        if (!IPAddress.TryParse(ip ?? "", out var a) || a.AddressFamily != AddressFamily.InterNetwork) return true;
        var b = a.GetAddressBytes();
        return b[0] == 10 || b[0] == 127 || b[0] == 0 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168)
            || (b[0] == 100 && (b[1] & 0xC0) == 64) || (b[0] == 169 && b[1] == 254);
    }

    /// <summary>요청이 인터넷(공인 주소)에서 왔는지 — LAN · 이 PC · VPN(100.64/10) · 링크 로컬은 아님</summary>
    public static bool IsPublicClient(IPAddress a)
    {
        if (a == null) return false;
        if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
        if (IPAddress.IsLoopback(a)) return false;
        if (a.AddressFamily == AddressFamily.InterNetworkV6)
            return !(a.IsIPv6LinkLocal || a.IsIPv6SiteLocal || a.IsIPv6UniqueLocal);
        return !IsPrivate(a.ToString());
    }
}

/// <summary>SOAP 로 말하는 진짜 공유기 (가짜 공유기 시험도 이것으로: 주소만 다름)</summary>
public sealed class SoapGateway : IUpnpGateway
{
    public string Location { get; }
    public string ControlUrl { get; }
    public string ServiceType { get; }
    public string Name { get; }
    public string LocalIp { get; }

    static readonly HttpClient Http = new(new SocketsHttpHandler { UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(3) }) { Timeout = TimeSpan.FromSeconds(6) };

    public SoapGateway(string location, string controlUrl, string serviceType, string name, string localIp)
    { Location = location; ControlUrl = controlUrl; ServiceType = serviceType; Name = name; LocalIp = localIp; }

    public string ExternalIp() => Val(Call("GetExternalIPAddress", new()), "NewExternalIPAddress");

    public UpnpMapping Get(int externalPort, string protocol)
    {
        XDocument x;
        try
        {
            x = Call("GetSpecificPortMappingEntry", new() { ["NewRemoteHost"] = "", ["NewExternalPort"] = externalPort.ToString(), ["NewProtocol"] = protocol });
        }
        catch (UpnpException ex) when (ex.Code == 714) { return null; }
        return new UpnpMapping(externalPort, protocol, int.TryParse(Val(x, "NewInternalPort"), out int ip) ? ip : 0, Val(x, "NewInternalClient") ?? "",
            Val(x, "NewEnabled") is "1" or "true", Val(x, "NewPortMappingDescription") ?? "", int.TryParse(Val(x, "NewLeaseDuration"), out int l) ? l : 0);
    }

    public void Add(UpnpMapping m) => Call("AddPortMapping", new()
    {
        ["NewRemoteHost"] = "", ["NewExternalPort"] = m.ExternalPort.ToString(), ["NewProtocol"] = m.Protocol,
        ["NewInternalPort"] = m.InternalPort.ToString(), ["NewInternalClient"] = m.InternalClient, ["NewEnabled"] = m.Enabled ? "1" : "0",
        ["NewPortMappingDescription"] = m.Description, ["NewLeaseDuration"] = m.LeaseSeconds.ToString()
    });

    public void Delete(int externalPort, string protocol) => Call("DeletePortMapping", new()
    { ["NewRemoteHost"] = "", ["NewExternalPort"] = externalPort.ToString(), ["NewProtocol"] = protocol });

    /// <summary>읽기 전용: 공유기의 n 번째 매핑 (목록 보기 · 시험용). 없으면 null</summary>
    public UpnpMapping GetByIndex(int index)
    {
        XDocument x;
        try { x = Call("GetGenericPortMappingEntry", new() { ["NewPortMappingIndex"] = index.ToString() }); }
        catch (UpnpException ex) when (ex.Code is 713 or 714 or 402 or 501) { return null; }
        return new UpnpMapping(int.TryParse(Val(x, "NewExternalPort"), out int ep) ? ep : 0, Val(x, "NewProtocol") ?? "",
            int.TryParse(Val(x, "NewInternalPort"), out int ip) ? ip : 0, Val(x, "NewInternalClient") ?? "",
            Val(x, "NewEnabled") is "1" or "true", Val(x, "NewPortMappingDescription") ?? "", int.TryParse(Val(x, "NewLeaseDuration"), out int l) ? l : 0);
    }

    static string Val(XDocument x, string name) => x.Descendants().FirstOrDefault(e => e.Name.LocalName == name)?.Value;

    XDocument Call(string action, Dictionary<string, string> args)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body>");
        sb.Append("<u:").Append(action).Append(" xmlns:u=\"").Append(ServiceType).Append("\">");
        foreach (var (k, v) in args) sb.Append('<').Append(k).Append('>').Append(SecurityElement.Escape(v)).Append("</").Append(k).Append('>');
        sb.Append("</u:").Append(action).Append("></s:Body></s:Envelope>");
        using var req = new HttpRequestMessage(HttpMethod.Post, ControlUrl) { Content = new StringContent(sb.ToString(), new UTF8Encoding(false)) };
        req.Content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse("text/xml; charset=\"utf-8\"");
        req.Headers.TryAddWithoutValidation("SOAPAction", $"\"{ServiceType}#{action}\"");
        req.Headers.ConnectionClose = true;
        HttpResponseMessage res;
        string body;
        try
        {
            res = Http.Send(req);
            using var s = res.Content.ReadAsStream();
            using var rd = new StreamReader(s, Encoding.UTF8);
            body = rd.ReadToEnd();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or SocketException)
        {
            throw new UpnpException(0, "공유기와 통신하지 못했습니다: " + ex.Message);
        }
        XDocument x = null;
        try { x = XDocument.Parse(body); } catch { }
        if (!res.IsSuccessStatusCode || x == null || x.Descendants().Any(e => e.Name.LocalName == "Fault"))
        {
            string code = x == null ? null : Val(x, "errorCode"), desc = x == null ? null : Val(x, "errorDescription");
            int c = int.TryParse(code, out int ci) ? ci : 0;
            throw new UpnpException(c == 0 && !res.IsSuccessStatusCode ? (int)res.StatusCode : c,
                $"{action}: {(c != 0 ? c + " " : "")}{desc ?? ("HTTP " + (int)res.StatusCode)}".Trim());
        }
        return x;
    }
}

/// <summary>SSDP 로 공유기 찾기 + 설명 XML 에서 WANIPConnection / WANPPPConnection 서비스 고르기</summary>
public static class UpnpDiscovery
{
    static readonly string[] Targets =
    {
        "urn:schemas-upnp-org:device:InternetGatewayDevice:1", "urn:schemas-upnp-org:device:InternetGatewayDevice:2",
        "urn:schemas-upnp-org:service:WANIPConnection:1", "urn:schemas-upnp-org:service:WANIPConnection:2",
        "urn:schemas-upnp-org:service:WANPPPConnection:1",
    };
    static readonly HttpClient Http = new(new SocketsHttpHandler { UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(3) }) { Timeout = TimeSpan.FromSeconds(5) };

    /// <summary>기본 게이트웨이가 있는 어댑터의 IPv4 주소 (SSDP 를 보낼 곳)</summary>
    public static List<IPAddress> LanAddresses()
    {
        var list = new List<IPAddress>();
        try
        {
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var p = n.GetIPProperties();
                if (!p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))) continue;
                foreach (var u in p.UnicastAddresses)
                    if (u.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(u.Address)) list.Add(u.Address);
            }
        }
        catch { }
        return list;
    }

    /// <summary>M-SEARCH 를 보내 응답한 장치의 (LOCATION, 받은 로컬 주소) 목록. target 을 주면 그 주소로 (시험용 가짜 공유기)</summary>
    public static List<(string location, string localIp)> Search(IEnumerable<IPAddress> locals, int timeoutMs = 2500, IPEndPoint target = null)
    {
        target ??= new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900);
        var found = new List<(string, string)>();
        var socks = new List<(UdpClient u, IPAddress local)>();
        try
        {
            foreach (var local in locals)
            {
                try
                {
                    var u = new UdpClient(new IPEndPoint(local, 0));
                    u.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 2);
                    foreach (var st in Targets)
                    {
                        var msg = Encoding.ASCII.GetBytes($"M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: {st}\r\n\r\n");
                        u.Send(msg, msg.Length, target);
                    }
                    socks.Add((u, local));
                }
                catch { }
            }
            var end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < end && socks.Count > 0)
            {
                bool any = false;
                foreach (var (u, local) in socks)
                {
                    while (u.Available > 0)
                    {
                        any = true;
                        IPEndPoint from = null;
                        byte[] b;
                        try { b = u.Receive(ref from); } catch { break; }
                        string loc = Header(Encoding.ASCII.GetString(b), "LOCATION");
                        if (loc != null && Uri.TryCreate(loc, UriKind.Absolute, out var uri) && uri.Scheme == "http" && !found.Any(f => f.Item1 == loc))
                            found.Add((loc, local.ToString()));
                    }
                }
                if (!any) Thread.Sleep(50);
                // 하나라도 찾았으면 조금만 더 기다린다
                if (found.Count > 0 && DateTime.UtcNow < end) end = DateTime.UtcNow.AddMilliseconds(Math.Min(400, (end - DateTime.UtcNow).TotalMilliseconds));
            }
        }
        finally { foreach (var (u, _) in socks) u.Dispose(); }
        return found;
    }

    static string Header(string resp, string name)
    {
        foreach (var line in resp.Split("\r\n"))
        {
            int c = line.IndexOf(':');
            if (c > 0 && line[..c].Trim().Equals(name, StringComparison.OrdinalIgnoreCase)) return line[(c + 1)..].Trim();
        }
        return null;
    }

    /// <summary>설명 XML 을 읽어 포트 매핑 서비스를 고른다 (WANIPConnection 먼저, 없으면 WANPPPConnection)</summary>
    public static SoapGateway FromDescription(string location, string xml, string localIp)
    {
        var x = XDocument.Parse(xml);
        string L(XElement e, string n) => e.Elements().FirstOrDefault(c => c.Name.LocalName == n)?.Value?.Trim();
        var root = x.Root;
        string urlBase = L(root, "URLBase");
        var dev = root.Elements().FirstOrDefault(e => e.Name.LocalName == "device");
        string name = dev == null ? "" : string.Join(" ", new[] { L(dev, "friendlyName") }.Where(s => !string.IsNullOrEmpty(s)));
        if (string.IsNullOrEmpty(name) && dev != null) name = L(dev, "modelName") ?? "";
        var services = x.Descendants().Where(e => e.Name.LocalName == "service")
            .Select(s => (type: L(s, "serviceType") ?? "", ctl: L(s, "controlURL") ?? ""))
            .Where(s => s.ctl.Length > 0 && (s.type.Contains(":WANIPConnection:") || s.type.Contains(":WANPPPConnection:")))
            .OrderBy(s => s.type.Contains(":WANIPConnection:") ? 0 : 1).ToList();
        if (services.Count == 0) return null;
        var baseUri = new Uri(string.IsNullOrEmpty(urlBase) ? location : urlBase);
        var s0 = services[0];
        var ctl = new Uri(baseUri, s0.ctl).ToString();
        return new SoapGateway(location, ctl, s0.type, string.IsNullOrWhiteSpace(name) ? new Uri(location).Host : name, localIp);
    }

    /// <summary>공유기 찾기: 처음으로 바깥 주소를 알려 주는 서비스. 못 찾으면 null</summary>
    public static SoapGateway Find(int timeoutMs = 2500, IPEndPoint target = null, IEnumerable<IPAddress> locals = null)
    {
        foreach (var (loc, local) in Search(locals ?? LanAddresses(), timeoutMs, target))
        {
            try
            {
                var gw = FromDescription(loc, Http.GetStringAsync(loc).GetAwaiter().GetResult(), local);
                if (gw == null) continue;
                try { gw.ExternalIp(); } catch (UpnpException ex) when (ex.Code == 0) { continue; }
                return gw;
            }
            catch { }
        }
        return null;
    }

    /// <summary>기록해 둔 공유기 주소로 바로 (찾기 없이) — 설명 XML 을 다시 읽어 확인</summary>
    public static SoapGateway FromLocation(string location, string localIp)
    {
        try { return FromDescription(location, Http.GetStringAsync(location).GetAwaiter().GetResult(), localIp); }
        catch { return null; }
    }
}
