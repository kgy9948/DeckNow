using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace PcLink;

/// <summary>
/// 부팅 직후 잠금 화면(로그인 전)에서도 DeckNow 로 조작하기 — 작업 스케줄러 '컴퓨터를 시작할 때 · SYSTEM' 작업.
///  1) 작업이 ProgramData\DeckNow\boot\DeckNow.exe --boot-supervisor 를 SYSTEM 으로 실행 (관리자만 쓸 수 있는 폴더에 복사한 exe)
///  2) 감시자는 콘솔 세션에 아직 아무도 로그인하지 않았으면 그 세션에 DeckNow 에이전트(--boot-agent, SYSTEM)를 띄운다
///     → 사용자의 설정 · 페어링(config-dir)을 그대로 써서 폰/태블릿이 평소처럼 연결되고, 입력은 잠금 화면(Winlogon 데스크톱)으로 들어간다
///  3) 로그인하면 에이전트를 끝내고, 로그인한 사용자의 DeckNow 가 이어받는다 (같은 포트)
/// RemoteNow 의 서비스 에이전트와 같은 방식 (Native.SystemTokenForSession · CreateProcessAsUser).
/// </summary>
public static class BootAgent
{
    public const string TaskName = "DeckNow Boot";   // 옛 이름 그대로 (이미 등록된 SYSTEM 작업 · 관리자 전용 폴더)
    /// <summary>--config-dir : 에이전트가 쓰는 사용자 설정 폴더 (비면 보통대로 %APPDATA%\PCLink)</summary>
    public static string ConfigDirOverride;
    /// <summary>이 프로세스가 잠금 화면용 에이전트인가</summary>
    public static bool IsAgent;

    static string BootDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DeckNow", "boot");
    public static string BootExe => Path.Combine(BootDir, "DeckNow.exe");
    static string PidFile(string dir) => Path.Combine(dir, "boot-agent.pid");
    static string StopFile(string dir) => Path.Combine(dir, "boot-stop");

    static string Arg(string[] args, string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

    /// <summary>
    /// 로그인 전(SYSTEM 으로 도는 동안)에는 막는 요청: 파일을 쓰거나 프로그램을 켜거나 설치하는 것. 사용자 폴더의 설정 · 덱은 사용자 권한으로도 고칠 수 있으므로,
    /// 그 내용으로 SYSTEM 권한의 프로그램이 켜지는 길을 남기지 않는다. 덱의 실행 동작은 Deck.Run 이 막는다
    /// </summary>
    public static bool Blocks(string path) => IsAgent && new[] { "/api/files", "/api/now", "/api/renow", "/api/replay", "/api/gaming/webui", "/api/vdisplay/install", "/api/vdisplay/uninstall", "/api/voice", "/api/wol/setup", "/api/clanotinow", "/api/macro", "/api/clipboard", "/api/deck/installed-apps", "/api/notifications" }
        .Any(p => path.Equals(p, StringComparison.OrdinalIgnoreCase) || path.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase));

    /// <summary>Main 맨 앞에서: 감시자 · 작업 등록 도우미면 처리하고 종료 코드, 아니면 null</summary>
    public static int? HandleEarly(string[] args)
    {
        if (args.Contains("--boot-supervisor")) return Supervise(Arg(args, "--config-dir"));
        if (args.Length >= 2 && args[0] == "--boot-task") return ElevatedTask(args[1], Arg(args, "--config-dir"));
        if (args.Contains("--boot-agent")) { IsAgent = true; ConfigDirOverride = Arg(args, "--config-dir"); }
        return null;
    }

    // ───────────────────────── 감시자 (SYSTEM, 세션 0) ─────────────────────────

    static int Supervise(string configDir)
    {
        using var m = new Mutex(true, "Global\\DeckNow.BootSupervisor", out bool first);
        if (!first || string.IsNullOrEmpty(configDir) || !Directory.Exists(configDir)) return 0;
        Child agent = null; uint session = uint.MaxValue;
        Write(configDir, "감시 시작 (SYSTEM=" + WindowsIdentity.GetCurrent().IsSystem + ")");
        while (true)
        {
            try
            {
                if (!File.Exists(Environment.ProcessPath)) break;   // 앱을 지움
                uint s = WTSGetActiveConsoleSessionId();
                bool loggedOn = s != uint.MaxValue && !string.IsNullOrEmpty(SessionUser(s));
                bool alive = agent != null && !agent.HasExited;
                if (alive && (loggedOn || s != session))
                {
                    Write(configDir, loggedOn ? "로그인함 → 잠금 화면 에이전트를 끝냄" : "콘솔 세션이 바뀜");
                    StopAgent(configDir, ref agent);
                    alive = false;
                }
                if (!alive && !loggedOn && s != uint.MaxValue)
                {
                    agent?.Dispose(); agent = null;
                    try { File.Delete(StopFile(configDir)); } catch { }
                    var tok = SystemTokenForSession(s);
                    try { agent = Start(Environment.ProcessPath, $"--boot-agent --tray --config-dir \"{configDir}\"", "winsta0\\Default", tok); session = s; }
                    finally { CloseHandle(tok); }
                    Write(configDir, $"잠금 화면 에이전트를 세션 {s} 에 띄움 (pid {agent.Pid})");
                }
            }
            catch (Exception ex) { Write(configDir, "에이전트 시작 실패: " + ex.Message); Thread.Sleep(4000); }
            Thread.Sleep(1000);
        }
        if (agent != null) StopAgent(configDir, ref agent);
        return 0;
    }

    static void StopAgent(string dir, ref Child agent)
    {
        if (agent == null) return;
        try { File.WriteAllText(StopFile(dir), "stop"); } catch { }
        for (int i = 0; i < 40 && !agent.HasExited; i++) Thread.Sleep(100);
        agent.Dispose(); agent = null;   // 안 끝났으면 Dispose 가 강제 종료
        try { File.Delete(StopFile(dir)); } catch { }
    }

    static void Write(string dir, string s) { try { File.AppendAllText(Path.Combine(dir, "boot.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + s + Environment.NewLine); } catch { } }

    // ───────────────────────── 에이전트 쪽 ─────────────────────────

    /// <summary>에이전트가 켜지면: pid 를 남기고, boot-stop 파일이 생기면 (로그인 · 사용자 DeckNow 시작) 끝낸다</summary>
    public static void AgentStarted()
    {
        if (!IsAgent) return;
        string dir = HostConfig.Dir;
        try { File.WriteAllText(PidFile(dir), Environment.ProcessId.ToString()); } catch { }
        Log.Write("잠금 화면 에이전트로 실행 (SYSTEM=" + WindowsIdentity.GetCurrent().IsSystem + ")");
        new Thread(() =>
        {
            while (true)
            {
                Thread.Sleep(500);
                if (File.Exists(StopFile(dir)))
                {
                    try { File.Delete(StopFile(dir)); File.Delete(PidFile(dir)); } catch { }
                    Log.Write("잠금 화면 에이전트 끝 (로그인)");
                    Environment.Exit(0);
                }
            }
        }) { IsBackground = true, Name = "boot-stop" }.Start();
    }

    /// <summary>사용자 DeckNow 가 켜질 때: 잠금 화면 에이전트가 아직 있으면 끝내 달라고 하고 (포트를 비우게) 잠깐 기다린다</summary>
    public static void YieldToUser()
    {
        if (IsAgent || Program.Profile.Length > 0) return;
        string dir = HostConfig.Dir;
        try
        {
            if (!File.Exists(PidFile(dir)) || !int.TryParse(File.ReadAllText(PidFile(dir)).Trim(), out int pid)) return;
            Process p; try { p = Process.GetProcessById(pid); } catch { File.Delete(PidFile(dir)); return; }
            if (p.ProcessName.ToLowerInvariant() is not ("decknow" or "tapdeck")) { File.Delete(PidFile(dir)); return; }
            File.WriteAllText(StopFile(dir), "stop");
            p.WaitForExit(6000);
            Log.Write("잠금 화면 에이전트에서 이어받음");
        }
        catch { }
    }

    // ── 입력: 잠금 화면(Winlogon 데스크톱)으로 보내려면 보내는 스레드를 지금 입력 데스크톱에 붙여야 함 ──
    [ThreadStatic] static IntPtr _desk;
    [ThreadStatic] static string _deskName;
    public static void AttachInputDesktop()
    {
        if (!IsAgent) return;
        try
        {
            var h = OpenInputDesktop(0, false, 0x10000000);
            if (h == IntPtr.Zero) return;
            var sb = new StringBuilder(256);
            string name = GetUserObjectInformation(h, 2, sb, sb.Capacity * 2, out _) ? sb.ToString() : "";
            if (name == _deskName && _desk != IntPtr.Zero) { CloseDesktop(h); return; }
            if (!SetThreadDesktop(h)) { CloseDesktop(h); return; }   // 창이 있는 스레드는 못 붙음 → 그냥 지금 데스크톱으로
            if (_desk != IntPtr.Zero) CloseDesktop(_desk);
            _desk = h; _deskName = name;
        }
        catch { }
    }

    // ───────────────────────── 작업 등록 ─────────────────────────

    static int Schtasks(string a)
    {
        try { using var p = Process.Start(new ProcessStartInfo("schtasks.exe", a) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true }); p.StandardOutput.ReadToEnd(); p.WaitForExit(15000); return p.ExitCode; }
        catch { return -1; }
    }
    public static bool TaskExists => Schtasks($"/Query /TN \"{TaskName}\"") == 0;

    /// <summary>등록 · 해제 (이미 관리자면 바로, 아니면 UAC 로 이 exe 를 한 번 실행). 성공하면 null, 아니면 이유</summary>
    public static string Apply(bool on)
    {
        if (StartupManager.IsAdmin) return ElevatedTask(on ? "create" : "delete", HostConfig.Dir) == 0 ? null : "작업을 등록하지 못했습니다 (host.log 확인)";
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath, $"--boot-task {(on ? "create" : "delete")} --config-dir \"{HostConfig.Dir}\"") { UseShellExecute = true, Verb = "runas" });
            p.WaitForExit(120000);
            return p.ExitCode == 0 ? null : "작업을 등록하지 못했습니다";
        }
        catch { return "관리자 권한 확인(UAC)을 취소했습니다"; }
    }

    /// <summary>(관리자) create: exe 를 관리자 전용 폴더에 복사하고 SYSTEM 부팅 작업 등록 + 지금 시작 · delete: 해제</summary>
    static int ElevatedTask(string op, string configDir)
    {
        try
        {
            if (op == "delete")
            {
                Schtasks($"/End /TN \"{TaskName}\"");
                Schtasks($"/Delete /F /TN \"{TaskName}\"");
                try { Directory.Delete(BootDir, true); } catch { }
                return 0;
            }
            if (string.IsNullOrEmpty(configDir) || !Directory.Exists(configDir)) return 2;
            Schtasks($"/End /TN \"{TaskName}\"");
            // 전에 있던 파일은 지우고 새로 (남이 미리 만들어 둔 exe 는 덮어써도 그 사람의 쓰기 권한이 남는다)
            for (int i = 0; Directory.Exists(BootDir); i++) try { Directory.Delete(BootDir, true); } catch when (i < 20) { Thread.Sleep(300); }
            if (!CopySecure()) return 3;
            string E(string x) => System.Security.SecurityElement.Escape(x ?? "");
            string xml = $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo><Description>DeckNow: Windows 가 켜지면 로그인 전 잠금 화면부터 폰/태블릿으로 조작 (SYSTEM)</Description></RegistrationInfo>
  <Triggers><BootTrigger><Enabled>true</Enabled></BootTrigger></Triggers>
  <Principals><Principal id=""Author""><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>4</Priority><StartWhenAvailable>true</StartWhenAvailable><RestartOnFailure><Interval>PT1M</Interval><Count>3</Count></RestartOnFailure></Settings>
  <Actions Context=""Author""><Exec><Command>{E(BootExe)}</Command><Arguments>--boot-supervisor --config-dir ""{E(configDir)}""</Arguments><WorkingDirectory>{E(BootDir)}</WorkingDirectory></Exec></Actions>
</Task>";
            string f = Path.Combine(Path.GetTempPath(), "decknow_boot_" + Guid.NewGuid().ToString("N") + ".xml");
            try { File.WriteAllText(f, xml, Encoding.Unicode); if (Schtasks($"/Create /F /TN \"{TaskName}\" /XML \"{f}\"") != 0) return 4; }
            finally { try { File.Delete(f); } catch { } }
            Schtasks($"/Run /TN \"{TaskName}\"");
            Log.Write("부팅 작업 등록 (잠금 화면부터)");
            return 0;
        }
        catch (Exception ex) { Log.Write("부팅 작업 등록 실패: " + ex.Message); return 1; }
    }

    /// <summary>(관리자) 폴더를 만들고 관리자 · SYSTEM 만 쓸 수 있게. 소유자도 관리자로 (소유자는 권한을 다시 바꿀 수 있음)</summary>
    public static void SecureDir(string dir)
    {
        var di = Directory.CreateDirectory(dir);
        if ((di.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("다른 곳을 가리키는 폴더입니다: " + dir);
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(true, false);
        foreach (var sid in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
            acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid, null), FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        acl.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
        di.SetAccessControl(acl);
    }

    /// <summary>SYSTEM 으로 실행되는 exe 는 일반 사용자가 바꿀 수 없는 곳에 둔다 (아니면 누구나 SYSTEM 권한을 얻음)</summary>
    static bool CopySecure()
    {
        try
        {
            SecureDir(Path.GetDirectoryName(BootDir)); SecureDir(BootDir);   // 위 폴더도: 남이 만들어 둔 것이면 안쪽 폴더를 통째로 바꿔 끼울 수 있다
            if (!string.Equals(Path.GetFullPath(Environment.ProcessPath), Path.GetFullPath(BootExe), StringComparison.OrdinalIgnoreCase))
                for (int i = 0; ; i++) { try { File.Copy(Environment.ProcessPath, BootExe, true); break; } catch when (i < 20) { Thread.Sleep(300); } }
            foreach (var extra in new[] { "app.ico", "THIRD-PARTY-NOTICES.txt" })
                try { var src = Path.Combine(AppContext.BaseDirectory, extra); if (File.Exists(src)) File.Copy(src, Path.Combine(BootDir, extra), true); } catch { }
            return true;
        }
        catch (Exception ex) { Log.Write("부팅 작업 exe 복사 실패: " + ex.Message); return false; }
    }

    /// <summary>앱을 업데이트한 뒤: 관리자 권한 DeckNow 가 켜지면 부팅 작업용 exe 도 새 버전으로 (다음 부팅부터 적용)</summary>
    public static void RefreshCopy()
    {
        if (IsAgent || Program.Profile.Length > 0 || !StartupManager.IsAdmin) return;
        Task.Run(() =>
        {
            try
            {
                if (!File.Exists(BootExe) || !TaskExists) return;
                var a = FileVersionInfo.GetVersionInfo(Environment.ProcessPath).FileVersion;
                var b = FileVersionInfo.GetVersionInfo(BootExe).FileVersion;
                if (a != b) { CopySecure(); Log.Write($"부팅 작업 exe 를 {a} 로 바꿈"); }
            }
            catch { }
        });
    }

    // ───────────────────────── Win32 ─────────────────────────
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll", SetLastError = true)] static extern bool CloseDesktop(IntPtr h);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SetThreadDesktop(IntPtr h);
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr h, int index, StringBuilder buf, int len, out int needed);
    [DllImport("kernel32.dll")] static extern uint WTSGetActiveConsoleSessionId();
    [DllImport("wtsapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool WTSQuerySessionInformationW(IntPtr server, uint session, int cls, out IntPtr buf, out int bytes);
    [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr proc, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool DuplicateTokenEx(IntPtr tok, uint access, IntPtr sa, int level, int type, out IntPtr dup);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetTokenInformation(IntPtr tok, int cls, ref uint info, int len);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr h, uint code);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO
    {
        public int cb; public string lpReserved; public string lpDesktop; public string lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }
    [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcessAsUserW(IntPtr token, string app, StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);

    static string SessionUser(uint s)
    {
        if (!WTSQuerySessionInformationW(IntPtr.Zero, s, 5 /* WTSUserName */, out var buf, out _)) return "";
        try { return Marshal.PtrToStringUni(buf) ?? ""; } finally { WTSFreeMemory(buf); }
    }

    static IntPtr SystemTokenForSession(uint session)
    {
        if (!OpenProcessToken(GetCurrentProcess(), 0x000F01FF, out var tok)) throw new Win32Exception();
        try
        {
            if (!DuplicateTokenEx(tok, 0x02000000, IntPtr.Zero, 2, 1, out var dup)) throw new Win32Exception();
            if (!SetTokenInformation(dup, 12, ref session, 4)) { CloseHandle(dup); throw new Win32Exception(); }
            return dup;
        }
        finally { CloseHandle(tok); }
    }

    sealed class Child : IDisposable
    {
        public int Pid; IntPtr _proc;
        public Child(IntPtr p, int pid) { _proc = p; Pid = pid; }
        public bool HasExited => _proc == IntPtr.Zero || WaitForSingleObject(_proc, 0) == 0;
        public void Dispose() { if (_proc == IntPtr.Zero) return; if (!HasExited) TerminateProcess(_proc, 1); CloseHandle(_proc); _proc = IntPtr.Zero; }
    }

    static Child Start(string exe, string args, string desktop, IntPtr token)
    {
        var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), lpDesktop = desktop };
        var cmd = new StringBuilder($"\"{exe}\" {args}");
        if (!CreateProcessAsUserW(token, exe, cmd, IntPtr.Zero, IntPtr.Zero, false, 0x400 /* UNICODE_ENVIRONMENT */, IntPtr.Zero, Path.GetDirectoryName(exe), ref si, out var pi))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        CloseHandle(pi.hThread);
        return new Child(pi.hProcess, pi.dwProcessId);
    }
}
