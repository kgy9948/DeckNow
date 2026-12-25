using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;

namespace PcLink;

/// <summary>
/// 화면 조각 버튼: PC 창의 한 부분을 버튼 위에 그대로 보여 주고, 누르면 그 자리를 클릭한다.
/// piece { app:"obs64", title:"일부(선택)", x,y,w,h, ww,wh (고를 때의 창 크기, 픽셀), sec:갱신 간격, stay:누른 뒤 그 창에 머물기, quiet:앞으로 꺼내지 않고 누르기 }
/// 창 크기가 바뀌면: 조각이 창의 왼쪽 · 가운데 · 오른쪽(위 · 가운데 · 아래) 가운데 어디에 있었는지 보고 그쪽 가장자리를 기준으로 따라간다.
/// 다른 창에 가려 있어도 보인다 (PrintWindow). 최소화한 창은 그릴 수 없어 그렇다고 알려 준다
/// </summary>
public static class DeckPiece
{
    static double D(JsonNode n, double def = 0) => double.TryParse(n?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : def;
    static bool B(JsonNode n) => n?.ToString() is "true" or "True";

    /// <summary>창 크기가 w×h 일 때 조각의 자리 (창 안 픽셀)</summary>
    public static Rectangle Place(JsonNode p, int w, int h)
    {
        double ww = Math.Max(1, D(p["ww"], w)), wh = Math.Max(1, D(p["wh"], h));
        double pw = Math.Clamp(D(p["w"], 100), 4, w), ph = Math.Clamp(D(p["h"], 100), 4, h);
        static double Axis(double at, double size, double was, double now)
        {
            double mid = (at + size / 2) / was, anchor = mid < 0.34 ? 0 : mid > 0.66 ? 1 : 0.5;
            // 창의 거의 전부를 고른 것은 비율로
            return at + (now - was) * anchor;
        }
        double x = D(p["x"]), y = D(p["y"]);
        if (pw > ww * 0.6) { x *= w / ww; pw = Math.Min(w, D(p["w"]) * w / ww); } else x = Axis(x, pw, ww, w);
        if (ph > wh * 0.6) { y *= h / wh; ph = Math.Min(h, D(p["h"]) * h / wh); } else y = Axis(y, ph, wh, h);
        int iw = Math.Max(4, (int)Math.Round(pw)), ih = Math.Max(4, (int)Math.Round(ph));
        return new((int)Math.Round(Math.Clamp(x, 0, Math.Max(0, w - iw))), (int)Math.Round(Math.Clamp(y, 0, Math.Max(0, h - ih))), iw, ih);
    }

    static IntPtr Find(JsonNode p)
    {
        string app = StateWatch.AppKey((string)p?["app"]);
        if (app.Length == 0) throw new ArgumentException("보여 줄 창을 먼저 고르세요");
        var h = WindowControl.FindWindow(app, ((string)p["title"] ?? "").Trim());
        return h != IntPtr.Zero ? h : throw new InvalidOperationException($"'{app}' 창이 없습니다");
    }

    static readonly object _lock = new();
    static readonly Dictionary<IntPtr, (Bitmap bmp, DateTime at)> _shots = new();

    /// <summary>창 전체 그림 (같은 창의 조각이 여러 개면 0.35초 동안 한 번만 찍음). 부른 쪽이 _lock 을 쥐고 있어야 함</summary>
    static Bitmap Shot(IntPtr h)
    {
        foreach (var k in _shots.Where(x => (DateTime.UtcNow - x.Value.at).TotalSeconds > 5).Select(x => x.Key).ToList()) { _shots[k].bmp.Dispose(); _shots.Remove(k); }
        if (_shots.TryGetValue(h, out var c)) { if ((DateTime.UtcNow - c.at).TotalMilliseconds < 350) return c.bmp; c.bmp.Dispose(); _shots.Remove(h); }
        if (IsIconic(h)) throw new InvalidOperationException("창이 최소화되어 있습니다");
        if (!GetWindowRect(h, out var r) || r.R - r.L < 4 || r.B - r.T < 4) throw new InvalidOperationException("창 크기를 알 수 없습니다");
        var bmp = new Bitmap(r.R - r.L, r.B - r.T, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bmp)) { var dc = g.GetHdc(); bool ok = PrintWindow(h, dc, 2); g.ReleaseHdc(dc); if (!ok) { bmp.Dispose(); throw new InvalidOperationException("이 창은 그림으로 가져올 수 없습니다"); } }
        _shots[h] = (bmp, DateTime.UtcNow);
        return bmp;
    }
    static System.Threading.Timer _drop;
    /// <summary>아무도 보지 않으면 찍어 둔 그림을 놓아 준다</summary>
    static void DropLater() { _drop ??= new(_ => { lock (_lock) if (_shots.Count > 0 && _shots.Values.All(x => (DateTime.UtcNow - x.at).TotalSeconds > 5)) { foreach (var x in _shots.Values) x.bmp.Dispose(); _shots.Clear(); } }); _drop.Change(6000, Timeout.Infinite); }

    public static Bitmap Crop(JsonNode p, int side)
    {
        lock (_lock)
        {
            var full = Shot(Find(p)); DropLater();
            var r = Place(p, full.Width, full.Height);
            double k = Math.Min(1, Math.Clamp(side, 40, 1200) / (double)Math.Max(r.Width, r.Height));
            var o = new Bitmap(Math.Max(1, (int)(r.Width * k)), Math.Max(1, (int)(r.Height * k)), PixelFormat.Format24bppRgb);
            using var g = Graphics.FromImage(o);
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            g.DrawImage(full, new Rectangle(0, 0, o.Width, o.Height), r, GraphicsUnit.Pixel);
            return o;
        }
    }

    public static byte[] Jpeg(Image b, int quality)
    {
        var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using var ep = new EncoderParameters(1); ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)quality);
        using var ms = new MemoryStream(); b.Save(ms, codec, ep); return ms.ToArray();
    }
    /// <summary>같은 그림이면 다시 보내지 않게</summary>
    public static string Hash(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(b))[..16];

    /// <summary>고르기 화면용: 창 전체 (너비 w 이하) + 원래 크기</summary>
    public static (byte[] jpg, int w, int h) Whole(long hwnd, int side)
    {
        var h = (IntPtr)hwnd; if (!IsWindow(h)) throw new InvalidOperationException("창이 닫혔습니다");
        lock (_lock)
        {
            var full = Shot(h); DropLater(); double k = Math.Min(1, Math.Clamp(side, 200, 2400) / (double)Math.Max(full.Width, full.Height));
            using var o = new Bitmap(full, Math.Max(1, (int)(full.Width * k)), Math.Max(1, (int)(full.Height * k)));
            return (Jpeg(o, 80), full.Width, full.Height);
        }
    }

    /// <summary>조각 안의 (fx, fy) 를 누른다. 보통은 창을 잠깐 앞으로 꺼내 누르고 쓰던 창과 마우스를 제자리로</summary>
    public static async Task<string> Click(JsonNode p, double fx, double fy)
    {
        if (!Features.On("input")) throw new UnauthorizedAccessException("PC 에서 '화면 조작' 을 꺼 두었습니다. TapDeck 창 → 기능 허용에서 켤 수 있습니다");
        var h = Find(p);
        if (IsIconic(h)) throw new InvalidOperationException("창이 최소화되어 있습니다");
        GetWindowRect(h, out var wr);
        var r = Place(p, wr.R - wr.L, wr.B - wr.T);
        var at = new POINT { X = wr.L + r.X + (int)(Math.Clamp(fx, 0, 1) * (r.Width - 1)), Y = wr.T + r.Y + (int)(Math.Clamp(fy, 0, 1) * (r.Height - 1)) };
        if (B(p["quiet"])) return Quiet(h, at);
        var before = GetForegroundWindow(); GetCursorPos(out var mouse);
        bool moved = before != h;
        if (moved) { WindowControl.Front(h); for (int i = 0; i < 20 && GetForegroundWindow() != h; i++) await Task.Delay(15); await Task.Delay(40); }
        // 다른 창이 그 자리를 덮고 있으면 엉뚱한 것을 누르지 않는다
        var top = GetAncestor(WindowFromPoint(at), 2);
        if (top != h && GetAncestor(top, 3) != h) { if (moved && before != IntPtr.Zero) WindowControl.Front(before); throw new InvalidOperationException("다른 창이 그 자리를 가리고 있어 누르지 않았습니다"); }
        var all = SystemInformation.VirtualScreen;
        Input.MoveTo((at.X - all.X + 0.5) / all.Width, (at.Y - all.Y + 0.5) / all.Height);
        await Task.Delay(15); Input.Button("left", "click"); await Task.Delay(60);
        if (!B(p["stay"]))
        {
            Input.MoveTo((mouse.X - all.X + 0.5) / all.Width, (mouse.Y - all.Y + 0.5) / all.Height);
            if (moved && before != IntPtr.Zero && IsWindow(before)) WindowControl.Front(before);
        }
        return "눌렀습니다";
    }

    /// <summary>창을 꺼내지 않고 그 자리의 컨트롤에 누름을 보낸다 (예전 방식 창에서 됨 · 게임이나 일부 앱은 받지 않음)</summary>
    static string Quiet(IntPtr h, POINT at)
    {
        var t = h;
        while (true)
        {
            var c = at; ScreenToClient(t, ref c);
            var n = ChildWindowFromPointEx(t, c, 1 | 2 | 4);   // 숨김 · 꺼짐 · 투명 창은 건너뜀
            if (n == IntPtr.Zero || n == t) break;
            t = n;
        }
        ScreenToClient(t, ref at);
        var l = (IntPtr)((at.Y << 16) | (at.X & 0xFFFF));
        if (!PostMessageW(t, 0x200, IntPtr.Zero, l) || !PostMessageW(t, 0x201, (IntPtr)1, l) || !PostMessageW(t, 0x202, IntPtr.Zero, l))
            throw new InvalidOperationException("관리자 권한으로 켠 창이라 누를 수 없습니다. TapDeck 도 관리자 권한으로 켜세요");
        return "눌렀습니다";
    }

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint f);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] static extern IntPtr ChildWindowFromPointEx(IntPtr h, POINT p, uint f);
    [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
}
