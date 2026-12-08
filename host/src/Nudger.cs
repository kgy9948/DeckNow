using System.Drawing;
using System.Windows.Forms;

namespace PcLink;

/// <summary>
/// 화면이 멈춰 있으면 Windows 화면 캡처(gfxcapture)가 새 프레임을 보내지 않고, AMF 인코더는 다음 프레임이 와야
/// 앞 프레임을 내보낸다. 그래서 정지 화면 모니터는 아예 안 보이거나 마지막 변화가 늦게 보인다.
/// 스트림이 150ms 넘게 멈춘 모니터에만, 오른쪽 아래 구석 1픽셀짜리(거의 투명 2%, 클릭 통과) 창의 색을
/// 아주 조금 바꿔 새 프레임을 만들게 한다. 눈에는 보이지 않는다.
/// </summary>
static class Nudger
{
    static Thread _thread;
    static readonly Dictionary<Rectangle, PixelForm> _forms = new();

    public static void Start()
    {
        if (_thread != null) return;
        _thread = new Thread(() =>
        {
            var t = new System.Windows.Forms.Timer { Interval = 40 };
            int tick = 0;
            t.Tick += (s, e) =>
            {
                tick++;
                List<Rectangle> stalled;
                try { stalled = ScreenStream.StalledMonitors(); } catch { return; }
                foreach (var r in stalled)
                {
                    if (!_forms.TryGetValue(r, out var f) || f.IsDisposed) { f = new PixelForm(r); _forms[r] = f; f.Show(); }
                    f.BackColor = (tick & 1) == 0 ? Color.Black : Color.FromArgb(6, 6, 6);
                    // 전체 화면 게임·영상(맨 위 창)에 가려지면 새 프레임이 안 생긴다 → 1초마다 다시 맨 위로
                    if (tick % 25 == 0) SetWindowPos(f.Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);   // HWND_TOPMOST, NOSIZE|NOMOVE|NOACTIVATE
                }
                // 더 이상 필요 없는 창 닫기
                foreach (var k in _forms.Keys.Where(k => !stalled.Contains(k)).ToList())
                    if (_forms[k].Idle++ > 50) { _forms[k].Close(); _forms.Remove(k); }
                foreach (var k in stalled) _forms[k].Idle = 0;
            };
            t.Start();
            Application.Run();
        }) { IsBackground = true, Name = "nudger" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

    sealed class PixelForm : Form
    {
        public int Idle;
        public PixelForm(Rectangle mon)
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(mon.Right - 1, mon.Bottom - 1, 1, 1); Opacity = 0.02; BackColor = Color.Black;
        }
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80 /*TOOLWINDOW*/ | 0x20 /*TRANSPARENT*/ | 0x08000000 /*NOACTIVATE*/ | 0x80000 /*LAYERED*/; return cp; }
        }
        protected override void OnShown(EventArgs e) { base.OnShown(e); Size = new Size(1, 1); Location = new Point(Bounds.X, Bounds.Y); }
    }
}
