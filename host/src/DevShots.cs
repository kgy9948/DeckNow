using System.Drawing.Imaging;
using PcLink.UI;

namespace PcLink;

/// <summary>
/// 개발용 (테스트 프로필 + --dev 에서만): 창을 화면 밖에 띄워 DrawToBitmap 으로 캡처하고 끝낸다.
///   DeckNow.exe --profile test --dev --shot C:\shots [--shot-themes 0,4]
/// 호스트 창(페이지마다) · 서브 모니터 4화면(가로·세로) · 초기 설정 6단계 · 업데이트 로그. 게임 중에도 창이 보이지 않는다.
/// </summary>
static class DevShots
{
    public static string Dir;
    public static int[] Themes;
    public static bool SubOnly;
    /// <summary>--shot-sub-size WxH: 서브 모니터를 이 크기 하나로만 · --shot-sub-quick: 페이지만 (시계 · 보호기 · 탭 모양 생략)</summary>
    public static Size? SubSize; public static bool SubQuick;
    /// <summary>이 페이지만 한 화면씩 끝까지 (--shot-pages submon,theme)</summary>
    public static string[] PageFilter;
    // 개발용: DECKNOW_SHOT_AT=x,y 면 그 위치에서 시작 (다른 배율 모니터에서 처음 열릴 때 시험)
    static readonly Point Off = ParseAt(Environment.GetEnvironmentVariable("DECKNOW_SHOT_AT")) ?? new(-31900, -31900);
    /// <summary>DECKNOW_SHOT_AT 로 화면 안에서 시작: 창을 투명하게</summary>
    public static bool Ghost => ParseAt(Environment.GetEnvironmentVariable("DECKNOW_SHOT_AT")) != null;
    static Point? ParseAt(string s)
    {
        var p = (s ?? "").Split(',');
        return p.Length == 2 && int.TryParse(p[0], out int x) && int.TryParse(p[1], out int y) ? new Point(x, y) : null;
    }

    public static async void Run(HostWindow w)
    {
        Directory.CreateDirectory(Dir);
        string original = T.Cur.Name;
        try
        {
            foreach (int i in Themes ?? new[] { Array.FindIndex(Theme.All, x => x.Name == original) })
            {
                ThemeKit.Set(Theme.All[i].Name);
                w.Rebuild();
                await Task.Delay(600);
                // 페이지마다 (긴 페이지는 맨 아래도)
                if (SubOnly) { await SubMonitorForm.Shots(Dir, i, Off); continue; }
                if (PageFilter != null)
                {
                    foreach (var key in PageFilter)
                    {
                        if (key is "editor" or "rules" or "history" or "piece")
                        {
                            // 덱 편집 창 · 1.9 의 도구 창
                            var doc = System.Text.Json.Nodes.JsonNode.Parse(Program.Deck.Json).AsObject();
                            if (key == "editor")
                            {
                                using var ed = new DeckEditor { StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, Location = Off };
                                ed.Show(); await Task.Delay(700); CapturePW(ed, $"editor_{i}.png");
                                for (int b = 0; b < 4 && b < ed.Buttons.Count; b++) { ed.Selected = b; await Task.Delay(1500); CapturePW(ed, $"editor_{i}_{b}.png"); }
                                ed.Close(); continue;
                            }
                            using Form tool = key == "rules" ? DeckTools.RulesForm(doc, out _) : key == "history" ? DeckTools.HistoryForm(Program.Deck, doc, out _) : new DeckTools.PieceForm(doc["pages"][0]["buttons"].AsArray().Select(b => b?["piece"] as System.Text.Json.Nodes.JsonObject).FirstOrDefault(p => p != null));
                            tool.StartPosition = FormStartPosition.Manual; tool.Location = Off; tool.Show(); await Task.Delay(1500); CapturePW(tool, $"{key}_{i}.png"); tool.Close();
                            continue;
                        }
                        if (key.StartsWith("action-"))
                        {
                            // 동작 편집 창 (모달) — 잠시 뒤(설치된 프로그램 목록을 불러온 뒤) 캡처하고 닫기
                            var tm = new System.Windows.Forms.Timer { Interval = 2500 };
                            string shot = key.Replace('-', '_') + $"_{i}.png";
                            tm.Tick += (s, e) => { tm.Stop(); var d = Application.OpenForms.Cast<Form>().LastOrDefault(x => x.Modal); if (d != null) { CapturePW(d, shot); d.Close(); } };
                            tm.Start();
                            System.Text.Json.Nodes.JsonObject J(string json) => System.Text.Json.Nodes.JsonNode.Parse(json).AsObject();
                            ActionDialog.Edit(w, key switch
                            {
                                "action-now" => J("{\"type\":\"now\",\"app\":\"AlarmNow\",\"op\":\"in\",\"min\":\"10\"}"),
                                "action-flow" => J("""{"type":"macro","steps":[{"type":"launch","path":"obs64.exe","name":"OBS"},{"type":"wait","from":{"kind":"app_run","app":"obs64"},"is":"on","sec":30},{"type":"if","from":{"kind":"mic"},"is":"off","then":[{"type":"mic","mute":"off"}],"else":[]},{"type":"repeat","times":3,"steps":[{"type":"volume","delta":5},{"type":"delay","ms":300}]},{"type":"obs","action":"stream"}]}"""),
                                "action-launch-pick" => J("{\"type\":\"launch\",\"from\":\"installed\",\"path\":\"notepad.exe\"}"),
                                "action-launch-path" => J("{\"type\":\"launch\",\"from\":\"path\",\"path\":\"C:\\\\Program Files\\\\obs-studio\\\\bin\\\\64bit\\\\obs64.exe\",\"args\":\"--startreplaybuffer\"}"),
                                "action-multi-pick" => J("{\"type\":\"launch_multi\",\"from\":\"installed\",\"apps\":[{\"path\":\"discord:\"},{\"path\":\"chrome.exe\",\"args\":\"https://twitch.tv\"}]}"),
                                _ => J("{\"type\":\"launch_multi\",\"from\":\"path\",\"apps\":[{\"path\":\"discord:\"},{\"path\":\"C:\\\\Program Files\\\\obs-studio\\\\bin\\\\64bit\\\\obs64.exe\"},{\"path\":\"chrome.exe\",\"args\":\"https://twitch.tv\"}]}")
                            });
                            continue;
                        }
                        if (key == "dpi")
                        {
                            // 다른 배율 모니터로 옮기기 (화면 밖: 가장 가까운 모니터의 배율을 받음) → 모니터마다 캡처
                            // 모니터마다: 그 모니터 바깥 모서리에 1픽셀만 걸치게 (창의 배율 = 겹친 모니터) — 거의 보이지 않음
                            var spots = new List<(Rectangle, bool, string)>();
                            foreach (var sc in Screen.AllScreens)
                            {
                                var b = sc.Bounds;
                                bool leftMost = Screen.AllScreens.All(o => o.Bounds.Left >= b.Left);
                                spots.Add((b, leftMost, new string(sc.DeviceName.Where(char.IsLetterOrDigit).ToArray())));
                            }
                            spots.Add((spots[0].Item1, spots[0].Item2, spots[0].Item3 + "_back"));
                            Point At(Rectangle b, bool leftMost) => leftMost ? new Point(b.Left - w.Width + 1, b.Top + 100) : new Point(b.Right - 1, b.Bottom - 1);
                            foreach (var (b, leftMost, mon) in spots)
                            {
                                w.Location = At(b, leftMost); await Task.Delay(1500);
                                w.Location = At(b, leftMost); await Task.Delay(300);   // 배율이 바뀌어 창 크기가 달라졌으면 다시 1픽셀만
                                Log.Write($"배율 시험: {mon} 위치 {w.Location} → DPI {w.CurrentDpi} · T.DpiScale {T.DpiScale:0.00} · 창 {w.Size}");
                                Capture(w, $"dpi_{i}_{mon}.png");
                                foreach (var pg in new[] { "general", "theme", "display" }) { w.ShowPage(pg); await Task.Delay(500); Capture(w, $"dpi_{i}_{mon}_{pg}.png"); }
                                w.ShowPage("home"); await Task.Delay(300);
                            }
                            w.Location = Off;
                            continue;
                        }
                        if (key == "themesync")
                        {
                            File.WriteAllText(ThemeSync.FilePath, "{ \"on\": true, \"theme\": \"라이트\", \"follow\": false, \"from\": \"Rewynd\" }");
                            await Task.Delay(1800);
                            Log.Write("테마 맞추기 시험: 받은 뒤 Cfg.Theme=" + Program.Cfg.Theme + " · T.Cur=" + T.Cur.Name);
                            w.ShowPage("theme"); await Task.Delay(600); if (w.ScrollToEnd()) await Task.Delay(400);
                            Capture(w, $"themesync_{i}.png");
                            ThemeSync.Push("오픈소스 다크", false);
                            var st = ThemeSync.Read();
                            Log.Write("테마 맞추기 시험: 보낸 뒤 파일 theme=" + st.Theme + " from=" + st.From + " on=" + st.On);
                            continue;
                        }
                        if (key == "update")
                        {
                            // 업데이트 창: 가짜 새 버전 (네트워크 없이) · 실제 GitHub 확인
                            var fake = new UpdateCheck.Release { Ver = new Version(9, 9, 9), Tag = "v9.9.9", SetupUrl = "about:blank", SetupName = "TapDeck-9.9.9-Setup.exe",
                                Notes = "## 새 기능\n- **업데이트 확인**: GitHub 저장소의 최신 릴리스와 비교\n- Rewynd 와 테마 맞추기\n\n## 고친 버그\n- 서브 모니터 글자가 도형과 어긋남" };
                            foreach (var (rel, nm) in new[] { (fake, "newer"), ((UpdateCheck.Release)null, "live") })
                            {
                                using var uf = new UpdateForm(rel) { StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, Location = Off };
                                uf.Show(); await Task.Delay(rel == null ? 6000 : 800); CapturePW(uf, $"update_{i}_{nm}.png"); uf.Close();
                            }
                            continue;
                        }
                        w.ShowPage(key); await Task.Delay(700);
                        int n = 0; Capture(w, $"host_{i}_{key}_{n}.png");
                        while (n < 15 && w.ScrollDown()) { await Task.Delay(350); n++; Capture(w, $"host_{i}_{key}_{n}.png"); }
                        w.ScrollToTop();
                    }
                    continue;
                }
                foreach (var p in HostWindow.Pages)
                {
                    if (p.key == null) continue;
                    w.ShowPage(p.key); await Task.Delay(p.key == "home" ? 900 : 500);
                    Capture(w, $"host_{i}_{p.key}.png");
                    if (w.ScrollToEnd()) { await Task.Delay(400); Capture(w, $"host_{i}_{p.key}_end.png"); w.ScrollToTop(); }
                }
                // 성능 프리셋: 사용자 지정 (설정 파일에는 저장하지 않음)
                string mode0 = Program.Cfg.Resources.Mode;
                Program.Cfg.Resources.Mode = "custom"; w.ShowPage("perf"); await Task.Delay(600);
                Capture(w, $"host_{i}_perf_custom.png");
                if (w.ScrollToEnd()) { await Task.Delay(400); Capture(w, $"host_{i}_perf_custom_end.png"); }
                Program.Cfg.Resources.Mode = mode0; w.ShowPage("home"); await Task.Delay(300);
                // 서브 모니터 (가로 1920×1080 · 세로 1080×1920, 화면 밖)
                await SubMonitorForm.Shots(Dir, i, Off);
                for (int st = 0; st < SetupWizard.Steps.Length; st++)
                {
                    var wz = new SetupWizard(null, st) { NoActivate = true, StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, Location = Off };
                    wz.Show();
                    await Task.Delay(st == 1 ? 2500 : 900);
                    Capture(wz, $"wiz_{i}_{st}.png");
                    wz.Close(); wz.Dispose();
                }
                // 글꼴을 실행 중에 바꾸기 (테마 › 글꼴 버튼과 같은 길) → 테마 페이지 · 서브 모니터 덱
                {
                    string f0 = Theme.FontOverride;
                    Theme.SetFontOverride(f0 == "Georgia" ? "Comic Sans MS" : "Georgia");
                    ThemeKit.Set(Theme.All[i].Name); w.Rebuild(); w.ShowPage("theme"); await Task.Delay(600);
                    if (w.ScrollToEnd()) await Task.Delay(400);
                    Capture(w, $"host_{i}_theme_fontswap.png");
                    Theme.SetFontOverride(f0);
                    ThemeKit.Set(Theme.All[i].Name); w.Rebuild(); w.ShowPage("home"); await Task.Delay(300);
                }
                using (var fp = FontPicker.ForShot(Theme.FontOverride, "테마 기본 글꼴"))
                {
                    fp.StartPosition = FormStartPosition.Manual; fp.Location = Off; fp.Show(); await Task.Delay(700); Capture(fp, $"font_{i}.png"); fp.Close();
                }
                using (var cl = new ChangelogForm { StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, Location = Off })
                {
                    cl.Show(); await Task.Delay(600); Capture(cl, $"log_{i}.png"); cl.Close();
                }
            }
        }
        catch (Exception ex) { Log.Write("스크린샷 오류: " + ex); }
        finally
        {
            ThemeKit.Set(original);
            File.WriteAllText(Path.Combine(Dir, "done.txt"), DateTime.Now.ToString("s"));
            Environment.Exit(0);
        }
    }

    static void Capture(Form f, string name)
    {
        using var bmp = new Bitmap(f.Width, f.Height, PixelFormat.Format24bppRgb);
        f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
        bmp.Save(Path.Combine(Dir, name), ImageFormat.Png);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    /// <summary>실제 화면 그리기로 캡처 (RichTextBox 처럼 DrawToBitmap 에 안 그려지는 컨트롤용)</summary>
    static void CapturePW(Form f, string name)
    {
        using var bmp = new Bitmap(f.Width, f.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp)) { var dc = g.GetHdc(); PrintWindow(f.Handle, dc, 2); g.ReleaseHdc(dc); }
        bmp.Save(Path.Combine(Dir, name), ImageFormat.Png);
    }

    public static Point OffscreenPoint => Off;
}
