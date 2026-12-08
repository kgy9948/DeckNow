using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using PcLink.UI;

namespace PcLink;

/// <summary>
/// 서브 모니터: 테마마다 다른 모양 (배경 · 위쪽 막대 · 탭 · 카드 · 버튼 · 덱 버튼) · 시계 모양 ·
/// 번인 방지(픽셀 이동 · 어둡게 · 탭 숨기기) · 화면 보호기 · 자원 절약(갱신 빈도 · 게임 중 절약) · 글자 크기.
/// </summary>
public sealed partial class SubMonitorForm
{
    static SubMonitorOptions Opt => Program.Cfg.SubMonitor ??= new SubMonitorOptions();

    // ─────────────────────────────────────────────
    //  글자 크기
    // ─────────────────────────────────────────────
    /// <summary>글자 크기 배율 (설정 › 서브 모니터 › 글자 크기)</summary>
    int? _tsPreview; string _tabPreview;
    float TS { get { int v = _tsPreview ?? Opt.TextScale; return Math.Clamp((v <= 0 ? 100 : v) / 100f, 0.8f, 1.4f); } }
    string TabStyleNow => _tabPreview ?? Opt.TabStyle;
    /// <summary>글자가 들어가는 칸의 높이: 글자 크기를 따라 커짐</summary>
    int PT(float v) => (int)Math.Round(v * S * TS);

    // ─────────────────────────────────────────────
    //  배치 방향 · 화면 돌리기 (세로 모니터)
    // ─────────────────────────────────────────────
    string _layoutPreview; int? _rotPreview;   // 개발용 스크린샷
    /// <summary>화면 돌리기 (0 · 90 · 180 · 270, 시계 방향): Windows 에서 돌리지 않은 세로 모니터용</summary>
    int Rot { get { int r = _rotPreview ?? Opt.Rotate; return r is 90 or 180 or 270 ? r : 0; } }
    /// <summary>돌린 뒤의 그리는 크기 (90 · 270 이면 가로 · 세로가 바뀜)</summary>
    Size VS => Rot is 90 or 270 ? new Size(ClientSize.Height, ClientSize.Width) : ClientSize;

    void ApplyRotation(Graphics g)
    {
        int w = ClientSize.Width, h = ClientSize.Height;
        switch (Rot)
        {
            case 90: g.TranslateTransform(w, 0); g.RotateTransform(90); break;
            case 180: g.TranslateTransform(w, h); g.RotateTransform(180); break;
            case 270: g.TranslateTransform(0, h); g.RotateTransform(270); break;
        }
    }
    /// <summary>창 좌표 → 돌린 화면 좌표 (누른 위치)</summary>
    Point ToVirtual(Point p)
    {
        int w = ClientSize.Width, h = ClientSize.Height;
        return Rot switch
        {
            90 => new Point(p.Y, w - p.X),
            180 => new Point(w - p.X, h - p.Y),
            270 => new Point(h - p.Y, p.X),
            _ => p,
        };
    }

    // ─────────────────────────────────────────────
    //  시계 모양
    // ─────────────────────────────────────────────
    public static readonly string[] ClockKeys = { "theme", "digital", "analog", "standby", "flip", "minimal" };
    public static readonly string[] ClockNames = { "테마에 맞춤", "디지털", "아날로그", "스탠바이 (큰 숫자)", "플립", "미니멀" };
    string _clockPreview;   // 개발용 스크린샷

    /// <summary>테마마다 어울리는 시계</summary>
    static string ThemeClock => Th.Chrome switch
    {
        Chrome.Win7 => "analog",
        Chrome.XP => "flip",
        Chrome.Mac => "standby",
        Chrome.Win10 or Chrome.Ubuntu => "minimal",
        _ => "digital",
    };
    string ClockStyle
    {
        get
        {
            string k = _clockPreview ?? Opt.ClockStyle;
            return string.IsNullOrEmpty(k) || k == "theme" || Array.IndexOf(ClockKeys, k) < 0 ? ThemeClock : k;
        }
    }

    static CultureInfo UiCulture => I18n.En ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("ko-KR");
    static string HourMin(DateTime t) => Opt.Clock24 ? t.ToString("HH:mm") : t.ToString("h:mm");
    static string AmPm(DateTime t) => Opt.Clock24 ? "" : (I18n.En ? t.ToString("tt", CultureInfo.GetCultureInfo("en-US")) : (t.Hour < 12 ? "오전" : "오후"));
    bool ShowSec => Opt.ClockSeconds && _level != Level.Game;

    /// <summary>시계 (칸 크기에 맞춰). 시계 · 시계+알림 · 시계+알림+덱 화면과 화면 보호기에서 씀</summary>
    void DrawClockFace(Graphics g, RectangleF r) => DrawClockStyle(g, r, ClockStyle, false);

    void DrawClockStyle(Graphics g, RectangleF r, string style, bool saver)
    {
        var now = DateTime.Now;
        switch (style)
        {
            case "analog": ClockAnalog(g, r, now, saver); break;
            case "standby": ClockStandby(g, r, now, saver); break;
            case "flip": ClockFlip(g, r, now, saver); break;
            case "minimal": ClockMinimal(g, r, now, saver); break;
            default: ClockDigital(g, r, now, saver); break;
        }
    }

    /// <summary>화면 보호기 글자 밝기 (오로라 위에서는 더 어둡게 · 번인 방지)</summary>
    float _inkK = 1f;
    Color Ink(int r, int g, int b) => Color.FromArgb((int)(r * _inkK), (int)(g * _inkK), (int)(b * _inkK));
    Color ClockInk(bool saver) => saver ? Ink(225, 225, 230) : Th.Text;
    Color ClockSub(bool saver) => saver ? Ink(130, 130, 140) : Th.SubText;
    Color ClockBack(bool saver) => saver ? Color.Black : Th.Window;

    void ClockDigital(Graphics g, RectangleF r, DateTime now, bool saver)
    {
        string hm = HourMin(now), ss = ShowSec ? now.ToString(":ss") : "", ap = AmPm(now);
        string date = now.ToString("D", UiCulture);
        float hpx = Math.Max(P(40), Math.Min(r.Width * (ShowSec ? 0.25f : 0.3f), r.Height * 0.42f));
        var hf = FA(hpx, FontStyle.Bold); var sf = FA(hpx * 0.42f); var df = FA(Math.Max(P(18), hpx * 0.15f));
        var hs = Measure(hm, hf); var s2 = Measure(ss + (ap.Length > 0 ? " " + ap : ""), sf); var ds = Measure(date, df);
        if (ss.Length == 0 && ap.Length == 0) s2 = Size.Empty;
        float totalH = hs.Height + ds.Height;
        float cx = r.X + (r.Width - hs.Width - s2.Width) / 2, cy = r.Y + (r.Height - totalH) / 2;
        Txt(g, hm, hf, cx, cy, ClockInk(saver));
        if (s2.Width > 0) Txt(g, ss + (ap.Length > 0 ? " " + ap : ""), sf, cx + hs.Width, cy + hs.Height - s2.Height - hs.Height * 0.1f, ClockSub(saver));
        Txt(g, date, df, new RectangleF(r.X, cy + hs.Height, r.Width, ds.Height + 2), ClockSub(saver), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    /// <summary>얇은 큰 숫자 (Windows 10 잠금 화면 · GNOME 잠금 화면 느낌). Windows 10 은 왼쪽 아래</summary>
    void ClockMinimal(Graphics g, RectangleF r, DateTime now, bool saver)
    {
        string hm = HourMin(now), ap = AmPm(now);
        string date = now.ToString(I18n.En ? "dddd, MMMM d" : "M월 d일 dddd", UiCulture);
        string fam = Theme.FontOverride.Length > 0 ? null : "Segoe UI Light";
        float hpx = Math.Max(P(40), Math.Min(r.Width * 0.3f, r.Height * 0.5f));
        var hf = FA(hpx, FontStyle.Regular, false, fam); var df = FA(Math.Max(P(18), hpx * 0.2f), FontStyle.Regular, false, fam);
        var apf = FA(hpx * 0.22f, FontStyle.Regular, false, fam);
        var hs = Measure(hm, hf); var ds = Measure(date, df); var aps = ap.Length > 0 ? Measure(ap, apf) : Size.Empty;
        bool leftBottom = !saver && Th.Chrome == Chrome.Win10 && r.Width > P(700);
        float w = hs.Width + aps.Width;
        float x = leftBottom ? r.X + P(40) : r.X + (r.Width - w) / 2;
        float y = leftBottom ? r.Bottom - hs.Height - ds.Height - P(40) : r.Y + (r.Height - hs.Height - ds.Height) / 2;
        Txt(g, hm, hf, x, y, ClockInk(saver));
        if (aps.Width > 0) Txt(g, ap, apf, x + hs.Width, y + hs.Height * 0.62f, ClockSub(saver));
        if (ShowSec)
        {
            // 초: 숫자 대신 아래의 가는 진행 막대 (번인 방지에도 좋음)
            float bw = Math.Min(hs.Width, P(520)), bx = leftBottom ? x + P(6) : r.X + (r.Width - bw) / 2;
            using var b = new SolidBrush(Color.FromArgb(60, ClockSub(saver)));
            g.FillRectangle(b, bx, y + hs.Height - P(4), bw, Math.Max(2, P(3)));
            using var b2 = new SolidBrush(saver ? ClockSub(true) : Th.Accent);
            g.FillRectangle(b2, bx, y + hs.Height - P(4), bw * (now.Second + now.Millisecond / 1000f) / 60f, Math.Max(2, P(3)));
        }
        Txt(g, date, df, leftBottom ? new RectangleF(x + P(6), y + hs.Height + P(4), r.Width, ds.Height + 2) : new RectangleF(r.X, y + hs.Height + P(4), r.Width, ds.Height + 2),
            ClockSub(saver), (leftBottom ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter);
    }

    /// <summary>스탠바이: 칸을 꽉 채우는 굵은 숫자 (시 · 분 색을 달리) + 위에 날짜</summary>
    void ClockStandby(Graphics g, RectangleF r, DateTime now, bool saver)
    {
        string h = Opt.Clock24 ? now.ToString("HH") : now.ToString("%h"), m = now.ToString("mm");
        string date = now.ToString(I18n.En ? "ddd d MMM" : "M월 d일 (ddd)", UiCulture) + (AmPm(now) is { Length: > 0 } ap ? "  " + ap : "") + (ShowSec ? "  ·  " + now.ToString("ss") : "");
        bool stack = r.Height > r.Width * 1.25f;   // 세로로 긴 칸: 시 위 · 분 아래
        float dpx = Math.Max(P(18), Math.Min(r.Height, r.Width) * 0.045f);
        var df = FA(dpx, FontStyle.Bold);
        var dsz = Measure(date, df);
        var area = new RectangleF(r.X, r.Y + dsz.Height + P(6), r.Width, r.Height - dsz.Height - P(6));
        float px = stack ? Math.Min(area.Height * 0.46f, area.Width * 0.62f) : Math.Min(area.Height * 0.95f, area.Width * 0.27f);
        px = Math.Max(P(40), px);
        var f = FA(px, FontStyle.Bold);
        var hsz = Measure(h, f); var msz = Measure(m, f); var csz = Measure(":", f);
        Color hc = saver ? Ink(235, 235, 240) : Th.Text;
        Color mc = saver ? Ink(255, 159, 10) : Th.Accent;
        float top;
        if (stack)
        {
            // 글자 칸은 위아래 여백이 커서 줄 간격은 글자 크기 기준으로
            float step = px * 1.02f, total = hsz.Height + step;
            top = area.Y + (area.Height - total) / 2;
            Txt(g, date, df, new RectangleF(r.X, top - dsz.Height + px * 0.22f, r.Width, dsz.Height), ClockSub(saver), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            Txt(g, h, f, r.X + (r.Width - hsz.Width) / 2, top, hc);
            Txt(g, m, f, r.X + (r.Width - msz.Width) / 2, top + step, mc);
        }
        else
        {
            float w = hsz.Width + csz.Width + msz.Width;
            float x = r.X + (r.Width - w) / 2;
            top = area.Y + (area.Height - hsz.Height) / 2;
            Txt(g, date, df, new RectangleF(x + px * 0.06f, top - dsz.Height + px * 0.16f, w, dsz.Height), ClockSub(saver), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            Txt(g, h, f, x, top, hc);
            Txt(g, ":", f, x + hsz.Width, top - px * 0.04f, Color.FromArgb(160, ClockSub(saver)));
            Txt(g, m, f, x + hsz.Width + csz.Width, top, mc);
        }
    }

    /// <summary>플립 시계: 숫자마다 카드 (가운데 갈라진 선)</summary>
    void ClockFlip(Graphics g, RectangleF r, DateTime now, bool saver)
    {
        string digits = (Opt.Clock24 ? now.ToString("HHmm") : now.ToString("hhmm")) + (ShowSec ? now.ToString("ss") : "");
        int n = digits.Length;
        string date = now.ToString("D", UiCulture) + (AmPm(now) is { Length: > 0 } ap ? "  " + ap : "");
        var df = FA(Math.Max(P(16), Math.Min(r.Width, r.Height) * 0.05f));
        var dsz = Measure(date, df);
        float groupGap = P(28), gap = P(8);
        int groups = n / 2;
        const float SecK = 0.62f;
        float units = 4 + (n > 4 ? 2 * SecK : 0);   // 카드 폭 합 (초 카드는 작게)
        float avW = r.Width * 0.9f - groupGap * (groups - 1) - gap * (n - groups);
        float cw = Math.Min(avW / units, (r.Height - dsz.Height - P(24)) / 1.5f);
        cw = Math.Max(P(24), cw);
        float ch = cw * 1.5f;
        float total = units * cw + (n - groups) * gap + (groups - 1) * groupGap;
        float x = r.X + (r.Width - total) / 2, y = r.Y + (r.Height - ch - dsz.Height - P(16)) / 2;
        Color card = saver ? Ink(28, 28, 32) : (Th.Chrome == Chrome.XP ? Color.FromArgb(34, 46, 90) : Th.Dark ? Theme.Mix(Th.Surface2, Color.Black, 0.25f) : Color.FromArgb(36, 36, 42));
        Color ink = saver ? Ink(240, 240, 244) : Color.FromArgb(240, 240, 244);
        var f = FA(ch * 0.78f, FontStyle.Bold);
        for (int i = 0; i < n; i++)
        {
            // 초 카드는 조금 작게
            bool sec = ShowSec && i >= 4;
            float k = sec ? SecK : 1f;
            var cr = new RectangleF(x, y + ch * (1 - k), cw * k, ch * k);
            using (var p = Theme.RoundRect(cr, cr.Width * 0.12f))
            {
                using (var lg = new LinearGradientBrush(cr, Theme.Lighten(card, 0.08f), card, LinearGradientMode.Vertical)) g.FillPath(lg, p);
            }
            var fk = sec ? FA(ch * k * 0.78f, FontStyle.Bold) : f;
            Txt(g, digits[i].ToString(), fk, cr, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            using (var pen = new Pen(Color.FromArgb(170, 0, 0, 0), Math.Max(2, P(3)))) g.DrawLine(pen, cr.X, cr.Y + cr.Height / 2, cr.Right, cr.Y + cr.Height / 2);
            x += cr.Width + (i % 2 == 0 ? gap : 0);
            if (i % 2 == 1 && i < n - 1) x += groupGap;
        }
        Txt(g, date, df, new RectangleF(r.X, y + ch + P(16), r.Width, dsz.Height + 2), ClockSub(saver), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    /// <summary>아날로그: 눈금 · 숫자 · 시침 · 분침 · 초침 (부드럽게면 초침이 미끄러짐)</summary>
    void ClockAnalog(Graphics g, RectangleF r, DateTime now, bool saver)
    {
        string date = now.ToString(I18n.En ? "ddd, MMM d" : "M월 d일 dddd", UiCulture);
        var df = FA(Math.Max(P(16), Math.Min(r.Width, r.Height) * 0.055f));
        var dsz = Measure(date, df);
        float d = Math.Min(r.Width, r.Height - dsz.Height - P(14)) * 0.94f;
        if (d < P(60)) { ClockDigital(g, r, now, saver); return; }
        var c = new PointF(r.X + r.Width / 2, r.Y + (r.Height - dsz.Height - P(14)) / 2);
        var face = new RectangleF(c.X - d / 2, c.Y - d / 2, d, d);
        var old = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
        Color faceC, rim, ink, sub;
        if (saver) { faceC = Ink(12, 12, 14); rim = Ink(60, 60, 66); ink = Ink(220, 220, 226); sub = Ink(110, 110, 120); }
        else if (Th.Chrome == Chrome.Win7 || Th.Chrome == Chrome.XP) { faceC = Color.FromArgb(250, 252, 255); rim = Th.Chrome == Chrome.XP ? Color.FromArgb(0, 84, 227) : Color.FromArgb(90, 120, 160); ink = Color.FromArgb(30, 34, 44); sub = Color.FromArgb(120, 128, 140); }
        else { faceC = CardC; rim = Th.Border; ink = Th.Text; sub = Th.SubText; }
        if (!saver && (Th.Chrome == Chrome.Win7 || Th.Chrome == Chrome.XP))
        {
            // 가젯 시계 느낌: 두꺼운 금속 테 + 유리 반사
            using var lg = new LinearGradientBrush(RectangleF.Inflate(face, P(10), P(10)), Color.FromArgb(235, 240, 248), Color.FromArgb(120, 140, 170), LinearGradientMode.ForwardDiagonal);
            g.FillEllipse(lg, RectangleF.Inflate(face, P(10), P(10)));
        }
        using (var b = new SolidBrush(faceC)) g.FillEllipse(b, face);
        using (var pen = new Pen(rim, Math.Max(2, d * 0.012f))) g.DrawEllipse(pen, face);
        for (int i = 0; i < 60; i++)
        {
            double a = i * Math.PI / 30;
            bool big = i % 5 == 0;
            float r1 = d / 2 * (big ? 0.84f : 0.89f), r2 = d / 2 * 0.93f;
            using var pen = new Pen(big ? ink : sub, Math.Max(1, d * (big ? 0.012f : 0.005f))) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(pen, c.X + (float)Math.Sin(a) * r1, c.Y - (float)Math.Cos(a) * r1, c.X + (float)Math.Sin(a) * r2, c.Y - (float)Math.Cos(a) * r2);
        }
        var nf = FA(d * 0.085f, FontStyle.Bold);
        for (int i = 1; i <= 12; i++)
        {
            if (d < P(260) && i % 3 != 0) continue;
            double a = i * Math.PI / 6; float rr = d / 2 * 0.7f;
            var pt = new PointF(c.X + (float)Math.Sin(a) * rr, c.Y - (float)Math.Cos(a) * rr);
            Txt(g, i.ToString(), nf, new RectangleF(pt.X - d * 0.08f, pt.Y - d * 0.06f, d * 0.16f, d * 0.12f), ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        double sec = now.Second + (_level == Level.Smooth ? now.Millisecond / 1000.0 : 0);
        double min = now.Minute + sec / 60, hr = now.Hour % 12 + min / 60;
        void Hand(double turns, float len, float w, Color col)
        {
            double a = turns * 2 * Math.PI;
            using var pen = new Pen(col, w) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(pen, c.X - (float)Math.Sin(a) * len * 0.12f, c.Y + (float)Math.Cos(a) * len * 0.12f, c.X + (float)Math.Sin(a) * len, c.Y - (float)Math.Cos(a) * len);
        }
        Hand(hr / 12, d / 2 * 0.5f, Math.Max(3, d * 0.03f), ink);
        Hand(min / 60, d / 2 * 0.74f, Math.Max(2, d * 0.02f), ink);
        var secC = saver ? Ink(200, 70, 60) : (Th.Chrome == Chrome.Win7 || Th.Chrome == Chrome.XP ? Color.FromArgb(200, 40, 40) : Th.Accent);
        if (ShowSec) Hand(sec / 60, d / 2 * 0.82f, Math.Max(1, d * 0.008f), secC);
        using (var b = new SolidBrush(ShowSec ? secC : ink)) g.FillEllipse(b, c.X - d * 0.025f, c.Y - d * 0.025f, d * 0.05f, d * 0.05f);
        if (!saver && (Th.Chrome == Chrome.Win7 || Th.Chrome == Chrome.XP))
            using (var gl = new LinearGradientBrush(face, Color.FromArgb(55, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
                g.FillEllipse(gl, face.X + d * 0.12f, face.Y + d * 0.04f, d * 0.76f, d * 0.46f);
        g.SmoothingMode = old;
        Txt(g, date, df, new RectangleF(r.X, face.Bottom + P(10), r.Width, dsz.Height + 2), ClockSub(saver), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    // ─────────────────────────────────────────────
    //  번인 방지 · 화면 보호기 · 자원 절약
    // ─────────────────────────────────────────────
    public static readonly string[] SaverKeys = { "clock", "black", "stars", "aurora" };
    public static readonly string[] SaverNames = { "떠다니는 시계", "검은 화면", "별", "오로라" };

    enum Level { Smooth, Normal, Eco, Game }
    Level _level = Level.Normal;
    bool _game;              // 전체 화면 게임 · 앱이 앞에 있음 (5초마다 확인)
    DateTime _gameChecked;
    string _saverNow;        // 지금 보이는 화면 보호기 (null = 아님)
    string _saverForce;      // '미리 보기' · 스크린샷
    DateTime _saverSince;
    bool _dimNow;
    bool _barHidden, _hideFillPreview;
    /// <summary>탭을 숨기고 그 자리까지 화면을 늘린 상태 (설정 '빈 자리 채우기')</summary>
    bool BarFilled => _hideFillPreview || (_barHidden && Opt.HideTabsFill);
    DateTime _lastMove = DateTime.Now;
    Point _lastMovePt;
    readonly Random _rnd = new();

    double IdleSec => (DateTime.Now - (_lastTouch > _lastMove ? _lastTouch : _lastMove)).TotalSeconds;

    /// <summary>번인 방지 상태 · 갱신 빈도를 정한다 (OnTick 맨 앞)</summary>
    void UpdateLook()
    {
        var o = Opt;
        if (!_shot && o.GameSaver && (DateTime.Now - _gameChecked).TotalSeconds >= 5) { _gameChecked = DateTime.Now; _game = FullscreenAppRunning(); }
        _level = _game && o.GameSaver && !_shot ? Level.Game : o.Refresh switch { "smooth" => Level.Smooth, "eco" => Level.Eco, _ => Level.Normal };

        double idle = _shot ? 0 : IdleSec;
        string saver = _saverForce ?? (o.SaverMinutes > 0 && idle >= o.SaverMinutes * 60 && _press == null ? (Array.IndexOf(SaverKeys, o.Saver) >= 0 ? o.Saver : "clock") : null);
        if (saver != _saverNow) { _saverNow = saver; _saverSince = DateTime.Now; InitSaver(); Invalidate(); }
        bool dim = !_shot && _saverNow == null && o.DimMinutes > 0 && idle >= o.DimMinutes * 60;
        if (dim != _dimNow) { _dimNow = dim; Invalidate(); }
        bool hide = !_shot && o.HideTabs && idle >= Math.Clamp(o.HideTabsSeconds <= 0 ? 20 : o.HideTabsSeconds, 5, 20) && _press == null;
        if (hide != _barHidden) { _barHidden = hide; Invalidate(); }

        // 타이머 간격: 화면 보호기 · 절약 · 게임 중엔 느리게
        int want = _saverNow switch
        {
            "black" => 2000,
            "clock" => 1000,
            "stars" or "aurora" => _level == Level.Eco || _level == Level.Game ? 250 : 100,
            _ => _level switch { Level.Eco => 1000, Level.Game => 2000, _ => 250 },
        };
        if (_tick.Interval != want) _tick.Interval = want;
    }

    /// <summary>이 간격(초)마다 한 번 true (타이머 간격이 바뀌어도 대략 맞게)</summary>
    bool Every(double sec) => _tickN % Math.Max(1, (int)Math.Round(sec * 1000.0 / _tick.Interval)) == 0;
    /// <summary>데이터 읽기 간격 배수: 절약 2배 · 게임 중 4배</summary>
    double Slow => _level switch { Level.Eco => 2, Level.Game => 4, _ => 1 };

    /// <summary>번인 방지 픽셀 이동: 몇 분마다 9곳을 돌아가며 화면 전체를 조금씩 옮김</summary>
    PointF? _shiftPreview;
    PointF Shift
    {
        get
        {
            if (_shiftPreview is PointF sp) return sp;
            if (_shot) return PointF.Empty;
            float amp = Opt.PixelShift switch { "off" => 0, "weak" => 3, "strong" => 10, _ => 6 } * S;
            if (amp <= 0) return PointF.Empty;
            long step = (long)(DateTime.Now - DateTime.Today).TotalMinutes / 3;
            int i = (int)(step % 9);
            return new PointF((i % 3 - 1) * amp, (i / 3 - 1) * amp);
        }
    }

    /// <summary>앞에 전체 화면 앱(게임 · 영상 · 발표)이 있으면 true — 서브 모니터 자신은 제외</summary>
    bool FullscreenAppRunning()
    {
        try
        {
            if (SHQueryUserNotificationState(out int st) == 0 && (st == 2 || st == 3 || st == 4)) return true;
            var fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == Handle) return false;
            var cls = new System.Text.StringBuilder(64); GetClassName(fg, cls, cls.Capacity);
            string cn = cls.ToString();
            if (cn == "Progman" || cn == "WorkerW" || cn == "Shell_TrayWnd") return false;
            if (!GetWindowRect(fg, out var wr)) return false;
            var scr = Screen.FromHandle(fg).Bounds;
            return wr.Left <= scr.Left && wr.Top <= scr.Top && wr.Right >= scr.Right && wr.Bottom >= scr.Bottom && scr != Bounds;
        }
        catch { return false; }
    }
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    /// <summary>화면 보호기 미리 보기 (DeckNow 창의 '미리 보기' · 아무 데나 누르면 끝)</summary>
    public void PreviewSaver(string kind)
    {
        _saverForce = Array.IndexOf(SaverKeys, kind) >= 0 ? kind : "clock";
        _lastMove = DateTime.Now; _lastMovePt = Cursor.Position;
        UpdateLook(); Invalidate();
    }

    DateTime _wokeAt;
    /// <summary>움직임 · 누름: 화면 보호기 · 어둡게 · 숨긴 탭을 깨운다. 화면 보호기를 깨웠으면 true (그 누름은 버튼으로 가지 않음)</summary>
    bool Wake(bool press)
    {
        bool wasSaver = _saverNow != null;
        if (press) _lastTouch = DateTime.Now; else _lastMove = DateTime.Now;
        if (_shot) return false;
        // 화면 보호기 · 늘려 채운 화면을 깨우면 배치가 바뀌므로 잠깐 동안의 누름은 버튼으로 보내지 않는다
        bool wasFilled = BarFilled;
        if (wasSaver || wasFilled) _wokeAt = DateTime.Now;
        _saverForce = null;
        if (wasSaver || _dimNow || _barHidden) { UpdateLook(); Invalidate(); }
        return (wasSaver || wasFilled) && press;
    }

    // ── 화면 보호기 그리기 ──
    PointF[] _stars; float[] _starZ;
    PointF _floatPos, _floatVel;
    void InitSaver()
    {
        _stars = null;
        _floatPos = new PointF(0.3f + (float)_rnd.NextDouble() * 0.4f, 0.3f + (float)_rnd.NextDouble() * 0.4f);
        _floatVel = new PointF(_rnd.Next(2) == 0 ? -1 : 1, _rnd.Next(2) == 0 ? -1 : 1);
    }

    void DrawSaver(Graphics g)
    {
        var W = VS.Width; var H = VS.Height;
        g.Clear(Color.Black);
        double t = (DateTime.Now - _saverSince).TotalSeconds;
        switch (_saverNow)
        {
            case "black":
                break;
            case "stars":
            {
                int n = 260;
                if (_stars == null) { _stars = new PointF[n]; _starZ = new float[n]; for (int i = 0; i < n; i++) { _stars[i] = new PointF((float)_rnd.NextDouble() * 2 - 1, (float)_rnd.NextDouble() * 2 - 1); _starZ[i] = (float)_rnd.NextDouble(); } }
                float dt = _tick.Interval / 1000f;
                var cx = W / 2f; var cy = H / 2f;
                for (int i = 0; i < n; i++)
                {
                    _starZ[i] -= dt * 0.12f;
                    if (_starZ[i] <= 0.02f) { _stars[i] = new PointF((float)_rnd.NextDouble() * 2 - 1, (float)_rnd.NextDouble() * 2 - 1); _starZ[i] = 1; }
                    float z = _starZ[i];
                    float x = cx + _stars[i].X / z * cx * 0.5f, y = cy + _stars[i].Y / z * cy * 0.5f;
                    if (x < 0 || y < 0 || x > W || y > H) { _starZ[i] = 1; continue; }
                    float sz = Math.Max(1, (1 - z) * P(5));
                    int a = (int)Math.Clamp((1 - z) * 255, 30, 230);
                    using var b = new SolidBrush(Color.FromArgb(a, 220, 225, 255));
                    g.FillEllipse(b, x - sz / 2, y - sz / 2, sz, sz);
                }
                break;
            }
            case "aurora":
            {
                // 천천히 움직이는 어두운 색 띠 (밝기를 낮게 유지)
                for (int k = 0; k < 3; k++)
                {
                    double ph = t * (0.05 + k * 0.02) + k * 2.1;
                    float bx = (float)(W * (0.5 + 0.4 * Math.Sin(ph))), by = (float)(H * (0.5 + 0.35 * Math.Cos(ph * 0.8)));
                    float rad = Math.Max(W, H) * (0.45f + 0.1f * k);
                    Color col = k switch { 0 => Color.FromArgb(70, 30, 160, 130), 1 => Color.FromArgb(60, 90, 60, 190), _ => Color.FromArgb(50, 20, 110, 200) };
                    using var path = new GraphicsPath();
                    path.AddEllipse(bx - rad, by - rad * 0.6f, rad * 2, rad * 1.2f);
                    using var pg = new PathGradientBrush(path) { CenterColor = col, SurroundColors = new[] { Color.FromArgb(0, col) } };
                    g.FillPath(pg, path);
                }
                DrawFloatingClock(g, W, H, 0.6f);
                break;
            }
            default:
                DrawFloatingClock(g, W, H, 1f);
                break;
        }
        // 처음 몇 초: 깨우는 방법
        if (t < 4)
        {
            var f = F(20);
            Txt(g, I18n.T("누르거나 마우스를 움직이면 돌아갑니다"), f, new RectangleF(0, H - P(80), W, P(40)), Color.FromArgb(120, 120, 128), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    /// <summary>검은 바탕에 작은 시계가 천천히 떠다님 (1분에 화면 폭의 몇 % · 벽에 닿으면 튕김)</summary>
    void DrawFloatingClock(Graphics g, int W, int H, float alpha)
    {
        float cw = Math.Min(W, H) * 0.62f, ch = cw * 0.42f;
        if (ClockStyle == "analog") ch = cw * 0.8f;
        float dt = _tick.Interval / 1000f;
        float speed = 0.004f * dt;   // 화면 비율/초
        _floatPos = new PointF(_floatPos.X + _floatVel.X * speed, _floatPos.Y + _floatVel.Y * speed * W / Math.Max(1, H));
        float maxX = 1 - cw / W, maxY = 1 - ch / H;
        if (_floatPos.X < 0) { _floatPos.X = 0; _floatVel.X = 1; } else if (_floatPos.X > maxX) { _floatPos.X = maxX; _floatVel.X = -1; }
        if (_floatPos.Y < 0) { _floatPos.Y = 0; _floatVel.Y = 1; } else if (_floatPos.Y > maxY) { _floatPos.Y = maxY; _floatVel.Y = -1; }
        var r = new RectangleF(_floatPos.X * W, _floatPos.Y * H, cw, ch);
        _inkK = alpha;
        try { DrawClockStyle(g, r, ClockStyle, true); } finally { _inkK = 1f; }
    }

    // ─────────────────────────────────────────────
    //  테마마다 다른 모양
    // ─────────────────────────────────────────────
    static Chrome Ch => Th.Chrome;
    static Color Hx(int rgb) => Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);

    /// <summary>모서리 반지름 (그 테마의 느낌으로)</summary>
    float Rad(float rad) => Ch switch
    {
        Chrome.Win10 => 0,
        Chrome.XP => Math.Min(rad, 5),
        Chrome.Win7 => Math.Min(rad, 7),
        Chrome.Win11 => Math.Min(rad, 9),
        Chrome.Ubuntu => Math.Min(rad, 14),
        Chrome.Mac => rad * 1.1f,
        _ => rad,
    };

    /// <summary>맥 테마의 배경 그림 (PC 상태 대시보드와 같은 색)</summary>
    static Color[] MacWall => Th.Dark ? new[] { Hx(0x0B1026), Hx(0x2A1B4A), Hx(0x0E2A3F) } : new[] { Hx(0xB9D7F7), Hx(0xE3D5F7), Hx(0xFBE3D0) };

    /// <summary>창 바탕</summary>
    void PaintBack(Graphics g, RectangleF r)
    {
        switch (Ch)
        {
            case Chrome.Mac:
            {
                var w = MacWall;
                using var lg = new LinearGradientBrush(new PointF(r.X, r.Y), new PointF(r.Right, r.Bottom), w[0], w[2]) { InterpolationColors = new ColorBlend { Colors = w, Positions = new[] { 0f, 0.5f, 1f } } };
                g.FillRectangle(lg, r);
                break;
            }
            case Chrome.Win7:
            {
                // Aero: 하늘색 → 창 색 + 빛줄기
                var top = Th.Dark ? Hx(0x16324F) : Hx(0x9CC3E8);
                using (var lg = new LinearGradientBrush(r, top, Th.Window, LinearGradientMode.Vertical)) g.FillRectangle(lg, r);
                using var path = new GraphicsPath();
                path.AddEllipse(r.X - r.Width * 0.2f, r.Y - r.Height * 0.6f, r.Width * 0.9f, r.Height * 1.1f);
                using var pg = new PathGradientBrush(path) { CenterColor = Color.FromArgb(Th.Dark ? 30 : 70, 255, 255, 255), SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) } };
                g.FillPath(pg, path);
                break;
            }
            case Chrome.Win11:
            {
                // Mica: 바탕색에 강조색이 아주 조금
                using var lg = new LinearGradientBrush(r, Theme.Mix(Th.Window, Th.Accent, Th.Dark ? 0.05f : 0.04f), Th.Window, LinearGradientMode.ForwardDiagonal);
                g.FillRectangle(lg, r);
                break;
            }
            default:
                using (var b = new SolidBrush(Th.Window)) g.FillRectangle(b, r);
                break;
        }
    }

    /// <summary>카드 바탕색 (맥은 반투명 유리)</summary>
    Color CardFill => Ch switch
    {
        Chrome.Mac => Th.Dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(165, 255, 255, 255),
        Chrome.Win7 => Th.Dark ? Color.FromArgb(150, 20, 30, 44) : Color.FromArgb(200, 255, 255, 255),
        Chrome.XP => Th.Dark ? Th.Surface : Theme.Mix(Th.Surface, Hx(0xD6DFF7), 0.55f),
        _ => CardC,
    };

    /// <summary>카드 (제목 · 그림 글자) → 안쪽 영역</summary>
    RectangleF CardBox(Graphics g, RectangleF r, string title, string glyph = null)
    {
        float pad = P(22);
        float head = PT(58);
        switch (Ch)
        {
            case Chrome.XP:
            {
                // 탐색기 작업 창 묶음: 위 머리띠 (흰색 → 파랑) · 굵은 파랑 제목
                float hr = PT(48);
                using (var p = Theme.RoundRect(r, P(6))) using (var b = new SolidBrush(CardFill)) g.FillPath(b, p);
                if (title != null)
                {
                    var hrect = new RectangleF(r.X, r.Y, r.Width, hr);
                    using (var p = TopRound(hrect, P(6)))
                    using (var lg = new LinearGradientBrush(hrect, Color.White, Theme.Mix(Hx(0xC6D3F7), Th.Accent, 0.15f), LinearGradientMode.Horizontal)) g.FillPath(lg, p);
                    float x = r.X + P(16);
                    if (glyph != null) { Txt(g, glyph, F(20, FontStyle.Regular, true), new RectangleF(x, r.Y, P(28), hr), Hx(0x215DC6)); x += P(32); }
                    Txt(g, I18n.T(title), F(21, FontStyle.Bold), new RectangleF(x, r.Y, r.Right - x - pad, hr), Hx(0x215DC6));
                }
                using (var p = Theme.RoundRect(r, P(6))) using (var pen = new Pen(Color.White, Math.Max(1, S))) g.DrawPath(pen, p);
                return title == null ? RectangleF.Inflate(r, -pad, -pad) : new RectangleF(r.X + pad, r.Y + hr + P(14), r.Width - pad * 2, r.Height - hr - P(14) - pad);
            }
            case Chrome.Win7:
            {
                using (var p = Theme.RoundRect(r, P(7)))
                {
                    using (var b = new SolidBrush(CardFill)) g.FillPath(b, p);
                    if (title != null)
                    {
                        var hrect = new RectangleF(r.X, r.Y, r.Width, head - P(8));
                        var clip = g.Clip; g.SetClip(p);
                        using (var lg = new LinearGradientBrush(hrect, Color.FromArgb(Th.Dark ? 50 : 150, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical)) g.FillRectangle(lg, hrect);
                        g.Clip = clip;
                    }
                    using (var pen = new Pen(Color.FromArgb(Th.Dark ? 70 : 220, 255, 255, 255), Math.Max(1, S))) g.DrawPath(pen, p);
                }
                using (var p = Theme.RoundRect(RectangleF.Inflate(r, S, S), P(8))) using (var pen = new Pen(Color.FromArgb(70, 20, 40, 70), Math.Max(1, S))) g.DrawPath(pen, p);
                break;
            }
            case Chrome.Mac:
            {
                using (var sh = Theme.RoundRect(new RectangleF(r.X, r.Y + P(6), r.Width, r.Height), P(22))) using (var b = new SolidBrush(Color.FromArgb(Th.Dark ? 60 : 22, 0, 0, 0))) g.FillPath(b, sh);
                using var p = Theme.RoundRect(r, P(22));
                using (var b = new SolidBrush(CardFill)) g.FillPath(b, p);
                using (var pen = new Pen(Th.Dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(120, 255, 255, 255), Math.Max(1, S))) g.DrawPath(pen, p);
                break;
            }
            case Chrome.Win10:
                using (var b = new SolidBrush(CardFill)) g.FillRectangle(b, r);
                if (title != null) using (var b = new SolidBrush(Th.Accent)) g.FillRectangle(b, r.X, r.Y, Math.Max(3, P(4)), head - P(10));
                break;
            case Chrome.Win11:
            {
                using var p = Theme.RoundRect(r, P(9));
                using (var b = new SolidBrush(CardFill)) g.FillPath(b, p);
                using (var pen = new Pen(Th.Dark ? Color.FromArgb(28, 255, 255, 255) : Color.FromArgb(22, 0, 0, 0), Math.Max(1, S))) g.DrawPath(pen, p);
                break;
            }
            case Chrome.Ubuntu:
            {
                using var p = Theme.RoundRect(r, P(14));
                using (var b = new SolidBrush(CardFill)) g.FillPath(b, p);
                using (var pen = new Pen(Th.Border, Math.Max(1, S))) g.DrawPath(pen, p);
                break;
            }
            default:
                Box(g, r, CardC, 20, Th.Dark ? null : Th.Border);
                break;
        }
        if (title != null)
        {
            float x = r.X + pad;
            var tc = TextOn(CardFill);
            if (glyph != null) { Txt(g, glyph, F(22, FontStyle.Regular, true), new RectangleF(x, r.Y + P(16), P(30), PT(32)), Th.Accent); x += P(34); }
            Txt(g, I18n.T(title), F(22, FontStyle.Bold), new RectangleF(x, r.Y + P(16), r.Right - x - pad, PT(32)), tc);
            return new RectangleF(r.X + pad, r.Y + head, r.Width - pad * 2, r.Height - head - pad);
        }
        return RectangleF.Inflate(r, -pad, -pad);
    }

    /// <summary>반투명 칸 위 글자색 (그 칸을 배경과 섞어 대비)</summary>
    Color TextOn(Color fill) => Th.Text;

    static GraphicsPath TopRound(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddLine(r.Right, r.Bottom, r.X, r.Bottom); p.CloseFigure(); return p;
    }

    /// <summary>버튼 바탕 (테마별: 광택 · 각진 · 캡슐 …)</summary>
    void ButtonFace(Graphics g, RectangleF r, Color fill, float rad, bool primary, bool down, bool enabled)
    {
        switch (Ch)
        {
            case Chrome.XP:
            case Chrome.Win7:
            {
                bool xp = Ch == Chrome.XP;
                float rr = P(xp ? 4 : 5);
                var top = Theme.Lighten(fill, down ? 0.02f : xp ? 0.35f : 0.45f);
                var bot = Theme.Darken(fill, down ? 0.05f : 0.08f);
                using var p = Theme.RoundRect(r, rr);
                using (var lg = new LinearGradientBrush(r, top, bot, LinearGradientMode.Vertical)) g.FillPath(lg, p);
                if (!down)
                {
                    // 위 절반 유리 반사
                    var hr = new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height * 0.48f);
                    using var hp = Theme.RoundRect(hr, rr);
                    using var hb = new SolidBrush(Color.FromArgb(xp ? 50 : 80, 255, 255, 255));
                    g.FillPath(hb, hp);
                }
                using (var pen = new Pen(Theme.Darken(fill, 0.35f), Math.Max(1, S))) g.DrawPath(pen, p);
                break;
            }
            case Chrome.Mac:
            {
                float rr = Math.Min(r.Height, r.Width) / 2;
                using var p = Theme.RoundRect(r, rr);
                var f = primary || !enabled ? fill : (Th.Dark ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(190, 255, 255, 255));
                if (down) f = Theme.Darken(Color.FromArgb(255, f), 0.15f);
                using (var b = new SolidBrush(f)) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(Th.Dark ? 40 : 30, Th.Dark ? 255 : 0, Th.Dark ? 255 : 0, Th.Dark ? 255 : 0), Math.Max(1, S))) g.DrawPath(pen, p);
                break;
            }
            case Chrome.Win10:
                using (var b = new SolidBrush(fill)) g.FillRectangle(b, r);
                if (!primary && enabled) using (var pen = new Pen(Th.Dark ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(60, 0, 0, 0), Math.Max(1, 2 * S))) g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
                break;
            case Chrome.Win11:
            {
                using var p = Theme.RoundRect(r, Math.Min(P(8), P(rad)));
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                // 아래쪽이 조금 진한 테두리
                using (var pen = new Pen(Th.Dark ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(28, 0, 0, 0), Math.Max(1, S))) g.DrawPath(pen, p);
                if (!down) using (var pen = new Pen(Color.FromArgb(primary ? 60 : 25, 0, 0, 0), Math.Max(1, S))) g.DrawLine(pen, r.X + P(6), r.Bottom - 1, r.Right - P(6), r.Bottom - 1);
                break;
            }
            case Chrome.Ubuntu:
            {
                using var p = Theme.RoundRect(r, Math.Min(P(10), P(rad)));
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                break;
            }
            default:
                Box(g, r, fill, rad);
                break;
        }
    }

    /// <summary>위쪽 막대 바탕</summary>
    void PaintTopBar(Graphics g, RectangleF r)
    {
        switch (Ch)
        {
            case Chrome.XP:
            {
                // 작업 표시줄 파랑
                using var lg = new LinearGradientBrush(r, Hx(0x3D95FF), Hx(0x1F57D6), LinearGradientMode.Vertical) { InterpolationColors = new ColorBlend { Colors = new[] { Hx(0x3D95FF), Hx(0x2468E0), Hx(0x1F57D6), Hx(0x1941A5) }, Positions = new[] { 0f, 0.15f, 0.85f, 1f } } };
                g.FillRectangle(lg, r);
                break;
            }
            case Chrome.Win7:
            {
                var a = Th.Dark ? Color.FromArgb(235, 22, 34, 48) : Color.FromArgb(215, 40, 66, 96);
                using (var b = new SolidBrush(a)) g.FillRectangle(b, r);
                using (var lg = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, r.Height / 2), Color.FromArgb(70, 255, 255, 255), Color.FromArgb(10, 255, 255, 255), LinearGradientMode.Vertical)) g.FillRectangle(lg, r.X, r.Y, r.Width, r.Height / 2);
                using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255), Math.Max(1, S))) g.DrawLine(pen, r.X, r.Y + 1, r.Right, r.Y + 1);
                break;
            }
            case Chrome.Mac:
            {
                using (var b = new SolidBrush(Th.Dark ? Color.FromArgb(70, 0, 0, 0) : Color.FromArgb(110, 255, 255, 255))) g.FillRectangle(b, r);
                using (var pen = new Pen(Th.Dark ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(25, 0, 0, 0), Math.Max(1, S))) g.DrawLine(pen, 0, r.Bottom - 1, r.Right, r.Bottom - 1);
                break;
            }
            case Chrome.Win10:
                using (var b = new SolidBrush(Th.Dark ? Hx(0x1F1F1F) : Hx(0xE6E6E6))) g.FillRectangle(b, r);
                break;
            case Chrome.Win11:
                using (var b = new SolidBrush(Th.Dark ? Color.FromArgb(150, 32, 32, 32) : Color.FromArgb(170, 243, 243, 243))) g.FillRectangle(b, r);
                using (var pen = new Pen(Th.Dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(25, 0, 0, 0), Math.Max(1, S))) g.DrawLine(pen, 0, r.Bottom - 1, r.Right, r.Bottom - 1);
                break;
            case Chrome.Ubuntu:
                using (var b = new SolidBrush(Th.TitleBar)) g.FillRectangle(b, r);
                using (var pen = new Pen(Th.Border, Math.Max(1, S))) g.DrawLine(pen, 0, r.Bottom - 1, r.Right, r.Bottom - 1);
                break;
            default:
                using (var b = new SolidBrush(Th.Dark ? Theme.Mix(Th.Sidebar, Th.Window, 0.3f) : Th.Sidebar)) g.FillRectangle(b, r);
                using (var pen = new Pen(Th.Border, Math.Max(1, S))) g.DrawLine(pen, 0, r.Bottom - 1, r.Right, r.Bottom - 1);
                break;
        }
    }

    /// <summary>위쪽 막대 글자색</summary>
    static Color BarText => Ch switch
    {
        Chrome.XP or Chrome.Win7 => Color.White,
        Chrome.Win10 => Th.Dark ? Color.White : Hx(0x1B1B1B),
        Chrome.Ubuntu => Th.TitleText,   // Yaru 헤더바는 라이트 테마에서도 어두움
        _ => Th.Text,
    };

    /// <summary>위쪽 탭 하나 (고름 · 누름). 글자색을 돌려준다</summary>
    Color PaintTab(Graphics g, RectangleF tr, bool sel, bool down)
    {
        switch (Ch)
        {
            case Chrome.XP:
            {
                // 작업 표시줄 단추: 고르면 눌린 진한 파랑
                var a = sel ? Hx(0x1E52B7) : down ? Hx(0x2E6BE0) : Hx(0x3C81F3);
                var b2 = sel ? Hx(0x174AAB) : Hx(0x2564DD);
                using var p = Theme.RoundRect(tr, P(4));
                using (var lg = new LinearGradientBrush(tr, sel ? b2 : Theme.Lighten(a, 0.12f), sel ? a : b2, LinearGradientMode.Vertical)) g.FillPath(lg, p);
                using (var pen = new Pen(sel ? Hx(0x0F3A8C) : Hx(0x1B4FBF), Math.Max(1, S))) g.DrawPath(pen, p);
                return Color.White;
            }
            case Chrome.Win7:
            {
                if (sel || down)
                {
                    using var p = Theme.RoundRect(tr, P(4));
                    using (var lg = new LinearGradientBrush(tr, Color.FromArgb(sel ? 120 : 70, 255, 255, 255), Color.FromArgb(sel ? 40 : 20, 255, 255, 255), LinearGradientMode.Vertical)) g.FillPath(lg, p);
                    using (var pen = new Pen(Color.FromArgb(150, 255, 255, 255), Math.Max(1, S))) g.DrawPath(pen, p);
                    if (sel)
                    {
                        // 아래 빛
                        using var gp = new GraphicsPath(); gp.AddEllipse(tr.X, tr.Y + tr.Height * 0.55f, tr.Width, tr.Height * 0.9f);
                        using var pg = new PathGradientBrush(gp) { CenterColor = Color.FromArgb(120, Th.Accent), SurroundColors = new[] { Color.FromArgb(0, Th.Accent) } };
                        var clip = g.Clip; g.SetClip(p); g.FillPath(pg, gp); g.Clip = clip;
                    }
                }
                return Color.White;
            }
            case Chrome.Mac:
            {
                if (sel)
                {
                    using (var sh = Theme.RoundRect(new RectangleF(tr.X, tr.Y + P(2), tr.Width, tr.Height), tr.Height / 2)) using (var b = new SolidBrush(Color.FromArgb(30, 0, 0, 0))) g.FillPath(b, sh);
                    using var p = Theme.RoundRect(tr, tr.Height / 2);
                    using (var b = new SolidBrush(Th.Dark ? Color.FromArgb(90, 255, 255, 255) : Color.White)) g.FillPath(b, p);
                }
                else if (down) { using var p = Theme.RoundRect(tr, tr.Height / 2); using var b = new SolidBrush(Color.FromArgb(40, 128, 128, 128)); g.FillPath(b, p); }
                return Th.Text;
            }
            case Chrome.Win10:
            {
                if (sel || down) using (var b = new SolidBrush(Th.Dark ? Color.FromArgb(45, 255, 255, 255) : Color.FromArgb(25, 0, 0, 0))) g.FillRectangle(b, tr);
                if (sel) using (var b = new SolidBrush(Th.Accent)) g.FillRectangle(b, tr.X, tr.Bottom - Math.Max(3, P(4)), tr.Width, Math.Max(3, P(4)));
                return BarText;
            }
            case Chrome.Win11:
            {
                if (sel || down)
                {
                    using var p = Theme.RoundRect(tr, P(8));
                    using var b = new SolidBrush(Th.Dark ? Color.FromArgb(sel ? 22 : 14, 255, 255, 255) : Color.FromArgb(sel ? 180 : 100, 255, 255, 255));
                    g.FillPath(b, p);
                    using var pen = new Pen(Th.Dark ? Color.FromArgb(20, 255, 255, 255) : Color.FromArgb(15, 0, 0, 0), Math.Max(1, S));
                    g.DrawPath(pen, p);
                }
                if (sel)
                {
                    float w = P(22), h = Math.Max(3, P(4));
                    using var p = Theme.RoundRect(new RectangleF(tr.X + (tr.Width - w) / 2, tr.Bottom - h - P(2), w, h), h / 2);
                    using var b = new SolidBrush(Th.Accent); g.FillPath(b, p);
                }
                return Th.Text;
            }
            case Chrome.Ubuntu:
            {
                bool darkBar = Th.TitleBar.GetBrightness() < 0.5f;
                if (sel || down) { using var p = Theme.RoundRect(tr, P(10)); using var b = new SolidBrush(darkBar ? Color.FromArgb(sel ? 40 : 22, 255, 255, 255) : Color.FromArgb(sel ? 22 : 12, 0, 0, 0)); g.FillPath(b, p); }
                return sel ? Th.TitleText : Theme.Mix(Th.TitleText, Th.TitleBar, 0.3f);
            }
            default:
                if (sel) Box(g, tr, Th.Accent, 16);
                else if (down) Box(g, tr, Th.Pressed, 16);
                return sel ? Th.AccentText : Th.SidebarText;
        }
    }

    /// <summary>덱 버튼 바탕 (테마별 모양 · 덱의 모서리 설정은 심플 테마에서만)</summary>
    void PaintTile(Graphics g, RectangleF r, float deckRadius, Color c, bool on)
    {
        switch (Ch)
        {
            case Chrome.Win10:
                using (var b = new SolidBrush(c)) g.FillRectangle(b, r);
                if (on) using (var pen = new Pen(Color.White, Math.Max(2, 3 * S))) g.DrawRectangle(pen, r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3);
                return;
            case Chrome.XP:
            {
                using var p = Theme.RoundRect(r, P(5));
                using (var lg = new LinearGradientBrush(r, Theme.Lighten(c, 0.22f), Theme.Darken(c, 0.12f), LinearGradientMode.Vertical)) g.FillPath(lg, p);
                // 입체 테 (밝은 위·왼쪽, 어두운 아래·오른쪽)
                float w = Math.Max(2, 2 * S);
                using (var pl = new Pen(Color.FromArgb(150, 255, 255, 255), w)) { g.DrawLine(pl, r.X + P(5), r.Y + w / 2, r.Right - P(5), r.Y + w / 2); g.DrawLine(pl, r.X + w / 2, r.Y + P(5), r.X + w / 2, r.Bottom - P(5)); }
                using (var pd = new Pen(Color.FromArgb(120, 0, 0, 0), w)) { g.DrawLine(pd, r.X + P(5), r.Bottom - w / 2, r.Right - P(5), r.Bottom - w / 2); g.DrawLine(pd, r.Right - w / 2, r.Y + P(5), r.Right - w / 2, r.Bottom - P(5)); }
                if (on) using (var pen = new Pen(Hx(0xFFD24A), Math.Max(2, 3 * S))) g.DrawPath(pen, p);
                return;
            }
            case Chrome.Win7:
            {
                using var p = Theme.RoundRect(r, P(7));
                using (var lg = new LinearGradientBrush(r, Theme.Lighten(c, 0.18f), Theme.Darken(c, 0.1f), LinearGradientMode.Vertical)) g.FillPath(lg, p);
                var hr = new RectangleF(r.X + P(3), r.Y + P(3), r.Width - P(6), r.Height * 0.46f);
                using (var hp = Theme.RoundRect(hr, P(5))) using (var lg = new LinearGradientBrush(hr, Color.FromArgb(120, 255, 255, 255), Color.FromArgb(20, 255, 255, 255), LinearGradientMode.Vertical)) g.FillPath(lg, hp);
                using (var pen = new Pen(Color.FromArgb(on ? 255 : 140, 255, 255, 255), Math.Max(1, (on ? 3 : 1) * S))) g.DrawPath(pen, p);
                using (var p2 = Theme.RoundRect(RectangleF.Inflate(r, S, S), P(8))) using (var pen = new Pen(Color.FromArgb(110, 0, 0, 0), Math.Max(1, S))) g.DrawPath(pen, p2);
                return;
            }
            case Chrome.Mac:
            {
                float rr = r.Width * 0.225f;   // 앱 아이콘 모양
                using (var sh = Theme.RoundRect(new RectangleF(r.X, r.Y + P(6), r.Width, r.Height), rr)) using (var b = new SolidBrush(Color.FromArgb(45, 0, 0, 0))) g.FillPath(b, sh);
                using var p = Theme.RoundRect(r, rr);
                using (var lg = new LinearGradientBrush(r, Theme.Lighten(c, 0.16f), Theme.Darken(c, 0.06f), LinearGradientMode.Vertical)) g.FillPath(lg, p);
                if (on) using (var pen = new Pen(Color.White, Math.Max(2, 3 * S))) g.DrawPath(pen, p);
                return;
            }
            case Chrome.Win11:
            case Chrome.Ubuntu:
            {
                using var p = Theme.RoundRect(r, Ch == Chrome.Win11 ? P(9) : P(14));
                using (var b = new SolidBrush(c)) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(on ? 230 : 40, 255, 255, 255), Math.Max(1, (on ? 3 : 1) * S))) g.DrawPath(pen, p);
                return;
            }
            default:
            {
                using var path = Theme.RoundRect(r, deckRadius);
                using (var br = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Theme.Lighten(c, 0.08f), Theme.Darken(c, 0.06f), LinearGradientMode.Vertical)) g.FillPath(br, path);
                if (on) using (var pen = new Pen(Color.FromArgb(220, 255, 255, 255), Math.Max(2, 3 * S))) g.DrawPath(pen, path);
                return;
            }
        }
    }

    /// <summary>XP: 로고 자리를 '시작' 단추처럼 (초록 · 오른쪽 둥근)</summary>
    float PaintXpStart(Graphics g, RectangleF r, string text, Font f)
    {
        float w = Measure(text, f).Width + P(60);
        var sr = new RectangleF(r.X, r.Y, w, r.Height);
        using var p = new GraphicsPath();
        float d = sr.Height;
        p.AddLine(sr.X, sr.Y, sr.Right - d / 2, sr.Y); p.AddArc(sr.Right - d, sr.Y, d, d, 270, 180); p.AddLine(sr.Right - d / 2, sr.Bottom, sr.X, sr.Bottom); p.CloseFigure();
        using (var lg = new LinearGradientBrush(sr, Hx(0x3C9A3C), Hx(0x2E7D2E), LinearGradientMode.Vertical) { InterpolationColors = new ColorBlend { Colors = new[] { Hx(0x5DB85D), Hx(0x3A9B3A), Hx(0x2F842F), Hx(0x2B6E2B) }, Positions = new[] { 0f, 0.2f, 0.8f, 1f } } }) g.FillPath(lg, p);
        Txt(g, text, f, new RectangleF(sr.X + P(24), sr.Y, sr.Width - P(30), sr.Height), Color.White);
        return w;
    }
}
