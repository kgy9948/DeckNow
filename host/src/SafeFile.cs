using System.Text;

namespace PcLink;

/// <summary>
/// 설정 · 덱처럼 잃으면 안 되는 작은 글 파일. 새 내용을 디스크까지 다 쓴 다음 한 번에 바꿔 끼우고, 같은 내용을 .bak 으로 하나 더 둔다
/// (쓰는 중에 정전 · 강제 종료가 나도 앞 것이나 새 것 가운데 하나는 온전하다). 읽을 때 깨져 있으면 .bak 을 쓴다.
/// </summary>
public static class SafeFile
{
    public static void Write(string path, string text)
    {
        string tmp = path + ".tmp";
        using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            f.Write(new UTF8Encoding(false).GetBytes(text));
            f.Flush(true);
        }
        for (int i = 0; ; i++)
            try
            {
                File.Move(tmp, path, true); break;
            }
            // 백신 · 백업 프로그램이 잠깐 쥐고 있으면 조금 기다렸다 다시
            catch (Exception ex) when (i < 20 && ex is IOException or UnauthorizedAccessException && i < 20) { Thread.Sleep(50); }
        try { File.Copy(path, tmp, true); File.Move(tmp, path + ".bak", true); } catch { }
    }

    /// <summary>무엇을 읽었는지: Ok(그대로) · Backup(깨져서 .bak) · Locked(다른 프로그램이 쥐고 있어 .bak) · None(파일 없음) · Lost(둘 다 못 읽음)</summary>
    public enum From { Ok, Backup, Locked, None, Lost }

    /// <summary>good 이 받아들이는 내용을 찾아 돌려준다 (없으면 null). 깨진 파일은 이름.bad-날짜 로 남겨 둔다</summary>
    public static (T value, From from) Read<T>(string path, Func<string, T> good) where T : class
    {
        T Try(string p, out bool locked)
        {
            locked = false;
            for (int i = 0; ; i++)
                try { return good(File.ReadAllText(p).TrimStart('\uFEFF')); }
                catch (Exception ex) when (ex is IOException and not FileNotFoundException and not DirectoryNotFoundException || ex is UnauthorizedAccessException) { if (i >= 20) { locked = true; return null; } Thread.Sleep(100); }
                catch { return null; }
        }
        bool has = File.Exists(path), bak = File.Exists(path + ".bak"), busy = false;
        if (!has && !bak) return (null, From.None);
        if (has)
        {
            if (Try(path, out busy) is { } v) return (v, From.Ok);
            if (!busy) try { File.Copy(path, path + ".bad-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true); } catch { }
        }
        if (bak && Try(path + ".bak", out _) is { } b) return (b, busy ? From.Locked : From.Backup);
        return (null, busy ? From.Locked : From.Lost);
    }
}
