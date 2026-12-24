using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace PcLink
{
    /// <summary>
    /// Windows 시작 시 실행 방식 (ReNow 와 같은 4가지). ReNow 에도 같은 파일이 있다 (네임스페이스만 다름).
    ///  off    : 자동으로 실행하지 않음
    ///  normal : 일반 권한 (HKCU\...\Run)
    ///  admin  : 관리자 권한, 시작할 때 UAC 창 (Run 에 --elevate → 시작하자마자 runas 로 다시 실행)
    ///  task   : 관리자 권한, UAC 창 없음 — 작업 스케줄러 '로그온 시 · 가장 높은 권한'.
    ///           (Windows 서비스는 세션 0 이라 화면 캡처·입력·트레이를 쓸 수 없어서, 서비스처럼 동작하는 로그온 작업을 쓴다.
    ///            등록·해제할 때만 한 번 UAC 확인이 필요)
    /// </summary>
    public static class StartupManager
    {
        public static readonly string[] Modes = { "off", "normal", "admin", "task" };
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static string Label(string mode) => mode switch
        {
            "normal" => "일반 권한으로 실행",
            "admin" => "관리자 권한으로 실행 (UAC 창 뜸)",
            "task" => "관리자 권한으로 실행 · 서비스처럼 (UAC 창 없음)",
            _ => "자동으로 실행하지 않음",
        };

        /// <summary>Windows 시작 시 실행됐을 때 창을 어떻게 할지</summary>
        public static readonly string[] Views = { "notify", "quiet", "window" };
        public static string ViewLabel(string v) => v switch
        {
            "quiet" => "최소화로 실행 (백그라운드 알림 OFF)",
            "window" => "창을 열어서 실행",
            _ => "최소화로 실행 (백그라운드 알림 ON)",
        };
        public static bool IsAdmin
        {
            get { try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } catch { return false; } }
        }

        static int Run(string file, string args, int timeoutMs = 15000)
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true });
                p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return -1; }
                return p.ExitCode;
            }
            catch { return -1; }
        }

        public static bool TaskExists(string name) => Run("schtasks.exe", $"/Query /TN \"{name}\"") == 0;

        /// <summary>
        /// 이름·실행 파일이 바뀐 뒤(ReplayLite→ReNow, PcLinkHost→DeckNow) 예전 Run 항목을 새 이름·새 exe 로 옮긴다.
        /// 작업 스케줄러 항목은 관리자 권한이 있어야 고칠 수 있어 그대로 둔다 (설정에서 다시 고르면 새로 등록됨).
        /// </summary>
        public static void Repair(string name, string oldName, string exe, string args)
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(RunKey, true);
                if (k == null) return;
                if (oldName != name && k.GetValue(oldName) is string ov)
                {
                    k.DeleteValue(oldName, false);
                    if (k.GetValue(name) == null) k.SetValue(name, ov);
                }
                // exe 가 바뀌었거나, 다른 프로그램(LauncherNow 의 '로그온할 때 자동 실행' 등)이 --tray 없이 등록해 창이 뜨는 경우 고침
                if (k.GetValue(name) is string v && (v.IndexOf(exe, StringComparison.OrdinalIgnoreCase) < 0
                    || (args ?? "").Split(' ').Any(a => a.StartsWith("--") && v.IndexOf(a, StringComparison.OrdinalIgnoreCase) < 0)))
                    k.SetValue(name, ($"\"{exe}\" {args}" + (v.Contains("--elevate") ? " --elevate" : "")).Trim());
            }
            catch { }
        }

        /// <summary>이름이 바뀌기 전에 등록한 작업의 이름 (없으면 null)</summary>
        static string OldTask(string name) { if (!name.StartsWith(Program.AppName)) return null; string o = Program.OldName + name.Substring(Program.AppName.Length); return TaskExists(o) ? o : null; }
        /// <summary>옛 이름의 작업을 새 이름으로 (관리자 권한으로 켜졌을 때만. 작업으로 켜졌으면 늘 관리자). 아니면 옛 작업이 옛 exe 를 불러 계속 켜진다</summary>
        public static void AdoptTask(string name, string exe, string args)
        {
            try
            {
                if (!IsAdmin) return;
                string old = OldTask(name); if (old == null) return;
                if (TaskExists(name) || TaskOp("create", name, exe, args, WindowsIdentity.GetCurrent().Name) == 0) { TaskOp("delete", old, exe, args, ""); Log.Write("시작 작업을 새 이름으로 옮김: " + old + " → " + name); }
            }
            catch (Exception ex) { Log.Write("시작 작업 옮기기: " + ex.Message); }
        }

        /// <summary>지금 Windows 에 등록된 방식</summary>
        public static string Detect(string name)
        {
            if (TaskExists(name) || OldTask(name) != null) return "task";
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(RunKey);
                if (k?.GetValue(name) is string v) return v.Contains("--elevate") ? "admin" : "normal";
            }
            catch { }
            return "off";
        }

        /// <summary>방식 적용. 성공하면 null, 실패하면 이유</summary>
        public static string Apply(string name, string exe, string mode, string args)
        {
            if (!Modes.Contains(mode)) mode = "off";
            try
            {
                using var k = Registry.CurrentUser.CreateSubKey(RunKey);
                if (mode == "normal") k.SetValue(name, $"\"{exe}\" {args}".Trim());
                else if (mode == "admin") k.SetValue(name, $"\"{exe}\" {args} --elevate".Trim());
                else k.DeleteValue(name, false);
            }
            catch (Exception ex) { return "레지스트리에 등록하지 못했습니다: " + ex.Message; }

            string old = OldTask(name); bool want = mode == "task", has = TaskExists(name) || old != null;
            if (!want && !has) return null;
            string op = want ? "create" : "delete";
            string user = WindowsIdentity.GetCurrent().Name;
            if (IsAdmin)
            {
                int code = TaskOp(op, name, exe, args, user);
                return code == 0 ? null : $"작업 스케줄러 {(want ? "등록" : "해제")} 실패 (코드 {code})";
            }
            // 관리자 권한이 필요 → 이번 한 번만 UAC 확인
            try
            {
                string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(args ?? ""));
                string bu = Convert.ToBase64String(Encoding.UTF8.GetBytes(user));
                using var p = Process.Start(new ProcessStartInfo(exe, $"--startup-task {op} \"{name}\" {b64} {bu}") { UseShellExecute = true, Verb = "runas" });
                p?.WaitForExit(30000);
            }
            catch (System.ComponentModel.Win32Exception) { return "UAC 확인을 취소해서 바꾸지 못했습니다"; }
            catch (Exception ex) { return ex.Message; }
            bool now = TaskExists(name) || OldTask(name) != null;
            if (want && !now) return "작업 스케줄러에 등록하지 못했습니다";
            if (!want && now) return "작업 스케줄러에서 지우지 못했습니다";
            return null;
        }

        /// <summary>관리자 권한으로 다시 실행된 도우미: --startup-task create|delete "이름" base64(args) base64(user)</summary>
        public static int ElevatedMain(string[] a)
        {
            if (a.Length < 3) return 2;
            string args = a.Length > 3 ? Encoding.UTF8.GetString(Convert.FromBase64String(a[3])) : "";
            string user = a.Length > 4 ? Encoding.UTF8.GetString(Convert.FromBase64String(a[4])) : WindowsIdentity.GetCurrent().Name;
            string exe = Process.GetCurrentProcess().MainModule?.FileName ?? "";
            return TaskOp(a[1], a[2], exe, args, user);
        }

        /// <summary>
        /// 작업 보안: 관리자 · SYSTEM 은 전부, 이 사용자는 읽기 · 실행.
        /// 관리자 권한으로 만든 작업은 기본으로 일반 권한 프로세스에게 안 보여서, 업데이트 · 다시 시작 · 직접 실행된
        /// 일반 권한 DeckNow 가 이 작업으로 관리자 권한 인스턴스를 띄울 수 없었다 (1.0.3 까지).
        /// </summary>
        static string TaskSddl(string user)
        {
            try
            {
                string sid = new NTAccount(user).Translate(typeof(SecurityIdentifier)).Value;
                return $"D:(A;;FA;;;BA)(A;;FA;;;SY)(A;;GRGX;;;{sid})";
            }
            catch { return null; }
        }

        static int TaskOp(string op, string name, string exe, string args, string user)
        {
            string was = OldTask(name); if (was != null) { int c = Run("schtasks.exe", $"/Delete /F /TN \"{was}\""); if (op == "delete" && !TaskExists(name)) return c; }
            if (op == "delete") return Run("schtasks.exe", $"/Delete /F /TN \"{name}\"");
            string E(string s) => SecurityElement.Escape(s ?? "");
            string sddl = TaskSddl(user);
            string sd = sddl == null ? "" : $"<SecurityDescriptor>{E(sddl)}</SecurityDescriptor>";
            string xml = $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo><Description>{E(name)}: 로그온하면 관리자 권한으로 실행 (UAC 창 없음)</Description>{sd}</RegistrationInfo>
  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{E(user)}</UserId><Delay>PT5S</Delay></LogonTrigger></Triggers>
  <Principals><Principal id=""Author""><UserId>{E(user)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>4</Priority>
    <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
  </Settings>
  <Actions Context=""Author""><Exec><Command>{E(exe)}</Command><Arguments>{E(args)}</Arguments><WorkingDirectory>{E(Path.GetDirectoryName(exe))}</WorkingDirectory></Exec></Actions>
</Task>";
            string f = Path.Combine(Path.GetTempPath(), "startup_task_" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(f, xml, Encoding.Unicode);
                return Run("schtasks.exe", $"/Create /F /TN \"{name}\" /XML \"{f}\"");
            }
            finally { try { File.Delete(f); } catch { } }
        }

        /// <summary>
        /// 'admin' 방식으로 시작됐을 때 (--elevate): 관리자가 아니면 UAC 창으로 다시 실행하고 true (호출자는 끝냄).
        /// 사용자가 UAC 를 취소하면 false → 일반 권한으로 그냥 계속.
        /// </summary>
        public static bool ElevateIfAsked(string[] args, string exe)
        {
            if (!args.Contains("--elevate") || IsAdmin) return false;
            try
            {
                string rest = string.Join(" ", args.Where(x => x != "--elevate").Select(x => x.Contains(' ') ? "\"" + x + "\"" : x));
                Process.Start(new ProcessStartInfo(exe, rest) { UseShellExecute = true, Verb = "runas" });
                return true;
            }
            catch { return false; }
        }

        /// <summary>config.json 의 startupMode (설정을 다 읽기 전, 시작하자마자 필요)</summary>
        public static string ModeFrom(string jsonPath)
        {
            try
            {
                if (!File.Exists(jsonPath)) return "off";
                var m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(jsonPath), @"""startupMode""\s*:\s*""(\w+)""", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                return m.Success ? m.Groups[1].Value : "off";
            }
            catch { return "off"; }
        }

        const string HandoffFile = "elevate-handoff.txt";

        /// <summary>
        /// 시작 방식이 '관리자 · UAC 없음'(task) 인데 일반 권한으로 켜졌을 때 (업데이트 뒤 다시 시작 · 설정의 다시 시작 · 직접 실행):
        /// 등록된 작업을 실행해 관리자 권한 인스턴스를 띄우고 true (호출자는 바로 끝낸다). 새 인스턴스는 이 프로세스가 끝나길 기다린다.
        /// 작업을 실행할 수 없으면 (예전 방식으로 등록돼 안 보이는 작업 등) false → 일반 권한으로 그냥 계속.
        /// </summary>
        public static bool HandOffToTask(string name, string mode, string dir, bool showWindow)
        {
            if (mode != "task" || IsAdmin) return false;
            // 작업이 이 exe 를 실행할 때만 (안 보이는 작업 · 다른 폴더의 예전 exe 를 가리키는 작업은 건너뜀)
            string exe = Environment.ProcessPath ?? "";
            if (!TaskExists(name) && OldTask(name) is { } was) name = was;   // 이름이 바뀌기 전의 작업: 옛 exe 를 부르고, 그 exe 가 이 앱으로 넘겨준다
            string xml = RunOut("schtasks.exe", $"/Query /TN \"{name}\" /XML");
            var cmd = System.Text.RegularExpressions.Regex.Match(xml ?? "", @"<Command>\s*""?([^<""]+?)""?\s*</Command>");
            if (!cmd.Success || !string.Equals(Path.GetFullPath(cmd.Groups[1].Value.Trim()), Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase) && !string.Equals(Path.GetFullPath(cmd.Groups[1].Value.Trim()), Path.Combine(Path.GetDirectoryName(Path.GetFullPath(exe)), Program.OldName + ".exe"), StringComparison.OrdinalIgnoreCase)) return false;
            string f = Path.Combine(dir, HandoffFile);
            try
            {
                File.WriteAllText(f, $"{Environment.ProcessId} {(showWindow ? 1 : 0)} {DateTime.UtcNow.Ticks}");
                if (Run("schtasks.exe", $"/Run /TN \"{name}\"") == 0)
                {
                    // 관리자 권한 인스턴스가 실제로 켜져 넘김 파일을 가져갔는지 확인 (못 켜졌으면 일반 권한으로 계속 — DeckNow 가 꺼진 채로 남지 않게)
                    for (int i = 0; i < 100 && File.Exists(f); i++) System.Threading.Thread.Sleep(100);
                    if (!File.Exists(f)) return true;
                }
            }
            catch { }
            try { File.Delete(f); } catch { }
            return false;
        }

        static string RunOut(string file, string args, int timeoutMs = 15000)
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true });
                var err = p.StandardError.ReadToEndAsync();
                string o = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return null; }
                return p.ExitCode == 0 ? o : null;
            }
            catch { return null; }
        }

        /// <summary>작업으로 켜진 관리자 인스턴스: 넘겨준 일반 권한 인스턴스가 끝나길 기다린다. 창을 열어야 하면 true</summary>
        public static bool TakeHandoff(string dir)
        {
            if (!IsAdmin) return false;
            string f = Path.Combine(dir, HandoffFile);
            try
            {
                if (!File.Exists(f)) return false;
                var p = File.ReadAllText(f).Split(' ');
                File.Delete(f);
                if (p.Length < 3 || !long.TryParse(p[2], out long ticks) || DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc) > TimeSpan.FromSeconds(60)) return false;
                if (int.TryParse(p[0], out int pid)) try { Process.GetProcessById(pid).WaitForExit(15000); } catch { }
                return p[1] == "1";
            }
            catch { return false; }
        }

        /// <summary>
        /// 관리자 권한 인스턴스에서 (로그온 작업으로 켜짐): 작업을 새 방식(일반 권한에서도 보이고 실행 가능)으로 다시 등록.
        /// 1.0.3 까지 등록한 작업도 다음 로그온에 저절로 고쳐진다. UAC 없음 (이미 관리자).
        /// </summary>
        public static void RefreshTask(string name, string exe, string args)
        {
            if (!IsAdmin) return;
            try { TaskOp("create", name, exe, args, WindowsIdentity.GetCurrent().Name); } catch { }
        }

        /// <summary>
        /// 지금 일반 권한일 때 '관리자 권한으로 다시 시작': 작업이 보이면 작업으로 (UAC 없음), 아니면 UAC 로.
        /// 시작했으면 true (호출자는 끝낸다).
        /// </summary>
        public static bool RestartElevated(string name, string mode, string dir, string exe, string args)
        {
            if (IsAdmin) return false;
            if (mode == "task" && HandOffToTask(name, mode, dir, true)) return true;
            try
            {
                Process.Start(new ProcessStartInfo(exe, $"{args} --wait-pid {Environment.ProcessId}".Trim()) { UseShellExecute = true, Verb = "runas" });
                return true;
            }
            catch { return false; }
        }
    }
}
