using System.Collections.Concurrent;
using System.IO.Compression;
using System.Xml.Linq;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using SharpCompress.Archives;

namespace AthenaeumServer.Media;

public enum ArchiveType { Unknown, Zip, Rar, SevenZip }

public record ComicInfo(string? Series, string? Title, string? Number, string? Volume, string? Summary, string? Writer,
    string? Publisher, string? Genre, string? Tags, string? LanguageISO, int? Year, string? AgeRating, int? PageCount);

/// <summary>
/// Reads comic archives and image folders. ZIP pages are read straight from the archive, one entry
/// at a time, with no extraction. RAR and 7z (which may be solid) are extracted once into the page
/// cache on first read and served from disk after that.
/// </summary>
public class ArchiveService(AppOptions options, ILogger<ArchiveService> log)
{
    public static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp", ".avif", ".jxl" };

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _extractLocks = new();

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

        var type = Detect(item.Path);
        if (type == ArchiveType.Zip)
        {
            using var zip = ZipFile.OpenRead(item.Path);
            var e = zip.GetEntry(entry);
            if (e == null) return null;
            using var s = e.Open();
            using var ms = new MemoryStream((int)Math.Min(e.Length, int.MaxValue));
            await s.CopyToAsync(ms, ct);
            return (ms.ToArray(), MimeFor(entry));
        }

        var dir = await EnsureExtractedAsync(item, ct);
        var cached = Path.Combine(dir, $"{index:D5}{Path.GetExtension(entry)}");
        return File.Exists(cached) ? (await File.ReadAllBytesAsync(cached, ct), MimeFor(entry)) : null;
    }

    /// <summary>Reads a single entry without the page cache (used by the scanner for covers).</summary>
    public byte[]? ReadEntry(string path, string entry)
    {
        try
        {
            if (Detect(path) == ArchiveType.Zip)
            {
                using var zip = ZipFile.OpenRead(path);
                var e = zip.GetEntry(entry);
                if (e == null) return null;
                using var s = e.Open();
                using var ms = new MemoryStream();
                s.CopyTo(ms);
                return ms.ToArray();
            }
            using var archive = ArchiveFactory.OpenArchive(path);
            var hit = archive.Entries.FirstOrDefault(x => x.Key == entry);
            if (hit == null) return null;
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

    private async Task<string> EnsureExtractedAsync(Item item, CancellationToken ct)
    {
        var dir = Path.Combine(options.PageCacheDir, $"{item.Id}-{ImageService.KeyFor(item.Signature)[..8]}");
        var done = Path.Combine(dir, ".complete");
        if (File.Exists(done)) { Directory.SetLastWriteTimeUtc(dir, DateTime.UtcNow); return dir; }

        var gate = _extractLocks.GetOrAdd(dir, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            if (File.Exists(done)) return dir;
            Directory.CreateDirectory(dir);
            var pages = (item.Pages ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var order = pages.Select((p, i) => (p, i)).ToDictionary(x => x.p, x => x.i);
            await Task.Run(() =>
            {
                using var archive = ArchiveFactory.OpenArchive(item.Path);
                // Sequential reader: the only fast way through a solid RAR.
                using var reader = archive.ExtractAllEntries();
                while (reader.MoveToNextEntry())
                {
                    ct.ThrowIfCancellationRequested();
                    var key = reader.Entry.Key;
                    if (reader.Entry.IsDirectory || key == null || !order.TryGetValue(key, out var idx)) continue;
                    using var fs = File.Create(Path.Combine(dir, $"{idx:D5}{Path.GetExtension(key)}"));
                    reader.WriteEntryTo(fs);
                }
            }, ct);
            await File.WriteAllTextAsync(done, DateTime.UtcNow.ToString("O"), ct);
            return dir;
        }
        finally { gate.Release(); }
    }

    /// <summary>Removes the oldest extracted folders until the cache fits the configured size.</summary>
    public void TrimPageCache(long maxBytes)
    {
        if (!Directory.Exists(options.PageCacheDir)) return;
        var dirs = new DirectoryInfo(options.PageCacheDir).GetDirectories()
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
            var x = XDocument.Load(s).Root;
            if (x == null) return null;
            string? V(string n) => x.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(n, StringComparison.OrdinalIgnoreCase))?.Value?.Trim() is { Length: > 0 } v ? v : null;
            int? I(string n) => int.TryParse(V(n), out var i) ? i : null;
            return new ComicInfo(V("Series"), V("Title"), V("Number"), V("Volume"), V("Summary"), V("Writer"), V("Publisher"),
                V("Genre"), V("Tags"), V("LanguageISO"), I("Year"), V("AgeRating"), I("PageCount"));
        }
        catch { return null; }
    }
}
