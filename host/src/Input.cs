using System.Runtime.InteropServices;

namespace PcLink;

/// <summary>마우스·키보드 입력 주입 (SendInput)</summary>
public static class Input
{
    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT { public int dx, dy; public int mouseData; public uint dwFlags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Explicit)]
    struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)]
    struct INPUT { public uint type; public INPUTUNION u; }

    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);

    const uint MOVE = 0x1, LDOWN = 0x2, LUP = 0x4, RDOWN = 0x8, RUP = 0x10, MDOWN = 0x20, MUP = 0x40, WHEEL = 0x800, HWHEEL = 0x1000, ABSOLUTE = 0x8000, VIRTUALDESK = 0x4000;
    const uint KEYUP = 0x2, UNICODE = 0x4, EXTENDED = 0x1;

    static void Send(params INPUT[] i)
    {
        if (DevDry.On) { DevDry.Skip("input " + string.Join(" ", i.Select(x => x.type == 0 ? "m" + x.u.mi.dwFlags.ToString("x") : (x.u.ki.dwFlags & UNICODE) != 0 ? "u" + x.u.ki.wScan : (x.u.ki.wVk == 0 ? "?" : Name(x.u.ki.wVk)) + ((x.u.ki.dwFlags & KEYUP) != 0 ? "-" : "+")))); return; }
        BootAgent.AttachInputDesktop(); SendInput((uint)i.Length, i, Marshal.SizeOf<INPUT>());
    }
    static INPUT M(uint flags, int dx = 0, int dy = 0, int data = 0) => new() { type = 0, u = new INPUTUNION { mi = new MOUSEINPUT { dx = dx, dy = dy, dwFlags = flags, mouseData = data } } };

    /// <summary>상대 이동 (터치패드)</summary>
    public static void MoveBy(int dx, int dy) => Send(M(MOVE, dx, dy));

    /// <summary>절대 위치 (0..1, 가상 데스크톱 전체 또는 지정 모니터 사각형 기준)</summary>
    public static void MoveTo(double x, double y, System.Drawing.Rectangle? screen = null)
    {
        int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77), vw = GetSystemMetrics(78), vh = GetSystemMetrics(79);
        var r = screen ?? new System.Drawing.Rectangle(vx, vy, vw, vh);
        double px = r.X + Math.Clamp(x, 0, 1) * (r.Width - 1), py = r.Y + Math.Clamp(y, 0, 1) * (r.Height - 1);
        int ax = (int)Math.Round((px - vx) * 65535.0 / Math.Max(1, vw - 1));
        int ay = (int)Math.Round((py - vy) * 65535.0 / Math.Max(1, vh - 1));
        Send(M(MOVE | ABSOLUTE | VIRTUALDESK, ax, ay));
    }

    public static void Button(string button, string action)
    {
        uint down = button switch { "right" => RDOWN, "middle" => MDOWN, _ => LDOWN };
        uint up = button switch { "right" => RUP, "middle" => MUP, _ => LUP };
        switch (action)
        {
            case "down": Send(M(down)); break;
            case "up": Send(M(up)); break;
            case "double": Send(M(down), M(up), M(down), M(up)); break;
            default: Send(M(down), M(up)); break;
        }
    }

    /// <summary>스크롤 (120 = 한 칸). horizontal 이면 가로</summary>
    public static void Scroll(int amount, bool horizontal = false) => Send(M(horizontal ? HWHEEL : WHEEL, data: amount));

    static readonly HashSet<ushort> Extended = new() { 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2D, 0x2E, 0x5B, 0x5C, 0x5D, 0x6F, 0x90, 0xA3, 0xA5 };
    static INPUT K(ushort vk, bool up)
    {
        uint flags = up ? KEYUP : 0;
        if (Extended.Contains(vk) || (vk >= 0xA6 && vk <= 0xB7)) flags |= EXTENDED;
        return new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wVk = vk, wScan = (ushort)MapVirtualKey(vk, 0), dwFlags = flags } } };
    }

    /// <summary>이름을 모르면 아무 키나 누르지 않고 알려 준다</summary>
    public static ushort Known(string name) { ushort v = Vk(name ?? ""); return v != 0 ? v : throw new ArgumentException("알 수 없는 키: " + name); }
    public static void KeyDown(ushort vk) => Send(K(vk, false));
    public static void KeyUp(ushort vk) => Send(K(vk, true));
    public static void KeyPress(ushort vk) => Send(K(vk, false), K(vk, true));

    /// <summary>"ctrl+shift+esc", "win+d", "alt+f4", "f12", "media_play_pause" 같은 조합을 누른다</summary>
    public static void Combo(string combo)
    {
        var keys = Parse(combo);
        var seq = new List<INPUT>();
        foreach (var k in keys) seq.Add(K(k, false));
        for (int i = keys.Count - 1; i >= 0; i--) seq.Add(K(keys[i], true));
        Send(seq.ToArray());
    }

    /// <summary>키 조합 읽기. 하나라도 모르는 이름이면 오류 (아는 것만 누르면 다른 단축키가 된다). "ctrl++" = Ctrl 과 + 키</summary>
    public static List<ushort> Parse(string combo)
    {
        combo = (combo ?? "").Trim();
        bool plus = combo == "+" || combo.EndsWith("++") || combo.EndsWith("+ +");
        var parts = combo.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (plus) parts.Add("plus");
        if (parts.Count == 0) throw new ArgumentException("키 조합을 적으세요");
        return parts.Select(Known).Distinct().ToList();
    }

    /// <summary>임의의 글자(한글 포함)를 입력</summary>
    public static void Text(string text)
    {
        var seq = new List<INPUT>();
        foreach (char c in text)
        {
            if (c == '\r') continue;   // 붙여 넣은 글의 줄바꿈(\r\n)이 두 번이 되지 않게
            if (c is '\n' or '\t') { ushort k = (ushort)(c == '\n' ? 0x0D : 0x09); seq.Add(K(k, false)); seq.Add(K(k, true)); continue; }
            seq.Add(new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wScan = c, dwFlags = UNICODE } } });
            seq.Add(new INPUT { type = 1, u = new INPUTUNION { ki = new KEYBDINPUT { wScan = c, dwFlags = UNICODE | KEYUP } } });
        }
        if (seq.Count > 0) Send(seq.ToArray());
    }

    public static ushort Vk(string name)
    {
        name = name.Trim().ToLowerInvariant();
        if (name.Length == 1)
        {
            char c = char.ToUpperInvariant(name[0]);
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9') return c;
        }
        if (name.Length >= 2 && name[0] == 'f' && int.TryParse(name[1..], out int fn) && fn is >= 1 and <= 24) return (ushort)(0x70 + fn - 1);
        if (name.StartsWith("vk") && ushort.TryParse(name[2..], out ushort raw)) return raw;
        return name switch
        {
            "ctrl" or "control" => 0x11, "shift" => 0x10, "alt" => 0x12, "win" or "meta" or "cmd" => 0x5B,
            "lctrl" => 0xA2, "rctrl" => 0xA3, "lshift" => 0xA0, "rshift" => 0xA1, "lalt" => 0xA4, "ralt" => 0xA5,
            "enter" or "return" => 0x0D, "esc" or "escape" => 0x1B, "tab" => 0x09, "space" => 0x20, "backspace" => 0x08,
            "delete" or "del" => 0x2E, "insert" or "ins" => 0x2D, "home" => 0x24, "end" => 0x23, "pageup" or "pgup" => 0x21, "pagedown" or "pgdn" => 0x22,
            "left" => 0x25, "up" => 0x26, "right" => 0x27, "down" => 0x28, "capslock" => 0x14, "printscreen" or "prtsc" => 0x2C,
            "pause" => 0x13, "scrolllock" => 0x91, "numlock" => 0x90, "apps" or "menu" => 0x5D, "hangul" or "hanyong" => 0x15, "hanja" => 0x19,
            "volume_up" or "volup" => 0xAF, "volume_down" or "voldown" => 0xAE, "volume_mute" or "mute" => 0xAD,
            "media_next" or "next" => 0xB0, "media_prev" or "prev" => 0xB1, "media_stop" or "stop" => 0xB2, "media_play_pause" or "playpause" => 0xB3,
            "num0" or "numpad0" => 0x60, "num1" or "numpad1" => 0x61, "num2" or "numpad2" => 0x62, "num3" or "numpad3" => 0x63, "num4" or "numpad4" => 0x64,
            "num5" or "numpad5" => 0x65, "num6" or "numpad6" => 0x66, "num7" or "numpad7" => 0x67, "num8" or "numpad8" => 0x68, "num9" or "numpad9" => 0x69,
            "num*" or "nummul" => 0x6A, "numadd" => 0x6B, "num-" or "numsub" => 0x6D, "num." or "numdot" => 0x6E, "num/" or "numdiv" => 0x6F, "numenter" => 0x0D,
            "prtscn" or "prtscr" => 0x2C, "bksp" => 0x08, "windows" => 0x5B, "option" => 0x12, "break" => 0x03,
            "-" or "minus" => 0xBD, "=" or "plus" => 0xBB, "[" => 0xDB, "]" => 0xDD, ";" => 0xBA, "'" => 0xDE, "," => 0xBC, "." => 0xBE, "/" => 0xBF, "\\" => 0xDC, "`" => 0xC0,
            _ => 0
        };
    }

    static Dictionary<ushort, string> _names;
    /// <summary>가상 키 코드 → Vk() 가 다시 읽을 수 있는 이름</summary>
    public static string Name(ushort vk)
    {
        if (_names == null)
        {
            var d = new Dictionary<ushort, string>();
            foreach (var n in new[] { "ctrl", "shift", "alt", "win", "lctrl", "rctrl", "lshift", "rshift", "lalt", "ralt", "enter", "esc", "tab", "space", "backspace", "delete", "insert", "home", "end", "pageup", "pagedown",
                                      "left", "up", "right", "down", "capslock", "printscreen", "pause", "scrolllock", "numlock", "apps", "hangul", "hanja", "volup", "voldown", "mute", "next", "prev", "stop", "playpause",
                                      "minus", "plus", "[", "]", ";", "'", ",", ".", "/", "\\", "`" })
                d.TryAdd(Vk(n), n);
            _names = d;
        }
        if (vk is >= 0x41 and <= 0x5A or >= 0x30 and <= 0x39) return ((char)vk).ToString().ToLowerInvariant();
        if (vk is >= 0x70 and <= 0x87) return "f" + (vk - 0x6F);
        if (vk == 0x5C) return "win";
        return _names.TryGetValue(vk, out var s) ? s : "vk" + vk;
    }
}

/// <summary>한 연결(또는 매크로 하나)이 누르고 있는 키 · 마우스 단추. 연결이 끊기거나 중간에 멈추면 모두 떼어 준다</summary>
public sealed class HeldInput
{
    readonly HashSet<ushort> _keys = new();
    readonly HashSet<string> _buttons = new();
    public void Key(ushort vk, bool down) { lock (_keys) { if (down) _keys.Add(vk); else _keys.Remove(vk); } if (down) Input.KeyDown(vk); else Input.KeyUp(vk); }
    public void Button(string b, string action)
    {
        lock (_keys) { if (action == "down") _buttons.Add(b); else if (action == "up") _buttons.Remove(b); }
        Input.Button(b, action);
    }
    public void Release()
    {
        ushort[] k; string[] b;
        lock (_keys) { k = _keys.ToArray(); b = _buttons.ToArray(); _keys.Clear(); _buttons.Clear(); }
        foreach (var x in k) try { Input.KeyUp(x); } catch { }
        foreach (var x in b) try { Input.Button(x, "up"); } catch { }
        if (k.Length + b.Length > 0) Log.Write($"누르고 있던 키 · 단추 {k.Length + b.Length}개를 뗌");
    }
}
