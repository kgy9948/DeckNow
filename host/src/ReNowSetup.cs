using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace PcLink;

/// <summary>
/// ReNow(리플레이 녹화 앱) 찾기 · 실행. ReNow 는 따로 설치하는 앱이다 (DeckNow 는 설치하지 않고, 있으면 연동만 한다).
/// </summary>
public static class ReNowSetup
{
    /// <summary>기본 설치 위치 (테스트 프로필이면 ReNow-프로필 — 사용자의 ReNow 와 섞이지 않게)</summary>
    static string InstallDir(string name) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", name + Program.Profile);

    /// <summary>프로그램 추가/제거 목록 키 이름 끝에 붙는 테스트 표시 (설치 프로그램의 /tag)</summary>
    static string Tag => new string(Program.Profile.Where(char.IsLetterOrDigit).ToArray());

    static readonly string[] Names = { "Rewynd", "ReNow", "ReplayLite" };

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
        foreach (var name in new[] { "Rewynd", "ReNow" })
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
            try
            {
                using var bk = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
                using var k = bk.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + name + Tag);
                if (k?.GetValue("InstallLocation") is string dir && File.Exists(Path.Combine(dir, name + ".exe"))) return Path.Combine(dir, name + ".exe");
            }
            catch { }
        }
        // 이름이 바뀌어도 설치 폴더는 옛 이름 그대로일 수 있음
        foreach (var name in new[] { "Rewynd", "ReNow" }) foreach (var folder in new[] { "Rewynd", "ReNow" }) { var inst = Path.Combine(InstallDir(folder), name + ".exe"); if (File.Exists(inst)) return inst; }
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
                if (Names.Any(n => fn.Equals(n + ".exe", StringComparison.OrdinalIgnoreCase)) && File.Exists(path)) return path;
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
            running, installed = running || exe != null, path = exe, canInstall = false,
            text = running ? "Rewynd 실행 중" : exe != null ? "Rewynd 꺼져 있음" : "Rewynd 감지 안됨"
        };
    }

    /// <summary>설치된 ReNow 실행 (이미 실행 중이면 아무것도 안 함)</summary>
    public static void Launch(string exe = null)
    {
        if (Running) return;
        exe ??= FindExe() ?? throw new InvalidOperationException("Rewynd 가 설치되어 있지 않습니다");
        // 테스트 프로필 DeckNow 는 같은 프로필의 ReNow 를 띄움 (사용자 ReNow 설정을 건드리지 않게)
        Process.Start(new ProcessStartInfo(exe, Tag.Length > 0 ? "--profile " + Tag : "") { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) });
        Log.Write("Rewynd 실행: " + exe);
    }
}
