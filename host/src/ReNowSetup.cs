using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace PcLink;

/// <summary>
/// ReNow(리플레이 녹화 앱) 찾기 · 설치 · 실행.
/// 설치 파일은 DeckNow 옆 'ReNow' 폴더(배포본에 같이 들어 있음)를 %LOCALAPPDATA%\Programs\ReNow 로 복사한다.
/// </summary>
public static class ReNowSetup
{
    /// <summary>기본 설치 위치 (테스트 프로필이면 ReNow-프로필 — 사용자의 ReNow 와 섞이지 않게)</summary>
    public static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "ReNow" + Program.Profile);

    /// <summary>프로그램 추가/제거 목록 키 이름 끝에 붙는 테스트 표시 (설치 프로그램의 /tag)</summary>
    static string Tag => new string(Program.Profile.Where(char.IsLetterOrDigit).ToArray());

    /// <summary>같이 배포된 ReNow 설치 프로그램 (ReNow 폴더 안의 ReNow*-Setup.exe). 없으면 null</summary>
    public static string SetupExe
    {
        get
        {
            var d = BundledDir;
            if (d == null) return null;
            try { return Directory.GetFiles(d, "ReNow*-Setup.exe").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault(); } catch { return null; }
        }
    }

    /// <summary>같이 배포된 ReNow 설치 파일 폴더 (없으면 null)</summary>
    public static string BundledDir
    {
        get
        {
            string b = AppContext.BaseDirectory;
            foreach (var d in new[] { Path.Combine(b, "ReNow"), Path.Combine(b, "..", "renow"), Path.Combine(b, "..", "ReNow") })
                if (File.Exists(Path.Combine(d, "ReNow.exe"))) return Path.GetFullPath(d);
            return null;
        }
    }

    static readonly string[] Names = { "ReNow", "ReplayLite" };

    /// <summary>실행 중인 ReNow(옛 이름 ReplayLite 포함)</summary>
    public static bool Running
    {
        get
        {
            if (Program.Replay?.Available == true) return true;
            foreach (var n in Names)
            {
                var ps = Process.GetProcessesByName(n);
                bool any = ps.Length > 0;
                foreach (var p in ps) p.Dispose();
                if (any) return true;
            }
            return false;
        }
    }

    /// <summary>설치된 ReNow 실행 파일 (실행 중인 것 → 설치 폴더 → 시작 프로그램 등록 순). 없으면 null</summary>
    public static string FindExe()
    {
        foreach (var n in Names)
            foreach (var p in Process.GetProcessesByName(n))
            {
                try { var f = p.MainModule?.FileName; if (File.Exists(f)) return f; } catch { }
                finally { p.Dispose(); }
            }
        // 설치 프로그램으로 설치한 ReNow (프로그램 추가/제거 목록: 나만 → 모든 사용자)
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
            try
            {
                using var bk = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
                using var k = bk.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\ReNow" + Tag);
                if (k?.GetValue("InstallLocation") is string dir && File.Exists(Path.Combine(dir, "ReNow.exe"))) return Path.Combine(dir, "ReNow.exe");
            }
            catch { }
        }
        var inst = Path.Combine(InstallDir, "ReNow.exe");
        if (File.Exists(inst)) return inst;
        if (Program.Profile.Length > 0) return null;   // 테스트 프로필은 사용자의 시작 프로그램을 보지 않음
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            foreach (var v in run?.GetValueNames() ?? Array.Empty<string>())
            {
                var s = run.GetValue(v) as string;
                if (string.IsNullOrEmpty(s)) continue;
                string path = s.StartsWith("\"") ? s.Substring(1, Math.Max(0, s.IndexOf('"', 1) - 1)) : s.Split(' ')[0];
                string fn = Path.GetFileName(path);
                if ((fn.Equals("ReNow.exe", StringComparison.OrdinalIgnoreCase) || fn.Equals("ReplayLite.exe", StringComparison.OrdinalIgnoreCase)) && File.Exists(path)) return path;
            }
        }
        catch { }
        return null;
    }

    public static object Status()
    {
        bool running = Running;
        string exe = FindExe();
        return new
        {
            running, installed = running || exe != null, path = exe, canInstall = BundledDir != null,
            text = running ? "ReNow 실행 중" : exe != null ? "ReNow 꺼져 있음" : "ReNow 감지 안됨"
        };
    }

    /// <summary>
    /// 같이 배포된 ReNow 설치 프로그램을 조용히 실행 → Windows 설정 › 앱 목록 등록 · 시작 메뉴 · 제거 프로그램까지.
    /// 설치 프로그램이 없는 예전 배포본이면 예전처럼 폴더를 복사한다. 설치 뒤 실행하고 exe 경로를 돌려준다.
    /// </summary>
    public static string Install()
    {
        string setup = SetupExe;
        if (setup == null) return CopyInstall();
        // 이미 설치된 곳 · 범위는 설치 프로그램이 알아서 찾음 (모든 사용자용이면 UAC 창)
        string args = "/S" + (Tag.Length > 0 ? $" /tag={Tag} \"/D={InstallDir}\"" : "");
        Log.Write($"ReNow 설치 프로그램 실행: {setup} {args}");
        int code;
        using (var p = Process.Start(new ProcessStartInfo(setup, args) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(setup) }))
        {
            if (!p.WaitForExit(180_000)) throw new TimeoutException("ReNow 설치 프로그램이 끝나지 않았습니다");
            code = p.ExitCode;
        }
        if (code == 1223) throw new OperationCanceledException("관리자 권한 요청을 취소해 설치하지 않았습니다");
        if (code != 0) throw new InvalidOperationException($"ReNow 설치 프로그램이 실패했습니다 (코드 {code})");
        string done = FindExe() ?? throw new InvalidOperationException("설치했지만 ReNow.exe 를 찾지 못했습니다");
        Log.Write("ReNow 설치 (설치 프로그램): " + done);
        Launch(done);
        return done;
    }

    /// <summary>예전 방식: ReNow 폴더를 복사 (설치 프로그램이 없는 배포본)</summary>
    static string CopyInstall()
    {
        string src = BundledDir ?? throw new InvalidOperationException($"ReNow 설치 파일이 없습니다 ({Program.AppName} 폴더 안의 'ReNow' 폴더)");
        string dst = InstallDir;
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
        {
            string to = Path.Combine(dst, Path.GetRelativePath(src, f));
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Copy(f, to, true);
        }
        string exe = Path.Combine(dst, "ReNow.exe");
        try
        {
            string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "ReNow.lnk");
            var t = Type.GetTypeFromProgID("WScript.Shell");
            if (t != null)
            {
                dynamic sh = Activator.CreateInstance(t);
                dynamic sc = sh.CreateShortcut(lnk);
                sc.TargetPath = exe; sc.WorkingDirectory = dst; sc.Description = "ReNow — 리플레이 녹화";
                sc.Save();
            }
        }
        catch (Exception ex) { Log.Write("ReNow 바로 가기 만들기 실패: " + ex.Message); }
        Log.Write("ReNow 설치: " + exe);
        Launch(exe);
        return exe;
    }

    /// <summary>설치된 ReNow 실행 (이미 실행 중이면 아무것도 안 함)</summary>
    public static void Launch(string exe = null)
    {
        if (Running) return;
        exe ??= FindExe() ?? throw new InvalidOperationException("ReNow 가 설치되어 있지 않습니다");
        // 테스트 프로필 DeckNow 는 같은 프로필의 ReNow 를 띄움 (사용자 ReNow 설정을 건드리지 않게)
        Process.Start(new ProcessStartInfo(exe, Tag.Length > 0 ? "--profile " + Tag : "") { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) });
        Log.Write("ReNow 실행: " + exe);
    }
}
