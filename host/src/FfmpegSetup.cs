using PcLink.UI;

using System.IO.Compression;

namespace PcLink;

/// <summary>화면 스트리밍 · 클립 미리보기에 쓰는 FFmpeg 받기 (%LOCALAPPDATA%\DeckNow\ffmpeg). ReNow 없이도 DeckNow 혼자 준비할 수 있게</summary>
public static class FfmpegSetup
{
    public const string Url = "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip";
    /// <summary>옛 이름의 폴더에 받아 둔 것이 있으면 거기</summary>
    public static string Dir { get { string l = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), old = Path.Combine(l, "DeckNow", "ffmpeg"); return Directory.Exists(old) ? old : Path.Combine(l, "TapDeck", "ffmpeg"); } }
    static Task<string> _busy;

    /// <summary>이미 받는 중이면 그 작업을 기다린다</summary>
    public static Task<string> Get(IProgress<int> progress)
    {
        if (_busy is { IsCompleted: false }) return _busy;
        return _busy = Download(progress);
    }

    static async Task<string> Download(IProgress<int> progress)
    {
        Directory.CreateDirectory(Dir);
        string zip = Path.Combine(Path.GetTempPath(), "decknow_ffmpeg_" + Environment.ProcessId + ".zip");
        try
        {
            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(60) })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("TapDeck");
                using var resp = await http.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead);
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? 0, got = 0; int last = -1;
                await using var src = await resp.Content.ReadAsStreamAsync();
                await using var dst = File.Create(zip);
                var b = new byte[1 << 16]; int n;
                while ((n = await src.ReadAsync(b)) > 0)
                {
                    await dst.WriteAsync(b.AsMemory(0, n)); got += n;
                    if (total > 0 && (int)(got * 100 / total) is var p && p != last) { last = p; progress?.Report(p); }
                }
                if (total > 0 && got != total) throw new IOException("받은 크기가 맞지 않습니다");
            }
            string exe = await Task.Run(() =>
            {
                string found = null;
                using var z = ZipFile.OpenRead(zip);
                foreach (var e in z.Entries.Where(x => x.FullName.Replace('\\', '/').Contains("/bin/") && x.Name.Length > 0 && !x.Name.StartsWith("ffplay") && !x.Name.StartsWith("ffprobe")))
                {
                    var d = Path.Combine(Dir, e.Name);
                    e.ExtractToFile(d, true);
                    if (e.Name.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase)) found = d;
                }
                return found ?? throw new IOException("압축 파일에서 ffmpeg.exe 를 찾지 못했습니다");
            });
            Program.Screen.ResetEncoders();
            Log.Write("FFmpeg 받음 → " + exe);
            return exe;
        }
        finally { try { File.Delete(zip); } catch { } }
    }

    /// <summary>상태 글 + 받기 단추 (연동 페이지 · 초기 설정에서 같이 씀)</summary>
    public static (TButton btn, Label state) Row()
    {
        var state = L.Text(""); var btn = new TButton("FFmpeg 받기 (약 200MB)", BtnKind.Primary);
        void Show()
        {
            string ff = Program.Screen.Ffmpeg;
            state.Text = I18n.T(ff != null ? "준비됨 ✓" : "없음 · 화면 스트리밍에 필요합니다"); state.ForeColor = ff != null ? T.Cur.Good : T.Cur.Warn;
            btn.Visible = ff == null; btn.Enabled = true;
        }
        btn.Click += async (s, e) =>
        {
            btn.Enabled = false; state.Text = I18n.T("받는 중…"); state.ForeColor = T.Cur.Text;
            try { await Get(new Progress<int>(p => { if (!state.IsDisposed && !btn.Enabled) state.Text = I18n.T("받는 중…") + " " + p + "%"; })); if (!state.IsDisposed) Show(); }
            catch (Exception ex) { Log.Write("FFmpeg 받기 실패: " + ex.Message); if (!state.IsDisposed) { Show(); state.Text = I18n.T("받지 못했습니다: ") + I18n.T(ex.Message); } }
        };
        Show();
        return (btn, state);
    }
}
