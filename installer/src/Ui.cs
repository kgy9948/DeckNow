using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NowSetup
{
    /// <summary>색 · 크기 (Windows 11 Fluent 느낌, Windows 앱 모드가 어두우면 다크)</summary>
    static class Ui
    {
        public static readonly bool Dark = ReadDark();
        public static readonly float S = ReadScale();
        public static int P(float px) => (int)Math.Round(px * S);

        public static readonly Color Window = Dark ? C(0x202020) : C(0xF3F3F3);
        public static readonly Color Card = Dark ? C(0x2B2B2B) : C(0xFFFFFF);
        public static readonly Color Card2 = Dark ? C(0x323232) : C(0xF7F7F7);
        public static readonly Color Border = Dark ? C(0x3A3A3A) : C(0xE3E3E3);
        public static readonly Color Text = Dark ? C(0xFFFFFF) : C(0x1B1B1B);
        public static readonly Color Sub = Dark ? C(0xB8B8B8) : C(0x616161);
        public static readonly Color Accent = Dark ? C(0x60CDFF) : C(0x005FB8);
        public static readonly Color AccentText = Dark ? C(0x000000) : C(0xFFFFFF);
        public static readonly Color Danger = Dark ? C(0xFF99A4) : C(0xC42B1C);
        public static readonly Color Input = Dark ? C(0x2D2D2D) : C(0xFFFFFF);

        public static readonly Font Body = new Font("Segoe UI", 9.75f);
        public static readonly Font Small = new Font("Segoe UI", 8.75f);
        public static readonly Font Bold = new Font("Segoe UI Semibold", 10.5f);
        public static readonly Font Title = new Font("Segoe UI Semibold", 16f);
        public static readonly Font Heading = new Font("Segoe UI Semibold", 12.5f);

        static Color C(int rgb) => Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);

        static bool ReadDark()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) return k?.GetValue("AppsUseLightTheme") is int v && v == 0; }
            catch { return false; }
        }
        static float ReadScale()
        {
            try { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(1f, g.DpiX / 96f); } catch { return 1f; }
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
        public static void DarkTitle(Form f)
        {
            if (!Dark) return;
            try { int on = 1; if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref on, 4); } catch { }
        }

        public static Bitmap Logo(int px)
        {
            try
            {
                using (var s = typeof(Ui).Assembly.GetManifestResourceStream("logo.ico"))
                using (var ico = new Icon(s, new Size(256, 256)))
                using (var big = ico.ToBitmap())
                {
                    var b = new Bitmap(px, px);
                    using (var g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(big, 0, 0, px, px); }
                    return b;
                }
            }
            catch { return new Bitmap(px, px); }
        }

        /// <summary>긴 경로를 가운데 … 로 줄여 폭에 맞춤 (경로는 줄바꿈이 안 돼서 잘리기 때문)</summary>
        public static string Fit(string path, Font f, int width)
        {
            if (string.IsNullOrEmpty(path) || TextRenderer.MeasureText(path, f).Width <= width) return path;
            int head = Math.Min(path.Length / 3, 3 + (path.IndexOf('\\', 3) < 0 ? 0 : path.IndexOf('\\', 3)));
            string a = path.Substring(0, Math.Max(3, head));
            for (int cut = a.Length + 1; cut < path.Length; cut++)
            {
                string s = a + "…" + path.Substring(cut);
                if (TextRenderer.MeasureText(s, f).Width <= width) return s;
            }
            return path;
        }

        public static Icon AppIcon()
        {
            try { using (var s = typeof(Ui).Assembly.GetManifestResourceStream("logo.ico")) return new Icon(s); } catch { return null; }
        }

        /// <summary>새 폴더 고르기 창 (Vista 이후 방식, 안 되면 옛 창)</summary>
        public static string PickFolder(IWin32Window owner, string start, string title)
        {
            try
            {
                var d = (IFileDialog)new FileOpenDialogRcw();
                d.SetOptions(0x20 | 0x40 | 0x800);   // PICKFOLDERS | FORCEFILESYSTEM | PATHMUSTEXIST
                d.SetTitle(title);
                string s = start;
                while (!string.IsNullOrEmpty(s) && !Directory.Exists(s)) s = Path.GetDirectoryName(s);
                if (!string.IsNullOrEmpty(s) && SHCreateItemFromParsingName(s, IntPtr.Zero, typeof(IShellItem).GUID, out var item) == 0) d.SetFolder(item);
                if (d.Show(owner?.Handle ?? IntPtr.Zero) != 0) return null;
                d.GetResult(out var res);
                res.GetDisplayName(0x80058000, out string path);
                return path;
            }
            catch
            {
                using (var fb = new FolderBrowserDialog { Description = title, SelectedPath = start ?? "", ShowNewFolderButton = true })
                    return fb.ShowDialog(owner) == DialogResult.OK ? fb.SelectedPath : null;
            }
        }

        /// <summary>파일 고르기 (설치 파일 찾기)</summary>
        public static string PickFile(IWin32Window owner, string title, string filter)
        {
            using (var o = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true })
                return o.ShowDialog(owner) == DialogResult.OK ? o.FileName : null;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IShellItem item);

        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FileOpenDialogRcw { }
        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint c, IntPtr f);
            void SetFileTypeIndex(uint i);
            void GetFileTypeIndex(out uint i);
            void Advise(IntPtr sink, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint fos);
            void GetOptions(out uint fos);
            void SetDefaultFolder(IShellItem si);
            void SetFolder(IShellItem si);
            void GetFolder(out IShellItem si);
            void GetCurrentSelection(out IShellItem si);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetResult(out IShellItem si);
        }
        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem si);
            void GetDisplayName(uint sigdn, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }
    }

    /// <summary>평평한 버튼 (강조 / 보통 / 위험)</summary>
    sealed class Btn : Button
    {
        public enum Kind { Normal, Primary, Danger }
        readonly Kind _k;
        public Btn(string text, Kind k = Kind.Normal)
        {
            _k = k; Text = text; Font = Ui.Body; FlatStyle = FlatStyle.Flat; Cursor = Cursors.Hand;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; MinimumSize = new Size(Ui.P(100), Ui.P(34));
            Padding = new Padding(Ui.P(12), 0, Ui.P(12), 0); Margin = new Padding(Ui.P(8), 0, 0, 0);
            UseVisualStyleBackColor = false; Apply();
        }
        void Apply()
        {
            var bg = _k == Kind.Primary ? Ui.Accent : _k == Kind.Danger ? Ui.Danger : Ui.Card2;
            BackColor = Enabled ? bg : Ui.Border;
            ForeColor = _k == Kind.Normal ? Ui.Text : Ui.AccentText;
            FlatAppearance.BorderSize = _k == Kind.Normal ? 1 : 0;
            FlatAppearance.BorderColor = Ui.Border;
            FlatAppearance.MouseOverBackColor = Mix(bg, Ui.Dark ? Color.White : Color.Black, 0.08f);
            FlatAppearance.MouseDownBackColor = Mix(bg, Ui.Dark ? Color.White : Color.Black, 0.16f);
        }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Apply(); }
        protected override bool ShowFocusCues => false;
        public static Color Mix(Color a, Color b, float t) => Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    /// <summary>제목 + 설명이 있는 큰 선택 버튼 (제거 방식 고르기)</summary>
    sealed class Choice : Control
    {
        public string Head, Desc; public bool Danger; bool _hover, _down;
        public Choice(string head, string desc, int width, bool danger = false)
        {
            Head = head; Desc = desc; Danger = danger; Width = width; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Margin = new Padding(0, 0, 0, Ui.P(8)); TabStop = true;
            Height = Measure();
        }
        int Measure()
        {
            int w = Width - Ui.P(32);
            var h1 = TextRenderer.MeasureText(Head, Ui.Bold, new Size(w, 0), TextFormatFlags.WordBreak);
            var h2 = TextRenderer.MeasureText(Desc, Ui.Small, new Size(w, 0), TextFormatFlags.WordBreak);
            return h1.Height + h2.Height + Ui.P(26);
        }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        public void PerformClick() => OnClick(EventArgs.Empty);
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) OnClick(EventArgs.Empty); base.OnKeyDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            var bg = _down ? Btn.Mix(Ui.Card, Ui.Dark ? Color.White : Color.Black, 0.1f) : _hover ? Btn.Mix(Ui.Card, Ui.Dark ? Color.White : Color.Black, 0.05f) : Ui.Card;
            g.Clear(Parent?.BackColor ?? Ui.Window);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Round(r, Ui.P(6)))
            using (var b = new SolidBrush(bg))
            using (var pen = new Pen(Focused || _hover ? (Danger ? Ui.Danger : Ui.Accent) : Ui.Border, Focused ? 2 : 1))
            { g.FillPath(b, path); g.DrawPath(pen, path); }
            int x = Ui.P(16), w = Width - Ui.P(32), y = Ui.P(11);
            var h1 = TextRenderer.MeasureText(Head, Ui.Bold, new Size(w, 0), TextFormatFlags.WordBreak);
            TextRenderer.DrawText(g, Head, Ui.Bold, new Rectangle(x, y, w, h1.Height), Danger ? Ui.Danger : Ui.Text, TextFormatFlags.WordBreak);
            TextRenderer.DrawText(g, Desc, Ui.Small, new Rectangle(x, y + h1.Height + Ui.P(3), w, Height - y - h1.Height), Ui.Sub, TextFormatFlags.WordBreak);
        }
        static GraphicsPath Round(Rectangle r, int rad)
        {
            var p = new GraphicsPath(); int d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
    }

    /// <summary>진행 막대 (강조색)</summary>
    sealed class Bar : Control
    {
        double _v; public double Value { get => _v; set { _v = Math.Max(0, Math.Min(1, value)); Invalidate(); } }
        public Bar() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true); Height = Ui.P(6); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Ui.Border);
            using (var b = new SolidBrush(Ui.Accent)) e.Graphics.FillRectangle(b, 0, 0, (int)(Width * _v), Height);
        }
    }

    /// <summary>머리(로고 · 제목) + 본문 + 아래 버튼 줄. 본문 높이에 맞춰 창 높이를 정한다 (글자가 잘리지 않게)</summary>
    class Frame : Form
    {
        protected readonly int W = Ui.P(560);
        readonly Panel _head = new Panel(), _foot = new Panel();
        protected readonly FlowLayoutPanel Body = new FlowLayoutPanel(), Buttons = new FlowLayoutPanel();
        protected readonly Label FootNote = new Label();
        readonly PictureBox _logo = new PictureBox();
        readonly Label _title = new Label(), _sub = new Label();
        readonly LinkLabel _lang = new LinkLabel();
        protected Action Rebuild;
        public int ExitCode = 2;

        public Frame()
        {
            Font = Ui.Body; BackColor = Ui.Window; ForeColor = Ui.Text;
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None; Icon = Ui.AppIcon(); ShowIcon = true;

            _head.BackColor = Ui.Card; _head.Dock = DockStyle.Top; _head.Height = Ui.P(92);
            _head.Paint += (s, e) => { using (var p = new Pen(Ui.Border)) e.Graphics.DrawLine(p, 0, _head.Height - 1, _head.Width, _head.Height - 1); };
            _logo.Image = Ui.Logo(Ui.P(52)); _logo.SizeMode = PictureBoxSizeMode.AutoSize; _logo.Location = new Point(Ui.P(24), Ui.P(20));
            _title.Font = Ui.Title; _title.AutoSize = true; _title.Location = new Point(Ui.P(90), Ui.P(16)); _title.ForeColor = Ui.Text;
            _sub.Font = Ui.Small; _sub.AutoSize = true; _sub.Location = new Point(Ui.P(92), Ui.P(54)); _sub.ForeColor = Ui.Sub;
            _sub.MaximumSize = new Size(Ui.P(440), 0);
            _lang.AutoSize = true; _lang.Font = Ui.Small; _lang.LinkColor = Ui.Accent; _lang.ActiveLinkColor = Ui.Accent; _lang.LinkBehavior = LinkBehavior.HoverUnderline;
            _lang.LinkClicked += (s, e) => { L.Ko = !L.Ko; Rebuild?.Invoke(); };
            _head.Controls.AddRange(new Control[] { _logo, _title, _sub, _lang });

            Body.FlowDirection = FlowDirection.TopDown; Body.WrapContents = false; Body.Dock = DockStyle.Fill;
            Body.Padding = new Padding(Ui.P(28), Ui.P(20), Ui.P(28), Ui.P(12)); Body.BackColor = Ui.Window; Body.AutoScroll = false;

            _foot.Dock = DockStyle.Bottom; _foot.Height = Ui.P(64); _foot.BackColor = Ui.Card;
            _foot.Paint += (s, e) => { using (var p = new Pen(Ui.Border)) e.Graphics.DrawLine(p, 0, 0, _foot.Width, 0); };
            Buttons.FlowDirection = FlowDirection.RightToLeft; Buttons.AutoSize = true; Buttons.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Buttons.WrapContents = false; Buttons.BackColor = Ui.Card;
            FootNote.AutoSize = true; FootNote.Font = Ui.Small; FootNote.ForeColor = Ui.Sub; FootNote.BackColor = Ui.Card;
            _foot.Controls.Add(Buttons); _foot.Controls.Add(FootNote);
            _foot.Layout += (s, e) =>
            {
                Buttons.Location = new Point(_foot.Width - Buttons.Width - Ui.P(24), (_foot.Height - Buttons.Height) / 2);
                FootNote.Location = new Point(Ui.P(24), (_foot.Height - FootNote.Height) / 2);
            };

            Controls.Add(Body); Controls.Add(_foot); Controls.Add(_head);
            ClientSize = new Size(W + Ui.P(56), Ui.P(420));
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Ui.DarkTitle(this); }

        /// <summary>개발용: 화면 밖에 띄운 채 지금 화면을 PNG 로</summary>
        public void Snap(string file)
        {
            if (!Visible) { StartPosition = FormStartPosition.Manual; Location = new Point(-30000, -30000); ShowInTaskbar = false; Show(); }
            Application.DoEvents();
            using (var b = new Bitmap(Width, Height)) { DrawToBitmap(b, new Rectangle(0, 0, Width, Height)); b.Save(file, System.Drawing.Imaging.ImageFormat.Png); }
        }

        protected void Header(string title, string sub)
        {
            _title.Text = title; _sub.Text = sub;
            _lang.Text = L.Ko ? "English" : "한국어";
            _lang.Location = new Point(ClientSize.Width - _lang.PreferredWidth - Ui.P(20), Ui.P(12));
            int h = Math.Max(Ui.P(92), _sub.Top + _sub.PreferredHeight + Ui.P(16));
            _head.Height = h;
        }

        protected static void Show(Control c, bool on) { c.Visible = on; c.Tag = on ? null : "hidden"; }

        /// <summary>본문 · 버튼을 비우고 새로 채울 준비</summary>
        protected void Clear()
        {
            Body.SuspendLayout();
            foreach (Control c in Body.Controls) c.Dispose();
            Body.Controls.Clear();
            foreach (Control c in Buttons.Controls) c.Dispose();
            Buttons.Controls.Clear(); FootNote.Text = "";
            AcceptButton = null; CancelButton = null;
        }

        /// <summary>채운 뒤: 본문 높이에 맞춰 창 크기</summary>
        protected void Done()
        {
            Body.ResumeLayout(true);
            int bodyH = Body.Padding.Vertical;
            // 창을 띄우기 전엔 Visible 이 모두 false 라서, 숨긴 것은 Tag="hidden" 으로 구분
            foreach (Control c in Body.Controls)
            {
                if (c.Tag as string == "hidden") continue;
                int h = c.AutoSize ? c.GetPreferredSize(new Size(c.MaximumSize.Width > 0 ? c.MaximumSize.Width : W, 0)).Height : c.Height;
                bodyH += h + c.Margin.Vertical;
            }
            ClientSize = new Size(W + Ui.P(56), _head.Height + Math.Max(Ui.P(200), bodyH) + _foot.Height);
            _foot.PerformLayout();
        }

        // ── 본문 만들기 도우미 ──
        protected Label H(string text) => Add(new Label { Text = text, Font = Ui.Heading, ForeColor = Ui.Text, Margin = new Padding(0, 0, 0, Ui.P(10)) });
        protected Label Section(string text) => Add(new Label { Text = text, Font = Ui.Bold, ForeColor = Ui.Text, Margin = new Padding(0, Ui.P(10), 0, Ui.P(4)) });
        protected Label Para(string text, bool sub = false, int indent = 0, Color? color = null) =>
            Add(new Label { Text = text, Font = sub ? Ui.Small : Ui.Body, ForeColor = color ?? (sub ? Ui.Sub : Ui.Text), Margin = new Padding(indent, 0, 0, Ui.P(sub ? 4 : 8)) }, indent);

        protected T Add<T>(T c, int indent = 0) where T : Control
        {
            if (c is Label l) { l.AutoSize = true; l.MaximumSize = new Size(W - indent, 0); }
            Body.Controls.Add(c); return c;
        }

        protected CheckBox Check(string text, bool on)
        {
            var c = new CheckBox { Text = text, Checked = on, AutoSize = true, MaximumSize = new Size(W, 0), ForeColor = Ui.Text, Margin = new Padding(0, Ui.P(2), 0, Ui.P(2)), FlatStyle = FlatStyle.System };
            if (Ui.Dark) c.FlatStyle = FlatStyle.Standard;
            return Add(c);
        }
        protected RadioButton Radio(string text, bool on)
        {
            var c = new RadioButton { Text = text, Checked = on, AutoSize = true, MaximumSize = new Size(W, 0), ForeColor = Ui.Text, Margin = new Padding(0, Ui.P(2), 0, Ui.P(2)) };
            return Add(c);
        }
        protected LinkLabel Link(string text, Action click, int indent = 0)
        {
            var l = new LinkLabel { Text = text, AutoSize = true, Font = Ui.Small, LinkColor = Ui.Accent, ActiveLinkColor = Ui.Accent, LinkBehavior = LinkBehavior.HoverUnderline, Margin = new Padding(indent, 0, 0, Ui.P(6)) };
            l.LinkClicked += (s, e) => click();
            return Add(l, indent);
        }
        protected Btn Button(string text, Btn.Kind k, Action click)
        {
            var b = new Btn(text, k); b.Click += (s, e) => click(); Buttons.Controls.Add(b); return b;
        }
    }
}
