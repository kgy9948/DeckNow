using System.Drawing.Drawing2D;
using System.Text.Json.Nodes;
using PcLink.UI;

namespace PcLink;

/// <summary>
/// 서브 모니터 'PC 상태': 태블릿 DeckNow 의 PC 상태 대시보드(DashboardScreen.kt)와 같은 모양.
/// 테마 계열마다 다르다 (밝은·다크 짝은 같은 모양, 색만 다름):
///  Win7·XP = 옛 작업 관리자(검정·초록 그래프), Win10 = 작업 관리자 성능 탭, Win11 = 새 작업 관리자,
///  Mac = Liquid Glass + 활성 상태 보기, Ubuntu = 시스템 감시 '리소스', 심플 = 단순 타일.
/// 크기 단위는 태블릿의 dp 를 그대로 쓰고 (_d = 1dp 의 픽셀), 화면 크기에 맞춰 늘린다.
/// </summary>
public sealed partial class SubMonitorForm
{
    float _d = 1.4f;
    float Dp(float v) => v * _d;
    const int Hist = 60;

    enum Wt { Reg, Light, Semi, Bold }
    /// <summary>대시보드 글꼴: 앱 글꼴을 바꿨으면 그 글꼴 (가는 굵기 → 보통, 중간 굵기 → 굵게)</summary>
    Font FD(float sp, Wt w = Wt.Reg, bool mono = false)
    {
        bool own = Theme.FontOverride.Length > 0;
        bool bold = w == Wt.Bold || (own && w == Wt.Semi);
        string fam = mono ? "Consolas" : own ? null : w == Wt.Light ? "Segoe UI Light" : w == Wt.Semi ? "Segoe UI Semibold" : null;
        return FA(sp * _d * TS, bold ? FontStyle.Bold : FontStyle.Regular, false, fam);
    }
    float LH(float sp) => sp * _d * TS * 1.36f;

    /// <summary>한 줄 글자 (칸 안 · 넘치면 …)</summary>
    void DT(Graphics g, string s, float sp, Color c, RectangleF r, Wt w = Wt.Reg, StringAlignment al = StringAlignment.Near, bool mono = false)
    {
        var fl = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine
               | (al == StringAlignment.Far ? TextFormatFlags.Right : al == StringAlignment.Center ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left);
        TextRenderer.DrawText(g, s ?? "", FD(sp, w, mono), Rectangle.Round(r), c, fl);
    }
    float TW(string s, float sp, Wt w = Wt.Reg, bool mono = false) => Measure(s, FD(sp, w, mono)).Width;

    static Color A(Color c, float a) => Color.FromArgb((int)Math.Clamp(a * 255, 0, 255), c.R, c.G, c.B);
    static Color Hex(uint argb) => Color.FromArgb((int)argb);

    void Fill(Graphics g, RectangleF r, Color c, float radDp = 0)
    {
        if (c.A == 0 || r.Width <= 0 || r.Height <= 0) return;
        using var b = new SolidBrush(c);
        if (radDp <= 0) { g.FillRectangle(b, r); return; }
        using var p = Theme.RoundRect(r, Math.Min(Dp(radDp), Math.Min(r.Width, r.Height) / 2));
        g.FillPath(b, p);
    }
    void Stroke(Graphics g, RectangleF r, Color c, float radDp = 0, float wDp = 1)
    {
        if (c.A == 0) return;
        using var pen = new Pen(c, Math.Max(1, Dp(wDp)));
        var rr = new RectangleF(r.X + pen.Width / 2, r.Y + pen.Width / 2, r.Width - pen.Width, r.Height - pen.Width);
        if (radDp <= 0) { g.DrawRectangle(pen, rr.X, rr.Y, rr.Width, rr.Height); return; }
        using var p = Theme.RoundRect(rr, Math.Min(Dp(radDp), Math.Min(rr.Width, rr.Height) / 2));
        g.DrawPath(pen, p);
    }

    /// <summary>나누기: w &gt; 0 = 비율, w &lt; 0 = 고정 픽셀(-w)</summary>
    static RectangleF[] Split(RectangleF r, bool horiz, float gap, params float[] w)
    {
        float total = horiz ? r.Width : r.Height;
        float fixedSum = w.Where(x => x < 0).Sum(x => -x) + gap * (w.Length - 1);
        float wsum = w.Where(x => x > 0).Sum();
        float free = Math.Max(0, total - fixedSum);
        var res = new RectangleF[w.Length];
        float pos = horiz ? r.X : r.Y;
        for (int i = 0; i < w.Length; i++)
        {
            float len = w[i] < 0 ? -w[i] : wsum > 0 ? free * w[i] / wsum : 0;
            res[i] = horiz ? new RectangleF(pos, r.Y, len, r.Height) : new RectangleF(r.X, pos, r.Width, len);
            pos += len + gap;
        }
        return res;
    }
    RectangleF Pad(RectangleF r, float l, float t, float rr, float b) => new(r.X + Dp(l), r.Y + Dp(t), Math.Max(0, r.Width - Dp(l + rr)), Math.Max(0, r.Height - Dp(t + b)));
    RectangleF Pad(RectangleF r, float a) => Pad(r, a, a, a, a);

    List<float> HS(string k) { lock (_hist) return _hist.TryGetValue(k, out var l) ? l.Skip(Math.Max(0, l.Count - Hist)).ToList() : new List<float>(); }

    /// <summary>선 그래프 (태블릿 Graph 와 같은 규칙). scroll = 격자가 시간 따라 흐름 (옛 작업 관리자)</summary>
    void Graph(Graphics g, RectangleF r, (List<float> s, Color c)[] series, Color bg, Color grid, float? max = 100, float fill = 0, float stroke = 1.5f,
               int gx = 10, int gy = 10, Color? border = null, bool scroll = false, float radDp = 0)
    {
        if (r.Width < 2 || r.Height < 2) return;
        var state = g.Save();
        if (radDp > 0) { using var cp = Theme.RoundRect(r, Math.Min(Dp(radDp), Math.Min(r.Width, r.Height) / 2)); g.SetClip(cp, CombineMode.Intersect); }
        else g.SetClip(r, CombineMode.Intersect);
        Fill(g, r, bg);
        float w = r.Width, h = r.Height;
        if (grid.A > 0)
        {
            using var gp = new Pen(grid, 1);
            float step = w / gx;
            float off = scroll ? step * ((_histN % 3) / 3f) : 0;
            for (int i = 0; i <= gx + 1; i++) { float x = i * step - off; if (x >= 0 && x <= w) g.DrawLine(gp, r.X + x, r.Y, r.X + x, r.Bottom); }
            for (int j = 1; j < gy; j++) g.DrawLine(gp, r.X, r.Y + h * j / gy, r.Right, r.Y + h * j / gy);
        }
        var all = series.SelectMany(x => x.s).Where(v => !float.IsNaN(v)).ToList();
        float m = max ?? Math.Max(1, all.Count > 0 ? all.Max() : 1) * 1.15f;
        foreach (var (s, col) in series)
        {
            if (s.Count < 2) continue;
            var pts = new List<PointF>();
            for (int i = 0; i < s.Count; i++)
            {
                if (float.IsNaN(s[i])) continue;
                float x = r.X + w * (i + Hist - s.Count) / (Hist - 1f);
                float y = r.Y + h * (1 - Math.Clamp(s[i] / m, 0, 1));
                pts.Add(new PointF(x, y));
            }
            if (pts.Count < 2) continue;
            if (fill > 0)
            {
                using var fp = new GraphicsPath();
                fp.AddLines(pts.ToArray());
                fp.AddLine(pts[^1], new PointF(pts[^1].X, r.Bottom));
                fp.AddLine(new PointF(pts[^1].X, r.Bottom), new PointF(pts[0].X, r.Bottom));
                fp.CloseFigure();
                using var fb = new SolidBrush(A(col, fill * col.A / 255f));
                g.FillPath(fb, fp);
            }
            using var pen = new Pen(col, Math.Max(1, Dp(stroke))) { LineJoin = LineJoin.Round };
            g.DrawLines(pen, pts.ToArray());
        }
        g.Restore(state);
        if (border is Color bc) Stroke(g, r, bc, radDp);
    }

    /// <summary>270° 링 게이지 (가운데 정사각형)</summary>
    void Ring(Graphics g, RectangleF r, float? v, Color col, Color track, float wDp)
    {
        float sw = Dp(wDp);
        float d = Math.Min(r.Width, r.Height) - sw;
        if (d <= 2) return;
        var rr = new RectangleF(r.X + (r.Width - d) / 2, r.Y + (r.Height - d) / 2, d, d);
        using (var p = new Pen(track, sw) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, rr, 135, 270);
        float sweep = 270 * Math.Clamp((v ?? 0) / 100f, 0, 1);
        if (sweep > 0.5f) using (var p = new Pen(col, sw) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, rr, 135, sweep);
    }

    /// <summary>가로 막대 (둥근)</summary>
    void PBar(Graphics g, RectangleF r, float frac, Color c, Color back, float radDp)
    {
        Fill(g, r, back, radDp);
        frac = Math.Clamp(frac, 0, 1);
        if (frac > 0.002f) Fill(g, new RectangleF(r.X, r.Y, Math.Max(radDp > 0 ? Math.Min(r.Width, r.Height) : 1, r.Width * frac), r.Height), c, radDp);
    }

    // ── 지금 값 ───────────────────────────────
    sealed class NowV
    {
        public string Host, CpuName, GpuName, Nic;
        public long Up;
        public float? CpuLoad, CpuTemp, CpuGhz, GpuLoad, GpuTemp, GpuW, GpuMhz, VramUsed, VramTotal, RamLoad, RamUsed, RamTotal;
        public double Down, UpB;
        public List<JsonNode> Vols, Top;
        public int Cores;
    }

    static NowV ReadNow(JsonNode o)
    {
        var c = o["cpu"]; var g = (o["gpus"] as JsonArray)?.FirstOrDefault(); var r = o["ram"]; var n = o["net"];
        float? F(JsonNode x, string k) { try { return (float?)x?[k]; } catch { return null; } }
        return new NowV
        {
            Host = (string)o["host"] ?? "", Up = (long?)o["uptimeSec"] ?? 0,
            CpuName = (string)c?["name"] ?? "", CpuLoad = F(c, "load"), CpuTemp = F(c, "temp"), CpuGhz = F(c, "clockMhz") / 1000f,
            GpuName = (string)g?["name"] ?? "", GpuLoad = F(g, "load"), GpuTemp = F(g, "temp"), GpuW = F(g, "powerW"), GpuMhz = F(g, "clockMhz"),
            VramUsed = F(g, "memUsedMB") / 1024f, VramTotal = F(g, "memTotalMB") / 1024f,
            RamLoad = F(r, "load"), RamUsed = F(r, "usedGB"), RamTotal = F(r, "totalGB"),
            Down = (double?)n?["downBps"] ?? 0, UpB = (double?)n?["upBps"] ?? 0,
            Nic = (string)(n?["interfaces"] as JsonArray)?.FirstOrDefault()?["name"] ?? I18n.T("네트워크"),
            Vols = (o["volumes"] as JsonArray)?.Where(x => x != null).ToList() ?? new(),
            Top = (o["top"] as JsonArray)?.Where(x => x != null).ToList() ?? new(),
            Cores = (c?["cores"] as JsonArray)?.Count ?? 0,
        };
    }

    static string Pct(float? v) => v is float f ? $"{(int)f}%" : "—";
    static string F1(float? v) => v is float f ? f.ToString("0.0") : "—";
    static string Deg(float? v) => v is float f ? $"{(int)f}°C" : "—";
    static string Uptime(long sec) => $"{sec / 86400}:{sec % 86400 / 3600:00}:{sec % 3600 / 60:00}:{sec % 60:00}";
    static string Rate(double bps) => bps >= 1e6 ? $"{bps / 1e6:0.0} MB/s" : bps >= 1e3 ? $"{bps / 1e3:0} KB/s" : $"{bps:0} B/s";
    static (double total, double free, float used) Vol(JsonNode v)
    {
        double t = (double?)v["totalGB"] ?? 0, f = (double?)v["freeGB"] ?? 0;
        return (t, f, t > 0 ? (float)((t - f) / t) : 0);
    }
    List<(List<float>, Color)> CoreSeries(Func<int, Color> col)
    {
        var res = new List<(List<float>, Color)>();
        for (int i = 0; ; i++)
        {
            lock (_hist) { if (!_hist.ContainsKey("c" + i)) break; }
            res.Add((HS("c" + i), col(i)));
        }
        return res;
    }
    static string Tr(string s) => I18n.T(s);

    // ─────────────────────────────────────────
    void DrawDash(Graphics g, RectangleF r)
    {
        bool land = !Portrait;
        _d = land ? Math.Min(r.Width / 1138f, r.Height / 711f) : Math.Min(r.Width / 711f, r.Height / 1138f);
        _d = Math.Max(0.6f, _d);
        var o = _stats;
        if (o == null)
        {
            Fill(g, r, Th.Window);
            Txt(g, I18n.T("PC 상태를 읽는 중…"), F(26), r, Th.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        var n = ReadNow(o);
        var st = g.Save();
        g.SetClip(r);
        switch (Th.Chrome)
        {
            case Chrome.Win7: case Chrome.XP: ClassicTaskMgr(g, r, n, Th.Chrome == Chrome.XP); break;
            case Chrome.Win10: Win10TaskMgr(g, r, n); break;
            case Chrome.Win11: Win11TaskMgr(g, r, n); break;
            case Chrome.Mac: GlassDash(g, r, n); break;
            case Chrome.Ubuntu: GnomeMonitor(g, r, n); break;
            default: ModernDash(g, r, n); break;
        }
        g.Restore(st);
    }

    // ── Windows 7 · XP: 옛 작업 관리자 '성능' 탭 ─────────
    static readonly Color G_BG = Color.Black, G_GRID = Hex(0xFF008040), G_LINE = Hex(0xFF00FF00), G_LINE2 = Hex(0xFFFFFF00);

    void ClassicTaskMgr(Graphics g, RectangleF R, NowV n, bool xp)
    {
        var face = xp ? Hex(0xFFECE9D8) : Hex(0xFFF0F0F0);
        var ink = Color.Black;
        Fill(g, R, face);
        // 제목 막대
        var tb = new RectangleF(R.X, R.Y, R.Width, Dp(30));
        using (var lg = new LinearGradientBrush(new RectangleF(tb.X, tb.Y - 1, tb.Width, tb.Height + 2), Color.White, Color.Black, LinearGradientMode.Vertical))
        {
            lg.InterpolationColors = xp
                ? new ColorBlend { Colors = new[] { Hex(0xFF0997FF), Hex(0xFF0053EE), Hex(0xFF0050EE), Hex(0xFF0058E6) }, Positions = new[] { 0f, 0.33f, 0.66f, 1f } }
                : new ColorBlend { Colors = new[] { Hex(0xFFDDE9F6), Hex(0xFFBFD3EB), Hex(0xFFAFC6E3) }, Positions = new[] { 0f, 0.5f, 1f } };
            g.FillRectangle(lg, tb);
        }
        var tink = xp ? Color.White : Hex(0xFF1E395B);
        Txt(g, "", FA(Dp(16), FontStyle.Regular, true), new RectangleF(tb.X + Dp(8), tb.Y, Dp(18), tb.Height), tink);
        DT(g, "  " + Tr("Windows 작업 관리자") + " — " + n.Host, 13, tink, new RectangleF(tb.X + Dp(24), tb.Y, tb.Width - Dp(32), tb.Height), Wt.Semi);
        // 메뉴
        float y = tb.Bottom + Dp(2), x = R.X + Dp(6);
        foreach (var m in new[] { "파일(F)", "옵션(O)", "보기(V)", "도움말(H)" })
        {
            string t = Tr(m); float w = TW(t, 11) + Dp(12);
            DT(g, t, 11, ink, new RectangleF(x + Dp(6), y, w, LH(11)));
            x += w;
        }
        y += LH(11) + Dp(4);
        // 탭
        x = R.X + Dp(8);
        float tabH = LH(11) + Dp(8);
        foreach (var t0 in new[] { "응용 프로그램", "프로세스", "서비스", "성능", "네트워킹", "사용자" })
        {
            bool sel = t0 == "성능";
            string t = Tr(t0);
            float w = TW(t, 11) + Dp(20);
            float hh = sel ? tabH : tabH - Dp(4);
            var rr = new RectangleF(x, y + tabH - hh, w, hh);
            Fill(g, rr, sel ? Color.White : face);
            Stroke(g, rr, Hex(0xFF898C95));
            DT(g, t, 11, ink, rr, al: StringAlignment.Center);
            x += w + Dp(1);
        }
        y += tabH;
        // 상태 표시줄 높이
        float sbH = LH(11) + Dp(6);
        var content = new RectangleF(R.X + Dp(8), y, R.Width - Dp(16), R.Bottom - sbH - y);
        Fill(g, content, Color.White);
        Stroke(g, content, Hex(0xFF898C95));
        var inner = Pad(content, 8);
        var rows = Split(inner, false, Dp(6), 1, 1, 1, -Dp(112));
        var groupBorder = xp ? Hex(0xFFD0D0BF) : Hex(0xFFD5DFE5);
        var groupTitle = xp ? Hex(0xFF0046D5) : Hex(0xFF1E395B);
        RectangleF Group(RectangleF gr, string title)
        {
            var box = new RectangleF(gr.X, gr.Y + Dp(7), gr.Width, gr.Height - Dp(7));
            Stroke(g, box, groupBorder, xp ? 4 : 2);
            string t = " " + title + " ";
            float tw = Math.Min(box.Width - Dp(16), TW(t, 11));
            var tr = new RectangleF(box.X + Dp(8), box.Y - LH(11) / 2, tw, LH(11));
            Fill(g, tr, Color.White);
            DT(g, t, 11, groupTitle, tr);
            return Pad(box, 6, 10, 6, 6);
        }
        void Row3(RectangleF rr, string gTitle, float? gauge, string gText, string hTitle, Action<RectangleF> hist)
        {
            var cols = Split(rr, true, Dp(8), -Dp(96), 1);
            Led(g, Group(cols[0], gTitle), gauge, gText);
            hist(Group(cols[1], hTitle));
        }
        Row3(rows[0], Tr("CPU 사용"), n.CpuLoad, Pct(n.CpuLoad), $"{Tr("CPU 사용 기록")} ({string.Format(Tr("논리 프로세서 {0}개"), n.Cores)})", hr =>
        {
            var cs = CoreSeries(_ => G_LINE);
            if (cs.Count == 0) { Graph(g, hr, new[] { (HS("cpu"), G_LINE) }, G_BG, G_GRID, scroll: true); return; }
            // 세로 화면에서 코어가 많으면 두 줄로
            var lines = Portrait && cs.Count > 6 ? cs.Chunk((cs.Count + 1) / 2).ToList() : new List<(List<float>, Color)[]> { cs.ToArray() };
            var lr = Split(hr, false, Dp(3), lines.Select(_ => 1f).ToArray());
            for (int li = 0; li < lines.Count; li++)
            {
                var cells = Split(lr[li], true, Dp(3), lines[li].Select(_ => 1f).ToArray());
                for (int ci = 0; ci < cells.Length; ci++) Graph(g, cells[ci], new[] { lines[li][ci] }, G_BG, G_GRID, gx: 4, gy: 6, scroll: true);
            }
        });
        Row3(rows[1], Tr("GPU 사용"), n.GpuLoad, Pct(n.GpuLoad), $"{Tr("GPU 사용 기록")} · {n.GpuName}", hr =>
            Graph(g, hr, new[] { (HS("vram"), G_LINE2), (HS("gpu"), G_LINE) }, G_BG, G_GRID, scroll: true));
        Row3(rows[2], Tr("메모리"), n.RamLoad, n.RamUsed is float ru ? $"{ru:0.0} GB" : "—", Tr("실제 메모리 사용 기록"), hr =>
            Graph(g, hr, new[] { (HS("ram"), G_LINE) }, G_BG, G_GRID, scroll: true));
        var bot = Split(rows[3], true, Dp(8), 1, 1, 1, 1);
        KV(g, Group(bot[0], Tr("실제 메모리 (GB)")), new[] { (Tr("합계"), F1(n.RamTotal)), (Tr("사용 중"), F1(n.RamUsed)), (Tr("사용 가능"), n.RamTotal is float rtot && n.RamUsed is float ruse ? (rtot - ruse).ToString("0.0") : "—"),
            (Tr("GPU 메모리"), $"{F1(n.VramUsed)} / {F1(n.VramTotal)}") }, ink);
        KV(g, Group(bot[1], Tr("시스템")), new[] { (Tr("가동 시간"), Uptime(n.Up)), (Tr("CPU 온도"), Deg(n.CpuTemp)), (Tr("GPU 온도"), Deg(n.GpuTemp)), (Tr("GPU 전력"), n.GpuW is float gw ? $"{(int)gw} W" : "—") }, ink);
        var nr = Group(bot[2], $"{Tr("네트워킹")} · {n.Nic}");
        var nrs = Split(nr, false, 0, 1, -LH(10));
        Graph(g, nrs[0], new[] { (HS("down"), G_LINE), (HS("up"), G_LINE2) }, G_BG, G_GRID, max: null, scroll: true);
        DT(g, $"{Tr("받기")} {Rate(n.Down)} · {Tr("보내기")} {Rate(n.UpB)}", 10, ink, nrs[1]);
        var dr = Group(bot[3], Tr("디스크"));
        float vy = dr.Y;
        foreach (var v in n.Vols.Take(4))
        {
            var (vt, f, used) = Vol(v);
            var line = new RectangleF(dr.X, vy, dr.Width, LH(10));
            var p = Split(line, true, 0, -Dp(22), 1, -Dp(40));
            DT(g, (string)v["name"], 10, ink, p[0]);
            var barR = new RectangleF(p[1].X, p[1].Y + (p[1].Height - Dp(10)) / 2, p[1].Width, Dp(10));
            Stroke(g, barR, Hex(0xFFBCBCBC));
            var fillR = Pad(barR, 1);
            fillR.Width *= Math.Clamp(used, 0, 1);
            var segs = Split(fillR, true, 0, Enumerable.Repeat(1f, 12).ToArray());
            foreach (var sg in segs) Fill(g, new RectangleF(sg.X, sg.Y, Math.Max(0, sg.Width - Dp(1)), sg.Height), used > 0.9f ? Hex(0xFFDA2626) : Hex(0xFF06B025));
            DT(g, $" {(int)f}G", 10, ink, p[2]);
            vy += LH(10) + Dp(2);
        }
        // 상태 표시줄
        x = R.X + Dp(8);
        foreach (var t in new[] { $"{Tr("프로세스")}: {n.Top.Count}+", $"{Tr("CPU 사용")}: {Pct(n.CpuLoad)}", $"{Tr("실제 메모리")}: {Pct(n.RamLoad)}", $"GPU: {Pct(n.GpuLoad)}" })
        {
            float w = TW(t, 11);
            DT(g, t, 11, ink, new RectangleF(x, R.Bottom - sbH, w + 4, sbH));
            x += w + Dp(28);
        }
    }

    /// <summary>옛 작업 관리자의 초록 LED 막대</summary>
    void Led(Graphics g, RectangleF r, float? v, string text)
    {
        Fill(g, r, G_BG);
        var inner = Pad(r, 6);
        var parts = Split(inner, false, Dp(4), 1, -LH(12));
        float cw = Math.Min(Dp(44), parts[0].Width);
        var c = new RectangleF(parts[0].X + (parts[0].Width - cw) / 2, parts[0].Y, cw, parts[0].Height);
        int rowsN = 22; float gap = Dp(1.5f);
        float rh = (c.Height - gap * (rowsN - 1)) / rowsN;
        int lit = (int)((v ?? 0) / 100f * rowsN);
        if (rh > 0.5f)
            for (int i = 0; i < rowsN; i++)
            {
                float yy = c.Bottom - (i + 1) * rh - i * gap;
                var col = i < lit ? G_LINE : Hex(0xFF004000);
                Fill(g, new RectangleF(c.X, yy, c.Width / 2 - gap, rh), col);
                Fill(g, new RectangleF(c.X + c.Width / 2 + gap, yy, c.Width / 2 - gap, rh), col);
            }
        DT(g, text, 12, G_LINE, parts[1], al: StringAlignment.Center, mono: true);
    }

    void KV(Graphics g, RectangleF r, (string k, string v)[] items, Color ink, float sp = 11)
    {
        float y = r.Y;
        foreach (var (k, v) in items)
        {
            if (y + LH(sp) > r.Bottom + Dp(2)) break;
            var line = new RectangleF(r.X, y, r.Width, LH(sp));
            float vw = Math.Min(r.Width * 0.6f, TW(v, sp) + 2);
            DT(g, k, sp, ink, new RectangleF(line.X, line.Y, line.Width - vw, line.Height));
            DT(g, v, sp, ink, new RectangleF(line.Right - vw, line.Y, vw, line.Height), al: StringAlignment.Far);
            y += LH(sp) + Dp(1);
        }
    }

    // ── Windows 10: 작업 관리자 성능 탭 ─────────
    static readonly Color W10_CPU = Hex(0xFF117DBB), W10_MEM = Hex(0xFF8B12AE), W10_DISK = Hex(0xFF4DA60C), W10_NET = Hex(0xFFA74F01), W10_GPU = Hex(0xFF0E9AA7);

    void Win10TaskMgr(Graphics g, RectangleF R, NowV n)
    {
        bool dark = Th.Dark;
        var bg = dark ? Hex(0xFF191919) : Color.White;
        var ink = dark ? Hex(0xFFF0F0F0) : Color.Black;
        var sub = dark ? Hex(0xFFA0A0A0) : Hex(0xFF6D6D6D);
        Fill(g, R, bg);
        var r = Pad(R, 14);
        // 탭 줄
        float hh = LH(13) + Dp(5);
        float x = r.X;
        string right = $"{n.Host} · {Tr("작동 시간")} {Uptime(n.Up)}";
        float rw = TW(right, 12) + 4;
        foreach (var t0 in new[] { "프로세스", "성능", "앱 기록", "시작프로그램", "사용자", "세부 정보", "서비스" })
        {
            string t = Tr(t0); float w = TW(t, 13);
            if (x + w > r.Right - rw - Dp(10)) break;
            bool sel = t0 == "성능";
            DT(g, t, 13, sel ? ink : sub, new RectangleF(x, r.Y, w + 4, LH(13)));
            if (sel) Fill(g, new RectangleF(x, r.Y + LH(13) + Dp(3), Dp(30), Dp(2)), W10_CPU);
            x += w + Dp(18);
        }
        DT(g, right, 12, sub, new RectangleF(r.Right - rw, r.Y, rw, LH(13)), al: StringAlignment.Far);
        var body = new RectangleF(r.X, r.Y + hh + Dp(10), r.Width, r.Bottom - r.Y - hh - Dp(10));
        var rows = Split(body, false, Dp(12), 1, 1);
        void Panel(RectangleF pr, string title, string name, Color col, string label, (List<float>, Color)[] s, float? max, (string, string)[] stats)
        {
            float y = pr.Y;
            float th = LH(22);
            float nw = Math.Min(Dp(220), TW(name, 12) + 4);
            DT(g, title, 22, ink, new RectangleF(pr.X, y, pr.Width - nw, th), Wt.Light);
            DT(g, name, 12, ink, new RectangleF(pr.Right - nw, y, nw, th), al: StringAlignment.Far);
            y += th;
            DT(g, label, 10, sub, new RectangleF(pr.X, y, pr.Width, LH(10)));
            if (max == 100) DT(g, "100%", 10, sub, new RectangleF(pr.X, y, pr.Width, LH(10)), al: StringAlignment.Far);
            y += LH(10);
            float statsH = Dp(2) + LH(10) + LH(17);
            var gr = new RectangleF(pr.X, y, pr.Width, Math.Max(Dp(10), pr.Bottom - y - LH(10) - statsH));
            Graph(g, gr, s, A(col, dark ? 0.06f : 0.03f), A(col, 0.18f), max, 0.12f, border: col);
            y = gr.Bottom;
            DT(g, Tr("60초"), 10, sub, new RectangleF(pr.X, y, pr.Width, LH(10)));
            DT(g, "0", 10, sub, new RectangleF(pr.X, y, pr.Width, LH(10)), al: StringAlignment.Far);
            y += LH(10) + Dp(2);
            float sx = pr.X;
            foreach (var (k, v) in stats)
            {
                float w = Math.Max(TW(k, 10), TW(v, 17)) + 4;
                if (sx + w > pr.Right + Dp(4)) break;
                DT(g, k, 10, sub, new RectangleF(sx, y, w, LH(10)));
                DT(g, v, 17, ink, new RectangleF(sx, y + LH(10), w, LH(17)));
                sx += w + Dp(16);
            }
        }
        var top = Split(rows[0], true, Dp(18), 1, 1, 1);
        Panel(top[0], "CPU", n.CpuName, W10_CPU, Tr("% 사용률"), new[] { (HS("cpu"), W10_CPU) }, 100,
            new[] { (Tr("사용률"), Pct(n.CpuLoad)), (Tr("속도"), n.CpuGhz is float gh ? $"{gh:0.00}GHz" : "—"), (Tr("온도"), Deg(n.CpuTemp)) });
        Panel(top[1], Tr("메모리"), $"{F1(n.RamTotal)}GB", W10_MEM, Tr("메모리 사용량"), new[] { (HS("ram"), W10_MEM) }, 100,
            new[] { (Tr("사용 중"), $"{F1(n.RamUsed)}GB"), (Tr("사용 가능"), n.RamTotal is float rtot && n.RamUsed is float ruse ? $"{rtot - ruse:0.0}GB" : "—"), (Tr("사용률"), Pct(n.RamLoad)) });
        Panel(top[2], "GPU 0", n.GpuName, W10_GPU, "3D", new[] { (HS("gpu"), W10_GPU) }, 100,
            new[] { (Tr("사용률"), Pct(n.GpuLoad)), (Tr("GPU 메모리"), $"{F1(n.VramUsed)}/{F1(n.VramTotal)}GB"), (Tr("온도"), Deg(n.GpuTemp)) });
        var b = Split(rows[1], true, Dp(18), 1, 1, 1);
        Panel(b[0], Tr("이더넷"), n.Nic, W10_NET, Tr("처리량"), new[] { (HS("down"), W10_NET), (HS("up"), A(W10_NET, 0.55f)) }, null,
            new[] { (Tr("보내기"), Rate(n.UpB)), (Tr("받기"), Rate(n.Down)) });
        // 디스크
        DT(g, Tr("디스크"), 22, ink, new RectangleF(b[1].X, b[1].Y, b[1].Width, LH(22)), Wt.Light);
        var db = new RectangleF(b[1].X, b[1].Y + LH(22) + Dp(6), b[1].Width, b[1].Height - LH(22) - Dp(6));
        Stroke(g, db, W10_DISK);
        var dIn = Pad(db, 10);
        var vols = n.Vols.Take(5).ToList();
        if (vols.Count > 0)
        {
            float itemH = LH(11) + Dp(8), space = (dIn.Height - itemH * vols.Count) / (vols.Count + 1);
            float y = dIn.Y + Math.Max(0, space);
            foreach (var v in vols)
            {
                var (vt, f, used) = Vol(v);
                string rt = $"{(int)f}GB {Tr("사용 가능")} / {(int)vt}GB";
                float rtw = TW(rt, 10) + 4;
                DT(g, $"{(string)v["name"]} {(string)v["label"]}", 11, ink, new RectangleF(dIn.X, y, dIn.Width - rtw, LH(11)));
                DT(g, rt, 10, sub, new RectangleF(dIn.Right - rtw, y, rtw, LH(11)), al: StringAlignment.Far);
                PBar(g, new RectangleF(dIn.X, y + LH(11), dIn.Width, Dp(8)), used, used > 0.9f ? Hex(0xFFDA2626) : W10_DISK, A(W10_DISK, 0.12f), 0);
                y += itemH + Math.Max(0, space);
            }
        }
        // 프로세스 (많이 쓸수록 진한 노랑 칸)
        DT(g, Tr("프로세스"), 22, ink, new RectangleF(b[2].X, b[2].Y, b[2].Width, LH(22)), Wt.Light);
        var pb = new RectangleF(b[2].X, b[2].Y + LH(22) + Dp(6), b[2].Width, b[2].Height - LH(22) - Dp(6));
        Stroke(g, pb, dark ? Hex(0xFF3A3A3A) : Hex(0xFFE5E5E5));
        float hy = pb.Y + Dp(3), headH = LH(11) + LH(10);
        var hc = Split(new RectangleF(pb.X + Dp(6), hy, pb.Width - Dp(12), headH), true, 0, 1, -Dp(56), -Dp(70));
        DT(g, Tr("이름"), 11, sub, hc[0]);
        DT(g, Pct(n.CpuLoad), 11, ink, new RectangleF(hc[1].X, hc[1].Y, hc[1].Width, LH(11)), al: StringAlignment.Far);
        DT(g, "CPU", 10, sub, new RectangleF(hc[1].X, hc[1].Y + LH(11), hc[1].Width, LH(10)), al: StringAlignment.Far);
        DT(g, Tr("메모리"), 10, sub, hc[2], al: StringAlignment.Far);
        var list = new RectangleF(pb.X, hy + headH + Dp(3), pb.Width, pb.Bottom - hy - headH - Dp(4));
        var procs = n.Top.Take(8).ToList();
        if (procs.Count > 0)
        {
            var pr = Split(list, false, 0, procs.Select(_ => 1f).ToArray());
            for (int i = 0; i < procs.Count; i++)
            {
                var p = procs[i];
                float cpu = (float?)p["cpu"] ?? 0; long mem = (long?)p["memMB"] ?? 0;
                var c = Split(pr[i], true, 0, 1, -Dp(56), -Dp(70));
                DT(g, (string)p["name"], 11, ink, new RectangleF(c[0].X + Dp(6), c[0].Y, c[0].Width - Dp(6), c[0].Height));
                Fill(g, c[1], Heat(cpu / 60f, dark));
                DT(g, $"{cpu:0.0}%", 11, ink, Pad(c[1], 0, 0, 4, 0), al: StringAlignment.Far);
                Fill(g, c[2], Heat(mem / 4000f, dark));
                DT(g, $"{mem} MB", 11, ink, Pad(c[2], 0, 0, 4, 0), al: StringAlignment.Far);
            }
        }
    }

    /// <summary>작업 관리자 프로세스 탭의 노란 칸 (많이 쓸수록 진하게)</summary>
    static Color Heat(float x, bool dark)
    {
        float a = Math.Clamp(x, 0, 1);
        if (dark) return A(Hex(0xFF7A5A00), 0.25f + a * 0.6f);
        Color c0 = Hex(0xFFFFF4C4), c1 = Hex(0xFFFFB900);
        return Color.FromArgb((int)(c0.R + (c1.R - c0.R) * a), (int)(c0.G + (c1.G - c0.G) * a), (int)(c0.B + (c1.B - c0.B) * a));
    }

    // ── Windows 11: 새 작업 관리자 ─────────
    void Win11TaskMgr(Graphics g, RectangleF R, NowV n)
    {
        bool dark = Th.Dark;
        var bg = dark ? Hex(0xFF202020) : Hex(0xFFF3F3F3);
        var card = dark ? Hex(0xFF2B2B2B) : Hex(0xFFFBFBFB);
        var ink = dark ? Color.White : Hex(0xFF1B1B1B);
        var sub = dark ? Hex(0xFFB8B8B8) : Hex(0xFF616161);
        Color cpuC = Hex(0xFF3A96DD), memC = Hex(0xFFB146C2), gpuC = Hex(0xFF00B294), netC = Hex(0xFFE3812B), diskC = Hex(0xFF6CCB5F);
        Fill(g, R, bg);
        var cols = Split(R, true, 0, -Dp(52), -Dp(210), 1);
        // 탐색 막대
        string[] icons = { "", "", "", "", "", "", "", "" };
        float iy = cols[0].Y + Dp(10);
        for (int i = 0; i < icons.Length; i++)
        {
            var ir = new RectangleF(cols[0].X + (cols[0].Width - Dp(40)) / 2, iy, Dp(40), Dp(40));
            if (ir.Bottom > cols[0].Bottom) break;
            if (i == 2)
            {
                Fill(g, ir, card, 6);
                Fill(g, new RectangleF(ir.X, ir.Y + (ir.Height - Dp(16)) / 2, Dp(3), Dp(16)), Th.Accent, 2);
            }
            Txt(g, icons[i], FA(Dp(18), FontStyle.Regular, true), ir, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            iy += Dp(46);
        }
        // 자원 목록
        var lr = Pad(cols[1], 0, 10, 0, 10);
        DT(g, Tr("성능"), 18, ink, new RectangleF(lr.X + Dp(6), lr.Y, lr.Width - Dp(6), LH(18)), Wt.Semi);
        var items = Split(new RectangleF(lr.X, lr.Y + LH(18) + Dp(10), lr.Width, lr.Height - LH(18) - Dp(10)), false, Dp(4), 1, 1, 1, 1, 1);
        void Item(RectangleF ir, string title, string value, List<float> s, Color col, bool sel, float? max = 100)
        {
            if (sel) Fill(g, ir, card, 6);
            var inr = Pad(ir, 6);
            var p = Split(inr, true, Dp(8), -Dp(64), 1);
            Graph(g, p[0], new[] { (s, col) }, A(col, 0.06f), Color.Transparent, max, 0.25f, border: col);
            float ty = p[1].Y + (p[1].Height - LH(13) - LH(11)) / 2;
            DT(g, title, 13, ink, new RectangleF(p[1].X, ty, p[1].Width, LH(13)));
            DT(g, value, 11, sub, new RectangleF(p[1].X, ty + LH(13), p[1].Width, LH(11)));
        }
        string gpuShort = n.GpuName.Replace("AMD ", "").Replace("NVIDIA ", "");
        Item(items[0], "CPU", $"{Pct(n.CpuLoad)} {(n.CpuGhz is float gh ? $"{gh:0.00} GHz" : "")}", HS("cpu"), cpuC, true);
        Item(items[1], Tr("메모리"), $"{F1(n.RamUsed)}/{F1(n.RamTotal)} GB ({Pct(n.RamLoad)})", HS("ram"), memC, false);
        Item(items[2], "GPU 0", $"{gpuShort} {Pct(n.GpuLoad)} ({(n.GpuTemp is float gt ? ((int)gt).ToString() : "—")}°C)", HS("gpu"), gpuC, false);
        Item(items[3], Tr("이더넷"), $"↓ {Rate(n.Down)} ↑ {Rate(n.UpB)}", HS("down"), netC, false, null);
        Item(items[4], Tr("GPU 메모리"), $"{F1(n.VramUsed)}/{F1(n.VramTotal)} GB", HS("vram"), gpuC, false);
        // 큰 그래프
        var main = Pad(cols[2], 10);
        var rows = Split(main, false, Dp(10), 1, 1, -Dp(116));
        void Big(RectangleF br, string title, string name, Color col, (List<float>, Color)[] s, float? max, (string, string)[] stats)
        {
            Fill(g, br, card, 8);
            var c = Pad(br, 12);
            float nw = Math.Min(Dp(200), TW(name, 11) + 4);
            DT(g, title, 20, ink, new RectangleF(c.X, c.Y, c.Width - nw, LH(20)), Wt.Semi);
            DT(g, name, 11, sub, new RectangleF(c.Right - nw, c.Y, nw, LH(20)), al: StringAlignment.Far);
            float statH = LH(10) + LH(15);
            var gr = new RectangleF(c.X, c.Y + LH(20) + Dp(6), c.Width, c.Height - LH(20) - Dp(12) - statH);
            Graph(g, gr, s, A(col, 0.05f), A(col, 0.15f), max, 0.18f, border: A(col, 0.6f), radDp: 4);
            float sx = c.X, sy = c.Bottom - statH;
            foreach (var (k, v) in stats)
            {
                float w = Math.Max(TW(k, 10), TW(v, 15, Wt.Semi)) + 4;
                if (sx + w > c.Right + Dp(4)) break;
                DT(g, k, 10, sub, new RectangleF(sx, sy, w, LH(10)));
                DT(g, v, 15, ink, new RectangleF(sx, sy + LH(10), w, LH(15)), Wt.Semi);
                sx += w + Dp(14);
            }
        }
        var r1 = Split(rows[0], true, Dp(10), 1, 1);
        Big(r1[0], "CPU", n.CpuName, cpuC, new[] { (HS("cpu"), cpuC) }, 100, new[] { (Tr("사용률"), Pct(n.CpuLoad)), (Tr("온도"), Deg(n.CpuTemp)), (Tr("작동 시간"), Uptime(n.Up)) });
        Big(r1[1], "GPU", n.GpuName, gpuC, new[] { (HS("gpu"), gpuC) }, 100, new[] { (Tr("사용률"), Pct(n.GpuLoad)), (Tr("온도"), Deg(n.GpuTemp)), (Tr("전력"), n.GpuW is float w ? $"{(int)w} W" : "—") });
        var r2 = Split(rows[1], true, Dp(10), 1, 1);
        Big(r2[0], Tr("메모리"), $"{F1(n.RamTotal)} GB", memC, new[] { (HS("ram"), memC) }, 100, new[] { (Tr("사용 중"), $"{F1(n.RamUsed)} GB"), (Tr("사용률"), Pct(n.RamLoad)) });
        Big(r2[1], Tr("이더넷"), n.Nic, netC, new[] { (HS("down"), netC), (HS("up"), A(netC, 0.5f)) }, null, new[] { (Tr("받기"), Rate(n.Down)), (Tr("보내기"), Rate(n.UpB)) });
        var r3 = Split(rows[2], true, Dp(10), 1, 1);
        Fill(g, r3[0], card, 8);
        var dIn = Pad(r3[0], 10);
        var vols = n.Vols.Take(4).ToList();
        if (vols.Count > 0)
        {
            var vr = Split(dIn, false, 0, vols.Select(_ => 1f).ToArray());
            for (int i = 0; i < vols.Count; i++)
            {
                var (vt, f, used) = Vol(vols[i]);
                var p = Split(vr[i], true, 0, -Dp(26), 1, -Dp(78));
                DT(g, (string)vols[i]["name"], 11, ink, p[0]);
                PBar(g, new RectangleF(p[1].X, p[1].Y + (p[1].Height - Dp(6)) / 2, p[1].Width, Dp(6)), used, used > 0.9f ? Th.Danger : diskC, A(diskC, 0.18f), 3);
                DT(g, $" {(int)f} GB {Tr("남음")}", 10, sub, p[2]);
            }
        }
        Fill(g, r3[1], card, 8);
        var pIn = Pad(r3[1], 10);
        var procs = n.Top.Take(5).ToList();
        if (procs.Count > 0)
        {
            var pr = Split(pIn, false, 0, procs.Select(_ => 1f).ToArray());
            for (int i = 0; i < procs.Count; i++)
            {
                var c = Split(pr[i], true, 0, 1, -Dp(48), -Dp(70));
                DT(g, (string)procs[i]["name"], 11, ink, c[0]);
                DT(g, $"{(float?)procs[i]["cpu"] ?? 0:0.0}%", 11, sub, c[1], al: StringAlignment.Far);
                DT(g, $"{(long?)procs[i]["memMB"] ?? 0} MB", 11, sub, c[2], al: StringAlignment.Far);
            }
        }
    }

    // ── macOS Liquid Glass ─────────
    void GlassDash(Graphics g, RectangleF R, NowV n)
    {
        bool dark = Th.Dark;
        var wall = dark ? new[] { Hex(0xFF0B1026), Hex(0xFF2A1B4A), Hex(0xFF0E2A3F) } : new[] { Hex(0xFFB9D7F7), Hex(0xFFE3D5F7), Hex(0xFFFBE3D0) };
        var glass = dark ? A(Color.White, 0.07f) : A(Color.White, 0.62f);
        var edge = dark ? A(Color.White, 0.16f) : A(Color.Black, 0.08f);
        var ink = dark ? Color.White : Hex(0xFF1D1D1F);
        var sub = dark ? A(Color.White, 0.6f) : A(Hex(0xFF1D1D1F), 0.55f);
        Color blue = Hex(0xFF0A84FF), green = Hex(0xFF30D158), purple = Hex(0xFFBF5AF2), orange = Hex(0xFFFF9F0A), red = Hex(0xFFFF453A);
        using (var lg = new LinearGradientBrush(new PointF(R.X, R.Y), new PointF(R.Right, R.Bottom), wall[0], wall[2]))
        {
            lg.InterpolationColors = new ColorBlend { Colors = wall, Positions = new[] { 0f, 0.5f, 1f } };
            g.FillRectangle(lg, R);
        }
        // 투명 글자는 TextRenderer 가 못 그린다 → 배경과 섞은 색
        Color Flat(Color c, Color over) => c.A == 255 ? c : Theme.Mix(Color.FromArgb(255, c), over, 1 - c.A / 255f);
        var bgMid = Theme.Mix(wall[1], Color.White, dark ? 0.07f : 0.62f);
        var inkF = ink; var subF = Flat(sub, bgMid);
        RectangleF Glass(RectangleF gr)
        {
            Fill(g, gr, glass, 22);
            Stroke(g, gr, edge, 22);
            return Pad(gr, 14);
        }
        var r = Pad(R, 16);
        float hy = r.Y, hh = Math.Max(Dp(12), LH(14));
        float dx = r.X;
        foreach (var c in new[] { red, orange, green }) { Fill(g, new RectangleF(dx, hy + (hh - Dp(12)) / 2, Dp(12), Dp(12)), c, 6); dx += Dp(19); }
        string upT = $"{Tr("가동")} {Uptime(n.Up)}";
        float uw = TW(upT, 12) + 4;
        DT(g, "  " + Tr("활성 상태 보기") + " — " + n.Host, 14, inkF, new RectangleF(dx, hy, r.Right - dx - uw, hh), Wt.Semi);
        DT(g, upT, 12, subF, new RectangleF(r.Right - uw, hy, uw, hh), al: StringAlignment.Far);
        var rows = Split(new RectangleF(r.X, r.Y + hh + Dp(12), r.Width, r.Height - hh - Dp(12)), false, Dp(12), 1, 1, 1.1f);
        // 링 게이지 4개
        var gs = Split(rows[0], true, Dp(12), 1, 1, 1, 1);
        void Gauge(RectangleF gr, string title, float? v, Color col, string line1, string line2)
        {
            var c = Glass(gr);
            DT(g, title, 13, subF, new RectangleF(c.X, c.Y, c.Width, LH(13)), Wt.Semi);
            var ringR = Pad(new RectangleF(c.X, c.Y + LH(13), c.Width, c.Height - LH(13) - LH(11)), 4);
            Ring(g, ringR, v, col, A(ink, 0.1f), 12);
            float cy = ringR.Y + ringR.Height / 2 - (LH(26) + LH(11)) / 2;
            DT(g, Pct(v), 26, inkF, new RectangleF(ringR.X, cy, ringR.Width, LH(26)), Wt.Bold, StringAlignment.Center);
            DT(g, line1, 11, subF, new RectangleF(ringR.X, cy + LH(26), ringR.Width, LH(11)), al: StringAlignment.Center);
            DT(g, line2, 11, subF, new RectangleF(c.X, c.Bottom - LH(11), c.Width, LH(11)), al: StringAlignment.Center);
        }
        var vramNow = HS("vram").LastOrDefault(float.NaN);
        Gauge(gs[0], "CPU", n.CpuLoad, blue, n.CpuTemp is float ct ? $"{(int)ct}°C" : $"{n.Cores} {Tr("스레드")}", n.CpuName);
        Gauge(gs[1], "GPU", n.GpuLoad, green, n.GpuTemp is float gt ? $"{(int)gt}°C" : "", $"{n.GpuName} · {(n.GpuW is float w ? ((int)w).ToString() : "—")} W");
        Gauge(gs[2], Tr("메모리"), n.RamLoad, purple, $"{F1(n.RamUsed)} GB", $"{Tr("전체")} {F1(n.RamTotal)} GB");
        Gauge(gs[3], Tr("GPU 메모리"), float.IsNaN(vramNow) ? null : vramNow, orange, $"{F1(n.VramUsed)} GB", $"{Tr("전체")} {F1(n.VramTotal)} GB");
        // 그래프 2개
        var gr2 = Split(rows[1], true, Dp(12), 1, 1);
        {
            var c = Glass(gr2[0]);
            float w1 = TW("GPU", 11), w2 = TW("  CPU", 11);
            DT(g, Tr("CPU 부하"), 13, subF, new RectangleF(c.X, c.Y, c.Width - w1 - w2, LH(13)), Wt.Semi);
            DT(g, "GPU", 11, green, new RectangleF(c.Right - w1 - w2, c.Y, w1 + 2, LH(13)));
            DT(g, "  CPU", 11, blue, new RectangleF(c.Right - w2, c.Y, w2 + 2, LH(13)));
            Graph(g, new RectangleF(c.X, c.Y + LH(13) + Dp(6), c.Width, c.Height - LH(13) - Dp(6)), new[] { (HS("gpu"), green), (HS("cpu"), blue) }, A(ink, 0.04f), A(ink, 0.06f), 100, 0.22f, 2, radDp: 10);
        }
        {
            var c = Glass(gr2[1]);
            string a = $"{Tr("받음")} {Rate(n.Down)}", b = $"  {Tr("보냄")} {Rate(n.UpB)}";
            float w1 = TW(a, 11), w2 = TW(b, 11);
            DT(g, Tr("네트워크"), 13, subF, new RectangleF(c.X, c.Y, c.Width - w1 - w2, LH(13)), Wt.Semi);
            DT(g, a, 11, blue, new RectangleF(c.Right - w1 - w2, c.Y, w1 + 2, LH(13)));
            DT(g, b, 11, red, new RectangleF(c.Right - w2, c.Y, w2 + 2, LH(13)));
            Graph(g, new RectangleF(c.X, c.Y + LH(13) + Dp(6), c.Width, c.Height - LH(13) - Dp(6)), new[] { (HS("down"), blue), (HS("up"), red) }, A(ink, 0.04f), A(ink, 0.06f), null, 0.22f, 2, radDp: 10);
        }
        // 프로세스 표 · 저장 공간
        var r3 = Split(rows[2], true, Dp(12), 1.4f, 1);
        {
            var c = Glass(r3[0]);
            var h = Split(new RectangleF(c.X, c.Y, c.Width, LH(11)), true, 0, 1, -Dp(60), -Dp(80));
            DT(g, Tr("프로세스 이름"), 11, subF, h[0], Wt.Semi);
            DT(g, "% CPU", 11, subF, h[1], al: StringAlignment.Far);
            DT(g, Tr("메모리"), 11, subF, h[2], al: StringAlignment.Far);
            var procs = n.Top.Take(6).ToList();
            if (procs.Count > 0)
            {
                var pr = Split(new RectangleF(c.X, c.Y + LH(11), c.Width, c.Height - LH(11)), false, 0, procs.Select(_ => 1f).ToArray());
                for (int i = 0; i < procs.Count; i++)
                {
                    if (i % 2 == 0) Fill(g, pr[i], A(ink, 0.04f), 6);
                    var cc = Split(Pad(pr[i], 4, 0, 4, 0), true, 0, 1, -Dp(60), -Dp(80));
                    DT(g, (string)procs[i]["name"], 12, inkF, cc[0]);
                    DT(g, $"{(float?)procs[i]["cpu"] ?? 0:0.0}", 12, inkF, cc[1], al: StringAlignment.Far);
                    DT(g, $"{(long?)procs[i]["memMB"] ?? 0} MB", 12, inkF, cc[2], al: StringAlignment.Far);
                }
            }
        }
        {
            var c = Glass(r3[1]);
            DT(g, Tr("저장 공간"), 13, subF, new RectangleF(c.X, c.Y, c.Width, LH(13)), Wt.Semi);
            var vols = n.Vols.Take(4).ToList();
            var area = new RectangleF(c.X, c.Y + LH(13) + Dp(4), c.Width, c.Height - LH(13) - Dp(4));
            if (vols.Count > 0)
            {
                float itemH = LH(11) + Dp(10), space = Math.Max(0, (area.Height - itemH * vols.Count) / (vols.Count + 1));
                float y = area.Y + space;
                foreach (var v in vols)
                {
                    var (vt, f, used) = Vol(v);
                    string rt = $"{(int)f} / {(int)vt} GB"; float rtw = TW(rt, 10) + 4;
                    DT(g, $"{(string)v["name"]} {(string)v["label"]}", 11, inkF, new RectangleF(area.X, y, area.Width - rtw, LH(11)));
                    DT(g, rt, 10, subF, new RectangleF(area.Right - rtw, y, rtw, LH(11)), al: StringAlignment.Far);
                    var br = new RectangleF(area.X, y + LH(11) + Dp(2), area.Width, Dp(8));
                    Fill(g, br, A(ink, 0.1f), 4);
                    var fr = new RectangleF(br.X, br.Y, Math.Max(br.Height, br.Width * Math.Clamp(used, 0, 1)), br.Height);
                    using (var lb = new LinearGradientBrush(new RectangleF(fr.X - 1, fr.Y, fr.Width + 2, fr.Height), blue, used > 0.9f ? red : purple, LinearGradientMode.Horizontal))
                    using (var p = Theme.RoundRect(fr, fr.Height / 2)) g.FillPath(lb, p);
                    y += itemH + space;
                }
            }
        }
    }

    // ── Ubuntu: GNOME 시스템 감시 '리소스' ─────────
    static readonly Color[] GNOME =
    {
        Hex(0xFFE01B24), Hex(0xFFFF7800), Hex(0xFFF6D32D), Hex(0xFF33D17A), Hex(0xFF3584E4), Hex(0xFF9141AC), Hex(0xFF986A44), Hex(0xFF26A269),
        Hex(0xFF1C71D8), Hex(0xFFC64600), Hex(0xFFE66100), Hex(0xFF813D9C), Hex(0xFF2EC27E), Hex(0xFFA51D2D), Hex(0xFF63452C), Hex(0xFF241F31),
    };

    void GnomeMonitor(Graphics g, RectangleF R, NowV n)
    {
        bool dark = Th.Dark;
        var bg = dark ? Hex(0xFF242424) : Hex(0xFFFAFAFA);
        var head = dark ? Hex(0xFF303030) : Hex(0xFFEBEBEB);
        var ink = dark ? Color.White : Hex(0xFF3D3D3D);
        var sub = dark ? Hex(0xFFB0B0B0) : Hex(0xFF777777);
        var gbg = dark ? Hex(0xFF1E1E1E) : Color.White;
        var grid = dark ? Hex(0xFF3A3A3A) : Hex(0xFFDCDCDC);
        Fill(g, R, bg);
        // 헤더 막대 (가운데 전환 단추)
        var hb = new RectangleF(R.X, R.Y, R.Width, Dp(44));
        Fill(g, hb, head);
        var segs = new[] { "프로세스", "리소스", "파일 시스템" }.Select(Tr).ToArray();
        var segW = segs.Select(t => TW(t, 12, Wt.Semi) + Dp(28)).ToArray();
        float sh = LH(12) + Dp(10);
        var sw = new RectangleF(hb.X + (hb.Width - segW.Sum() - Dp(4)) / 2, hb.Y + (hb.Height - sh - Dp(4)) / 2, segW.Sum() + Dp(4), sh + Dp(4));
        Fill(g, sw, dark ? Hex(0xFF3A3A3A) : Hex(0xFFDDDDDD), 8);
        float sx = sw.X + Dp(2);
        for (int i = 0; i < segs.Length; i++)
        {
            var sr = new RectangleF(sx, sw.Y + Dp(2), segW[i], sh);
            if (i == 1) Fill(g, sr, dark ? Hex(0xFF555555) : Color.White, 6);
            DT(g, segs[i], 12, ink, sr, Wt.Semi, StringAlignment.Center);
            sx += segW[i];
        }
        DT(g, $"{Tr("시스템 감시")} · {n.Host}", 12, sub, new RectangleF(hb.X + Dp(14), hb.Y, sw.X - hb.X - Dp(20), hb.Height));
        var body = Pad(new RectangleF(R.X, hb.Bottom, R.Width, R.Bottom - hb.Bottom), 12);
        var cols = Split(body, true, Dp(14), 2.2f, 1);
        // 왼쪽: CPU · 메모리 · 네트워크
        var cs = CoreSeries(i => GNOME[i % GNOME.Length]);
        int legendRows = Math.Max(1, (cs.Count + 5) / 6);
        float legH = LH(10);
        var secs = Split(cols[0], false, Dp(8), 1.3f, 1, 1);
        RectangleF Sec(RectangleF sr, string title, float legendH, out RectangleF legend)
        {
            DT(g, title, 13, ink, new RectangleF(sr.X, sr.Y, sr.Width, LH(13)), Wt.Bold);
            var gr = new RectangleF(sr.X, sr.Y + LH(13) + Dp(4), sr.Width, sr.Height - LH(13) - Dp(8) - legendH);
            var parts = Split(gr, true, Dp(4), 1, -(TW("100 %", 9) + 2));
            DT(g, "100 %", 9, sub, new RectangleF(parts[1].X, parts[1].Y, parts[1].Width, LH(9)));
            DT(g, "50 %", 9, sub, new RectangleF(parts[1].X, parts[1].Y + (parts[1].Height - LH(9)) / 2, parts[1].Width, LH(9)));
            DT(g, "0 %", 9, sub, new RectangleF(parts[1].X, parts[1].Bottom - LH(9), parts[1].Width, LH(9)));
            legend = new RectangleF(sr.X, gr.Bottom + Dp(4), sr.Width, legendH);
            return parts[0];
        }
        var cg = Sec(secs[0], "CPU", legH * legendRows, out var cl);
        Graph(g, cg, cs.Count > 0 ? cs.ToArray() : new[] { (HS("cpu"), GNOME[4]) }, gbg, grid, 100, 0, 1.2f, 6, 4, grid);
        for (int i = 0; i < cs.Count; i++)
        {
            float cw = cl.Width / 6;
            var cr = new RectangleF(cl.X + i % 6 * cw, cl.Y + i / 6 * legH, cw, legH);
            Fill(g, new RectangleF(cr.X, cr.Y + (legH - Dp(9)) / 2, Dp(9), Dp(9)), GNOME[i % GNOME.Length]);
            float last = cs[i].Item1.Count > 0 ? cs[i].Item1[^1] : 0;
            DT(g, $" CPU{i + 1} {(float.IsNaN(last) ? 0 : last):0.0}%", 10, ink, new RectangleF(cr.X + Dp(9), cr.Y, cr.Width - Dp(9), legH));
        }
        void Legend2(RectangleF lr, (string t, Color c) a, (string t, Color c) b)
        {
            var p = Split(lr, true, 0, 1, 1);
            foreach (var (pr, it) in new[] { (p[0], a), (p[1], b) })
            {
                Fill(g, new RectangleF(pr.X, pr.Y + (legH - Dp(9)) / 2, Dp(9), Dp(9)), it.c);
                DT(g, " " + it.t, 10, ink, new RectangleF(pr.X + Dp(9), pr.Y, pr.Width - Dp(9), legH));
            }
        }
        var mg = Sec(secs[1], Tr("메모리와 GPU 메모리"), legH, out var ml);
        Graph(g, mg, new[] { (HS("ram"), GNOME[5]), (HS("vram"), GNOME[3]) }, gbg, grid, 100, 0.1f, 1.6f, 6, 4, grid);
        Legend2(ml, ($"{Tr("메모리")} {F1(n.RamUsed)} GiB ({F1(n.RamLoad)}%) / {F1(n.RamTotal)} GiB", GNOME[5]), ($"{Tr("GPU 메모리")} {F1(n.VramUsed)} / {F1(n.VramTotal)} GiB", GNOME[3]));
        var ng = Sec(secs[2], Tr("네트워크"), legH, out var nl);
        Graph(g, ng, new[] { (HS("down"), GNOME[4]), (HS("up"), GNOME[0]) }, gbg, grid, null, 0.1f, 1.6f, 6, 4, grid);
        Legend2(nl, ($"{Tr("받는 중")} {Rate(n.Down)}", GNOME[4]), ($"{Tr("보내는 중")} {Rate(n.UpB)}", GNOME[0]));
        // 오른쪽: GPU · 파일 시스템
        var rc = cols[1];
        float y = rc.Y;
        DT(g, "GPU", 13, ink, new RectangleF(rc.X, y, rc.Width, LH(13)), Wt.Bold);
        y += LH(13) + Dp(10);
        float gpuH = Dp(20) + LH(11) + LH(24) + Dp(44);
        var gc = new RectangleF(rc.X, y, rc.Width, gpuH);
        Fill(g, gc, gbg, 10); Stroke(g, gc, grid, 10);
        var gi = Pad(gc, 10);
        DT(g, n.GpuName, 11, sub, new RectangleF(gi.X, gi.Y, gi.Width, LH(11)));
        string t1 = Deg(n.GpuTemp), t2 = $"{(n.GpuW is float w ? ((int)w).ToString() : "—")} W · {(n.GpuMhz is float mz ? ((int)mz).ToString() : "—")} MHz";
        float t2w = Math.Max(TW(t1, 11), TW(t2, 10)) + 4;
        var lr2 = new RectangleF(gi.X, gi.Y + LH(11), gi.Width, LH(24));
        DT(g, Pct(n.GpuLoad), 24, ink, new RectangleF(lr2.X, lr2.Y, lr2.Width - t2w, lr2.Height), Wt.Bold);
        DT(g, t1, 11, ink, new RectangleF(lr2.Right - t2w, lr2.Y + (lr2.Height - LH(11) - LH(10)) / 2, t2w, LH(11)), al: StringAlignment.Far);
        DT(g, t2, 10, sub, new RectangleF(lr2.Right - t2w, lr2.Y + (lr2.Height - LH(11) - LH(10)) / 2 + LH(11), t2w, LH(10)), al: StringAlignment.Far);
        Graph(g, new RectangleF(gi.X, lr2.Bottom, gi.Width, Dp(44)), new[] { (HS("gpu"), GNOME[7]) }, gbg, grid, 100, 0.15f, 1.5f, 6, 2);
        y = gc.Bottom + Dp(10);
        DT(g, Tr("파일 시스템"), 13, ink, new RectangleF(rc.X, y, rc.Width, LH(13)), Wt.Bold);
        y += LH(13) + Dp(10);
        float upH = LH(11);
        var fc = new RectangleF(rc.X, y, rc.Width, rc.Bottom - y - upH - Dp(10));
        Fill(g, fc, gbg, 10); Stroke(g, fc, grid, 10);
        var fi = Pad(fc, 10);
        var vols = n.Vols.Take(4).ToList();
        if (vols.Count > 0)
        {
            float itemH = LH(11) + Dp(6), space = Math.Max(0, (fi.Height - itemH * vols.Count) / (vols.Count + 1));
            float vy = fi.Y + space;
            foreach (var v in vols)
            {
                var (vt, f, used) = Vol(v);
                string pc = $"{(int)(used * 100)}%"; float pw = TW(pc, 10) + 4;
                DT(g, (string)v["name"], 11, ink, new RectangleF(fi.X, vy, fi.Width - pw, LH(11)), Wt.Semi);
                DT(g, pc, 10, sub, new RectangleF(fi.Right - pw, vy, pw, LH(11)), al: StringAlignment.Far);
                PBar(g, new RectangleF(fi.X, vy + LH(11), fi.Width, Dp(6)), used, used > 0.9f ? GNOME[0] : Hex(0xFFE95420), grid, 3);
                vy += itemH + space;
            }
        }
        DT(g, $"{Tr("가동 시간")} {Uptime(n.Up)}", 11, sub, new RectangleF(rc.X, rc.Bottom - upH, rc.Width, upH));
    }

    // ── 심플: 단순 타일 ─────────
    void ModernDash(Graphics g, RectangleF R, NowV n)
    {
        var tile = Th.Surface; var ink = Th.Text; var sub = Th.SubText; var acc = Th.Accent; var s2 = Th.Surface2;
        Fill(g, R, Th.Window);
        var r = Pad(R, 14);
        var rows = Split(r, false, Dp(12), 1.2f, 1);
        RectangleF Tile(RectangleF tr) { Fill(g, tr, tile, 16); if (!Th.Dark) Stroke(g, tr, A(Th.Border, 0.6f), 16); return Pad(tr, 14); }
        var top = Split(rows[0], true, Dp(12), 1, 1, 1);
        void Big(RectangleF tr, string title, float? v, string key, string extra)
        {
            var c = Tile(tr);
            float rs = Math.Min(Dp(84), c.Height * 0.5f);
            var ringR = new RectangleF(c.X, c.Y, rs, rs);
            Ring(g, Pad(ringR, 3.5f), v, acc, s2, 7);
            DT(g, Pct(v), 18, ink, ringR, Wt.Bold, StringAlignment.Center);
            float tx = ringR.Right + Dp(12);
            float ty = c.Y + (rs - LH(16) - LH(11)) / 2;
            DT(g, title, 16, ink, new RectangleF(tx, ty, c.Right - tx, LH(16)), Wt.Semi);
            DT(g, extra, 11, sub, new RectangleF(tx, ty + LH(16), c.Right - tx, LH(11)));
            Graph(g, new RectangleF(c.X, ringR.Bottom + Dp(8), c.Width, c.Bottom - ringR.Bottom - Dp(8)), new[] { (HS(key), acc) }, A(s2, 0.5f), Color.Transparent, 100, 0.15f, 2, radDp: 8);
        }
        Big(top[0], "CPU", n.CpuLoad, "cpu", n.CpuTemp is float ct ? $"{(int)ct}°C · {n.Cores} {Tr("스레드")}" : $"{n.Cores} {Tr("스레드")}");
        Big(top[1], "GPU", n.GpuLoad, "gpu", $"{(n.GpuTemp is float gt ? ((int)gt).ToString() : "—")}°C · {(n.GpuW is float w ? ((int)w).ToString() : "—")} W");
        Big(top[2], Tr("메모리"), n.RamLoad, "ram", $"{F1(n.RamUsed)} / {F1(n.RamTotal)} GB");
        var bot = Split(rows[1], true, Dp(12), 1, 1, 1);
        {
            var c = Tile(bot[0]);
            DT(g, Tr("네트워크"), 13, sub, new RectangleF(c.X, c.Y, c.Width, LH(13)));
            string a = $"↓ {Rate(n.Down)}", b = $"↑ {Rate(n.UpB)}";
            float aw = TW(a, 20, Wt.Bold) + 4;
            DT(g, a, 20, ink, new RectangleF(c.X, c.Y + LH(13), aw, LH(20)), Wt.Bold);
            DT(g, b, 20, sub, new RectangleF(c.X + aw + Dp(16), c.Y + LH(13), c.Width - aw - Dp(16), LH(20)), Wt.Bold);
            float gy = c.Y + LH(13) + LH(20) + Dp(6);
            Graph(g, new RectangleF(c.X, gy, c.Width, c.Bottom - gy), new[] { (HS("down"), acc), (HS("up"), sub) }, A(s2, 0.5f), Color.Transparent, null, 0.12f, 2, radDp: 8);
        }
        {
            var c = Tile(bot[1]);
            DT(g, Tr("디스크"), 13, sub, new RectangleF(c.X, c.Y, c.Width, LH(13)));
            var vols = n.Vols.Take(4).ToList();
            var area = new RectangleF(c.X, c.Y + LH(13), c.Width, c.Height - LH(13));
            if (vols.Count > 0)
            {
                float itemH = LH(12), space = Math.Max(0, (area.Height - itemH * vols.Count) / (vols.Count + 1));
                float y = area.Y + space;
                foreach (var v in vols)
                {
                    var (vt, f, used) = Vol(v);
                    var p = Split(new RectangleF(area.X, y, area.Width, itemH), true, 0, -Dp(28), 1, -Dp(60));
                    DT(g, (string)v["name"], 12, ink, p[0], Wt.Semi);
                    PBar(g, new RectangleF(p[1].X, p[1].Y + (p[1].Height - Dp(6)) / 2, p[1].Width, Dp(6)), used, used > 0.9f ? Th.Danger : acc, s2, 3);
                    DT(g, $" {(int)f} GB", 11, sub, p[2]);
                    y += itemH + space;
                }
            }
        }
        {
            var c = Tile(bot[2]);
            string upT = $"{Tr("가동")} {Uptime(n.Up)}"; float uw = TW(upT, 11) + 4;
            DT(g, Tr("프로그램"), 13, sub, new RectangleF(c.X, c.Y, c.Width - uw, LH(13)));
            DT(g, upT, 11, sub, new RectangleF(c.Right - uw, c.Y, uw, LH(13)), al: StringAlignment.Far);
            var procs = n.Top.Take(6).ToList();
            if (procs.Count > 0)
            {
                var pr = Split(new RectangleF(c.X, c.Y + LH(13), c.Width, c.Height - LH(13)), false, 0, procs.Select(_ => 1f).ToArray());
                for (int i = 0; i < procs.Count; i++)
                {
                    var cc = Split(pr[i], true, 0, 1, -Dp(52));
                    DT(g, (string)procs[i]["name"], 12, ink, cc[0]);
                    DT(g, $"{(float?)procs[i]["cpu"] ?? 0:0.0}%", 12, acc, cc[1], al: StringAlignment.Far);
                }
            }
        }
    }
}
