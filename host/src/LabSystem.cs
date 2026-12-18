using System.Runtime.InteropServices;
using System.Text.Json;

namespace PcLink;

/// <summary>
/// 실험실의 '시스템 튜닝' (Windows 를 건드림). Labs.cs 가 켜고 끈다. 이 파일은 다른 DeckNow 코드에 기대지 않는다 (단위 시험용).
///  - 오래 남는 값(전원 계획의 무선 어댑터 절전)은 바꾸기 전 값을 labs-restore.json 에 적어 두고,
///    끄거나 · DeckNow 를 끝내거나 · '모두 되돌리기' · 제거(DeckNow.exe --labs-restore) 때 정확히 원래 값으로 되돌린다.
///    그사이 사용자가 직접 다른 값으로 바꿨으면 그 값은 건드리지 않는다.
///  - 프로세스에 묶인 것(절전 막기 요청 · Wi-Fi 스트리밍 모드)은 끄거나 DeckNow 가 끝나면 Windows 가 알아서 원래대로 한다.
/// </summary>
public static class LabSystem
{
    /// <summary>되돌릴 수 있는 시스템 값 하나. Read/Write 는 문자열 (예: "3,3")</summary>
    public interface ITweak
    {
        string Id { get; }
        string Read();
        void Write(string value);
    }

    public static Action<string> Log = _ => { };
    /// <summary>원래 값 기록 파일 (DeckNow: 설정 폴더\labs-restore.json)</summary>
    public static string StoreFile;
    /// <summary>기록 파일의 id → 되돌릴 대상. 시험에서는 바꿔 끼운다</summary>
    public static Func<string, ITweak> Resolve = DefaultResolve;
    static readonly object Gate = new();

    sealed class Entry { public string Orig { get; set; } public string Applied { get; set; } public string Note { get; set; } }

    static Dictionary<string, Entry> Load()
    {
        try { if (StoreFile != null && File.Exists(StoreFile)) return JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(StoreFile)) ?? new(); }
        catch (Exception ex) { Log("실험실 되돌리기 기록 읽기 실패: " + ex.Message); }
        return new();
    }

    static void Save(Dictionary<string, Entry> d)
    {
        if (StoreFile == null) return;
        if (d.Count == 0) { try { File.Delete(StoreFile); } catch { } return; }
        Directory.CreateDirectory(Path.GetDirectoryName(StoreFile));
        string tmp = StoreFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(d, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, StoreFile, true);
    }

    /// <summary>원래 값을 먼저 적어 두고(파일에 남김) 새 값을 쓴다. 이미 적어 둔 원래 값이 있으면 그대로 둔다 (두 번 켜도 원래 값을 잃지 않음)</summary>
    public static void Apply(ITweak t, string value, string note = null)
    {
        lock (Gate)
        {
            var d = Load();
            if (!d.TryGetValue(t.Id, out var e))
            {
                e = new Entry { Orig = t.Read(), Note = note };
                if (e.Orig == null) throw new InvalidOperationException("지금 값을 읽지 못했습니다");
            }
            e.Applied = value;
            d[t.Id] = e;
            Save(d);   // 쓰기 전에 기록 → 쓰다가 꺼져도 되돌릴 수 있음
            if (t.Read() != value) t.Write(value);
            Log($"실험실 시스템 값 바꿈: {t.Id} {e.Orig} → {value}");
        }
    }

    /// <summary>원래 값으로. 사용자가 그사이 직접 바꿨으면(지금 값 ≠ 우리가 쓴 값) 건드리지 않고 기록만 지운다. 돌려주는 값: 되돌렸는지</summary>
    public static bool Restore(string id)
    {
        lock (Gate)
        {
            var d = Load();
            if (!d.TryGetValue(id, out var e)) return false;
            bool done = false;
            try
            {
                var t = Resolve(id);
                if (t == null) Log("실험실 되돌리기: 알 수 없는 항목 " + id);
                else
                {
                    string now = t.Read();
                    if (now == e.Applied || now == null) { t.Write(e.Orig); done = true; Log($"실험실 시스템 값 되돌림: {id} → {e.Orig}"); }
                    else Log($"실험실 되돌리기: {id} 를 사용자가 바꿈 ({e.Applied} → {now}) — 그대로 둠");
                }
            }
            catch (Exception ex) { Log($"실험실 되돌리기 실패: {id} ({ex.Message})"); return false; }   // 기록은 남겨 다음에 다시
            d.Remove(id);
            Save(d);
            return done;
        }
    }

    /// <summary>적어 둔 것 모두 원래대로 (시작 때 · 끝낼 때 · 모두 되돌리기 · 제거). 돌려주는 값: 되돌린 개수</summary>
    public static int RestoreAll()
    {
        int n = 0;
        foreach (var id in Pending()) if (Restore(id)) n++;
        return n;
    }

    /// <summary>아직 되돌리지 않은 항목 id</summary>
    public static string[] Pending() { lock (Gate) return Load().Keys.ToArray(); }

    public static bool IsApplied(string id) => Pending().Contains(id);

    static ITweak DefaultResolve(string id)
        => id.StartsWith(WifiPowerTweak.Prefix) && Guid.TryParse(id.AsSpan(WifiPowerTweak.Prefix.Length), out var g) ? new WifiPowerTweak(g) : null;

    // ───────────── 전원 계획 › 무선 어댑터 설정 › 절전 모드 (AC · DC) ─────────────

    static readonly Guid SubWireless = new("19cae4e3-5ffc-4fe7-9b30-2a5c8ff1e2e4");
    static readonly Guid WirelessPowerSaving = new("12bbebe6-58d6-4636-95bb-3217ef867c1a");
    [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr guid);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root, ref Guid guid);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

    public static Guid ActiveScheme()
    {
        if (PowerGetActiveScheme(IntPtr.Zero, out IntPtr p) != 0) return Guid.Empty;
        try { return Marshal.PtrToStructure<Guid>(p); } finally { LocalFree(p); }
    }

    /// <summary>전원 계획 하나의 '무선 어댑터 절전 모드' (0 최대 성능 · 1 낮은 절전 · 2 중간 절전 · 3 최대 절전). 값 "AC,DC"</summary>
    public sealed class WifiPowerTweak : ITweak
    {
        public const string Prefix = "powerwifi:";
        readonly Guid _scheme;
        public WifiPowerTweak(Guid scheme) => _scheme = scheme;
        public string Id => Prefix + _scheme;

        public string Read()
        {
            Guid s = _scheme, sub = SubWireless, set = WirelessPowerSaving;
            uint ra = PowerReadACValueIndex(IntPtr.Zero, ref s, ref sub, ref set, out uint ac);
            uint rd = PowerReadDCValueIndex(IntPtr.Zero, ref s, ref sub, ref set, out uint dc);
            return ra == 0 && rd == 0 ? $"{ac},{dc}" : null;
        }

        public void Write(string value)
        {
            var p = value.Split(',');
            uint ac = uint.Parse(p[0]), dc = uint.Parse(p.Length > 1 ? p[1] : p[0]);
            if (ac > 3 || dc > 3) throw new ArgumentOutOfRangeException(nameof(value));
            Guid s = _scheme, sub = SubWireless, set = WirelessPowerSaving;
            uint r = PowerWriteACValueIndex(IntPtr.Zero, ref s, ref sub, ref set, ac);
            if (r == 0) r = PowerWriteDCValueIndex(IntPtr.Zero, ref s, ref sub, ref set, dc);
            if (r != 0) throw new InvalidOperationException(r == 5 ? "권한이 없습니다 (회사 · 학교 PC 정책)" : "전원 설정을 바꾸지 못했습니다 (오류 " + r + ")");
            if (ActiveScheme() == _scheme) PowerSetActiveScheme(IntPtr.Zero, ref s);   // 지금 쓰는 계획이면 바로 적용
        }
    }

    // ───────────── 절전 막기 (전원 요청: powercfg /requests 에 'DeckNow' 로 보임 · 프로세스가 끝나면 사라짐) ─────────────

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ReasonContext { public uint Version; public uint Flags; [MarshalAs(UnmanagedType.LPWStr)] public string Reason; }
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr PowerCreateRequest(ref ReasonContext ctx);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool PowerSetRequest(IntPtr h, int type);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool PowerClearRequest(IntPtr h, int type);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    const int RequestDisplay = 0, RequestSystem = 1;
    static IntPtr _req = IntPtr.Zero;
    static bool _sys, _disp;

    /// <summary>PC 잠자기(와 화면 꺼짐)를 막는다. (false,false) 면 요청을 지운다</summary>
    public static void KeepAwake(bool system, bool display, string reason)
    {
        lock (Gate)
        {
            if (system == _sys && display == _disp) return;
            if (_req == IntPtr.Zero && (system || display))
            {
                var ctx = new ReasonContext { Version = 0, Flags = 1 /*POWER_REQUEST_CONTEXT_SIMPLE_STRING*/, Reason = reason };
                _req = PowerCreateRequest(ref ctx);
                if (_req == IntPtr.Zero || _req == new IntPtr(-1)) { _req = IntPtr.Zero; Log("실험실 절전 막기 실패: " + Marshal.GetLastWin32Error()); return; }
            }
            if (_req == IntPtr.Zero) return;
            if (system != _sys) { if (system) PowerSetRequest(_req, RequestSystem); else PowerClearRequest(_req, RequestSystem); }
            if (display != _disp) { if (display) PowerSetRequest(_req, RequestDisplay); else PowerClearRequest(_req, RequestDisplay); }
            _sys = system; _disp = display;
            if (!system && !display) { CloseHandle(_req); _req = IntPtr.Zero; }
            Log($"실험실 절전 막기: PC {(system ? "켜 둠" : "원래대로")} · 화면 {(display ? "켜 둠" : "원래대로")}");
        }
    }

    public static bool KeepingAwake => _sys || _disp;

    // ───────────── Wi-Fi 스트리밍 모드 (WLAN API: 핸들을 닫으면 Windows 가 원래대로) ─────────────

    [DllImport("wlanapi.dll")] static extern uint WlanOpenHandle(uint ver, IntPtr reserved, out uint negotiated, out IntPtr handle);
    [DllImport("wlanapi.dll")] static extern uint WlanCloseHandle(IntPtr handle, IntPtr reserved);
    [DllImport("wlanapi.dll")] static extern uint WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);
    [DllImport("wlanapi.dll")] static extern uint WlanSetInterface(IntPtr handle, ref Guid iface, int opcode, uint size, IntPtr data, IntPtr reserved);
    [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);
    const int OpBackgroundScan = 2, OpMediaStreaming = 3;   // WLAN_INTF_OPCODE
    static IntPtr _wlan = IntPtr.Zero;

    /// <summary>켜면: 연결된 Wi-Fi 어댑터마다 백그라운드 검색 끄기 + 미디어 스트리밍 모드. 끄면 핸들을 닫아 Windows 가 원래대로. 돌려주는 값: 결과 설명 (실패면 이유)</summary>
    public static string WlanStreaming(bool on)
    {
        lock (Gate)
        {
            if (!on)
            {
                if (_wlan != IntPtr.Zero) { WlanCloseHandle(_wlan, IntPtr.Zero); _wlan = IntPtr.Zero; Log("실험실 Wi-Fi 스트리밍 모드: 원래대로"); }
                return null;
            }
            if (_wlan != IntPtr.Zero) return null;
            uint r;
            try { r = WlanOpenHandle(2, IntPtr.Zero, out _, out _wlan); }
            catch (DllNotFoundException) { return "이 PC 에는 Wi-Fi 기능이 없습니다"; }
            if (r != 0) { _wlan = IntPtr.Zero; return "Wi-Fi 서비스(WLAN AutoConfig)를 쓸 수 없습니다 (유선만 쓰는 PC)"; }
            int n = 0;
            if (WlanEnumInterfaces(_wlan, IntPtr.Zero, out IntPtr list) == 0)
            {
                try
                {
                    int count = Marshal.ReadInt32(list);
                    const int itemSize = 16 + 512 + 4;   // GUID + WCHAR[256] + 상태
                    IntPtr off = PtrPlus(list, 8);
                    IntPtr f = Marshal.AllocHGlobal(4);
                    try
                    {
                        Marshal.WriteInt32(f, 0);   // FALSE
                        IntPtr t = Marshal.AllocHGlobal(4);
                        Marshal.WriteInt32(t, 1);   // TRUE
                        for (int i = 0; i < count; i++)
                        {
                            var g = Marshal.PtrToStructure<Guid>(PtrPlus(off, i * itemSize));
                            int state = Marshal.ReadInt32(PtrPlus(off, i * itemSize + 16 + 512));
                            if (state != 1) continue;   // wlan_interface_state_connected 만
                            bool a = WlanSetInterface(_wlan, ref g, OpBackgroundScan, 4, f, IntPtr.Zero) == 0;
                            bool b = WlanSetInterface(_wlan, ref g, OpMediaStreaming, 4, t, IntPtr.Zero) == 0;
                            if (a || b) n++;
                        }
                        Marshal.FreeHGlobal(t);
                    }
                    finally { Marshal.FreeHGlobal(f); }
                }
                finally { WlanFreeMemory(list); }
            }
            if (n == 0) { WlanCloseHandle(_wlan, IntPtr.Zero); _wlan = IntPtr.Zero; return "연결된 Wi-Fi 어댑터가 없습니다 (유선 연결이면 필요 없음)"; }
            Log($"실험실 Wi-Fi 스트리밍 모드: 어댑터 {n}개 (백그라운드 검색 끔 · 스트리밍 모드)");
            return null;
        }
    }

    public static bool WlanStreamingOn => _wlan != IntPtr.Zero;

    static IntPtr PtrPlus(IntPtr p, int n) => new(p.ToInt64() + n);
}
