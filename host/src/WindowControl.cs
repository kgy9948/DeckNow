using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace PcLink;

/// <summary>
/// 덱 동작 '창 제어' (type = window).
///   op: focus(그 앱 창을 앞으로 · 없으면 path 로 실행) · minimize · maximize(최대화 ↔ 원래 크기) · close · topmost(항상 위 켜기/끄기) · next_monitor(다음 모니터로)
///   app: 실행 파일 이름 (chrome · discord.exe). 비우면 지금 앞에 있는 창. path: focus 에서 앱이 없을 때 실행할 경로 (선택)
/// </summary>
public static class WindowControl
{
    public static string Run(JsonNode a)
    {
        string op = ((string)a["op"] ?? "focus").Trim().ToLowerInvariant();
        if (op is not ("focus" or "minimize" or "maximize" or "close" or "topmost" or "next_monitor")) throw new ArgumentException("알 수 없는 창 동작: " + op);
        string app = Norm((string)a["app"]);
        IntPtr h = app.Length > 0 ? FindAppWindow(app) : GetForegroundWindow();
        if (op == "focus")
        {
            if (app.Length == 0) throw new ArgumentException("앞으로 가져올 앱(실행 파일 이름)을 적으세요");
            if (h == IntPtr.Zero)
            {
                if (string.IsNullOrWhiteSpace((string)a["path"])) throw new InvalidOperationException($"'{app}' 창이 없습니다 (실행할 경로를 적으면 없을 때 실행합니다)");
                Process.Start(Deck.LaunchInfo(new JsonObject { ["path"] = (string)a["path"] }))?.Dispose();
                return "실행: " + app;
            }
            Focus(h);
            return IsIconic(h) ? throw new InvalidOperationException(Denied(app)) : "앞으로: " + app;
        }
        if (h == IntPtr.Zero || h == GetShellWindow()) throw new InvalidOperationException(app.Length > 0 ? $"'{app}' 창이 없습니다" : "앞에 있는 창이 없습니다");
        switch (op)
        {
            case "minimize": if (!ShowWindowAsync(h, SW_MINIMIZE)) throw new InvalidOperationException(Denied(app)); return "최소화";
            case "maximize":
                bool max = IsZoomed(h);
                if (!ShowWindowAsync(h, max ? SW_RESTORE : SW_MAXIMIZE)) throw new InvalidOperationException(Denied(app));
                return max ? "원래 크기" : "최대화";
            // X 를 누른 것과 같게 (아래 AppWindow 참고): WM_CLOSE 를 바로 보내면 저장할지 묻지 않고 끝나는 앱이 있다
            case "close": if (!PostMessage(h, WM_SYSCOMMAND, (IntPtr)SC_CLOSE, IntPtr.Zero)) throw new InvalidOperationException(Denied(app)); return "창 닫기";
            case "topmost":
            {
                bool top = (GetWindowLongW(h, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;
                if (!SetWindowPos(h, top ? HWND_NOTOPMOST : HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE)) throw new InvalidOperationException(Denied(app));
                return top ? "항상 위 끔" : "항상 위 켬";
            }
            case "next_monitor": return NextMonitor(h);
            default: throw new ArgumentException("알 수 없는 창 동작: " + op);
        }
    }

    /// <summary>그 앱의 창이 보이면 앞으로 (없으면 false)</summary>
    public static bool TryFront(string exe)
    {
        var h = FindAppWindow(exe);
        if (h == IntPtr.Zero) return false;
        Focus(h); return true;
    }

    /// <summary>Now 앱의 창 동작: front · minimize · close.
    /// 닫기는 사용자가 X 를 누른 것과 같은 SC_CLOSE — WM_CLOSE 를 바로 보내면 WinForms 앱이 '작업 관리자가 닫음' 으로 보아
    /// 저장할지 묻지 않거나 알림 영역으로 숨지 않고 끝나 버린다</summary>
    public static void AppWindow(string exe, string op)
    {
        var h = FindAppWindow(exe);
        if (h == IntPtr.Zero) throw new InvalidOperationException($"'{exe}' 창이 없습니다");
        if (op == "front") { Focus(h); return; }
        // 관리자 권한으로 켠 앱의 창은 일반 권한 DeckNow 가 조작할 수 없음
        if (!PostMessage(h, WM_SYSCOMMAND, (IntPtr)(op == "close" ? SC_CLOSE : SC_MINIMIZE), IntPtr.Zero)) throw new InvalidOperationException(Denied(exe));
    }

    /// <summary>관리자 권한으로 켠 창은 일반 권한의 TapDeck 이 움직일 수 없다</summary>
    static string Denied(string app) => $"'{(app.Length > 0 ? app : "앞 창")}' 이(가) 관리자 권한으로 켜져 있어 조작할 수 없습니다. TapDeck 도 관리자 권한으로 켜세요";

    static string Norm(string s)
    {
        s = (s ?? "").Trim().Trim('"');
        if (s.Contains('\\') || s.Contains('/')) s = Path.GetFileName(s);
        if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s[..^4];
        return s;
    }

    /// <summary>화면 조각: 그 프로그램의 창 (제목 일부를 적었으면 그 글자가 든 것만)</summary>
    public static IntPtr FindWindow(string exe, string title) => FindAppWindow(exe, title);
    public static void Front(IntPtr h) => Focus(h);

    /// <summary>그 프로그램의 보이는 최상위 창 (가장 위에 있는 것부터)</summary>
    static IntPtr FindAppWindow(string exe, string title = "")
    {
        var pids = new HashSet<uint>();
        foreach (var p in Process.GetProcessesByName(exe)) { pids.Add((uint)p.Id); p.Dispose(); }
        if (pids.Count == 0) return IntPtr.Zero;
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || GetWindow(h, GW_OWNER) != IntPtr.Zero) return true;
            if ((GetWindowLongW(h, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0) return true;
            if (GetWindowTextLengthW(h) == 0) return true;
            GetWindowThreadProcessId(h, out uint pid);
            if (!pids.Contains(pid)) return true;
            if (title.Length > 0) { var sb = new System.Text.StringBuilder(300); GetWindowTextW(h, sb, 300); if (!sb.ToString().Contains(title, StringComparison.OrdinalIgnoreCase)) return true; }
            found = h; return false;   // EnumWindows 는 위(Z 순서)부터
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>백그라운드 프로그램은 SetForegroundWindow 가 막힐 수 있어 Alt 를 한 번 눌렀다 떼고(포그라운드 잠금 풀기) 앞 창 스레드에 붙어서 바꾼다</summary>
    static void Focus(IntPtr h)
    {
        if (IsIconic(h)) ShowWindow(h, SW_RESTORE);
        if (SetForegroundWindow(h)) return;
        keybd_event(VK_MENU, 0, 0, UIntPtr.Zero);
        keybd_event(VK_MENU, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        if (SetForegroundWindow(h)) return;
        uint fg = GetWindowThreadProcessId(GetForegroundWindow(), out _), me = GetCurrentThreadId();
        if (fg != me && AttachThreadInput(me, fg, true))
        {
            try { BringWindowToTop(h); SetForegroundWindow(h); }
            finally { AttachThreadInput(me, fg, false); }
        }
    }

    /// <summary>창을 다음 모니터로 옮긴다 (모니터 안에서의 상대 위치 · 최대화 상태 유지)</summary>
    static string NextMonitor(IntPtr h)
    {
        var screens = Screen.AllScreens.OrderBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).ToArray();
        if (screens.Length < 2) throw new InvalidOperationException("모니터가 하나뿐입니다");
        var cur = Screen.FromHandle(h);
        int i = Array.FindIndex(screens, s => s.DeviceName == cur.DeviceName);
        var next = screens[(i + 1) % screens.Length];
        bool max = IsZoomed(h);
        if (max) ShowWindow(h, SW_RESTORE);
        GetWindowRect(h, out var r);
        var from = cur.WorkingArea; var to = next.WorkingArea;
        int w = Math.Min(r.R - r.L, to.Width), hh = Math.Min(r.B - r.T, to.Height);
        double fx = from.Width > w ? (double)(r.L - from.X) / Math.Max(1, from.Width - (r.R - r.L)) : 0;
        double fy = from.Height > hh ? (double)(r.T - from.Y) / Math.Max(1, from.Height - (r.B - r.T)) : 0;
        int x = to.X + (int)(Math.Clamp(fx, 0, 1) * (to.Width - w)), y = to.Y + (int)(Math.Clamp(fy, 0, 1) * (to.Height - hh));
        SetWindowPos(h, IntPtr.Zero, x, y, w, hh, SWP_NOZORDER | SWP_NOACTIVATE);
        if (max) ShowWindow(h, SW_MAXIMIZE);
        return "다음 모니터로: " + (Array.IndexOf(screens, next) + 1) + "번";
    }

    const int SW_MAXIMIZE = 3, SW_MINIMIZE = 6, SW_RESTORE = 9, GW_OWNER = 4, GWL_EXSTYLE = -20;
    const int WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80;
    const uint WM_SYSCOMMAND = 0x112, SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, KEYEVENTF_KEYUP = 2;
    const int SC_MINIMIZE = 0xF020, SC_CLOSE = 0xF060;
    const byte VK_MENU = 0x12;
    static readonly IntPtr HWND_TOPMOST = new(-1), HWND_NOTOPMOST = new(-2);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int GetWindowTextLengthW(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, System.Text.StringBuilder s, int n);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
    [DllImport("user32.dll", SetLastError = true)] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
}
