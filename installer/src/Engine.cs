using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace NowSetup
{
    /// <summary>무엇을 어디에 설치할지</summary>
    sealed class Plan
    {
        public Product Main, Extra;
        public bool AllUsers, StartMenu = true, Desktop, AutoRun, WithExtra, WithApk;
        public string Dir, ExtraDir, Tag = "";
        public Installed MainOld, ExtraOld;
        /// <summary>옛 이름으로 설치된 것 모두 (setup.ini 의 replaces). Replacing = 새 이름의 설치는 아직 없고 옛 이름의 것을 이어받음</summary>
        public List<Installed> Olds = new List<Installed>();
        public bool Replacing, MustAll;

        public static Plan From(Args a, Product main, Product extra)
        {
            var p = new Plan { Main = main, Extra = extra, Tag = a.Tag ?? "" };
            p.MainOld = Sys.Find(main.Name, p.Tag, a.AllUsers);
            p.ExtraOld = extra == null ? null : Sys.Find(extra.Name, p.Tag, a.AllUsers);
            p.Olds = main.Replaces.SelectMany(n => Replace.FindAll(n, p.Tag)).ToList();
            if (p.MainOld == null && p.Olds.Count > 0)
            {
                p.Replacing = true; p.MainOld = p.Olds.FirstOrDefault(o => o.AllUsers == a.AllUsers) ?? p.Olds[0];
                p.MustAll = p.Olds.Any(o => o.AllUsers);   // 모든 사용자용이 있으면 그것을 지워야 하므로 관리자 권한으로 (두 개로 남지 않게)
                if (p.MustAll) p.MainOld = p.Olds.First(o => o.AllUsers);
            }
            p.AllUsers = a.AllUsers || p.MustAll || (!a.Me && p.MainOld?.AllUsers == true);
            p.Dir = a.Dir ?? p.DefaultDir();
            p.ExtraDir = a.ExtraDir;
            p.StartMenu = !a.NoStartMenu; p.Desktop = a.Desktop; p.AutoRun = a.AutoRun;
            // 업데이트 · 다시 설치: 지난번 고른 바로 가기 · 자동 실행을 그대로 (조용한 업데이트가 바탕 화면 바로 가기를 지우지 않게)
            var od = p.MainOld != null ? Engine.ReadDat(p.MainOld.Dir) : null;
            if (od != null)
            {
                var ol = od.All("lnk").ToList();
                if (!a.NoStartMenu) p.StartMenu = ol.Count == 0 || ol.Any(l => IsIn(l, Sys.StartMenu(true)) || IsIn(l, Sys.StartMenu(false)));
                if (!a.NoDesktop) p.Desktop |= ol.Any(l => IsIn(l, Sys.Desktop(true)) || IsIn(l, Sys.Desktop(false)));
                if (!a.NoAutoRun) p.AutoRun |= RunsAtLogon(main.Name, p.MainOld.Dir);
            }
            else if (!a.Silent && !a.NoDesktop) p.Desktop = true;   // 새로 설치하는 창: 바탕 화면 바로 가기 기본 켬
            if (a.NoDesktop) p.Desktop = false;
            // 지금 설치하는 폴더를 가리키는 자동 실행이 이미 있으면 그대로 (설치 기록이 다른 폴더를 가리켜도 — 업데이트가 자동 실행을 지우지 않게)
            if (!a.NoAutoRun) p.AutoRun |= RunsAtLogon(main.Name, p.Dir);
            if (p.Replacing && !a.NoAutoRun) p.AutoRun |= p.Olds.Any(o => RunsAtLogon(o.Name, o.Dir));
            if (a.NoAutoRun) p.AutoRun = false;
            p.WithExtra = extra != null && !a.NoExtra;
            p.WithApk = !string.IsNullOrEmpty(main.Apk) && !a.NoApk;
            return p;
        }

        static bool IsIn(string path, string dir) { try { return string.Equals(Path.GetDirectoryName(path)?.TrimEnd('\\'), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); } catch { return false; } }

        /// <summary>HKCU Run 의 이름 값이 그 폴더의 exe 를 가리키는지</summary>
        public static bool RunsAtLogon(string name, string dir)
        {
            try { using (var run = Registry.CurrentUser.OpenSubKey(Engine.RunKey)) return run?.GetValue(name) is string s && Sys.Under(Engine.ExePart(s), dir); } catch { return false; }
        }

        public string DefaultDir() => MainOld != null && MainOld.AllUsers == AllUsers ? MainOld.Dir : Sys.DefaultDir(Main.Name, AllUsers);

        /// <summary>같이 설치하는 앱 폴더: 지정한 곳 → 같은 범위로 이미 설치된 곳 → 주 앱 폴더 옆</summary>
        public string ExtraTarget()
        {
            if (Extra == null) return null;
            if (!string.IsNullOrEmpty(ExtraDir)) return ExtraDir;
            if (ExtraOld != null && ExtraOld.AllUsers == AllUsers) return ExtraOld.Dir;
            string full = Path.GetFullPath(Dir.TrimEnd('\\'));
            string parent = Path.GetDirectoryName(full);
            return string.Equals(Path.GetFileName(full), Main.Name, StringComparison.OrdinalIgnoreCase) && parent != null
                ? Path.Combine(parent, Extra.Name) : Path.Combine(full, Extra.Name);
        }

        /// <summary>UAC 로 다시 실행할 때 넘길 인자</summary>
        public string ToArgs()
        {
            var sb = new StringBuilder();
            sb.Append(AllUsers ? "/allusers " : "/me ").Append(Args.Q("D", Dir)).Append(' ');
            if (!StartMenu) sb.Append("/nostartmenu ");
            sb.Append(Desktop ? "/desktop " : "/nodesktop ");
            sb.Append(AutoRun ? "/autorun " : "/noautorun ");
            if (Extra != null && !WithExtra) sb.Append("/noextra ");
            if (WithExtra) sb.Append(Args.Q("extradir", ExtraTarget())).Append(' ');
            if (!string.IsNullOrEmpty(Main.Apk) && !WithApk) sb.Append("/noapk ");
            if (Tag.Length > 0) sb.Append("/tag=").Append(Tag).Append(' ');
            sb.Append("/lang=").Append(L.Ko ? "ko" : "en");
            return sb.ToString();
        }

        /// <summary>설치하는 폴더들 (실행 중인 앱 찾기용)</summary>
        public IEnumerable<string> Dirs() { yield return Dir; if (WithExtra) yield return ExtraTarget(); foreach (var o in Olds) if (!Replace.Same(o.Dir, Dir)) yield return o.Dir; }
    }

    static class Engine
    {
        public const string Dat = "uninstall.dat", Uninstaller = "uninstall.exe";

        static string Rel(ZipArchiveEntry e, string prefix) => e.FullName.Substring(prefix.Length + 1).Replace('/', '\\');

        static List<ZipArchiveEntry> Entries(ZipArchive z, Product pr, bool withApk)
        {
            string apk = (pr.Apk ?? "").Replace('/', '\\');
            return z.Entries.Where(e => e.FullName.StartsWith(pr.Prefix + "/", StringComparison.Ordinal) && !e.FullName.EndsWith("/") && e.Name.Length > 0)
                            .Where(e => withApk || apk.Length == 0 || !string.Equals(Rel(e, pr.Prefix), apk, StringComparison.OrdinalIgnoreCase))
                            .ToList();
        }

        /// <summary>필요한 공간 (바이트)</summary>
        public static long Need(Plan p, bool withExtra, bool withApk)
        {
            using (var z = Payload.Open())
            {
                long n = Entries(z, p.Main, withApk).Sum(e => e.Length) + (1L << 20);
                if (withExtra && p.Extra != null) n += Entries(z, p.Extra, false).Sum(e => e.Length);
                return n;
            }
        }

        public static Ini ReadDat(string dir)
        {
            try { string f = Path.Combine(dir, Dat); return File.Exists(f) ? Ini.Parse(File.ReadAllText(f, Encoding.UTF8)) : null; }
            catch { return null; }
        }

        /// <summary>설치. progress(0~1, 지금 하는 일)</summary>
        public static void Install(Plan p, Action<double, string> progress)
        {
            progress = progress ?? ((a, b) => { });
            using (var z = Payload.Open())
            {
                var main = Entries(z, p.Main, p.WithApk);
                var extra = p.WithExtra ? Entries(z, p.Extra, false) : new List<ZipArchiveEntry>();
                long total = Math.Max(1, main.Sum(e => e.Length) + extra.Sum(e => e.Length)), done = 0;
                Action<long, string> step = (n, what) => { done += n; progress(Math.Min(0.97, done / (double)total), what); };
                InstallOne(p, p.Main, p.Dir, main, step);
                Replace.Finish(p);
                if (p.WithExtra) InstallOne(p, p.Extra, p.ExtraTarget(), extra, step);
            }
            Sys.RefreshShell();
            progress(1, L.S("마쳤습니다", "Done"));
        }

        static void InstallOne(Plan p, Product pr, string dir, List<ZipArchiveEntry> entries, Action<long, string> step)
        {
            dir = Path.GetFullPath(dir.TrimEnd('\\'));
            Directory.CreateDirectory(dir);
            var old = ReadDat(dir);
            var files = new List<string>();
            var buf = new byte[1 << 16];
            foreach (var e in entries)
            {
                string rel = Rel(e, pr.Prefix), to = Path.Combine(dir, rel);
                if (!Sys.Under(to, dir)) continue;   // zip 안의 '..' 경로 막기
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                step(0, L.S("파일 복사: ", "Copying: ") + rel);
                for (int tries = 0; ; tries++)
                {
                    try
                    {
                        using (var src = e.Open())
                        using (var dst = new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            int r;
                            while ((r = src.Read(buf, 0, buf.Length)) > 0) { dst.Write(buf, 0, r); step(r, null); }
                        }
                        break;
                    }
                    catch (IOException) when (tries < 12) { Thread.Sleep(500); }   // 방금 끈 앱이 파일을 아직 잡고 있을 때
                }
                try { File.SetLastWriteTime(to, e.LastWriteTime.DateTime); } catch { }
                files.Add(rel);
            }
            // 옛 이름의 exe 를 남겨 두는 앱: 이 폴더에 아직 있으면 (앱이 스스로 지우기 전까지는 다음 업데이트에서도) 새 exe 의 사본으로 다시 둠
            var keepOld = pr == p.Main && pr.KeepOldExe
                ? p.Olds.Where(o => Replace.Same(o.Dir, dir)).Select(o => Path.GetFileName(Replace.ExeOf(o))).Concat(pr.Replaces.Select(n => n + ".exe")).Distinct(StringComparer.OrdinalIgnoreCase)
                    .Where(x => !x.Equals(Path.GetFileName(pr.Exe), StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(dir, x))).ToList() : new List<string>();
            foreach (var o in keepOld) try { File.Copy(Path.Combine(dir, pr.Exe), Path.Combine(dir, o), true); files.Add(o); } catch (Exception ex) { Log("old exe name: " + ex.Message); }
            // 예전 버전에만 있던 파일 지우기
            if (old != null)
                foreach (var f in old.All("file").Except(files, StringComparer.OrdinalIgnoreCase))
                {
                    string path = Path.Combine(dir, f);
                    // 하위 폴더에 따로 설치된 앱(자기 설치 기록이 있음: 예전에 같이 설치한 ReNow)의 파일은 건드리지 않는다
                    string sub = Path.GetDirectoryName(path);
                    if (!string.Equals(sub, dir, StringComparison.OrdinalIgnoreCase) && ReadDat(sub) != null) continue;
                    if (Sys.Under(path, dir)) try { File.Delete(path); } catch { }
                }

            Payload.WriteStub(Path.Combine(dir, Uninstaller));

            // CLI: exe 의 콘솔 버전 사본(이름.com, PE 하위 시스템만 콘솔로) + PATH 등록 → 터미널에서 '이름 명령'
            if (!string.IsNullOrEmpty(pr.Cli))
            {
                string com = pr.Cli + ".com";
                try { MakeConsoleCopy(Path.Combine(dir, pr.Exe), Path.Combine(dir, com)); files.Add(com); } catch (Exception ex) { Log("cli copy failed: " + ex.Message); }
                // 옛 이름의 exe 를 남기면 터미널이 그것(창 프로그램)을 먼저 찾으므로 옛 이름.com 도 둠 (없으면 옛 명령의 출력이 보이지 않음)
                foreach (var o in keepOld) try { string oc = Path.ChangeExtension(o, ".com"); MakeConsoleCopy(Path.Combine(dir, pr.Exe), Path.Combine(dir, oc)); files.Add(oc); } catch (Exception ex) { Log("old cli copy: " + ex.Message); }
                if (p.Tag.Length == 0) PathEdit(p.AllUsers, dir, true);
            }

            // 옛 이름에서 이어받는 것: 옛 명령 이름 · 방화벽 규칙 이름 · 시작 이름 · 설정 폴더 (제거할 때 함께 정리하려고 기록)
            var from = pr == p.Main && pr.Replaces.Length > 0 ? new Replace.Legacy(p, old) : null;
            if (from != null) files.AddRange(from.WriteAliases(dir, pr));

            // 바로 가기
            string exe = Path.Combine(dir, pr.Exe);
            string lnkName = pr.Name + (p.Tag.Length > 0 ? " (" + p.Tag + ")" : "") + ".lnk";
            var lnks = new List<string>();
            if (p.StartMenu) { string l = Path.Combine(Sys.StartMenu(p.AllUsers), lnkName); Sys.Shortcut(l, exe, pr.Desc); lnks.Add(l); }
            if (p.Desktop) { string l = Path.Combine(Sys.Desktop(p.AllUsers), lnkName); Sys.Shortcut(l, exe, pr.Desc); lnks.Add(l); }
            // 로그온할 때 자동 실행 (HKCU Run, 이 앱 이름). 끄면 이 폴더를 가리키는 값만 지움
            try
            {
                if (from != null) Replace.MoveRun(p, exe);
                using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    // 이미 이 exe 를 가리키면 그대로 둔다 (--tray 같은 실행 옵션을 지우지 않게)
                    if (p.AutoRun && pr == p.Main) { if (!(run.GetValue(pr.Name) is string cur && string.Equals(Path.GetFullPath(ExePart(cur)), Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase))) run.SetValue(pr.Name, "\"" + exe + "\""); }
                    else if (pr == p.Main && run.GetValue(pr.Name) is string rs && Sys.Under(ExePart(rs), dir)) run.DeleteValue(pr.Name, false);
                }
            }
            catch (Exception ex) { Log("autorun failed: " + ex.Message); }
            if (old != null)
                foreach (var l in old.All("lnk").Except(lnks, StringComparer.OrdinalIgnoreCase))
                    if (File.Exists(l) && Sys.Under(Sys.ShortcutTarget(l) ?? exe, dir)) try { File.Delete(l); } catch { }

            long size = files.Sum(f => { try { return new FileInfo(Path.Combine(dir, f)).Length; } catch { return 0L; } });
            string key = pr.Name + p.Tag;

            var dat = new Ini();
            dat.Add("name", pr.Name); dat.Add("key", key); dat.Add("version", pr.Version); dat.Add("exe", pr.Exe);
            dat.Add("publisher", pr.Publisher); dat.Add("scope", p.AllUsers ? "all" : "user"); dat.Add("tag", p.Tag);
            dat.Add("desc.ko", pr.DescKo); dat.Add("desc.en", pr.DescEn); dat.Add("keep.ko", pr.KeepKo); dat.Add("keep.en", pr.KeepEn);
            dat.Add("firewall", Product.Join(from == null ? pr.Firewall : from.Union(pr.Firewall, "firewall"))); dat.Add("sendto", Product.Join(pr.SendTo));
            var startup = pr.Startup.Contains(pr.Name) ? pr.Startup : pr.Startup.Concat(new[] { pr.Name }).ToArray();
            dat.Add("startup", Product.Join(from == null ? startup : from.Union(startup, "startup"))); dat.Add("data", Product.Join(from == null ? pr.Data : from.Union(pr.Data, "data")));
            if (from != null) { dat.Add("replaces", Product.Join(pr.Replaces)); dat.Add("cli.alias", Product.Join(from.Aliases)); }
            dat.Add("purge.exec", pr.PurgeExec); dat.Add("purge.if", pr.PurgeIf); dat.Add("purge.what.ko", pr.PurgeWhatKo); dat.Add("purge.what.en", pr.PurgeWhatEn);
            dat.Add("source", Payload.Self);   // 다시 설치할 때 쓸 설치 파일
            dat.Add("apk", pr.Apk);
            dat.Add("cli", pr.Cli ?? ""); dat.Add("cleanup.exec", pr.Cleanup ?? "");
            if (pr == p.Main && p.Extra != null) dat.Add("companion", p.Extra.Name);
            foreach (var l in lnks) dat.Add("lnk", l);
            foreach (var f in files) dat.Add("file", f);
            File.WriteAllText(Path.Combine(dir, Dat), dat.ToString(), new UTF8Encoding(false));

            using (var h = Sys.Hive(p.AllUsers))
            using (var k = h.CreateSubKey(Sys.UninstallKey + key))
            {
                k.SetValue("DisplayName", pr.Name + (p.Tag.Length > 0 ? " (" + p.Tag + ")" : ""));
                k.SetValue("DisplayVersion", pr.Version);
                k.SetValue("Publisher", pr.Publisher);
                k.SetValue("DisplayIcon", exe + ",0");
                k.SetValue("InstallLocation", dir);
                k.SetValue("UninstallString", "\"" + Path.Combine(dir, Uninstaller) + "\" /uninstall");
                k.SetValue("QuietUninstallString", "\"" + Path.Combine(dir, Uninstaller) + "\" /uninstall /S");
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                k.SetValue("EstimatedSize", (int)Math.Min(int.MaxValue, size / 1024), RegistryValueKind.DWord);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                if (!string.IsNullOrEmpty(pr.Desc)) k.SetValue("Comments", pr.Desc);
            }
        }

        /// <summary>exe 를 복사하고 PE 하위 시스템을 콘솔(3)로 바꾼다</summary>
        static void MakeConsoleCopy(string exe, string to)
        {
            var b = File.ReadAllBytes(exe);
            int pe = BitConverter.ToInt32(b, 0x3C);
            if (pe <= 0 || pe + 0x5E >= b.Length || b[pe] != 'P' || b[pe + 1] != 'E') throw new InvalidDataException("not a PE file");
            b[pe + 24 + 68] = 3; b[pe + 24 + 69] = 0;   // OptionalHeader.Subsystem
            File.WriteAllBytes(to, b);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, string l, int flags, int timeout, out IntPtr result);
        /// <summary>PATH 에 폴더 넣기 / 빼기 (모든 사용자 = 시스템 PATH)</summary>
        internal static void PathEdit(bool all, string dir, bool add)
        {
            try
            {
                using (var k = all ? Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment", true) : Registry.CurrentUser.CreateSubKey("Environment"))
                {
                    if (k == null) return;
                    string cur = (k.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string) ?? "";
                    var parts = cur.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Where(x => !string.Equals(x.TrimEnd('\\'), dir.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)).ToList();
                    if (add) parts.Add(dir);
                    string nv = string.Join(";", parts);
                    if (nv == cur) return;
                    var kind = RegistryValueKind.ExpandString;
                    try { kind = k.GetValueKind("Path"); } catch { }
                    k.SetValue("Path", nv, kind == RegistryValueKind.String ? RegistryValueKind.String : RegistryValueKind.ExpandString);
                }
                SendMessageTimeout((IntPtr)0xFFFF, 0x001A, IntPtr.Zero, "Environment", 2, 3000, out _);
            }
            catch (Exception ex) { Log("PATH edit failed: " + ex.Message); }
        }

        /// <summary>제거. 지우지 못한 것 목록을 돌려준다</summary>
        public static List<string> Uninstall(string dir, bool purge, Action<double, string> progress)
        {
            progress = progress ?? ((a, b) => { });
            var left = new List<string>();
            dir = Path.GetFullPath(dir.TrimEnd('\\'));
            var dat = ReadDat(dir) ?? throw new InvalidOperationException(L.S("설치 정보(uninstall.dat)를 찾지 못했습니다: ", "Install info (uninstall.dat) not found: ") + dir);
            bool all = dat["scope"] == "all";
            string tag = dat.Get("tag", ""), name = dat["name"], exe = Path.Combine(dir, dat.Get("exe", name + ".exe"));
            bool global = tag.Length == 0;   // 개발 테스트(tag) 설치는 방화벽 · 시작 프로그램 · 설정을 건드리지 않는다
            LogKey = dat.Get("key", name + tag);
            Log("uninstall " + dir + " purge=" + purge + " global=" + global + " admin=" + Sys.IsAdmin + " user=" + Environment.UserName + " udata=" + (UserData ?? "-"));

            // 관리자 권한이 필요한 정리 (방화벽 규칙 · 관리자 권한 시작 작업 · 드라이버) — 관리자가 아니면 모아서 UAC 한 번으로
            var elevated = new List<string>();
            var check = new List<Func<string>>();   // UAC 뒤 남은 것 확인 (남았으면 설명)

            progress(0.05, L.S("Windows 시작 시 실행 끄는 중", "Removing start with Windows"));
            if (global)
                foreach (var s in dat.Get("startup", "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)) RemoveStartup(s, dir, elevated, check);

            if (global)
            {
                string sendTo = Sys.Folder(Environment.SpecialFolder.SendTo);
                foreach (var s in dat.Get("sendto", "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string l = Path.Combine(sendTo, s);
                    if (File.Exists(l) && Sys.Under(Sys.ShortcutTarget(l) ?? exe, dir)) try { File.Delete(l); } catch { }
                }
            }

            if (global)
            {
                progress(0.15, L.S("방화벽 규칙 지우는 중", "Removing firewall rules"));
                var rules = dat.Get("firewall", "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Where(Sys.FirewallRuleExists).ToList();
                foreach (var r in rules)
                {
                    if (Sys.IsAdmin) Sys.Run("netsh.exe", "advfirewall firewall delete rule name=\"" + r + "\"");
                    else elevated.Add("netsh advfirewall firewall delete rule name=\"" + r + "\" >nul");
                    check.Add(() => Sys.FirewallRuleExists(r) ? L.S("방화벽 규칙: ", "Firewall rule: ") + r : null);
                }
            }

            // 전부 삭제: 앱이 정한 정리 명령 (DeckNow: 가상 모니터 드라이버 · ProgramData\PCLink). 앱 파일을 지우기 전에, 관리자 권한으로
            string pexec = dat.Get("purge.exec", ""), pif = Environment.ExpandEnvironmentVariables(dat.Get("purge.if", ""));
            if (global && purge && pexec.Length > 0 && File.Exists(exe) && (pif.Length == 0 || Directory.Exists(pif) || File.Exists(pif)))
            {
                progress(0.2, L.S("드라이버 지우는 중", "Removing driver"));
                if (Sys.IsAdmin) Sys.Run(exe, pexec, false, 180000);
                else elevated.Add("start \"\" /wait \"" + exe + "\" " + pexec);
                if (pif.Length > 0) check.Add(() => Directory.Exists(pif) || File.Exists(pif) ? dat.Get(L.Ko ? "purge.what.ko" : "purge.what.en", pexec) + " (" + pif + ")" : null);
            }

            if (elevated.Count > 0)
            {
                progress(0.25, L.S("관리자 권한 확인 중", "Waiting for admin approval"));
                Sys.Run("cmd.exe", "/s /c \"" + string.Join(" & ", elevated) + "\"", true, 240000);
            }
            foreach (var c in check) { string m = c(); if (m != null) left.Add(m); }

            // 앱이 만든 시스템 연동(탐색기 메뉴 · 예약 작업 등) 정리
            string cln = dat.Get("cleanup.exec", "");
            if (global && cln.Length > 0 && File.Exists(exe)) { progress(0.27, L.S("연동 정리 중", "Cleaning up integration")); Sys.Run(exe, cln, false, 60000); }
            if (dat.Get("cli", "").Length > 0 && global) PathEdit(all, dir, false);
            Replace.Sweep(dat, dir, all, tag);

            progress(0.3, L.S("바로 가기 지우는 중", "Removing shortcuts"));
            foreach (var l in dat.All("lnk")) if (File.Exists(l)) try { File.Delete(l); } catch { left.Add(l); }

            var files = dat.All("file").ToList();
            int i = 0;
            foreach (var f in files)
            {
                string path = Path.Combine(dir, f);
                progress(0.3 + 0.6 * (++i) / Math.Max(1, files.Count), L.S("파일 지우는 중: ", "Deleting: ") + f);
                if (!Sys.Under(path, dir) || !File.Exists(path)) continue;
                if (!TryDelete(path)) left.Add(path);
            }
            { string path = Path.Combine(dir, Dat); if (File.Exists(path) && !TryDelete(path)) left.Add(path); }
            {
                // 설치 폴더의 uninstall.exe 는 (조용히 제거할 때) 기다리는 바깥 프로세스가 잡고 있을 수 있음 → 끝난 뒤 지우기
                string path = Path.Combine(dir, Uninstaller);
                if (File.Exists(path) && !TryDelete(path, 2)) { Pending.Add(path); PendingDir = dir; }
            }
            // 전부 삭제: 설치 폴더에 앱이 만든 파일(포터블 설정 등)도 지움 — 폴더 이름이 앱 이름일 때만
            if (purge && Replace.Names(dat).Concat(new[] { name }).Contains(Path.GetFileName(dir), StringComparer.OrdinalIgnoreCase) && Directory.Exists(dir))
                try { Directory.Delete(dir, true); } catch { }
            RemoveEmptyDirs(dir);
            if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any(e => !Pending.Contains(e, StringComparer.OrdinalIgnoreCase))) left.Add(dir);

            try { using (var h = Sys.Hive(all)) h.DeleteSubKeyTree(Sys.UninstallKey + dat.Get("key", name + tag), false); }
            catch { left.Add(L.S("프로그램 목록 항목", "Programs list entry")); }

            if (global && purge)
            {
                progress(0.95, L.S("설정 지우는 중", "Deleting settings"));
                foreach (var path in DataDirs(dat))
                {
                    bool ex = Directory.Exists(path);
                    Log("data " + path + " exists=" + ex);
                    if (ex && !DeleteTree(path)) left.Add(path);
                }
            }
            Log("done, left=" + left.Count + (left.Count > 0 ? " (" + string.Join("; ", left) + ")" : ""));
            Sys.RefreshShell();
            progress(1, L.S("마쳤습니다", "Done"));
            return left;
        }

        /// <summary>제거를 시작한 사용자 기준으로 풀어 둔 데이터 폴더 · 사용자 폴더 (Program 이 /udata · /uhome 로 받음)</summary>
        public static string UserData, UserHome;

        /// <summary>설치 정보의 data 항목을 지금 사용자 기준으로 푼 경로</summary>
        public static List<string> ExpandData(Ini dat) =>
            dat.Get("data", "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Select(Environment.ExpandEnvironmentVariables).ToList();

        /// <summary>지울 데이터 폴더: 처음 사용자 것(넘겨받았으면) · 사용자 폴더 안의 앱 폴더만 (빈 값 · 드라이브 루트 · 사용자 폴더 자체는 절대 안 지움).
        /// 넘겨받은 목록은 설치 정보의 항목과 마지막 폴더 이름이 같은 것만 받는다</summary>
        public static List<string> DataDirs(Ini dat)
        {
            var mine = ExpandData(dat);
            var names = new HashSet<string>(mine.Select(p => Path.GetFileName(p.TrimEnd('\\'))), StringComparer.OrdinalIgnoreCase);
            var given = string.IsNullOrEmpty(UserData) ? null
                : UserData.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Where(p => names.Contains(Path.GetFileName(p.TrimEnd('\\')))).ToList();
            string home = !string.IsNullOrEmpty(UserHome) && Directory.Exists(UserHome) ? UserHome : Sys.Folder(Environment.SpecialFolder.UserProfile);
            var list = new List<string>();
            foreach (var p in (given != null && given.Count > 0 ? given : mine))
            {
                string path;
                try { path = Path.GetFullPath(p.TrimEnd('\\')); } catch { continue; }
                if (path.Contains("%") || !Sys.Under(path, home) || Path.GetFileName(path).Length < 3) continue;
                if (!list.Contains(path, StringComparer.OrdinalIgnoreCase)) list.Add(path);
            }
            return list;
        }

        /// <summary>폴더 통째로 지우기: 읽기 전용 풀기 · 잠깐 잡혀 있으면 다시 · 지운 뒤 잠시 뒤 다시 확인 (곧바로 다시 생기는 경우)</summary>
        static bool DeleteTree(string path)
        {
            for (int t = 0; t < 6; t++)
            {
                try
                {
                    if (Directory.Exists(path))
                    {
                        foreach (var f in Directory.EnumerateFileSystemEntries(path, "*", SearchOption.AllDirectories))
                            try { File.SetAttributes(f, FileAttributes.Normal); } catch { }
                        Directory.Delete(path, true);
                    }
                }
                catch (Exception ex) { Log("  delete try " + t + ": " + ex.GetType().Name + " " + ex.Message); }
                Thread.Sleep(t == 0 ? 300 : 700);
                if (!Directory.Exists(path)) { Thread.Sleep(1200); if (!Directory.Exists(path)) { Log("  deleted"); return true; } Log("  reappeared after delete"); }
            }
            return !Directory.Exists(path);
        }

        /// <summary>제거 기록 (%TEMP%\설치이름-uninstall.log) — 조용히 제거할 때 무엇이 남았는지 알 수 있게</summary>
        public static string LogKey = "app";
        internal static void Log(string s)
        {
            try { File.AppendAllText(Path.Combine(Path.GetTempPath(), LogKey + "-uninstall.log"), DateTime.Now.ToString("s") + " " + s + Environment.NewLine, Encoding.UTF8); } catch { }
        }

        /// <summary>제거 프로그램이 끝난 뒤 지울 파일 · 폴더 (Program.DeleteSelfLater)</summary>
        public static readonly List<string> Pending = new List<string>();
        public static string PendingDir;

        internal static bool TryDelete(string f, int tries = 8)
        {
            for (int t = 0; t < tries; t++)
            {
                try { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); return true; }
                catch (IOException) { Thread.Sleep(400); }
                catch (UnauthorizedAccessException) { Thread.Sleep(400); }
            }
            return !File.Exists(f);
        }

        internal static void RemoveEmptyDirs(string dir)
        {
            if (!Directory.Exists(dir)) return;
            foreach (var d in Directory.GetDirectories(dir)) RemoveEmptyDirs(d);
            try { if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); } catch { }
        }

        /// <summary>시작 프로그램 등록(HKCU Run 값 · 같은 이름 작업 스케줄러 작업) 중 이 폴더의 exe 를 가리키는 것만 지운다</summary>
        static void RemoveStartup(string name, string dir, List<string> elevated, List<Func<string>> check)
        {
            try
            {
                using (var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (run?.GetValue(name) is string s && Sys.Under(ExePart(s), dir)) run.DeleteValue(name, false);
                }
            }
            catch { }
            // 작업 스케줄러 ('관리자 권한 · 서비스처럼' 시작). 읽기는 일반 권한으로 되지만, 가장 높은 권한 작업은 지울 때 관리자 권한이 필요
            string cmd = TaskCommand(name);
            if (cmd == null || !Sys.Under(cmd, dir)) return;
            if (DeleteTask(name)) return;
            elevated.Add("schtasks /Delete /F /TN \"" + name + "\" >nul");
            check.Add(() => TaskCommand(name) != null ? L.S("작업 스케줄러 작업: ", "Scheduled task: ") + name : null);
        }

        /// <summary>작업 스케줄러 작업이 실행하는 exe (없으면 null). Task Scheduler COM — schtasks /XML 출력은 인코딩이 콘솔마다 달라 쓰지 않음</summary>
        internal static string TaskCommand(string name)
        {
            try
            {
                dynamic svc = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
                svc.Connect();
                dynamic task = svc.GetFolder("\\").GetTask(name);
                foreach (dynamic a in task.Definition.Actions)
                    if ((int)a.Type == 0) return Environment.ExpandEnvironmentVariables((string)a.Path).Trim().Trim('"');
                return "";
            }
            catch { return null; }   // 없음
        }

        static bool DeleteTask(string name)
        {
            try
            {
                dynamic svc = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
                svc.Connect();
                svc.GetFolder("\\").DeleteTask(name, 0);
                return true;
            }
            catch { return TaskCommand(name) == null; }
        }

        public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        internal static string ExePart(string cmd) => cmd.StartsWith("\"") ? cmd.Substring(1, Math.Max(0, cmd.IndexOf('"', 1) - 1)) : cmd.Split(' ')[0];
    }
}
