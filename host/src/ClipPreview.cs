using System.Diagnostics;

namespace PcLink;

/// <summary>
/// 태블릿 재생용 클립 미리보기: 1280x720 · 30fps.
/// 원본 비율을 지키고 남는 곳은 검은 띠로 채운다 (가장자리가 잘리지 않음). 원본 파일은 그대로 두고,
/// 다듬기·압축은 원본 기준으로 ReNow 가 한다. 한 번 만든 미리보기는 임시 폴더에 두었다가 다시 쓴다.
/// </summary>
public static class ClipPreview
{
    public const int Width = 1280, Height = 720, Fps = 30;
    static readonly SemaphoreSlim _gate = new(1, 1);
    static string Dir => Path.Combine(Path.GetTempPath(), "TapDeck-preview" + Program.Profile);

    static string PathOf(string id) => Path.Combine(Dir, string.Concat(id.Where(char.IsLetterOrDigit)) + ".mp4");

    /// <summary>미리보기 파일 경로 (없으면 만든다. 30초 클립은 하드웨어 인코더로 몇 초)</summary>
    public static async Task<string> Ensure(string id, CancellationToken ct)
    {
        string path = PathOf(id);
        if (Ready(path)) return path;
        await _gate.WaitAsync(ct);
        try
        {
            if (Ready(path)) return path;
            Directory.CreateDirectory(Dir);
            Cleanup();
            var (port, key, _) = Program.Replay.Endpoint();
            if (port == 0) throw new InvalidOperationException("Rewynd 가 실행 중이 아닙니다");
            string ff = Program.Screen.Ffmpeg ?? throw new InvalidOperationException("FFmpeg 를 찾지 못했습니다");
            string tmp = path + ".part.mp4";
            string err = await Encode(ff, Program.Screen.Encoder, port, key, id, tmp, ct);
            if (err != null && Program.Screen.Encoder != "libx264")
            {
                Log.Write("클립 미리보기: 하드웨어 인코더 실패, x264 로 다시 · " + err);
                err = await Encode(ff, "libx264", port, key, id, tmp, ct);
            }
            if (err != null) { try { File.Delete(tmp); } catch { } throw new InvalidOperationException("미리보기를 만들지 못했습니다: " + err); }
            File.Move(tmp, path, true);
            return path;
        }
        finally { _gate.Release(); }
    }

    static bool Ready(string p) { try { return File.Exists(p) && new FileInfo(p).Length > 1024; } catch { return false; } }

    static async Task<string> Encode(string ff, string enc, int port, string key, string id, string outPath, CancellationToken ct)
    {
        string venc = enc switch
        {
            "h264_amf" => "-c:v h264_amf -quality balanced -rc cbr -b:v 4000k",
            "h264_nvenc" => "-c:v h264_nvenc -preset p4 -rc cbr -b:v 4000k",
            "h264_qsv" => "-c:v h264_qsv -preset medium -b:v 4000k",
            _ => "-c:v libx264 -preset veryfast -crf 23 -pix_fmt yuv420p"
        };
        string vf = $"scale={Width}:{Height}:force_original_aspect_ratio=decrease,pad={Width}:{Height}:(ow-iw)/2:(oh-ih)/2:black,fps={Fps},format={(enc == "libx264" ? "yuv420p" : "nv12")}";
        string args = $"-hide_banner -nostdin -loglevel error -y -headers \"X-Api-Key: {key}\" -i \"http://127.0.0.1:{port}/api/clips/{Uri.EscapeDataString(id)}/file\" " +
                      $"-map 0:v:0 -map 0:a:0? -vf \"{vf}\" {venc} -g {Fps} -bf 0 -c:a aac -b:a 128k -ac 2 -movflags +faststart \"{outPath}\"";
        var psi = new ProcessStartInfo(ff, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        using var p = Process.Start(psi);
        Resources.ApplyToEncoder(p);
        var errTask = p.StandardError.ReadToEndAsync();
        try { await p.WaitForExitAsync(ct); }
        catch (OperationCanceledException) { try { p.Kill(); } catch { } throw; }
        string e = (await errTask).Trim();
        return p.ExitCode == 0 && Ready(outPath) ? null : (e.Length > 0 ? e.Split('\n').Last().Trim() : "종료 코드 " + p.ExitCode);
    }

    /// <summary>하루 지난 것 · 20개 넘는 것 지우기</summary>
    static void Cleanup()
    {
        try
        {
            var files = new DirectoryInfo(Dir).GetFiles("*.mp4").OrderByDescending(f => f.LastWriteTimeUtc).ToList();
            for (int i = 0; i < files.Count; i++)
                if (i >= 20 || (DateTime.UtcNow - files[i].LastWriteTimeUtc).TotalHours > 24) files[i].Delete();
        }
        catch { }
    }
}
