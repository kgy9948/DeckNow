using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PcLink;

/// <summary>
/// 포트를 이미 다른 프로세스가 쓰고 있을 때: 그 프로세스를 찾아 끄고 다시 시작.
///  - 다른 DeckNow(옛 이름 PcLinkHost, 다른 프로필 · 다른 폴더 포함) → 묻지 않고 끔
///  - 그 밖의 프로그램 → 이름을 보여 주고 끌지 묻기
/// </summary>
static class PortGuard
{
    [DllImport("iphlpapi.dll", SetLastError = true)]
    static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool order, int af, int tableClass, uint reserved);

    const int AF_INET = 2, AF_INET6 = 23, TCP_TABLE_OWNER_PID_LISTENER = 3;

    /// <summary>이 TCP 포트에서 듣고 있는 프로세스 ID (없으면 0)</summary>
    public static int OwnerPid(int port)
    {
        foreach (int af in new[] { AF_INET, AF_INET6 })
        {
            int size = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref size, false, af, TCP_TABLE_OWNER_PID_LISTENER, 0);
            if (size <= 0) continue;
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                if (GetExtendedTcpTable(buf, ref size, false, af, TCP_TABLE_OWNER_PID_LISTENER, 0) != 0) continue;
                int n = Marshal.ReadInt32(buf);
                // MIB_TCPROW_OWNER_PID (24바이트: state, localAddr, localPort, remoteAddr, remotePort, pid)
                // MIB_TCP6ROW_OWNER_PID (56바이트: localAddr[16], scope, localPort, remoteAddr[16], scope, remotePort, state, pid)
                int rowSize = af == AF_INET ? 24 : 56, portOff = af == AF_INET ? 8 : 20, pidOff = af == AF_INET ? 20 : 52;
                for (int i = 0; i < n; i++)
                {
                    IntPtr row = buf + 4 + i * rowSize;
                    int raw = Marshal.ReadInt32(row + portOff);
                    int p = ((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF);   // 네트워크 바이트 순서
                    if (p == port) return Marshal.ReadInt32(row + pidOff);
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        return 0;
    }

    public static bool InUse(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
            if (e is SocketException se && se.SocketErrorCode == SocketError.AddressAlreadyInUse) return true;
            else if (e.Message.Contains("address already in use", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>포트를 쓰는 프로세스를 끈다. 껐으면 true (다시 시작해 볼 것)</summary>
    public static bool TakeOver(int port)
    {
        int pid = OwnerPid(port);
        if (pid <= 0 || pid == Environment.ProcessId) return false;
        Process p;
        try { p = Process.GetProcessById(pid); } catch { return true; }   // 그새 끝남
        using (p)
        {
            string name = p.ProcessName;
            bool ours = name.Equals("TapDeck", StringComparison.OrdinalIgnoreCase) || name.Equals("DeckNow", StringComparison.OrdinalIgnoreCase) || name.Equals("PcLinkHost", StringComparison.OrdinalIgnoreCase);
            if (!ours &&
                I18n.Box($"포트 {port} 를 다른 프로그램({name}, PID {pid})이 쓰고 있습니다.\n그 프로그램을 끄고 TapDeck 을 시작할까요?",
                         "TapDeck", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return false;
            try
            {
                Log.Write($"포트 {port} 를 쓰던 {name} (PID {pid}) 를 끄고 다시 시작");
                p.Kill();
                p.WaitForExit(8000);
            }
            catch (Exception ex)
            {
                Log.Write($"{name} (PID {pid}) 끄기 실패: {ex.Message}");
                I18n.Box($"포트 {port} 를 쓰는 {name} (PID {pid}) 를 끄지 못했습니다.\n관리자 권한으로 실행 중일 수 있습니다. 트레이 아이콘에서 직접 끈 뒤 다시 실행하세요.",
                         "TapDeck", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }
        // 포트가 풀릴 때까지 잠깐 기다림
        for (int i = 0; i < 20 && OwnerPid(port) == pid; i++) Thread.Sleep(150);
        return true;
    }
}
