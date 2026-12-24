using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace NowSetup
{
    static class Program
    {
        [STAThread]
        static int Main(string[] argv)
        {
            var a = Args.Parse(argv);
            if (a.Lang == "ko") L.Ko = true; else if (a.Lang == "en") L.Ko = false;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                return a.Uninstall || !Payload.Has ? UninstallMain(a, argv) : InstallMain(a, argv);
            }
            catch (Exception ex)
            {
                if (!a.Silent) MessageBox.Show(ex.Message, "Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        static string Join(string[] argv) => string.Join(" ", argv.Select(x => x.Contains(" ") && !x.StartsWith("\"") ? "\"" + x + "\"" : x));

        static int InstallMain(Args a, string[] argv)
        {
            var ini = Payload.ReadIni();
            var main = Product.From(ini, "", "app") ?? throw new InvalidOperationException("setup.ini: name");
            var plan = Plan.From(a, main, Product.From(ini, "extra.", "extra"));

            if (a.Shot != null) { using (var sf = new InstallForm(plan, false, false)) sf.Shots(a.Shot); return 0; }
            if (a.Silent)
            {
                if (plan.AllUsers && !Sys.IsAdmin)
                {
                    int code = Relaunch(Payload.Self, Join(argv), true);
                    if (code == 1223 && a.Run && plan.Replacing) InstallForm.Launch(Replace.ExeOf(plan.MainOld));   // 권한을 거절함 → 쓰던 앱을 다시 켜 줌
                    return code;
                }
                foreach (var d in plan.Dirs()) Sys.Kill(Sys.RunningIn(d));
                Engine.Install(plan, null);
                if (a.Run) InstallForm.Launch(Path.Combine(plan.Dir, main.Exe));
                return 0;
            }
            var f = new InstallForm(plan, a.Child, argv.Any(x => x.Equals("/auto", StringComparison.OrdinalIgnoreCase)));
            Application.Run(f);
            return f.ExitCode;
        }

        static int UninstallMain(Args a, string[] argv)
        {
            string dir = a.UDir ?? Path.GetDirectoryName(Payload.Self);
            var dat = Engine.ReadDat(dir);
            if (dat == null)
            {
                if (!a.Silent) MessageBox.Show(L.S("설치 정보(uninstall.dat)를 찾지 못했습니다.\n", "Install info (uninstall.dat) wasn't found.\n") + dir, "Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
            bool all = dat["scope"] == "all";
            if (a.Shot != null) { using (var sf = new UninstallForm(dir, dat)) sf.Shots(a.Shot); return 0; }

            // 설치 폴더 안의 uninstall.exe 는 자기 자신을 지울 수 없으므로 임시 폴더로 복사해서 다시 실행 (모든 사용자 설치면 UAC)
            if (!a.FromTemp)
            {
                string tmp = Path.Combine(Path.GetTempPath(), dat.Get("key", "app") + "-uninstall-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
                File.Copy(Payload.Self, tmp, true);
                // 사용자 데이터 폴더는 지금(제거를 시작한 사용자) 기준으로 풀어서 넘긴다: UAC 에서 다른 관리자 계정으로 올라가면
                // 그 계정의 %APPDATA% 를 보게 되어 정작 사용자의 설정 폴더가 남았다
                string udata = string.Join("|", Engine.ExpandData(dat));
                string args = "/uninstall /fromtemp " + Args.Q("udir", dir) + " " + Args.Q("udata", udata) + " " + Args.Q("uhome", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) + (a.Silent ? " /S" : "") + (a.Purge ? " /purge" : "") + (a.Lang != null ? " /lang=" + a.Lang : "") + (a.Action != null ? " /action=" + a.Action : "");
                int code = Relaunch(tmp, args, all && !Sys.IsAdmin, a.Silent);
                if (code == 1223) try { File.Delete(tmp); } catch { }
                return code;
            }

            // 작업 폴더가 설치 폴더면(바깥 uninstall.exe 에게서 물려받음) 그 폴더를 지울 수 없다 → 임시 폴더로
            try { Environment.CurrentDirectory = Path.GetTempPath(); } catch { }
            Engine.UserData = a.UData; Engine.UserHome = a.UHome;
            try
            {
                if (all && !Sys.IsAdmin) throw new UnauthorizedAccessException(L.S("모든 사용자용 설치를 지우려면 관리자 권한이 필요합니다.", "Admin rights are needed to remove an all-users install."));
                if (a.Silent)
                {
                    Sys.Kill(Sys.RunningIn(dir));
                    return Engine.Uninstall(dir, a.Purge, null).Count == 0 ? 0 : 3;
                }
                var f = new UninstallForm(dir, dat, a.Action);
                Application.Run(f);
                return f.ExitCode;
            }
            finally { DeleteSelfLater(); }
        }

        /// <summary>다른 exe 로 다시 실행. wait 면 끝날 때까지 기다려 종료 코드를 돌려준다 (UAC 취소 = 1223)</summary>
        static int Relaunch(string exe, string args, bool elevate, bool wait = true)
        {
            try
            {
                var psi = new ProcessStartInfo(exe, args) { UseShellExecute = Sys.Root == null, WorkingDirectory = Path.GetTempPath() };
                if (elevate) psi.Verb = "runas";
                using (var p = Process.Start(psi))
                {
                    if (!wait) return 0;
                    p.WaitForExit(); return p.ExitCode;
                }
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { return 1223; }
        }

        /// <summary>임시 폴더의 제거 프로그램: 끝나고 몇 초 뒤 스스로 지움</summary>
        static void DeleteSelfLater()
        {
            try
            {
                if (!Sys.Under(Payload.Self, Path.GetTempPath())) return;
                string cmd = "/c ping 127.0.0.1 -n 4 > nul & del /f /q \"" + Payload.Self + "\"";
                foreach (var f in Engine.Pending) cmd += " & del /f /q \"" + f + "\"";
                if (Engine.PendingDir != null) cmd += " & rmdir \"" + Engine.PendingDir + "\"";   // 비어 있을 때만 지워짐
                Process.Start(new ProcessStartInfo("cmd.exe", cmd)
                { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Path.GetTempPath() });
            }
            catch { }
        }
    }
}
