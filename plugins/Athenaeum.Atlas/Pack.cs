using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Athenaeum.Atlas;

/// <summary>
/// The file of a map, <c>.atlas</c>: a zip with "map.json", the world as <see cref="World"/> has it, and its pictures under "pictures/". It goes from one server to
/// another, and stands in the folder "Maps" of a series. Older ones, and what other programs write, are read too.
/// </summary>
internal static class Pack
{
    public const long PictureMax = 40_000_000, FileMax = 160_000_000;
    private sealed record Inside(string? Athenaeum, int Version, World? World);
    private sealed record Older(string? Athenaeum, World? World, Dictionary<string, string>? Pictures);

    /// <summary>What a file really is, by its first bytes and not by its name. An SVG can hold a program: none here.</summary>
    public static string? Kind(ReadOnlySpan<byte> h) => h.Length < 12 ? null : h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF ? "jpg" : h[0] == 0x89 && h[1] == 'P' && h[2] == 'N' && h[3] == 'G' ? "png"
        : h[0] == 'R' && h[1] == 'I' && h[2] == 'F' && h[3] == 'F' && h[8] == 'W' && h[9] == 'E' && h[10] == 'B' && h[11] == 'P' ? "webp" : h[0] == 'G' && h[1] == 'I' && h[2] == 'F' && h[3] == '8' ? "gif" : null;
    public static string Mime(string ext) => ext switch { "jpg" or ".jpg" => "image/jpeg", "png" or ".png" => "image/png", "gif" or ".gif" => "image/gif", _ => "image/webp" };

    /// <summary>The same for the numbers of the books: they mean nothing elsewhere, their rank in the story is what is kept.</summary>
    public static byte[] Write(World w, Func<int, int> rank, Func<string, byte[]?> picture)
    {
        using var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true))
        {
            var said = w.Shown() with { Owner = 0, Links = [], About = w.About, Personal = false, Rev = w.Rev, Sheets = [.. w.Sheets.Select(s => Store.Rename(s, rank))] };
            using (var s = zip.CreateEntry("map.json", CompressionLevel.SmallestSize).Open()) JsonSerializer.Serialize(s, new Inside("atlas", 2, said), Small);
            foreach (var name in w.Sheets.Select(s => s.Picture).Append(w.Thumb).OfType<string>().Distinct())
                if (picture(name) is { } bytes) { using var s = zip.CreateEntry($"pictures/{name}", CompressionLevel.NoCompression).Open(); s.Write(bytes); }
        }
        return file.ToArray();
    }
    private static readonly JsonSerializerOptions Small = new(Store.Json) { WriteIndented = false };

    /// <summary>A world and its pictures, by the names they have in it. The world is as it was written: <see cref="Clean"/> comes after.</summary>
    /// <exception cref="AtlasException">It is not a map.</exception>
    public static (World World, Dictionary<string, byte[]> Pictures) Read(byte[] bytes, string name)
    {
        var called = name.Trim() is { Length: > 0 } n ? n[..Math.Min(n.Length, 120)] : "Atlas"; var pictures = new Dictionary<string, byte[]>();
        if (Kind(bytes) is { } ext)
        {
            var one = $"{Store.New()}.{ext}"; pictures[one] = bytes;
            return (new World { Name = called, Sheets = [new Sheet { Id = Store.New(), Back = "picture", Picture = one, Ratio = Sizes.Of(bytes) is { } s ? (double)s.Width / s.Height : 1.5 }] }, pictures);
        }
        if (bytes.Length > 4 && bytes[0] == 'P' && bytes[1] == 'K')
        {
            try
            {
                using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
                var map = zip.GetEntry("map.json") ?? throw new AtlasException("Ce fichier n'est pas une carte que l'Atlas sait lire.");
                var inside = JsonSerializer.Deserialize<Inside>(Bytes(map, 40_000_000), Store.Json);
                if (inside is not { Athenaeum: "atlas", World: { } w }) throw new AtlasException("Ce fichier n'est pas une carte que l'Atlas sait lire.");
                long all = 0;
                foreach (var e in zip.Entries.Where(e => e.FullName.StartsWith("pictures/", StringComparison.Ordinal) && e.Name.Length is > 0 and < 60).Take(80))
                {
                    // What a small file grows to is counted as it comes, not as it says.
                    var b = Bytes(e, PictureMax); if ((all += b.Length) > FileMax * 2) break;
                    if (Kind(b) != null) pictures[e.Name] = b;
                }
                return (w, pictures);
            }
            catch (Exception x) when (x is InvalidDataException or JsonException or NotSupportedException) { throw new AtlasException("Ce fichier n'est pas une carte que l'Atlas sait lire."); }
        }
        if (bytes.LongLength > PictureMax * 4) throw new AtlasException("Cette carte est trop lourde.");
        try
        {
            if (JsonSerializer.Deserialize<Older>(bytes, Store.Json) is { Athenaeum: "atlas", World: { } old } o)
            {
                foreach (var (k, data) in (o.Pictures ?? []).Take(60)) try { if (Convert.FromBase64String(data) is { Length: <= (int)PictureMax } b && Kind(b) != null) pictures[k] = b; } catch (FormatException) { }
                return (old, pictures);
            }
        }
        catch (JsonException) { }
        if (bytes.LongLength > PictureMax) throw new AtlasException("Cette carte est trop lourde.");
        var text = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
        return (new World { Name = called, Sheets = [text.StartsWith('{') ? Readers.Outlines(text, "") : Readers.Stars(text, "")] }, pictures);
    }
    private static byte[] Bytes(ZipArchiveEntry e, long most)
    {
        using var s = e.Open(); using var all = new MemoryStream(); var part = new byte[81920]; int n;
        while ((n = s.Read(part)) > 0) { if (all.Length + n > most) throw new AtlasException("Cette carte est trop lourde."); all.Write(part, 0, n); }
        return all.ToArray();
    }

    /// <summary>What came from outside, cut to a size, with its pictures in the folder of the world under new names.</summary>
    public static async Task<World> TakeAsync(World w, Dictionary<string, byte[]> pictures, string folder, CancellationToken ct)
    {
        Directory.CreateDirectory(folder); var names = new Dictionary<string, string>(); var used = (w.Sheets ?? []).Select(s => s?.Picture).Append(w.Thumb).OfType<string>().ToHashSet();
        foreach (var (name, bytes) in pictures.Where(p => used.Contains(p.Key))) { names[name] = $"{Store.New()}.{Kind(bytes)}"; await File.WriteAllBytesAsync(Path.Combine(folder, names[name]), bytes, ct); }
        static string Cut(string? s, int n) { s = (s ?? "").Trim(); return s.Length <= n ? s : s[..n]; }
        static string[] Few(string[]? all) => [.. (all ?? []).Take(40).Select(x => Cut(x, 160)).Where(x => x.Length > 0)];
        return new World
        {
            Id = w.Id, Name = Cut(w.Name, 160) is { Length: > 0 } n ? n : "Atlas", Text = Cut(w.Text, 6000) is { Length: > 0 } t ? t : null, Texts = Store.Other(w.Texts, 6000), Names = Store.Other(w.Names), Source = w.Source is { Length: > 0 and < 60 } ? w.Source : null, Category = w.Category is "fantasy" or "scifi" or "comics" or "adventure" or "real" ? w.Category : null,
            Thumb = w.Thumb != null ? names.GetValueOrDefault(w.Thumb) : null, Parts = w.Parts is { Count: > 0 } known ? [.. known.Take(200).Select(p => new Part(Cut(p?.Title, 200)))] : w.About?.Books is { Count: > 0 } told ? [.. told.Take(200).Select(b => new Part(Cut(Catalogue.Say(b?.Title, "en"), 200)))] : null,
            About = w.About is { } a ? new() { Authors = Few(a.Authors), Sagas = Few(a.Sagas), Books = [.. (a.Books ?? []).Take(200).Where(b => b != null)], Volumes = a.Volumes is { Count: > 0 } all ? [.. all.Take(100).Where(v => v != null && v.Holds(200)).Select(v => new Volume(Few(v.Names), v.From, v.To, v.Ends is { } ends && ends.Length == v.To - v.From + 1 && ends.All(x => x is > 0 and <= 1) && ends.Zip(ends.Skip(1)).All(x => x.First < x.Second) ? ends : null, v.Start is > 0 and < 1 ? v.Start : null, v.End is > 0 and < 1 ? v.End : null))] : null } : null,
            Sheets = [.. (w.Sheets ?? []).Take(40).Where(s => s != null).Select(s => Store.Clean(s) with { Picture = s.Picture != null ? names.GetValueOrDefault(s.Picture) : null })],
        };
    }
}

/// <summary>How large a picture is, from its first bytes: a page of them is laid out before any has come.</summary>
internal static class Sizes
{
    public static (int Width, int Height)? Of(ReadOnlySpan<byte> b)
    {
        static int Big(ReadOnlySpan<byte> s) => s.Length == 2 ? s[0] << 8 | s[1] : s[0] << 24 | s[1] << 16 | s[2] << 8 | s[3];
        static (int, int)? Good(int w, int h) => w > 0 && h > 0 ? (w, h) : null;
        switch (Pack.Kind(b))
        {
            case "png": return b.Length < 24 ? null : Good(Big(b[16..20]), Big(b[20..24]));
            case "gif": return Good(b[6] | b[7] << 8, b[8] | b[9] << 8);
            case "webp":
                if (b.Length < 30) return null;
                if (b[15] == 'X') return Good(1 + (b[24] | b[25] << 8 | b[26] << 16), 1 + (b[27] | b[28] << 8 | b[29] << 16));
                if (b[15] == 'L') { var v = (uint)(b[21] | b[22] << 8 | b[23] << 16 | b[24] << 24); return Good((int)(v & 0x3FFF) + 1, (int)(v >> 14 & 0x3FFF) + 1); }
                return Good((b[26] | b[27] << 8) & 0x3FFF, (b[28] | b[29] << 8) & 0x3FFF);
            case "jpg":
                // A photograph that was taken with the camera on its side says so: it is shown upright, and so is its size.
                var i = 2; var turned = false;
                while (i + 9 < b.Length)
                {
                    if (b[i] != 0xFF) { i++; continue; }
                    int mark = b[i + 1], size = Big(b.Slice(i + 2, 2)); if (mark is 0xFF) { i++; continue; }
                    if (mark is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC)) { int h = Big(b.Slice(i + 5, 2)), w = Big(b.Slice(i + 7, 2)); return turned ? Good(h, w) : Good(w, h); }
                    if (mark == 0xE1 && i + 4 + size < b.Length) turned |= Turned(b.Slice(i + 4, size - 2));
                    i += 2 + Math.Max(2, size);
                }
                return null;
            default: return null;
        }
    }
    private static bool Turned(ReadOnlySpan<byte> e)
    {
        if (e.Length < 26 || e[0] != 'E' || e[1] != 'x') return false; var t = e[6..]; var little = t[0] == 'I';
        int Two(ReadOnlySpan<byte> s) => little ? s[0] | s[1] << 8 : s[0] << 8 | s[1]; int at = little ? t[4] | t[5] << 8 : t[6] << 8 | t[7]; if (at + 2 > t.Length) return false;
        var n = Two(t.Slice(at, 2)); for (var k = 0; k < n && at + 14 + k * 12 <= t.Length; k++) { var x = t.Slice(at + 2 + k * 12, 12); if (Two(x) == 0x112) return Two(x[8..]) is >= 5 and <= 8; }
        return false;
    }
}
