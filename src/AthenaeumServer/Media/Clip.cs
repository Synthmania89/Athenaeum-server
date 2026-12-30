using System.Collections.Concurrent;

namespace AthenaeumServer.Media;

/// <summary>
/// A few seconds of a recording, as a small file of its own that a browser can decode: to draw the wave of the sound around a chapter. Nothing is decoded here, the pieces of
/// sound are copied as they are. MP3, and the AAC of M4B and M4A. Null for the others.
/// </summary>
public static partial class Mp4Chapters
{
    private static readonly int[] Rates = [96000, 88200, 64000, 48000, 44100, 32000, 24000, 22050, 16000, 12000, 11025, 8000, 7350];

    public static (byte[] Data, double From)? Adts(string path, double from, double to)
    {
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536); Track? sound = null;
        foreach (var (type, at, length) in Boxes(f, 0, f.Length)) if (type == "moov") foreach (var (t, a, l) in Boxes(f, at, at + length)) if (t == "trak" && ReadTrack(f, a, l) is { Handler: "soun" } track) sound ??= track;
        if (sound == null || !sound.Tables.TryGetValue("stsd", out var sd) || Config(Bytes(f, sd.At, (int)Math.Min(sd.Length, 4096))) is not var (profile, rate, channels) || rate < 0) return null;
        byte[] Table(string name) => sound.Tables.TryGetValue(name, out var p) ? Bytes(f, p.At, (int)Math.Min(p.Length, 200_000_000)) : [];
        byte[] stts = Table("stts"), stsc = Table("stsc"), stsz = Table("stsz"), stco = Table("stco"), co64 = Table("co64"); if (stts.Length < 16 || stsc.Length < 20 || stsz.Length < 12) return null;
        // From the time to the number of the piece.
        long first = -1, last = -1, n = 0; double time = 0, began = 0; int entries = (int)U32(stts, 4);
        for (var e = 0; e < entries && 16 + e * 8 <= stts.Length; e++)
        {
            long many = U32(stts, 8 + e * 8); var each = U32(stts, 12 + e * 8) / (double)sound.Scale; if (each <= 0) { n += many; continue; }
            if (first < 0 && time + many * each > from) { var k = (long)Math.Max(0, Math.Floor((from - time) / each)); first = n + k; began = time + k * each; }
            if (time + many * each > to) { last = n + (long)Math.Ceiling((to - time) / each); break; }
            n += many; time += many * each;
        }
        if (first < 0) return null; if (last < 0) last = n; var same = U32(stsz, 4); long total = U32(stsz, 8); last = Math.Min(last, total);
        long Size(long i) => same > 0 ? same : 12 + i * 4 + 4 <= stsz.Length ? U32(stsz, (int)(12 + i * 4)) : 0;
        var wide = co64.Length >= 8; int chunks = (int)U32(wide ? co64 : stco, 4), runs = (int)U32(stsc, 4), run = 0; long sample = 0; using var ms = new MemoryStream();
        for (var c = 0; c < chunks && sample < last; c++)
        {
            while (run + 1 < runs && U32(stsc, 8 + (run + 1) * 12) <= c + 1) run++; long inside = U32(stsc, 8 + run * 12 + 4);
            if (sample + inside <= first) { sample += inside; continue; }
            long at = wide ? (long)U64(co64, 8 + c * 8) : U32(stco, 8 + c * 4);
            for (var k = 0L; k < inside && sample < last; k++, sample++)
            {
                var size = Size(sample);
                if (sample >= first && size is > 0 and < 8000 && at + size <= f.Length)
                {
                    var whole = (int)size + 7; ReadOnlySpan<byte> head = [0xFF, 0xF1, (byte)((profile - 1) << 6 | rate << 2 | channels >> 2), (byte)((channels & 3) << 6 | whole >> 11), (byte)(whole >> 3), (byte)((whole & 7) << 5 | 0x1F), 0xFC];
                    ms.Write(head); ms.Write(Bytes(f, at, (int)size)); if (ms.Length > 12_000_000) return null;
                }
                at += size;
            }
        }
        return ms.Length == 0 ? null : (ms.ToArray(), began);
    }

    /// <summary>The kind of AAC, from the description of the track. HE-AAC is announced by its plain half, which every browser reads.</summary>
    private static (int Profile, int Rate, int Channels)? Config(byte[] stsd)
    {
        for (var i = 0; i + 8 < stsd.Length; i++)
        {
            if (stsd[i] != 'e' || stsd[i + 1] != 's' || stsd[i + 2] != 'd' || stsd[i + 3] != 's') continue;
            // Inside: tag 5, its length (one to four bytes), then the description itself.
            for (var j = i + 8; j + 4 < stsd.Length; j++)
            {
                if (stsd[j] != 5) continue; var k = j + 1; var length = 0; do length = length << 7 | stsd[k] & 0x7F; while ((stsd[k++] & 0x80) != 0 && k - j < 5); if (length is < 2 or > 64 || k + 2 > stsd.Length) continue;
                int kind = stsd[k] >> 3, rate = (stsd[k] & 7) << 1 | stsd[k + 1] >> 7, channels = stsd[k + 1] >> 3 & 15; if (kind is 5 or 29) kind = 2;
                return kind is >= 1 and <= 4 && rate < Rates.Length && channels is >= 1 and <= 7 ? (kind, rate, channels) : null;
            }
        }
        return null;
    }
}

public static class Mp3Clip
{
    private static readonly int[][] Bitrates = [[0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320], [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160]];
    private static readonly int[][] Hertz = [[44100, 48000, 32000], [22050, 24000, 16000], [11025, 12000, 8000]];
    /// <summary>Where the sound is every ten seconds: looked for once for each file.</summary>
    private static readonly ConcurrentDictionary<string, List<long>> Marks = new();

    private static (int Size, double Seconds)? Frame(ReadOnlySpan<byte> h)
    {
        if (h.Length < 4 || h[0] != 0xFF || (h[1] & 0xE0) != 0xE0 || (h[1] >> 1 & 3) != 1) return null;
        var version = h[1] >> 3 & 3; if (version == 1) return null; int rate = h[2] >> 4, hz = h[2] >> 2 & 3; if (rate is 0 or 15 || hz == 3) return null;
        var one = version == 3; var bits = Bitrates[one ? 0 : 1][rate] * 1000; var hertz = Hertz[one ? 0 : version == 2 ? 1 : 2][hz]; var samples = one ? 1152 : 576;
        return (samples / 8 * bits / hertz + (h[2] >> 1 & 1), samples / (double)hertz);
    }

    public static (byte[] Data, double From)? Cut(string path, double from, double to)
    {
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 17); var head = new byte[4]; long start = 0; var ten = new byte[10];
        if (f.Read(ten) == 10 && ten[0] == 'I' && ten[1] == 'D' && ten[2] == '3') start = 10 + (ten[6] << 21 | ten[7] << 14 | ten[8] << 7 | ten[9]);
        var key = path + "|" + f.Length; var had = Marks.GetValueOrDefault(key); double time = 0; long at = start;
        if (had != null) { var i = Math.Min((int)(from / 10), had.Count - 1); if (i >= 0) { at = had[i]; time = i * 10; } }
        var marks = had == null ? new List<long>() : null; using var ms = new MemoryStream(); double? began = null; var lost = 0;
        while (at + 4 < f.Length)
        {
            f.Position = at; if (f.Read(head) < 4) break;
            if (Frame(head) is not { } x || x.Size < 24) { at++; if (++lost > 200_000) break; continue; }
            lost = 0; if (marks != null && time >= marks.Count * 10) marks.Add(at);
            if (time >= from && time < to) { began ??= time; var b = new byte[x.Size]; f.Position = at; var got = f.Read(b); ms.Write(b, 0, got); if (ms.Length > 12_000_000) return null; }
            // The first time the whole file is walked, so that the next ones begin at the right place.
            if (time >= to && marks == null) break;
            at += x.Size; time += x.Seconds;
        }
        if (marks is { Count: > 0 }) { if (Marks.Count > 200) Marks.Clear(); Marks[key] = marks; }
        return began == null || ms.Length == 0 ? null : (ms.ToArray(), began.Value);
    }
}
