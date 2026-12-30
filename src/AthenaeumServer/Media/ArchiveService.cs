using System.Collections.Concurrent;
using System.IO.Compression;
using System.Xml.Linq;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using SharpCompress.Archives;

namespace AthenaeumServer.Media;

public enum ArchiveType { Unknown, Zip, Rar, SevenZip }

public record ComicInfo(string? Series, string? Title, string? Number, string? Volume, string? Summary, string? Writer,
    string? Publisher, string? Genre, string? Tags, string? LanguageISO, int? Year, string? AgeRating, int? PageCount)
{
    public string? Artists { get; init; }
    /// <summary>The pages where a chapter begins, as readers mark them.</summary>
    public List<(int Page, string Title)> Marks { get; init; } = [];
    /// <summary>The day it came out, when all of it is written.</summary>
    public DateTime? Published { get; init; }
}

/// <summary>
/// Reads comic archives and image folders. ZIP pages are read straight from the archive, one entry
/// at a time, with no extraction. RAR and 7z (which may be solid) are extracted once into the page
/// cache on first read and served from disk after that.
/// </summary>
public class ArchiveService(AppOptions options, ILogger<ArchiveService> log)
{
    /// <summary>No page is that big: it is a file made to fill the memory.</summary>
    private const long LargestPage = 250_000_000;
    public static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp", ".avif", ".jxl" };

    private readonly ConcurrentDictionary<string, Lazy<Task>> _extracting = new();

    public static bool IsImageName(string name)
    {
        var file = name.Replace('\\', '/');
        var baseName = file[(file.LastIndexOf('/') + 1)..];
        if (baseName.StartsWith('.') || file.Contains("__MACOSX", StringComparison.OrdinalIgnoreCase)) return false;
        return ImageExtensions.Contains(Path.GetExtension(baseName));
    }

    public static string MimeFor(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".bmp" => "image/bmp",
        ".avif" => "image/avif",
        ".jxl" => "image/jxl",
        _ => "application/octet-stream",
    };

    /// <summary>Detects the real container type from magic bytes: many .cbr files are ZIPs and the reverse.</summary>
    public static ArchiveType Detect(string path)
    {
        Span<byte> head = stackalloc byte[8];
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1);
        var n = fs.Read(head);
        if (n >= 4 && head[0] == 'P' && head[1] == 'K') return ArchiveType.Zip;
        if (n >= 4 && head[0] == 'R' && head[1] == 'a' && head[2] == 'r' && head[3] == '!') return ArchiveType.Rar;
        if (n >= 6 && head[0] == '7' && head[1] == 'z' && head[2] == 0xBC && head[3] == 0xAF) return ArchiveType.SevenZip;
        return ArchiveType.Unknown;
    }

    /// <summary>Ordered page names for an archive.</summary>
    public List<string> ListArchivePages(string path, out ComicInfo? comicInfo)
    {
        comicInfo = null;
        if (DjvuBooks.Is(path)) return DjvuBooks.Pages(path);
        var type = Detect(path);
        var names = new List<string>();
        if (type == ArchiveType.Zip)
        {
            using var zip = ZipFile.OpenRead(path);
            foreach (var e in zip.Entries)
            {
                if (e.FullName.EndsWith("ComicInfo.xml", StringComparison.OrdinalIgnoreCase)) comicInfo = ParseComicInfo(e.Open());
                else if (e.Length > 0 && IsImageName(e.FullName)) names.Add(e.FullName);
            }
        }
        else
        {
            using var archive = ArchiveFactory.OpenArchive(path);
            foreach (var e in archive.Entries)
            {
                if (e.IsDirectory || e.Key == null) continue;
                if (e.Key.EndsWith("ComicInfo.xml", StringComparison.OrdinalIgnoreCase)) { using var s = e.OpenEntryStream(); comicInfo = ParseComicInfo(s); }
                else if (IsImageName(e.Key)) names.Add(e.Key);
            }
        }
        names.Sort(NaturalComparer.Instance);
        return names;
    }

    /// <summary>The chapters of a comic: those that its ComicInfo marks, or its folders when the pages are in several.</summary>
    public List<PdfChapter> Chapters(string path, IReadOnlyList<string> pages)
    {
        if (DjvuBooks.Is(path)) return DjvuBooks.Chapters(path);
        List<PdfChapter> all = [];
        try { ListArchivePages(path, out var info); if (info?.Marks is { Count: > 0 } m) all.AddRange(m.Where(x => x.Page < pages.Count).OrderBy(x => x.Page).Select(x => new PdfChapter(x.Title, x.Page, 0))); }
        catch (Exception ex) { log.LogWarning("No chapters in {Path}: {Message}", path, ex.Message); }
        if (all.Count > 0) return all;
        string? last = null;
        for (var i = 0; i < pages.Count; i++)
        {
            var parts = pages[i].Replace('\\', '/').Split('/'); var folder = parts.Length > 1 ? parts[^2] : "";
            if (folder != last && folder.Length > 0) all.Add(new(folder, i, 0));
            last = folder;
        }
        // One folder for the whole book is not a chapter.
        return all.Count > 1 ? all : [];
    }

    /// <summary>Ordered image files of a folder (one book made of loose images).</summary>
    public static List<string> ListFolderPages(string folder)
    {
        var names = Directory.EnumerateFiles(folder).Select(Path.GetFileName).Where(n => n != null && IsImageName(n!)).Select(n => n!).ToList();
        names.Sort(NaturalComparer.Instance);
        return names;
    }

    /// <summary>Picks the entry that should be used as the cover: an explicit cover file, else the first page.</summary>
    public static string? PickCoverEntry(IReadOnlyList<string> pages)
    {
        if (pages.Count == 0) return null;
        var explicitCover = pages.FirstOrDefault(p =>
        {
            var b = Path.GetFileNameWithoutExtension(p.Replace('\\', '/').Split('/')[^1]).ToLowerInvariant();
            return b is "cover" or "couverture" or "folder" or "front" || b.EndsWith("_cover") || b.EndsWith("-cover") || b.EndsWith(" cover");
        });
        return explicitCover ?? pages[0];
    }

    /// <summary>Reads one page of an item. Returns the image bytes and their MIME type.</summary>
    public async Task<(byte[] Data, string Mime)?> ReadPageAsync(Item item, int index, CancellationToken ct)
    {
        var pages = (item.Pages ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (index < 0 || index >= pages.Length) return null;
        var entry = pages[index];

        if (item.Format == ItemFormat.ImageFolder)
        {
            var file = Path.Combine(item.Path, entry);
            return File.Exists(file) ? (await File.ReadAllBytesAsync(file, ct), MimeFor(entry)) : null;
        }

        if (DjvuBooks.Is(item.Path))
        {
            var kept = Path.Combine(options.PageCacheDir, $"{item.Id}-{ImageService.KeyFor(item.Signature)[..8]}"); var drawn = Path.Combine(kept, $"{index:D5}.jpg");
            if (File.Exists(drawn)) return (await File.ReadAllBytesAsync(drawn, ct), "image/jpeg");
            if (await Task.Run(() => DjvuBooks.Page(item.Path, index), ct) is not { } picture) return null;
            Directory.CreateDirectory(kept); var part = $"{drawn}.{Guid.NewGuid().ToString("N")[..6]}"; await File.WriteAllBytesAsync(part, picture, CancellationToken.None); File.Move(part, drawn, true); return (picture, "image/jpeg");
        }
        var type = Detect(item.Path);
        if (type == ArchiveType.Zip)
        {
            using var zip = ZipFile.OpenRead(item.Path);
            var e = zip.GetEntry(entry);
            if (e == null || e.Length > LargestPage) return null;
            using var s = e.Open();
            using var ms = new MemoryStream((int)e.Length);
            await s.CopyToAsync(ms, ct);
            return (ms.ToArray(), MimeFor(entry));
        }

        var (dir, work) = Extract(item);
        var cached = Path.Combine(dir, $"{index:D5}{Path.GetExtension(entry)}");
        // The pages come out one after the other: this one does not wait for the last.
        while (!File.Exists(cached))
        {
            if (work.IsCompleted) { await work; break; }
            await Task.WhenAny(work, Task.Delay(50, ct));
            ct.ThrowIfCancellationRequested();
        }
        return File.Exists(cached) ? (await File.ReadAllBytesAsync(cached, ct), MimeFor(entry)) : null;
    }

    /// <summary>Reads a single entry without the page cache (used by the scanner for covers).</summary>
    public byte[]? ReadEntry(string path, string entry)
    {
        try
        {
            if (DjvuBooks.Is(path)) return DjvuBooks.Page(path, int.Parse(Path.GetFileNameWithoutExtension(entry), System.Globalization.CultureInfo.InvariantCulture) - 1);
            if (Detect(path) == ArchiveType.Zip)
            {
                using var zip = ZipFile.OpenRead(path);
                var e = zip.GetEntry(entry);
                if (e == null || e.Length > LargestPage) return null;
                using var s = e.Open();
                using var ms = new MemoryStream();
                s.CopyTo(ms);
                return ms.ToArray();
            }
            using var archive = ArchiveFactory.OpenArchive(path);
            var hit = archive.Entries.FirstOrDefault(x => x.Key == entry);
            if (hit == null || hit.Size > LargestPage) return null;
            using var es = hit.OpenEntryStream();
            using var ms2 = new MemoryStream();
            es.CopyTo(ms2);
            return ms2.ToArray();
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Could not read {Entry} from {Path}", entry, path);
            return null;
        }
    }

    /// <summary>
    /// RAR and 7z are taken out of their archive once, into the page cache. Started by the first page that is asked for and not tied to it:
    /// it used to stop and begin again each time a page was turned before it had arrived.
    /// </summary>
    private (string Dir, Task Work) Extract(Item item)
    {
        var dir = Path.Combine(options.PageCacheDir, $"{item.Id}-{ImageService.KeyFor(item.Signature)[..8]}");
        var done = Path.Combine(dir, ".complete");
        if (File.Exists(done))
        {
            try { Directory.SetLastWriteTimeUtc(dir, DateTime.UtcNow); } catch (IOException) { }
            return (dir, Task.CompletedTask);
        }
        var mine = new Lazy<Task>(() => Task.Run(() =>
        {
            if (File.Exists(done)) return;
            Directory.CreateDirectory(dir);
            var pages = (item.Pages ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var order = new Dictionary<string, int>();
            for (var i = 0; i < pages.Length; i++) order.TryAdd(pages[i], i);
            using var archive = ArchiveFactory.OpenArchive(item.Path);
            // Sequential reader: the only fast way through a solid RAR.
            using var reader = archive.ExtractAllEntries();
            while (reader.MoveToNextEntry())
            {
                var name = reader.Entry.Key;
                if (reader.Entry.IsDirectory || name == null || !order.TryGetValue(name, out var idx)) continue;
                var target = Path.Combine(dir, $"{idx:D5}{Path.GetExtension(name)}");
                if (File.Exists(target)) continue;
                // Under another name until it is whole: a reader is waiting for it.
                using (var fs = File.Create(target + ".part")) reader.WriteEntryTo(fs);
                File.Move(target + ".part", target, true);
            }
            File.WriteAllText(done, DateTime.UtcNow.ToString("O"));
        }));
        var one = _extracting.GetOrAdd(dir, mine);
        if (one == mine) _ = one.Value.ContinueWith(_ => _extracting.TryRemove(new(dir, mine)), TaskScheduler.Default);
        return (dir, one.Value);
    }

    /// <summary>
    /// Removes the pages of the books read longest ago until the cache fits the configured size: the archives taken out, and the pages drawn
    /// for a screen ("resized") or from a PDF ("pdf"), one folder a book in each.
    /// </summary>
    public void TrimPageCache(long maxBytes)
    {
        var top = new DirectoryInfo(options.PageCacheDir);
        if (!top.Exists) return;
        var kinds = new[] { "resized", "pdf" };
        var dirs = top.GetDirectories().Where(d => !kinds.Contains(d.Name)).Concat(kinds.Select(k => new DirectoryInfo(Path.Combine(top.FullName, k))).Where(d => d.Exists).SelectMany(d => d.GetDirectories()))
            .Select(d => (d, size: d.EnumerateFiles().Sum(f => f.Length))).OrderBy(x => x.d.LastWriteTimeUtc).ToList();
        var total = dirs.Sum(x => x.size);
        foreach (var (d, size) in dirs)
        {
            if (total <= maxBytes) break;
            try { d.Delete(true); total -= size; } catch { /* in use: try next time */ }
        }
    }

    private static ComicInfo? ParseComicInfo(Stream s)
    {
        try
        {
            var x = Xml.Load(s).Root;
            if (x == null) return null;
            string? V(string n) => x.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(n, StringComparison.OrdinalIgnoreCase))?.Value?.Trim() is { Length: > 0 } v ? v : null;
            int? I(string n) => int.TryParse(V(n), out var i) ? i : null;
            return new ComicInfo(V("Series"), V("Title"), V("Number"), V("Volume"), V("Summary"), V("Writer"), V("Publisher"),
                V("Genre"), V("Tags"), V("LanguageISO"), I("Year"), V("AgeRating"), I("PageCount"))
            {
                Published = I("Year") is > 1800 and < 2200 and var y && I("Month") is >= 1 and <= 12 and var m && I("Day") is >= 1 and var d && d <= DateTime.DaysInMonth(y, m) ? new DateTime(y, m, d, 0, 0, 0, DateTimeKind.Utc) : null,
                // Letters and cover are not named: a volume would have ten artists.
                Artists = string.Join(", ", new[] { V("Penciller"), V("Inker"), V("Colorist") }.OfType<string>().SelectMany(v => v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    .Distinct(StringComparer.OrdinalIgnoreCase).Take(6)) is { Length: > 0 } drawn ? drawn : V("CoverArtist"),
                Marks = x.Descendants().Where(e => e.Name.LocalName == "Page" && !string.IsNullOrWhiteSpace((string?)e.Attribute("Bookmark")) && int.TryParse((string?)e.Attribute("Image"), out var n) && n >= 0)
                    .Select(e => (int.Parse((string)e.Attribute("Image")!), ((string)e.Attribute("Bookmark")!).Trim())).Take(2000).ToList(),
            };
        }
        catch { return null; }
    }
}
