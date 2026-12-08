using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Principal;
using Microsoft.Win32;

namespace PcLink;

/// <summary>
/// Wake-on-LAN / Wake-on-WLAN: 태블릿이 PC 의 MAC 을 저장해 두었다가 매직 패킷으로 깨운다.
///  - 유선(이더넷): 절전 · 최대 절전 · (BIOS 가 허용하면) 시스템 종료 상태에서 깨움
///  - 무선(Wi-Fi, WoWLAN): 절전(최신 대기 포함) 상태에서만. 완전히 끈 PC 는 Wi-Fi 가 꺼져 깨울 수 없다
/// PC 쪽 준비: 어댑터 '매직 패킷으로 깨우기' · '이 장치로 컴퓨터의 대기 모드를 종료할 수 있음' (+ 끈 상태에서 깨우려면 빠른 시작 끄기).
/// 설정 바꾸기는 관리자 권한 → 자기 자신을 UAC 로 다시 실행(--wol-setup).
/// </summary>
public static class Wol
{
    const string NetClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}";
    const string PowerKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Power";
    /// <summary>켜면 깨우기에 도움이 되는 어댑터 고급 속성 (드라이버마다 있는 것만): 표준 매직 패킷 · Realtek 끈 상태 깨우기 · Intel PME</summary>
    static readonly string[] WakeKeywords = { "*WakeOnMagicPacket", "S5WakeOnLan", "EnablePME" };

    static IEnumerable<NetworkInterface> Adapters() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up
                        && n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.GigabitEthernet
                        && n.GetIPProperties().GatewayAddresses.Count > 0
                        && n.GetPhysicalAddress().GetAddressBytes().Length == 6
                        && !n.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase)
                        && !n.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase));

    /// <summary>어댑터 드라이버 설정 키 (HKLM\...\Class\{네트워크}\00xx). 일반 권한으로 읽기만</summary>
    static RegistryKey DriverKey(string netCfgId, bool write = false)
    {
        using var cls = Registry.LocalMachine.OpenSubKey(NetClass);
        if (cls == null) return null;
        foreach (var sub in cls.GetSubKeyNames())
        {
            if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
            try
            {
                var k = Registry.LocalMachine.OpenSubKey(NetClass + "\\" + sub, write);
                if (k == null) continue;
                if (string.Equals(k.GetValue("NetCfgInstanceId") as string, netCfgId, StringComparison.OrdinalIgnoreCase)) return k;
                k.Dispose();
            }
            catch { }
        }
        return null;
    }

    /// <summary>'이 장치로 컴퓨터의 대기 모드를 종료할 수 있음' 이 켜진 장치 이름 (powercfg)</summary>
    static HashSet<string> WakeArmed()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var p = Process.Start(new ProcessStartInfo("powercfg.exe", "/devicequery wake_armed") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
            string o = p.StandardOutput.ReadToEnd(); p.WaitForExit(8000);
            foreach (var l in o.Split('\n')) { var s = l.Trim(); if (s.Length > 0) set.Add(s); }
        }
        catch { }
        return set;
    }

    /// <summary>빠른 시작 (켜져 있으면 '시스템 종료'가 실제로는 최대 절전 비슷 → 많은 PC 에서 끈 상태 WoL 이 안 됨)</summary>
    public static bool FastStartup
    {
        get
        {
            try
            {
                using var k = Registry.LocalMachine.OpenSubKey(PowerKey);
                return k?.GetValue("HiberbootEnabled") is int v && v == 1;
            }
            catch { return false; }
        }
    }

    public static object Status()
    {
        var armed = WakeArmed();
        var list = Adapters().Select(n =>
        {
            var ip = n.GetIPProperties().UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
            string magic = null;   // "1" 켜짐 · "0" 꺼짐 · null 드라이버에 설정 없음(알 수 없음)
            try { using var k = DriverKey(n.Id); magic = k?.GetValue("*WakeOnMagicPacket") as string; } catch { }
            bool wake = armed.Contains(n.Description);
            bool wifi = n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
            return new
            {
                name = n.Name, description = n.Description, wifi,
                mac = string.Join(":", n.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("X2"))),
                ip = ip?.Address.ToString(), mask = ip?.IPv4Mask?.ToString(),
                magicPacket = magic == null ? (bool?)null : magic == "1",
                wakeArmed = wake,
                ready = wake && magic != "0",
            };
        }).ToList();
        bool fast = FastStartup;
        return new
        {
            adapters = list,
            fastStartup = fast,
            ready = list.Any(a => a.ready),
            // 유선이 준비돼 있으면 꺼진 PC 도 (빠른 시작이 꺼져 있고 BIOS 가 허용하면) 깨울 수 있음
            fromShutdown = list.Any(a => a.ready && !a.wifi) && !fast,
        };
    }

    /// <summary>태블릿 → PC 에서 설정 켜기 (UAC). fastStartupOff: 빠른 시작도 끔</summary>
    public static async Task<string> RunSetup(bool fastStartupOff)
    {
        string result = Path.Combine(Path.GetTempPath(), "decknow-wol-" + Guid.NewGuid().ToString("N") + ".txt");
        var psi = new ProcessStartInfo(Environment.ProcessPath, $"--wol-setup{(fastStartupOff ? " --fast-startup-off" : "")} --out \"{result}\"")
        { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        Process p;
        try { p = Process.Start(psi); }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { throw new InvalidOperationException("PC에서 관리자 권한 요청이 취소되었습니다"); }
        Log.Write("Wake-on-LAN 설정 시작" + (fastStartupOff ? " (빠른 시작 끄기 포함)" : ""));
        using (p)
        {
            var done = p.WaitForExitAsync();
            if (await Task.WhenAny(done, Task.Delay(TimeSpan.FromMinutes(3))) != done) throw new TimeoutException("설정이 3분 안에 끝나지 않았습니다");
            string msg = File.Exists(result) ? File.ReadAllText(result).Trim() : "";
            try { File.Delete(result); } catch { }
            if (p.ExitCode != 0) throw new InvalidOperationException(msg.Length > 0 ? msg : "설정 실패 (코드 " + p.ExitCode + ")");
            // 어댑터를 다시 시작했으면 다시 연결될 때까지 잠깐 기다림
            for (int i = 0; i < 40 && !Adapters().Any(); i++) await Task.Delay(500);
            Log.Write("Wake-on-LAN: " + msg);
            return msg;
        }
    }

    /// <summary>관리자 하위 프로세스 (Program.Main 에서 뮤텍스보다 먼저)</summary>
    public static int ElevatedMain(string[] args)
    {
        string Arg(string k) { int i = Array.IndexOf(args, k); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        string outFile = Arg("--out");
        void Report(string s) { try { if (outFile != null) File.WriteAllText(outFile, s); } catch { } }
        try
        {
            if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)) { Report("관리자 권한이 아닙니다"); return 2; }
            var done = new List<string>();
            var restart = new List<string>();
            foreach (var n in Adapters())
            {
                bool changed = false;
                using (var k = DriverKey(n.Id, write: true))
                {
                    if (k != null)
                        foreach (var kw in WakeKeywords)
                            if (k.GetValue(kw) is string v && v != "1") { k.SetValue(kw, "1"); changed = true; }
                }
                // '이 장치로 컴퓨터의 대기 모드를 종료할 수 있음' + '매직 패킷만 허용'은 건드리지 않음
                Run("powercfg.exe", $"/deviceenablewake \"{n.Description}\"");
                if (changed) restart.Add(n.Name);
                done.Add(n.Name + (n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? " (Wi-Fi)" : ""));
            }
            if (args.Contains("--fast-startup-off"))
                using (var k = Registry.LocalMachine.OpenSubKey(PowerKey, true)) k?.SetValue("HiberbootEnabled", 0, RegistryValueKind.DWord);
            // 바뀐 고급 속성은 어댑터를 다시 시작해야 적용됨 (네트워크가 몇 초 끊김 — 응답을 먼저 쓰고 다시 시작)
            string msg = done.Count == 0 ? "깨우기에 쓸 수 있는 네트워크 어댑터가 없습니다"
                : "Wake-on-LAN 켬: " + string.Join(", ", done) + (args.Contains("--fast-startup-off") ? " · 빠른 시작 끔" : "")
                  + (restart.Count > 0 ? " · 어댑터를 다시 시작해 네트워크가 몇 초 끊깁니다" : "");
            Report(msg);
            foreach (var name in restart)
                Run("powershell.exe", $"-NoProfile -NonInteractive -Command \"Restart-NetAdapter -Name '{name.Replace("'", "''")}' -Confirm:$false\"", 30000);
            return done.Count == 0 ? 1 : 0;
        }
        catch (Exception ex) { Report(ex.Message); return 1; }
    }

    static int Run(string file, string args, int timeoutMs = 15000)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true });
            if (!p.WaitForExit(timeoutMs)) return -1;
            return p.ExitCode;
        }
        catch { return -2; }
    }
}
