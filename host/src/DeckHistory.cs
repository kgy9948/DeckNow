using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PcLink;

/// <summary>
/// 덱 편집의 되돌리기: 고칠 때마다 바로 앞 덱을 history\프리셋\ 에 남긴다 (최근 40개 · 프리셋마다 24 MB 까지, 오래된 것부터 지움).
/// 되돌리면 지금 것은 redo 로 가서 '다시 하기' 로 돌아온다. 새로 고치면 redo 는 비운다. 켜기/끄기 상태만 바뀐 것은 남기지 않는다
/// </summary>
public sealed class DeckHistory
{
    const int Keep = 40; const long MaxBytes = 24L << 20;
    readonly string _dir, _redo;
    readonly object _lock = new();
    public DeckHistory(string dir) { _dir = dir; _redo = Path.Combine(dir, "redo"); }

    public sealed record Item(string Id, DateTime At, string By, string Text);

    static List<string> Files(string dir) { try { return Directory.Exists(dir) ? Directory.GetFiles(dir, "*.gz").OrderByDescending(f => f, StringComparer.Ordinal).ToList() : new(); } catch { return new(); } }

    static void Put(string dir, JsonNode deck, string by, string text)
    {
        Directory.CreateDirectory(dir);
        long n = DateTime.UtcNow.Ticks; string f;
        while (File.Exists(f = Path.Combine(dir, n.ToString("D19") + ".gz"))) n++;
        // 첫 줄 = 목록에 쓸 것, 그 뒤 = 덱
        var head = new JsonObject { ["at"] = DateTime.UtcNow.ToString("O"), ["by"] = by ?? "", ["text"] = text };
        using (var z = new StreamWriter(new GZipStream(File.Create(f + ".tmp"), CompressionLevel.Fastest))) { z.WriteLine(head.ToJsonString()); z.Write(deck.ToJsonString()); }
        File.Move(f + ".tmp", f);
    }
    static StreamReader Open(string f) => new(new GZipStream(File.OpenRead(f), CompressionMode.Decompress));
    static JsonNode ReadDeck(string f) { using var r = Open(f); r.ReadLine(); return JsonNode.Parse(r.ReadToEnd()); }
    static Item ReadHead(string f)
    {
        try { using var r = Open(f); var h = JsonNode.Parse(r.ReadLine()); return new(Path.GetFileNameWithoutExtension(f), DateTime.Parse((string)h["at"], null, System.Globalization.DateTimeStyles.RoundtripKind), (string)h["by"], (string)h["text"]); }
        catch { return null; }   // 읽을 수 없는 것은 목록에서 뺌
    }

    /// <summary>덱을 바꾸기 바로 전에: 바뀌는 것이 있으면 지금 덱을 남긴다</summary>
    public void Edited(JsonNode before, JsonNode after, string by)
    {
        lock (_lock)
        {
            var c = DeckDiff.Compare(before, after);
            if (c.Count == 0) return;
            Put(_dir, before, by, DeckDiff.Line(c));
            Clear(_redo);
            long sum = 0; int i = 0;
            foreach (var f in Files(_dir)) { sum += new FileInfo(f).Length; if (++i > 1 && (i > Keep || sum > MaxBytes)) TryDelete(f); }
        }
    }

    public List<Item> List() { lock (_lock) return Files(_dir).Select(ReadHead).Where(x => x != null).ToList(); }
    public Item Next() { lock (_lock) return Files(_dir).Select(ReadHead).FirstOrDefault(x => x != null); }
    public Item NextRedo() { lock (_lock) return Files(_redo).Select(ReadHead).FirstOrDefault(x => x != null); }
    public JsonNode Deck(string id)
    {
        if (string.IsNullOrEmpty(id) || !id.All(char.IsAsciiDigit)) throw new ArgumentException("없는 기록입니다");
        lock (_lock) { string f = Path.Combine(_dir, id + ".gz"); return File.Exists(f) ? ReadDeck(f) : throw new ArgumentException("없는 기록입니다"); }
    }

    /// <summary>되돌리기(또는 다시 하기): 바꿀 덱과 그 이름. 지금 덱은 반대쪽에 남긴다. 없으면 null</summary>
    public (JsonNode deck, string text)? Step(JsonNode now, bool redo)
    {
        lock (_lock)
        {
            string from = redo ? _redo : _dir, to = redo ? _dir : _redo;
            foreach (var f in Files(from))
            {
                var h = ReadHead(f); JsonNode d = null; try { d = ReadDeck(f); } catch { }
                if (h == null || d?["pages"] is not JsonArray { Count: > 0 }) { TryDelete(f); continue; }
                Put(to, now, h.By, h.Text); TryDelete(f);
                return (DeckDiff.KeepStates(d, now), h.Text);
            }
            return null;
        }
    }

    static void Clear(string dir) { foreach (var f in Files(dir)) TryDelete(f); }
    static void TryDelete(string f) { try { File.Delete(f); } catch { } }
    public void Remove() { lock (_lock) try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { } }
    public static void Move(string from, string to) { try { if (Directory.Exists(from) && !Directory.Exists(to)) Directory.Move(from, to); } catch { } }
}
