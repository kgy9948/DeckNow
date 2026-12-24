using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace NowSetup
{
    /// <summary>한국어 / English 문자열</summary>
    static class L
    {
        public static bool Ko = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ko";
        public static string S(string ko, string en) => Ko ? ko : en;
    }

    /// <summary>
    /// 명령줄 (대소문자 무시)
    ///   /S                조용히 (창 없음)          /D=폴더           설치 폴더
    ///   /allusers | /me   모든 사용자 / 나만        /desktop          바탕 화면 바로 가기
    ///   /nostartmenu      시작 메뉴 바로 가기 없음  /noextra /noapk   같이 설치 항목 빼기
    ///   /extradir=폴더    같이 설치할 앱 폴더       /lang=ko|en
    ///   /uninstall        제거                      /purge            설정 · 로그도 지우기
    ///   /keepfw           방화벽 규칙 남기기        /run              설치 후 실행 (조용히 설치할 때)
    ///   /tag=이름         (개발 테스트용) 레지스트리 · 바로 가기 이름 뒤에 붙임 · 방화벽 · 설정 정리 안 함
    ///   내부용: /child (UAC 로 다시 실행된 설치) /fromtemp /dir=폴더 (임시 폴더로 옮긴 제거 프로그램)
    /// </summary>
    sealed class Args
    {
        public bool Silent, AllUsers, Me, Desktop, NoDesktop, AutoRun, NoAutoRun, NoStartMenu, NoExtra, NoApk, Uninstall, Purge, KeepFw, Run, Child, FromTemp;
        public string Dir, ExtraDir, Lang, Tag = "", UDir, Shot, Action, UData, UHome;

        public static Args Parse(string[] argv)
        {
            var a = new Args();
            foreach (var raw in argv)
            {
                string s = raw.Trim(); if (s.Length < 2 || (s[0] != '/' && s[0] != '-')) continue;
                s = s.Substring(1);
                int eq = s.IndexOf('=');
                string k = (eq < 0 ? s : s.Substring(0, eq)).ToLowerInvariant(), v = eq < 0 ? null : s.Substring(eq + 1).Trim('"');
                switch (k)
                {
                    case "s": case "silent": case "quiet": a.Silent = true; break;
                    case "d": case "dir": a.Dir = v; break;
                    case "allusers": a.AllUsers = true; break;
                    case "me": case "currentuser": a.Me = true; break;
                    case "desktop": a.Desktop = true; break;
                    case "nodesktop": a.NoDesktop = true; break;
                    case "autorun": a.AutoRun = true; break;
                    case "noautorun": a.NoAutoRun = true; break;
                    case "nostartmenu": a.NoStartMenu = true; break;
                    case "noextra": a.NoExtra = true; break;
                    case "noapk": a.NoApk = true; break;
                    case "extradir": a.ExtraDir = v; break;
                    case "lang": a.Lang = v; break;
                    case "tag": a.Tag = new string((v ?? "").Where(char.IsLetterOrDigit).ToArray()); break;
                    case "uninstall": a.Uninstall = true; break;
                    case "purge": a.Purge = true; break;
                    case "keepfw": a.KeepFw = true; break;
                    case "run": a.Run = true; break;
                    case "child": a.Child = true; break;
                    case "fromtemp": a.FromTemp = true; break;
                    case "udir": a.UDir = v; break;
                    case "udata": a.UData = v; break;   // 제거: 처음 실행한 사용자 기준으로 풀어 둔 데이터 폴더 (관리자 권한으로 다시 실행돼도 그 사용자 것을 지우도록)
                    case "uhome": a.UHome = v; break;
                    case "shot": a.Shot = v; break;
                    case "action": a.Action = (v ?? "").ToLowerInvariant(); break;   // 제거 창에서 바로: keep | purge | reinstall   // 개발용: 화면마다 PNG 로 저장 (창을 화면 밖에 띄움)
                }
            }
            return a;
        }

        public static string Q(string k, string v) => "\"/" + k + "=" + v + "\"";
    }

    /// <summary>설치 파일 설명 (zip 안의 setup.ini · 설치한 폴더의 uninstall.dat 같은 형식: 키=값, 같은 키 여러 줄 가능)</summary>
    sealed class Ini
    {
        public readonly List<KeyValuePair<string, string>> Items = new List<KeyValuePair<string, string>>();
        public string this[string k] => Items.LastOrDefault(p => p.Key == k).Value;
        public IEnumerable<string> All(string k) => Items.Where(p => p.Key == k).Select(p => p.Value);
        public string Get(string k, string def) => this[k] ?? def;
        public void Add(string k, string v) { if (v != null) Items.Add(new KeyValuePair<string, string>(k, v)); }

        public static Ini Parse(string text)
        {
            var i = new Ini();
            foreach (var line in text.Replace("\r", "").Split('\n'))
            {
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                int eq = line.IndexOf('='); if (eq <= 0) continue;
                i.Add(line.Substring(0, eq).Trim(), line.Substring(eq + 1).Trim());
            }
            return i;
        }
        public override string ToString() => string.Join("\r\n", Items.Select(p => p.Key + "=" + p.Value)) + "\r\n";
    }

    /// <summary>설치할 앱 하나 (setup.ini 의 앞부분 = 주 앱, 'extra.' 로 시작하는 키 = 같이 설치하는 앱)</summary>
    sealed class Product
    {
        public string Name, Version, Exe, Publisher, DescKo, DescEn, Prefix, Apk, KeepKo, KeepEn, PurgeExec, PurgeIf, PurgeWhatKo, PurgeWhatEn, Cli, Cleanup, TakeOver;
        public string[] Firewall = new string[0], SendTo = new string[0], Startup = new string[0], Data = new string[0];
        /// <summary>replaces=옛이름[,옛이름…] → 옛 이름으로 설치된 것을 이어받음 (Replace.cs)</summary>
        public string[] Replaces = new string[0];
        /// <summary>replaces.keepexe=1: 같은 폴더의 옛 exe 를 지우지 않고 새 exe 의 사본으로 둠 (옛 버전의 업데이트 도우미가 옛 이름을 다시 켜는 앱: ReNow · DeckNow). 앱이 넘겨받아 스스로 지움</summary>
        public bool KeepOldExe;
        public string Desc => L.Ko ? DescKo : DescEn;

        public static Product From(Ini ini, string p, string prefix) => ini[p + "name"] == null ? null : new Product
        {
            Name = ini[p + "name"], Version = ini.Get(p + "version", "1.0.0"), Exe = ini[p + "exe"], Publisher = ini.Get(p + "publisher", ini[p + "name"]),
            DescKo = ini.Get(p + "desc.ko", ""), DescEn = ini.Get(p + "desc.en", ""), Prefix = prefix, Apk = ini[p + "apk"],
            KeepKo = ini.Get(p + "keep.ko", ""), KeepEn = ini.Get(p + "keep.en", ""),
            // 전부 삭제 때 관리자 권한으로 실행할 앱 명령 (purge.if 경로가 있을 때만) — DeckNow: 가상 모니터 드라이버 제거
            PurgeExec = ini.Get(p + "purge.exec", ""), PurgeIf = ini.Get(p + "purge.if", ""),
            PurgeWhatKo = ini.Get(p + "purge.what.ko", ""), PurgeWhatEn = ini.Get(p + "purge.what.en", ""),
            // cli=이름 → 설치 폴더에 콘솔용 사본 이름.com 을 만들고 PATH 에 넣음 (Now 시리즈 CLI) · cleanup.exec = 제거 때마다 먼저 실행할 앱 명령
            Cli = ini.Get(p + "cli", ""), Cleanup = ini.Get(p + "cleanup.exec", ""),
            Firewall = Split(ini[p + "firewall"]), SendTo = Split(ini[p + "sendto"]), Startup = Split(ini[p + "startup"]), Data = Split(ini[p + "data"]),
            // takeover.exec = 옛 이름의 설치를 관리자 권한으로 이어받은 직후 한 번 부를 새 앱의 명령 (예: --take-over → 관리자 권한 자동 실행을 새 이름으로)
            TakeOver = ini.Get(p + "takeover.exec", ""), KeepOldExe = ini.Get(p + "replaces.keepexe", "") == "1",
            Replaces = Split((ini[p + "replaces"] ?? "").Replace(',', '|')).Where(x => Replace.GoodName(x) && !x.Equals(ini[p + "name"], StringComparison.OrdinalIgnoreCase)).ToArray(),
        };
        static string[] Split(string s) => string.IsNullOrEmpty(s) ? new string[0] : s.Split('|').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
        public static string Join(string[] a) => string.Join("|", a);
    }

    /// <summary>이 exe 끝에 붙은 설치 파일 zip</summary>
    static class Payload
    {
        const string Magic = "RNSETUP1";
        static readonly long Off = -1, Len;
        public static readonly string Self = System.Reflection.Assembly.GetExecutingAssembly().Location;

        static Payload()
        {
            try
            {
                using (var fs = new FileStream(Self, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (fs.Length < 32) return;
                    fs.Seek(-16, SeekOrigin.End);
                    var b = new byte[16]; fs.Read(b, 0, 16);
                    if (Encoding.ASCII.GetString(b, 8, 8) != Magic) return;
                    Len = BitConverter.ToInt64(b, 0);
                    Off = fs.Length - 16 - Len;
                    if (Off <= 0) Off = -1;
                }
            }
            catch { Off = -1; }
        }

        public static bool Has => Off > 0;

        /// <summary>이 파일이 설치 파일(끝에 zip 이 붙은 exe)인가</summary>
        public static bool IsSetup(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (fs.Length < 32) return false;
                    fs.Seek(-8, SeekOrigin.End);
                    var b = new byte[8]; fs.Read(b, 0, 8);
                    return Encoding.ASCII.GetString(b) == Magic;
                }
            }
            catch { return false; }
        }

        public static ZipArchive Open() => new ZipArchive(new SubStream(new FileStream(Self, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Off, Len), ZipArchiveMode.Read);

        public static Ini ReadIni()
        {
            using (var z = Open())
            {
                var e = z.GetEntry("setup.ini") ?? throw new InvalidDataException("setup.ini");
                using (var r = new StreamReader(e.Open(), Encoding.UTF8)) return Ini.Parse(r.ReadToEnd());
            }
        }

        /// <summary>zip 을 뺀 껍데기 부분만 복사 → 제거 프로그램</summary>
        public static void WriteStub(string to)
        {
            using (var src = new FileStream(Self, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var dst = new FileStream(to, FileMode.Create, FileAccess.Write))
            {
                long n = Has ? Off : src.Length;
                var buf = new byte[81920];
                while (n > 0) { int r = src.Read(buf, 0, (int)Math.Min(buf.Length, n)); if (r <= 0) break; dst.Write(buf, 0, r); n -= r; }
            }
        }
    }

    /// <summary>파일의 일부분만 읽는 스트림 (ZipArchive 용)</summary>
    sealed class SubStream : Stream
    {
        readonly Stream _s; readonly long _off, _len; long _pos;
        public SubStream(Stream s, long off, long len) { _s = s; _off = off; _len = len; }
        public override bool CanRead => true; public override bool CanSeek => true; public override bool CanWrite => false;
        public override long Length => _len;
        public override long Position { get => _pos; set => _pos = Math.Max(0, Math.Min(_len, value)); }
        public override int Read(byte[] buffer, int offset, int count)
        {
            long left = _len - _pos; if (left <= 0) return 0;
            _s.Position = _off + _pos;
            int n = _s.Read(buffer, offset, (int)Math.Min(count, left));
            _pos += n; return n;
        }
        public override long Seek(long o, SeekOrigin origin)
        {
            Position = origin == SeekOrigin.Begin ? o : origin == SeekOrigin.Current ? _pos + o : _len + o;
            return _pos;
        }
        public override void Flush() { }
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
        protected override void Dispose(bool d) { if (d) _s.Dispose(); base.Dispose(d); }
    }

    /// <summary>이미 설치된 앱 (프로그램 추가/제거 목록 · 예전 방식 폴더)</summary>
    sealed class Installed
    {
        public string Name, Dir, Version, OldExe; public bool AllUsers, Registered;
    }

    static class Sys
    {
        public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\";
        /// <summary>시험용 가짜 폴더 (시험 프로그램만 넣음, 명령줄 · 환경 변수로는 못 바꿈). null = 진짜 Windows 폴더</summary>
        internal static string Root;
        public static string Folder(Environment.SpecialFolder f) => Root == null ? Environment.GetFolderPath(f) : Path.Combine(Root, f.ToString());
        public static bool IsAdmin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

        public static string DefaultDir(string name, bool all) => all
            ? Path.Combine(Folder(Environment.SpecialFolder.ProgramFiles), name)
            : Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), "Programs", name);

        public static RegistryKey Hive(bool all) => all ? RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64) : RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default);

        /// <summary>프로그램 추가/제거에 등록된 설치 (나만 → 모든 사용자 순). 없으면 예전 방식(DeckNow 가 복사한 %LOCALAPPDATA%\Programs\이름) 폴더</summary>
        /// <remarks>폴더에 설치 기록(uninstall.dat)이 없는 옛 등록은 건너뜀: 믿으면 업데이트가 지금 자리가 아닌 기본 폴더에 하나 더 깔림. allFirst = 모든 사용자 설치부터</remarks>
        public static Installed Find(string name, string tag, bool allFirst = false)
        {
            foreach (bool all in new[] { allFirst, !allFirst })
            {
                try
                {
                    using (var h = Hive(all)) using (var k = h.OpenSubKey(UninstallKey + name + tag))
                    {
                        string dir = k?.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "uninstall.dat"))) return new Installed { Name = name, Dir = dir.TrimEnd('\\'), Version = k.GetValue("DisplayVersion") as string, AllUsers = all, Registered = true };
                    }
                }
                catch { }
            }
            if (tag.Length == 0)
            {
                string old = DefaultDir(name, false);
                if (File.Exists(Path.Combine(old, name + ".exe"))) return new Installed { Name = name, Dir = old, Version = FileVersion(Path.Combine(old, name + ".exe")) };
            }
            return null;
        }

        public static string FileVersion(string f)
        {
            try { var v = FileVersionInfo.GetVersionInfo(f); return v.ProductVersion?.Split('+')[0] ?? v.FileVersion; } catch { return null; }
        }

        public static bool Under(string file, string dir)
        {
            if (string.IsNullOrEmpty(file) || string.IsNullOrEmpty(dir)) return false;
            string d = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
            return Path.GetFullPath(file).StartsWith(d, StringComparison.OrdinalIgnoreCase);
        }

        // ── 실행 중인 앱 ──
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        public static string ProcessPath(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);   // PROCESS_QUERY_LIMITED_INFORMATION (관리자 권한 프로세스도 됨)
            if (h == IntPtr.Zero) return null;
            try { var sb = new StringBuilder(1024); int n = sb.Capacity; return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null; }
            finally { CloseHandle(h); }
        }

        /// <summary>폴더 안의 exe 로 실행 중인 프로세스</summary>
        public static List<Process> RunningIn(string dir)
        {
            var list = new List<Process>();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return list;
            int me = Process.GetCurrentProcess().Id;
            foreach (var f in Directory.GetFiles(dir, "*.exe", SearchOption.AllDirectories))
                if (!string.Equals(Path.GetFileName(f), "uninstall.exe", StringComparison.OrdinalIgnoreCase))   // 기다리고 있는 제거 프로그램 자신은 빼기
                foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(f)))
                {
                    if (p.Id != me && string.Equals(ProcessPath(p.Id), f, StringComparison.OrdinalIgnoreCase)) list.Add(p); else p.Dispose();
                }
            return list;
        }

        /// <summary>끝내기. 못 끝낸 이름 목록 (관리자 권한으로 실행 중인데 우리가 일반 권한이면 실패)</summary>
        public static List<string> Kill(List<Process> ps)
        {
            var fail = new List<string>();
            foreach (var p in ps)
            {
                try { p.Kill(); p.WaitForExit(8000); }
                catch { fail.Add(p.ProcessName); }
                finally { p.Dispose(); }
            }
            return fail.Distinct().ToList();
        }

        public static int Run(string file, string args, bool elevate = false, int timeoutMs = 60000)
        {
            try
            {
                var psi = new ProcessStartInfo(file, args) { UseShellExecute = elevate, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
                if (elevate) psi.Verb = "runas";
                using (var p = Process.Start(psi)) { if (!p.WaitForExit(timeoutMs)) return -1; return p.ExitCode; }
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { return 1223; }
            catch { return -2; }
        }

        // ── 바로 가기 ──
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder f, int cch, IntPtr fd, int flags);
            void GetIDList(out IntPtr pidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetHotkey(out short h);
            void SetHotkey(short h);
            void GetShowCmd(out int c);
            void SetShowCmd(int c);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int cch, out int i);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string s, int i);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string s, int r);
            void Resolve(IntPtr hwnd, int flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string s);
        }

        public static void Shortcut(string lnk, string target, string desc)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(lnk));
            var l = (IShellLinkW)new ShellLink();
            try
            {
                l.SetPath(target); l.SetWorkingDirectory(Path.GetDirectoryName(target));
                l.SetDescription(desc ?? ""); l.SetIconLocation(target, 0);
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)l).Save(lnk, true);
            }
            finally { Marshal.ReleaseComObject(l); }
        }

        /// <summary>바로 가기가 가리키는 파일 (못 읽으면 null)</summary>
        public static string ShortcutTarget(string lnk)
        {
            try
            {
                var l = (IShellLinkW)new ShellLink();
                try
                {
                    ((System.Runtime.InteropServices.ComTypes.IPersistFile)l).Load(lnk, 0);
                    var sb = new StringBuilder(1024); l.GetPath(sb, sb.Capacity, IntPtr.Zero, 0x4 /*SLGP_RAWPATH*/);
                    return Environment.ExpandEnvironmentVariables(sb.ToString());
                }
                finally { Marshal.ReleaseComObject(l); }
            }
            catch { return null; }
        }

        /// <summary>남이 만든 바로 가기(작업 표시줄 고정 등)의 대상만 바꿈. 인자 · 단축키 · 파일 이름은 그대로</summary>
        public static void Retarget(string lnk, Func<string, string> map)
        {
            var l = (IShellLinkW)new ShellLink();
            try
            {
                var f = (System.Runtime.InteropServices.ComTypes.IPersistFile)l; f.Load(lnk, 2);
                var sb = new StringBuilder(1024);
                l.GetPath(sb, sb.Capacity, IntPtr.Zero, 4); string path = sb.ToString(), to = map(path);
                sb.Clear(); l.GetIconLocation(sb, sb.Capacity, out int icon); string ico = sb.ToString();
                sb.Clear(); l.GetWorkingDirectory(sb, sb.Capacity); string wd = sb.ToString();
                l.SetPath(to);
                if (ico.Length > 0) l.SetIconLocation(map(ico), icon);
                if (wd.Length > 0) l.SetWorkingDirectory(map(wd.TrimEnd('\\') + "\\").TrimEnd('\\'));
                f.Save(lnk, true);
            }
            finally { Marshal.ReleaseComObject(l); }
        }

        public static string StartMenu(bool all) => Folder(all ? Environment.SpecialFolder.CommonPrograms : Environment.SpecialFolder.Programs);
        public static string Desktop(bool all) => Folder(all ? Environment.SpecialFolder.CommonDesktopDirectory : Environment.SpecialFolder.DesktopDirectory);

        [DllImport("shell32.dll")] static extern void SHChangeNotify(int e, int f, IntPtr a, IntPtr b);
        public static void RefreshShell() { try { SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); } catch { } }

        public static long FreeBytes(string dir)
        {
            try { string root = Path.GetPathRoot(Path.GetFullPath(dir)); return new DriveInfo(root).AvailableFreeSpace; } catch { return -1; }
        }

        public static string Size(long b) => b < 0 ? "?" : b >= 1L << 30 ? (b / (double)(1L << 30)).ToString("0.#") + " GB" : Math.Max(1, (long)Math.Round(b / (double)(1L << 20))) + " MB";

        public static bool FirewallRuleExists(string name) => Run("netsh.exe", "advfirewall firewall show rule name=\"" + name + "\"", false, 15000) == 0;
    }
}
