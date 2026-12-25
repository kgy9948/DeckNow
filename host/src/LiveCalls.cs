using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Http;

namespace PcLink;

/// <summary>지금 붙어 있는 요청 · WebSocket (리모컨 · 화면 · 소리 · 파일). 페어링을 지우거나 기능을 끄면 그 자리에서 끊는다</summary>
public static class LiveCalls
{
    static readonly ConcurrentDictionary<HttpContext, string> _now = new();
    public static void Add(HttpContext c, string deviceId) => _now[c] = deviceId;
    public static void Remove(HttpContext c) => _now.TryRemove(c, out _);
    public static void Drop(string deviceId) { foreach (var (c, id) in _now) if (id == deviceId) Abort(c); }
    /// <summary>꺼진 기능의 오래 붙어 있는 연결</summary>
    public static void DropBlocked() { foreach (var (c, _) in _now) if (c.WebSockets.IsWebSocketRequest && Features.Blocked(c.Request.Path.Value ?? "", c.Request.Method) != null) Abort(c); }
    static void Abort(HttpContext c) { try { c.Abort(); } catch { } }

    /// <summary>
    /// 웹 페이지가 보낸 요청인지. 앱 · 시계는 Origin 을 보내지 않고, 브라우저는 다른 곳으로 보내는 요청에 늘 붙인다.
    /// 페어링 없이 받는 주소(PIN · 이 PC 안의 후크)를 PC 에서 연 아무 웹 페이지나 부르지 못하게
    /// </summary>
    public static bool FromWebPage(HttpContext c)
    {
        string o = c.Request.Headers.Origin;
        return !string.IsNullOrEmpty(o) && (o == "null" || o.StartsWith("http", StringComparison.OrdinalIgnoreCase)) || c.Request.Headers["Sec-Fetch-Site"].ToString() is "cross-site" or "same-site" or "same-origin";
    }
    public static bool LoopbackHost(HttpContext c) { string h = c.Request.Host.Host.Trim('[', ']'); return h.Equals("localhost", StringComparison.OrdinalIgnoreCase) || IPAddress.TryParse(h, out var ip) && IPAddress.IsLoopback(ip); }
}
