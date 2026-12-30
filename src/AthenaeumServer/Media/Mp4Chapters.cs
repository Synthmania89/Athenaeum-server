using System.Buffers.Binary;
using System.Text;

namespace AthenaeumServer.Media;

/// <summary>
/// Chapter markers of MP4 audio (M4B, M4A), read straight from the file. There are two kinds, and most files have one or
/// both: a text track that the sound refers to ("chap", Apple), and one list in the user data ("chpl", Nero, 255 at most).
/// Only the boxes that matter are read, so a file of 1 GB costs a few KB.
/// </summary>
public static partial class Mp4Chapters
{
    private sealed class Track
    {
        public uint Id, Scale = 1;
        public string Handler = "";
        public List<uint> Chapters = [];
        public Dictionary<string, (long At, long Length)> Tables = [];
    }

    /// <summary>Null when the file is not an MP4 that can be read; empty when it has no chapters.</summary>
    public static List<ProbedChapter>? Read(string path)
    {
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536);
        List<ProbedChapter> nero = [];
        var tracks = new List<Track>();
        double total = 0;
        var found = false;
        foreach (var (type, at, length) in Boxes(f, 0, f.Length))
        {
            if (type != "moov") continue;
            found = true;
            foreach (var (t, a, l) in Boxes(f, at, at + length))
                switch (t)
                {
                    case "mvhd":
                    {
                        var b = Bytes(f, a, (int)Math.Min(l, 32));
                        var (scale, duration) = b[0] == 1 ? (U32(b, 20), (double)U64(b, 24)) : (U32(b, 12), U32(b, 16));
                        if (scale > 0) total = duration / scale;
                        break;
                    }
                    case "trak": tracks.Add(ReadTrack(f, a, l)); break;
                    case "udta":
                        foreach (var (u, x, y) in Boxes(f, a, a + l)) if (u == "chpl") nero = Nero(Bytes(f, x, (int)Math.Min(y, 1 << 20)));
                        break;
                }
            break;
        }
        if (!found) return null;

        var wanted = tracks.SelectMany(t => t.Chapters).ToHashSet();
        var text = tracks.FirstOrDefault(t => wanted.Contains(t.Id) && t.Handler is ("text" or "sbtl"));
        var list = text == null ? [] : Titles(f, text);
        if (list.Count == 0) list = nero;
        for (var i = 0; i < list.Count; i++)
        {
            var end = i + 1 < list.Count ? list[i + 1].Start : total > list[i].Start ? total : list[i].End;
            list[i] = list[i] with { End = end, Title = string.IsNullOrWhiteSpace(list[i].Title) ? $"Chapitre {i + 1}" : list[i].Title.Trim() };
        }
        return list;
    }

    private static Track ReadTrack(FileStream f, long at, long length)
    {
        var t = new Track();
        void Walk(long from, long to)
        {
            foreach (var (type, a, l) in Boxes(f, from, to))
                switch (type)
                {
                    case "mdia" or "minf" or "stbl": Walk(a, a + l); break;
                    case "tkhd": { var b = Bytes(f, a, 24); t.Id = U32(b, b[0] == 1 ? 20 : 12); break; }
                    case "mdhd": { var b = Bytes(f, a, 24); t.Scale = Math.Max(1, U32(b, b[0] == 1 ? 20 : 12)); break; }
                    case "hdlr": { var h = Encoding.ASCII.GetString(Bytes(f, a + 8, 4)); if (h is "text" or "sbtl" or "soun" or "vide") t.Handler = h; break; }
                    case "tref":
                        foreach (var (r, x, y) in Boxes(f, a, a + l))
                            if (r == "chap") { var b = Bytes(f, x, (int)Math.Min(y, 256)); for (var i = 0; i + 4 <= b.Length; i += 4) t.Chapters.Add(U32(b, i)); }
                        break;
                    case "stts" or "stsc" or "stsz" or "stco" or "co64" or "stsd": t.Tables[type] = (a, l); break;
                }
        }
        Walk(at, at + length);
        return t;
    }

    /// <summary>One sample of the text track per chapter: two bytes of length, then the title.</summary>
    private static List<ProbedChapter> Titles(FileStream f, Track t)
    {
        const int Most = 20_000;
        byte[] Table(string name) => t.Tables.TryGetValue(name, out var p) ? Bytes(f, p.At, (int)Math.Min(p.Length, 1 << 20)) : [];
        byte[] stts = Table("stts"), stsc = Table("stsc"), stsz = Table("stsz"), stco = Table("stco"), co64 = Table("co64");
        if (stts.Length < 8 || stsc.Length < 8 || stsz.Length < 12 || stco.Length + co64.Length < 8) return [];

        var count = (int)Math.Min(U32(stsz, 8), Most);
        var same = U32(stsz, 4);
        long Size(int i) => same > 0 ? same : 12 + i * 4 + 4 <= stsz.Length ? U32(stsz, 12 + i * 4) : 0;
        var wide = co64.Length >= 8;
        var chunks = (int)Math.Min(U32(wide ? co64 : stco, 4), Most);
        long Offset(int i) => wide ? (8 + i * 8 + 8 <= co64.Length ? (long)U64(co64, 8 + i * 8) : -1) : 8 + i * 4 + 4 <= stco.Length ? U32(stco, 8 + i * 4) : -1;

        var places = new List<long>(count);
        int runs = (int)Math.Min(U32(stsc, 4), (stsc.Length - 8) / 12), run = 0;
        for (var c = 0; c < chunks && places.Count < count && runs > 0; c++)
        {
            while (run + 1 < runs && U32(stsc, 8 + (run + 1) * 12) <= c + 1) run++;
            var at = Offset(c);
            for (var n = U32(stsc, 8 + run * 12 + 4); n > 0 && places.Count < count && at >= 0; n--) { places.Add(at); at += Size(places.Count - 1); }
        }

        var list = new List<ProbedChapter>(places.Count);
        double time = 0;
        int entries = (int)Math.Min(U32(stts, 4), (stts.Length - 8) / 8), entry = 0;
        var left = entries > 0 ? U32(stts, 8) : 0;
        for (var i = 0; i < places.Count; i++)
        {
            while (left == 0 && ++entry < entries) left = U32(stts, 8 + entry * 8);
            if (entry >= entries) break;
            var length = U32(stts, 8 + entry * 8 + 4) / (double)t.Scale;
            left--;
            var size = (int)Math.Min(Size(i), 4096);
            var title = "";
            if (size > 2)
            {
                var b = Bytes(f, places[i], size);
                title = Text(b.AsSpan(2, Math.Min(b[0] << 8 | b[1], size - 2)));
            }
            list.Add(new ProbedChapter(title, time, time + length));
            time += length;
        }
        return list;
    }

    private static List<ProbedChapter> Nero(byte[] b)
    {
        var list = new List<ProbedChapter>();
        if (b.Length < 9) return list;
        var at = b[0] == 0 ? 4 : 8;
        int count = b[at++];
        for (var i = 0; i < count && at + 9 <= b.Length; i++)
        {
            var start = U64(b, at) / 1e7;
            int size = b[at + 8];
            at += 9;
            if (at + size > b.Length) break;
            list.Add(new ProbedChapter(Text(b.AsSpan(at, size)), start, start));
            at += size;
        }
        return list;
    }

    private static string Text(ReadOnlySpan<byte> b) =>
        (b is [0xFE, 0xFF, ..] ? Encoding.BigEndianUnicode.GetString(b[2..]) : b is [0xFF, 0xFE, ..] ? Encoding.Unicode.GetString(b[2..]) : Encoding.UTF8.GetString(b)).Trim('\0', '\uFEFF', ' ');

    /// <summary>The boxes between two places: name, start of the content, length of the content.</summary>
    private static IEnumerable<(string Type, long At, long Length)> Boxes(FileStream f, long from, long to)
    {
        while (from + 8 <= to)
        {
            var head = Bytes(f, from, (int)Math.Min(16, to - from));
            long size = U32(head, 0), skip = 8;
            if (size == 1 && head.Length == 16) { size = (long)U64(head, 8); skip = 16; }
            else if (size == 0) size = to - from;
            if (size < skip || from + size > to) yield break;
            yield return (Encoding.ASCII.GetString(head, 4, 4), from + skip, size - skip);
            from += size;
        }
    }

    private static byte[] Bytes(FileStream f, long at, int length)
    {
        var b = new byte[length];
        f.Position = at;
        f.ReadExactly(b);
        return b;
    }
    private static uint U32(byte[] b, int at) => BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at));
    private static ulong U64(byte[] b, int at) => BinaryPrimitives.ReadUInt64BigEndian(b.AsSpan(at));
}
