using System.Runtime.InteropServices;

// 설치된 프로그램 목록 (덱 '프로그램 실행' 편집의 '설치된 프로그램에서 고르기')
//  - 시작 메뉴 바로 가기(.lnk): 대상이 exe 면 exe 경로(인수를 그대로 넘길 수 있게), 아니면 바로 가기 경로
//  - 스토어(패키지) 앱: shell:AppsFolder\<AUMID>
static class InstalledApps
{
    public sealed record App(string Name, string Path, bool Store)
    {
        public override string ToString() => Store ? Name + "  (스토어 앱)" : Name;
    }

    static List<App> _cache;
    static readonly object _lock = new();

    public static Task<List<App>> LoadAsync()
    {
        lock (_lock) if (_cache != null) return Task.FromResult(_cache);
        var tcs = new TaskCompletionSource<List<App>>();
        var th = new Thread(() =>
        {
            try { var l = Load(); lock (_lock) _cache = l; tcs.SetResult(l); }
            catch (Exception ex) { tcs.SetException(ex); }
        }) { IsBackground = true };
        th.SetApartmentState(ApartmentState.STA); // 셸 COM
        th.Start();
        return tcs.Task;
    }

    /// <summary>경로가 목록에 있으면 보기 좋은 이름</summary>
    public static string NameOf(string path)
    {
        lock (_lock) return _cache?.FirstOrDefault(a => string.Equals(a.Path, path, StringComparison.OrdinalIgnoreCase))?.Name;
    }

    static List<App> Load()
    {
        var byName = new Dictionary<string, App>(StringComparer.OrdinalIgnoreCase);
        dynamic wsh = null;
        try { wsh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); } catch { }
        foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), Environment.GetFolderPath(Environment.SpecialFolder.Programs) })
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
            IEnumerable<string> links;
            try { links = Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories).ToList(); } catch { continue; }
            foreach (var lnk in links)
            {
                string name = System.IO.Path.GetFileNameWithoutExtension(lnk);
                if (Skip(name) || byName.ContainsKey(name)) continue;
                string path = lnk;
                try
                {
                    string target = wsh?.CreateShortcut(lnk).TargetPath;
                    if (!string.IsNullOrEmpty(target) && target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(target))
                    {
                        if (Skip(System.IO.Path.GetFileNameWithoutExtension(target))) continue;
                        path = target;
                    }
                }
                catch { }
                byName[name] = new App(name, path, false);
            }
        }
        if (wsh != null) try { Marshal.FinalReleaseComObject(wsh); } catch { }
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            dynamic folder = shell.NameSpace("shell:AppsFolder");
            foreach (dynamic item in folder.Items())
            {
                string id = item.Path, name = item.Name;
                if (string.IsNullOrEmpty(id) || !id.Contains('!') || string.IsNullOrEmpty(name) || Skip(name) || byName.ContainsKey(name)) continue;
                byName[name] = new App(name, @"shell:AppsFolder\" + id, true);
            }
        }
        catch { }
        return byName.Values.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static bool Skip(string n) =>
        n.Contains("uninstall", StringComparison.OrdinalIgnoreCase) || n.Contains("제거") || n.Contains("언인스톨")
        || n.StartsWith("unins", StringComparison.OrdinalIgnoreCase);
}
