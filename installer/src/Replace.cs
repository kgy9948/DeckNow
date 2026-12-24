// 앱 이름이 바뀐 업데이트: setup.ini 의 replaces=옛이름[,옛이름…] 이 있으면 옛 이름으로 설치된 것을 이어받는다.
//   폴더 · 범위(나만/모두) · 바로 가기 · 자동 실행 · 파일 연결 · PATH · 옛 명령 이름을 넘겨받고, 옛 등록을 지워 두 개로 남지 않게 한다.
//   설정 폴더(%APPDATA%)는 건드리지 않는다: 앱이 처음 켜질 때 스스로 옮긴다 (NowKit/Kit/TakeOver.cs).
//   replaces 가 없는 앱에서는 아무것도 하지 않는다.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace NowSetup
{
    static class Replace
    {
        /// <summary>이름은 레지스트리 키 · 폴더 이름으로 쓰이므로 글자 · 숫자 · 가운데 빈칸 · 점 · - 만</summary>
        public static bool GoodName(string s) => s.Length >= 3 && s.Length <= 40 && char.IsLetterOrDigit(s[0]) && char.IsLetterOrDigit(s[s.Length - 1]) && s.IndexOf("..", StringComparison.Ordinal) < 0 && s.All(c => char.IsLetterOrDigit(c) || c == ' ' || c == '.' || c == '-');
        public static bool Same(string a, string b) { try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); } catch { return false; } }
        public static string[] Names(Ini dat) => dat.Get("replaces", "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Where(GoodName).ToArray();
        public static string ExeOf(Installed o) => Path.Combine(o.Dir, o.OldExe ?? o.Name + ".exe");

        /// <summary>그 이름으로 등록된 설치 (나만 · 모든 사용자 둘 다). 폴더의 설치 기록이 정말 그 앱의 것일 때만</summary>
        public static List<Installed> FindAll(string name, string tag)
        {
            var list = new List<Installed>();
            foreach (bool all in new[] { false, true })
                try
                {
                    using (var h = Sys.Hive(all)) using (var k = h.OpenSubKey(Sys.UninstallKey + name + tag))
                    {
                        string dir = (k?.GetValue("InstallLocation") as string)?.TrimEnd('\\');
                        if (string.IsNullOrEmpty(dir)) continue;
                        var dat = Engine.ReadDat(dir);
                        if (dat == null || !string.Equals(dat["name"], name, StringComparison.OrdinalIgnoreCase) || dat.Get("tag", "") != tag || (dat["scope"] == "all") != all) continue;
                        list.Add(new Installed { Name = name, Dir = dir, Version = k.GetValue("DisplayVersion") as string, AllUsers = all, Registered = true, OldExe = Path.GetFileName(dat.Get("exe", name + ".exe")) });
                    }
                }
                catch { }
            // 등록이 없는 예전 방식 폴더
            var old = list.Count == 0 ? Sys.Find(name, tag) : null;
            if (old != null && !old.Registered) list.Add(old);
            return list;
        }

        /// <summary>옛 설치 기록에서 이어받을 이름들</summary>
        public sealed class Legacy
        {
            readonly List<Ini> _dats = new List<Ini>();
            public string[] Aliases = new string[0];
            public Legacy(Plan p, Ini here)
            {
                if (here != null) _dats.Add(here);
                foreach (var o in p.Olds) { var d = Engine.ReadDat(o.Dir); if (d != null && !Same(o.Dir, p.Dir)) _dats.Add(d); }
            }
            static IEnumerable<string> Cut(string s) => (s ?? "").Split('|').Select(x => x.Trim()).Where(x => x.Length > 0);
            public string[] Union(string[] now, string key) => now.Concat(_dats.SelectMany(d => Cut(d[key]))).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

            /// <summary>옛 명령 이름 → 새 명령을 부르는 작은 파일 (옛이름.cmd). 쓰던 스크립트가 멈추지 않게</summary>
            public List<string> WriteAliases(string dir, Product pr)
            {
                var made = new List<string>();
                if (string.IsNullOrEmpty(pr.Cli)) return made;
                Aliases = _dats.SelectMany(d => Cut(d["cli"]).Concat(Cut(d["cli.alias"]))).Where(GoodName).Where(x => !x.Equals(pr.Cli, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                foreach (var a in Aliases)
                    try { File.WriteAllText(Path.Combine(dir, a + ".cmd"), "@\"%~dp0" + pr.Cli + ".com\" %*\r\n", new ASCIIEncoding()); made.Add(a + ".cmd"); }
                    catch (Exception ex) { Engine.Log("alias failed: " + ex.Message); }
                return made;
            }
        }

        // ── 경로 바꾸기 ──
        /// <summary>글자 안의 옛 exe 경로 → 새 exe, 옛 폴더 → 새 폴더. 바뀔 것이 없으면 그대로</summary>
        static string Map(string s, string oldDir, string oldExe, string newDir, string newExe)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf(oldDir, StringComparison.OrdinalIgnoreCase) < 0) return s;
            s = Swap(s, Path.Combine(oldDir, oldExe), Path.Combine(newDir, newExe));
            return Same(oldDir, newDir) ? s : Swap(s, oldDir + "\\", newDir + "\\");
        }
        static string Swap(string s, string a, string b)
        {
            for (int i = 0; (i = s.IndexOf(a, i, StringComparison.OrdinalIgnoreCase)) >= 0; i += b.Length) s = s.Substring(0, i) + b + s.Substring(i + a.Length);
            return s;
        }

        const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        /// <summary>로그인 자동 실행: 옛 exe 를 가리키는 값을 새 exe 로 (실행 옵션 · '작업 관리자에서 꺼 둠' 상태 그대로), 이름도 새 이름으로</summary>
        public static void MoveRun(Plan p, string exe)
        {
            foreach (var o in p.Olds)
                try
                {
                    string oldExe = Path.GetFileName(ExeOf(o)), dir = Path.GetDirectoryName(exe);
                    using (var run = Registry.CurrentUser.CreateSubKey(Engine.RunKey))
                    using (var ok = Registry.CurrentUser.OpenSubKey(Approved, true))
                        foreach (var n in run.GetValueNames())
                        {
                            if (!(run.GetValue(n) is string cmd) || !Same(Engine.ExePart(cmd), Path.Combine(o.Dir, oldExe))) continue;
                            bool mine = n.Equals(o.Name, StringComparison.OrdinalIgnoreCase);
                            string to = Map(cmd, o.Dir, oldExe, dir, Path.GetFileName(exe)), name = mine ? p.Main.Name : n;
                            if (!mine || run.GetValue(name) == null)
                            {
                                run.SetValue(name, to);
                                if (mine && ok?.GetValue(n) is byte[] b) ok.SetValue(name, b, RegistryValueKind.Binary);
                            }
                            if (mine) { run.DeleteValue(n, false); ok?.DeleteValue(n, false); }
                        }
                }
                catch (Exception ex) { Engine.Log("run value: " + ex.Message); }
        }

        /// <summary>새 파일을 다 놓은 뒤: 파일 연결 · 바로 가기를 새 exe 로 돌리고 옛 설치를 치움</summary>
        public static void Finish(Plan p)
        {
            string dir = Path.GetFullPath(p.Dir.TrimEnd('\\')), exe = Path.GetFileName(p.Main.Exe);
            foreach (var o in p.Olds)
            {
                string oldExe = o.OldExe ?? o.Name + ".exe"; bool same = Same(o.Dir, dir);
                Func<string, string> map = s => Map(s, o.Dir, oldExe, dir, exe);
                bool can = !o.AllUsers || Sys.IsAdmin;
                if (p.Tag.Length == 0) Repoint(o.Name, oldExe, map);
                if (!same && can) Retire(o);
                if (p.Tag.Length == 0) Links(o, dir, map);
                if (!can) { Engine.Log("left (needs admin): " + o.Dir); continue; }
                if (same && !p.Main.KeepOldExe)
                {
                    string f = Path.Combine(dir, oldExe);
                    if (!oldExe.Equals(exe, StringComparison.OrdinalIgnoreCase) && File.Exists(f)) Engine.TryDelete(f);
                }
                try { using (var h = Sys.Hive(o.AllUsers)) h.DeleteSubKeyTree(Sys.UninstallKey + o.Name + p.Tag, false); } catch (Exception ex) { Engine.Log("old entry: " + ex.Message); }
            }
            if (p.Tag.Length > 0 || !Sys.IsAdmin || p.Olds.Count == 0) return;
            Firewall(p, dir, exe);
            if (p.Main.TakeOver.Length > 0) { int rc = Sys.Run(Path.Combine(dir, exe), p.Main.TakeOver, false, 60000); if (rc != 0) Engine.Log("take-over command: " + rc); }
        }

        /// <summary>다른 폴더에 있던 옛 설치의 파일 · 바로 가기만 지움 (설정은 그대로, 앱의 정리 명령도 부르지 않음: 사용자가 켜 둔 것을 되돌리면 안 되므로)</summary>
        static void Retire(Installed o)
        {
            var dat = Engine.ReadDat(o.Dir);
            if (dat != null)
            {
                foreach (var l in dat.All("lnk")) if (File.Exists(l) && Sys.Under(Sys.ShortcutTarget(l) ?? "", o.Dir)) try { File.Delete(l); } catch { }
                foreach (var f in dat.All("file").Concat(new[] { Engine.Dat, Engine.Uninstaller }))
                {
                    string path = Path.Combine(o.Dir, f), sub = Path.GetDirectoryName(path);
                    if (Sys.IsAdmin && !o.AllUsers && Linked(sub, o.Dir)) continue;   // 사용자가 바꿀 수 있는 폴더: 다른 곳으로 이어진 폴더를 따라가 관리자 권한으로 지우지 않게
                    if (!Sys.Under(path, o.Dir) || !File.Exists(path) || !Same(sub, o.Dir) && Engine.ReadDat(sub) != null) continue;
                    if (!Engine.TryDelete(path)) Engine.Log("left " + path);
                }
                if (dat.Get("cli", "").Length > 0 && dat.Get("tag", "").Length == 0) Engine.PathEdit(o.AllUsers, o.Dir, false);
            }
            else Engine.TryDelete(Path.Combine(o.Dir, o.OldExe ?? o.Name + ".exe"));
            Engine.RemoveEmptyDirs(o.Dir);
        }

        static bool Linked(string dir, string top)
        {
            for (string d = dir; !string.IsNullOrEmpty(d) && d.Length >= top.TrimEnd('\\').Length; d = Path.GetDirectoryName(d))
                try { if (Directory.Exists(d) && (File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) return true; } catch { return true; }
            return false;
        }

        // ── 파일 연결 · 탐색기 메뉴 ──
        // ProgID 이름은 바꾸지 않는다: 사용자가 고른 기본 앱(UserChoice)이 옛 ProgID 를 가리키므로, 그 안의 경로만 새 exe 로 돌린다
        static readonly string[] Shells = { "*", "Directory", @"Directory\Background", "Drive", "Folder", "AllFilesystemObjects", "DesktopBackground" };
        static bool Mine(string key, string name) => key.Equals(name, StringComparison.OrdinalIgnoreCase) || key.StartsWith(name, StringComparison.OrdinalIgnoreCase) && key.Length > name.Length && !char.IsLetterOrDigit(key[name.Length]);

        /// <summary>Software\Classes 에서 이 이름으로 만든 키들 (ProgID · Applications\이름.exe · 메뉴)</summary>
        static IEnumerable<string> ClassKeys(RegistryKey cls, string name, string oldExe)
        {
            foreach (var k in cls.GetSubKeyNames()) if (Mine(k, name)) yield return k;
            yield return @"Applications\" + oldExe;
            var shells = Shells.ToList();
            using (var s = cls.OpenSubKey("SystemFileAssociations")) if (s != null) shells.AddRange(s.GetSubKeyNames().Select(x => @"SystemFileAssociations\" + x));
            foreach (var r in shells)
                using (var s = cls.OpenSubKey(r + @"\shell")) if (s != null) foreach (var v in s.GetSubKeyNames()) yield return r + @"\shell\" + v;
        }

        static void Repoint(string name, string oldExe, Func<string, string> map)
        {
            foreach (bool all in Sys.IsAdmin ? new[] { false, true } : new[] { false })
                try
                {
                    using (var h = Sys.Hive(all)) using (var sw = h.OpenSubKey("Software", true))
                    {
                        if (sw == null) continue;
                        using (var cls = sw.OpenSubKey("Classes", true))
                            if (cls != null)
                            {
                                foreach (var k in ClassKeys(cls, name, oldExe).ToList()) Walk(cls, k, map, 0);
                                if (!all) using (var c = cls.OpenSubKey("CLSID")) if (c != null) foreach (var id in c.GetSubKeyNames()) Walk(cls, @"CLSID\" + id, map, 0);
                            }
                        foreach (var k in new[] { name, @"NAMU.LABS\" + name, @"Microsoft\Windows\CurrentVersion\App Paths\" + oldExe }) Walk(sw, k, map, 0);
                    }
                }
                catch (Exception ex) { Engine.Log("classes: " + ex.Message); }
        }

        static void Walk(RegistryKey root, string path, Func<string, string> map, int depth)
        {
            if (depth > 8) return;
            try
            {
                using (var k = root.OpenSubKey(path, true))
                {
                    if (k == null) return;
                    foreach (var n in k.GetValueNames())
                        if (k.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string s) { string t = map(s); if (t != s) k.SetValue(n, t, k.GetValueKind(n)); }
                    foreach (var sub in k.GetSubKeyNames()) Walk(k, sub, map, depth + 1);
                }
            }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
        }

        static bool Points(RegistryKey root, string path, string dir, int depth = 0)
        {
            using (var k = root.OpenSubKey(path))
            {
                if (k == null || depth > 8) return false;
                foreach (var n in k.GetValueNames()) if (k.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string s && s.IndexOf(dir + "\\", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                return k.GetSubKeyNames().Any(x => Points(k, x, dir, depth + 1));
            }
        }

        // ── 사용자가 만든 바로 가기 · 작업 표시줄 고정 ──
        static void Links(Installed o, string dir, Func<string, string> map)
        {
            var places = new List<(string dir, bool deep)>
            {
                (Sys.Desktop(false), false), (Sys.StartMenu(false), true), (Sys.Folder(Environment.SpecialFolder.SendTo), false),
                (Path.Combine(Sys.Folder(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned"), true),
            };
            if (Sys.IsAdmin) { places.Add((Sys.Desktop(true), false)); places.Add((Sys.StartMenu(true), true)); }
            foreach (var pl in places)
            {
                if (!Directory.Exists(pl.dir)) continue;
                string[] fs; try { fs = Directory.GetFiles(pl.dir, "*.lnk", pl.deep ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly); } catch { continue; }
                foreach (var l in fs)
                    try { string t = Sys.ShortcutTarget(l); if (!string.IsNullOrEmpty(t) && map(t) != t && File.Exists(map(t))) Sys.Retarget(l, map); }
                    catch (Exception ex) { Engine.Log("shortcut " + l + ": " + ex.Message); }
            }
        }

        // ── 방화벽 (관리자 권한일 때만. 아니면 앱이 다음에 규칙을 만들 때 옛 이름의 것을 지움) ──
        internal interface IRule { string Name { get; set; } string App { get; set; } }
        sealed class ComRule : IRule
        {
            readonly dynamic _r; public ComRule(object r) { _r = r; }
            public string Name { get => (string)_r.Name ?? ""; set => _r.Name = value; }
            public string App { get => (string)_r.ApplicationName ?? ""; set => _r.ApplicationName = value; }
        }
        /// <summary>옛 이름(뒤에 말이 더 붙은 것도)이면서 옛 exe 를 가리키는 규칙만 새 이름 · 새 exe 로. 허용 범위(포트 · 네트워크)는 그대로</summary>
        internal static int RenameRules(IEnumerable<IRule> rules, string oldName, string newName, Func<string, string> map)
        {
            int n = 0;
            foreach (var r in rules)
            {
                string to = map(r.App); if (to == r.App || !Mine(r.Name, oldName)) continue;
                r.App = to; r.Name = r.Name.Length == oldName.Length ? newName : newName.Split(' ')[0] + r.Name.Substring(oldName.Length); n++;   // "DeckNow Host" → "TapDeck Host"
            }
            return n;
        }
        static void Firewall(Plan p, string dir, string exe)
        {
            if (p.Main.Firewall.Length == 0 || Sys.Root != null) return;
            try
            {
                dynamic pol = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2"));
                var rules = new List<IRule>(); foreach (var r in pol.Rules) rules.Add(new ComRule(r));
                foreach (var o in p.Olds) { string oe = o.OldExe ?? o.Name + ".exe"; RenameRules(rules, o.Name, p.Main.Firewall[0], s => Map(s, o.Dir, oe, dir, exe)); }
            }
            catch (Exception ex) { Engine.Log("firewall: " + ex.Message); }
        }

        /// <summary>제거할 때: 옛 이름으로 남아 있던 파일 연결 · 메뉴 · 등록 가운데 이 폴더를 가리키는 것</summary>
        public static void Sweep(Ini dat, string dir, bool all, string tag)
        {
            if (tag.Length > 0) return;
            foreach (var name in Names(dat))
                foreach (bool h0 in all && Sys.IsAdmin ? new[] { false, true } : new[] { false })
                    try
                    {
                        using (var h = Sys.Hive(h0))
                        {
                            using (var cls = h.OpenSubKey(@"Software\Classes", true))
                                if (cls != null)
                                    foreach (var k in ClassKeys(cls, name, name + ".exe").ToList())
                                        if ((Mine(Path.GetFileName(k), name) || k.StartsWith("Applications\\", StringComparison.OrdinalIgnoreCase)) && Points(cls, k, dir)) cls.DeleteSubKeyTree(k, false);
                            string un = Sys.UninstallKey + name; bool gone;
                            using (var k = h.OpenSubKey(un)) gone = k != null && Same(k.GetValue("InstallLocation") as string ?? "", dir);
                            if (gone) h.DeleteSubKeyTree(un, false);
                        }
                    }
                    catch (Exception ex) { Engine.Log("sweep " + name + ": " + ex.Message); }
        }
    }
}
