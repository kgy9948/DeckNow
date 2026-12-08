using System.Diagnostics;
using System.Runtime.InteropServices;
using System.ServiceProcess;

namespace PcLink;

/// <summary>미디어 · 볼륨 · 전원 · 화면</summary>
public static class SystemControl
{
    // ── 미디어 키 ──
    public static void Media(string action)
    {
        string key = action switch
        {
            "playpause" or "play" or "pause" => "media_play_pause",
            "next" => "media_next",
            "prev" or "previous" => "media_prev",
            "stop" => "media_stop",
            "volup" => "volume_up",
            "voldown" => "volume_down",
            "mute" => "volume_mute",
            _ => throw new ArgumentException("알 수 없는 미디어 동작: " + action)
        };
        if (DevDry.Skip("media " + action)) { DevDry.Media(action); return; }
        Input.Combo(key);
    }

    // ── 마스터 볼륨 (Core Audio) ──
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCo { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
        int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr n);
        int UnregisterControlChangeNotify(IntPtr n);
        int GetChannelCount(out uint c);
        int SetMasterVolumeLevel(float db, ref Guid ctx);
        int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
        int GetMasterVolumeLevel(out float db);
        int GetMasterVolumeLevelScalar(out float level);
        int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
        int SetChannelVolumeLevelScalar(uint ch, float level, ref Guid ctx);
        int GetChannelVolumeLevel(uint ch, out float db);
        int GetChannelVolumeLevelScalar(uint ch, out float level);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    // 직접 만든 Core Audio COM 선언은 이 빌드(단일 파일 · .NET 10)에서 "Specified cast is not valid" 로 실패했다.
    // 믹서와 같은 NAudio 로 기본 출력 장치를 매번 새로 얻는다 (장치를 바꿔도 바로 따라감).
    static NAudio.CoreAudioApi.MMDevice Endpoint()
    {
        using var en = new NAudio.CoreAudioApi.MMDeviceEnumerator();
        return en.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.Role.Multimedia);
    }

    static readonly object VolLock = new();
    public static (int level, bool muted) GetVolume()
    {
        if (DevDry.On) return (DevDry.Volume, DevDry.Muted);
        lock (VolLock)
        {
            using var dev = Endpoint();
            var v = dev.AudioEndpointVolume;
            return ((int)Math.Round(v.MasterVolumeLevelScalar * 100), v.Mute);
        }
    }

    public static void SetVolume(int? level, bool? mute)
    {
        if (DevDry.On) { DevDry.SetVolume(level, mute); return; }
        lock (VolLock)
        {
            using var dev = Endpoint();
            var v = dev.AudioEndpointVolume;
            if (level.HasValue) v.MasterVolumeLevelScalar = Math.Clamp(level.Value, 0, 100) / 100f;
            if (mute.HasValue) v.Mute = mute.Value;
        }
    }

    // ── 전원 ──
    [DllImport("user32.dll")] static extern bool LockWorkStation();
    [DllImport("powrprof.dll")] static extern bool SetSuspendState(bool hibernate, bool force, bool disableWake);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);

    public static string Power(string action, HostConfig cfg)
    {
        if (DevDry.Skip("power " + action)) return "dry: " + action;
        switch (action)
        {
            case "lock": LockWorkStation(); return "잠금";
            case "sleep":
                Task.Run(async () => { await Task.Delay(800); SetSuspendState(false, false, false); });
                return "절전";
            case "hibernate":
                Task.Run(async () => { await Task.Delay(800); SetSuspendState(true, false, false); });
                return "최대 절전";
            case "display_off":
                // HWND_BROADCAST, WM_SYSCOMMAND, SC_MONITORPOWER, 2=끄기
                Task.Run(() => SendMessage((IntPtr)0xFFFF, 0x0112, (IntPtr)0xF170, (IntPtr)2));
                return "화면 끄기";
            case "shutdown":
            case "restart":
                if (!cfg.AllowPowerOff) throw new UnauthorizedAccessException("PC에서 원격 전원 끄기가 꺼져 있습니다");
                Process.Start(new ProcessStartInfo("shutdown.exe", (action == "shutdown" ? "/s" : "/r") + " /t 5 /c \"DeckNow 에서 요청\"") { CreateNoWindow = true, UseShellExecute = false });
                return action == "shutdown" ? "5초 뒤 종료" : "5초 뒤 다시 시작";
            case "cancel":
                Process.Start(new ProcessStartInfo("shutdown.exe", "/a") { CreateNoWindow = true, UseShellExecute = false });
                return "종료 취소";
            default: throw new ArgumentException("알 수 없는 전원 동작: " + action);
        }
    }

    // ── 게임 스트리밍 (Sunshine / Moonlight) 상태 ──
    /// <summary>
    /// 게임 스트리밍 서버 (GNow·Moonlight·Artemis 가 붙는 곳): Sunshine 또는 Apollo (Sunshine 포크, 가상 모니터 내장).
    /// 둘 다 실행 파일 이름은 sunshine.exe 라서 서비스 이름·설치 폴더로 구분한다.
    /// </summary>
    public static object GamingStatus(HostConfig cfg)
    {
        string Svc(string name)
        {
            try { using var s = new ServiceController(name); return s.Status.ToString(); }
            catch { return "NotInstalled"; }
        }
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        bool sunFile = File.Exists(Path.Combine(pf, "Sunshine", "sunshine.exe"));
        bool apoFile = File.Exists(Path.Combine(pf, "Apollo", "sunshine.exe")) || File.Exists(Path.Combine(pf, "Apollo", "apollo.exe"));
        string sunSvc = Svc("SunshineService"), apoSvc = Svc("ApolloService");
        // 실행 중인 프로세스의 경로로 어느 쪽인지
        string runningFrom = null;
        foreach (var p in Process.GetProcessesByName("sunshine").Concat(Process.GetProcessesByName("apollo")))
        {
            try { runningFrom = p.MainModule?.FileName; } catch { runningFrom ??= "?"; }
            p.Dispose();
            if (runningFrom != null) break;
        }
        bool apolloRunning = runningFrom != null && runningFrom.Contains("Apollo", StringComparison.OrdinalIgnoreCase);
        bool port = false;
        try { port = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == 47989); } catch { }
        bool sunInstalled = sunFile || sunSvc != "NotInstalled", apoInstalled = apoFile || apoSvc != "NotInstalled";
        string server = apolloRunning || (apoInstalled && !sunInstalled) ? "Apollo" : sunInstalled ? "Sunshine" : apoInstalled ? "Apollo" : null;
        string vigem = Svc("ViGEmBus");
        string state = server == null ? "none" : port ? "ready" : runningFrom != null ? "starting" : "stopped";
        return new
        {
            server, state, ready = port,
            message = state switch
            {
                "none" => "PC에 Sunshine 이나 Apollo 가 설치되어 있지 않습니다. 게임 스트리밍(GNow·Moonlight·Artemis)을 쓰려면 둘 중 하나를 설치하세요.",
                "stopped" => $"{server} 가 설치되어 있지만 실행 중이 아닙니다. PC에서 {server} 를 실행하세요.",
                "starting" => $"{server} 가 실행 중이지만 아직 연결을 받지 않습니다 (포트 47989). 잠시 뒤 다시 확인하세요.",
                _ => $"{server} 실행 중 · 연결할 수 있습니다."
            },
            sunshine = new { installed = sunInstalled, service = sunSvc },
            apollo = new { installed = apoInstalled, service = apoSvc },
            running = runningFrom != null, listening = port, webUi = "https://localhost:47990",
            download = new { sunshine = "https://github.com/LizardByte/Sunshine/releases/latest", apollo = "https://github.com/ClassicOldSong/Apollo/releases/latest" },
            vigembus = vigem,
            gamepadReady = vigem == "Running",
            hint = vigem == "Running" ? null : "가상 게임패드를 쓰려면 PC에 ViGEmBus 드라이버가 필요합니다 (github.com/nefarius/ViGEmBus). Sunshine/Apollo 설치 때 함께 설치할 수 있습니다.",
            moonlight = new { host = string.IsNullOrEmpty(cfg.MoonlightHostName) ? Environment.MachineName : cfg.MoonlightHostName, ip = Net.LanIPs().FirstOrDefault() }
        };
    }

    /// <summary>PC 에서 Sunshine/Apollo 웹 화면 (PIN 입력) 열기</summary>
    public static void OpenStreamWebUi(string page)
    {
        var url = page switch
        {
            "pin" => "https://localhost:47990/pin",
            "dl-sunshine" => "https://github.com/LizardByte/Sunshine/releases/latest",
            "dl-apollo" => "https://github.com/ClassicOldSong/Apollo/releases/latest",
            "dl-vigem" => "https://github.com/nefarius/ViGEmBus/releases/latest",
            _ => "https://localhost:47990/"
        };
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}

public static class Net
{
    public static List<string> LanIPs()
    {
        var list = new List<string>();
        foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
            if (ni.NetworkInterfaceType is System.Net.NetworkInformation.NetworkInterfaceType.Loopback or System.Net.NetworkInformation.NetworkInterfaceType.Tunnel) continue;
            var props = ni.GetIPProperties();
            if (props.GatewayAddresses.Count == 0) continue;   // 가상 어댑터 제외
            foreach (var a in props.UnicastAddresses)
                if (a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) list.Add(a.Address.ToString());
        }
        return list;
    }
}
