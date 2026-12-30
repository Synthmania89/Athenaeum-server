using System.IO.Compression;
using System.Xml.Linq;

namespace AthenaeumServer.Media;

public record EpubInfo(string? Title, List<string> Authors, string? Summary, string? Publisher, string? Language, int? Year,
    string? Isbn, List<string> Subjects, string? Series, double? SeriesIndex, string? CoverEntry, int SpineCount)
{
    public List<string> Artists { get; init; } = [];
}

/// <summary>Reads EPUB metadata and the cover straight from the OPF package document.</summary>
public static class EpubService
{
    private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";

    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".xhtml"] = "application/xhtml+xml", [".html"] = "application/xhtml+xml", [".htm"] = "application/xhtml+xml", [".xml"] = "application/xml", [".opf"] = "application/oebps-package+xml", [".ncx"] = "application/x-dtbncx+xml",
        [".css"] = "text/css", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".png"] = "image/png", [".gif"] = "image/gif", [".webp"] = "image/webp", [".svg"] = "image/svg+xml", [".avif"] = "image/avif",
        [".ttf"] = "font/ttf", [".otf"] = "font/otf", [".woff"] = "font/woff", [".woff2"] = "font/woff2", [".mp3"] = "audio/mpeg", [".m4a"] = "audio/mp4", [".mp4"] = "video/mp4", [".smil"] = "application/smil+xml",
    };

    /// <summary>Why a book cannot be opened: "missing", "locked" (no right to read it, or in use), "damaged", "protected" (sold with a lock), or null when it can.</summary>
    public static string? Problem(string book)
    {
        if (!File.Exists(book)) return "missing";
        try
        {
            book = OtherBooks.Real(book);
            using var stream = new FileStream(book, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            // Fonts are often scrambled in books that are not protected: only a licence, or an encrypted text, says that a book is.
            if (zip.GetEntry("META-INF/rights.xml") != null || zip.GetEntry("META-INF/license.lcpl") != null) return "protected";
            if (zip.GetEntry("META-INF/encryption.xml") is { } lockFile)
            {
                using var s = lockFile.Open();
                if (Xml.Load(s).Descendants().Any(e => e.Name.LocalName == "CipherReference" && ((string?)e.Attribute("URI"))?.Split('?')[0] is { } uri && Path.GetExtension(uri).ToLowerInvariant() is ".xhtml" or ".html" or ".htm")) return "protected";
            }
            return zip.Entries.Any(e => e.FullName.EndsWith(".opf", StringComparison.OrdinalIgnoreCase)) ? null : "damaged";
        }
        catch (InvalidDataException ex) { return ex.Message == "protected" ? "protected" : "damaged"; }
        catch (System.Xml.XmlException) { return null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return "locked"; }
    }

    /// <summary>
    /// One file of the book. Names are compared as they are written, then without regard to capitals, escapes or slashes: many books point
    /// to "Text/Chapter%201.xhtml" and hold "text\\Chapter 1.xhtml". Null: not in the book.
    /// </summary>
    public static async Task<(byte[] Data, string Mime)?> FileAsync(string book, string name, CancellationToken ct)
    {
        static string Plain(string s) => Uri.UnescapeDataString(s).Replace('\\', '/').TrimStart('/').ToLowerInvariant();
        try
        {
            book = await Task.Run(() => OtherBooks.Real(book), ct);
            await using var stream = new FileStream(book, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536, FileOptions.Asynchronous | FileOptions.RandomAccess);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            var entry = zip.GetEntry(name) ?? zip.Entries.FirstOrDefault(e => Plain(e.FullName) == Plain(name));
            // A book without its first file, which only says where the contents are: they are found anyway.
            if (entry == null && name == "META-INF/container.xml" && zip.Entries.FirstOrDefault(e => e.FullName.EndsWith(".opf", StringComparison.OrdinalIgnoreCase)) is { } opf)
                return (System.Text.Encoding.UTF8.GetBytes($"<container xmlns=\"urn:oasis:names:tc:opendocument:xmlns:container\" version=\"1.0\"><rootfiles><rootfile full-path=\"{System.Security.SecurityElement.Escape(opf.FullName.Replace('\\', '/'))}\" media-type=\"application/oebps-package+xml\"/></rootfiles></container>"), "application/xml");
            // Asked for by the reader for every book, and hardly ever there.
            if (entry == null && name == "META-INF/com.apple.ibooks.display-options.xml") return ("<display_options/>"u8.ToArray(), "application/xml");
            if (entry == null || entry.Length > 200_000_000) return null;
            await using var s = entry.Open();
            using var ms = new MemoryStream((int)entry.Length);
            await s.CopyToAsync(ms, ct);
            var mime = Types.GetValueOrDefault(Path.GetExtension(entry.FullName), "application/octet-stream");
            return (mime.Contains("xml") && !mime.StartsWith("image/") ? Xml.Usual(ms.ToArray()) : ms.ToArray(), mime);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException) { return null; }
    }

    public static EpubInfo? Read(string path)
    {
        path = OtherBooks.Real(path);
        using var zip = ZipFile.OpenRead(path);
        var container = zip.GetEntry("META-INF/container.xml");
        if (container == null) return null;
        string? opfPath;
        using (var cs = container.Open())
        {
            var cx = Xml.Load(cs);
            opfPath = cx.Descendants().FirstOrDefault(e => e.Name.LocalName == "rootfile")?.Attribute("full-path")?.Value;
        }
        if (opfPath == null) return null;
        var opfEntry = zip.GetEntry(opfPath);
        if (opfEntry == null) return null;

        XDocument opf;
        using (var os = opfEntry.Open()) opf = Xml.Load(os);
        var root = opf.Root!;
        var meta = root.Elements().FirstOrDefault(e => e.Name.LocalName == "metadata");
        var manifest = root.Elements().FirstOrDefault(e => e.Name.LocalName == "manifest");
        var spine = root.Elements().FirstOrDefault(e => e.Name.LocalName == "spine");
        if (meta == null) return null;

        string? Dcv(string n) => meta.Elements(Dc + n).Select(e => e.Value.Trim()).FirstOrDefault(v => v.Length > 0);
        var metas = meta.Elements().Where(e => e.Name.LocalName == "meta").ToList();
        string? MetaName(string n) => metas.FirstOrDefault(m => (string?)m.Attribute("name") == n)?.Attribute("content")?.Value;

        var title = Dcv("title");
        var authors = Scanning.Opf.Authors(meta);
        var summary = Dcv("description");
        summary = Metadata.ProviderBase.Plain(summary);
        var year = Scanning.Opf.Year(Dcv("date"));
        var isbn = meta.Elements(Dc + "identifier").Select(e => e.Value.Trim())
            .Select(v => v.Replace("urn:isbn:", "", StringComparison.OrdinalIgnoreCase).Replace("-", ""))
            .FirstOrDefault(v => v.Length is 10 or 13 && v.All(c => char.IsDigit(c) || c == 'X'));
        var subjects = meta.Elements(Dc + "subject").Select(e => e.Value.Trim()).Where(v => v.Length > 0).Distinct().ToList();

        // The series in the OPF, then the EPUB 3 collection.
        var series = MetaName("calibre:series");
        double? seriesIndex = double.TryParse(MetaName("calibre:series_index"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var si) ? si : null;
        if (series == null)
        {
            var coll = metas.FirstOrDefault(m => (string?)m.Attribute("property") == "belongs-to-collection");
            if (coll != null)
            {
                series = coll.Value.Trim();
                var id = (string?)coll.Attribute("id");
                var pos = metas.FirstOrDefault(m => (string?)m.Attribute("property") == "group-position" && (string?)m.Attribute("refines") == "#" + id);
                if (pos != null && double.TryParse(pos.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var gp)) seriesIndex = gp;
            }
        }

        string? coverEntry = null;
        var baseDir = opfPath.Contains('/') ? opfPath[..(opfPath.LastIndexOf('/') + 1)] : "";
        if (manifest != null)
        {
            var items = manifest.Elements().Where(e => e.Name.LocalName == "item").ToList();
            var cover = items.FirstOrDefault(i => ((string?)i.Attribute("properties"))?.Split(' ').Contains("cover-image") == true);
            if (cover == null && MetaName("cover") is { } coverId) cover = items.FirstOrDefault(i => (string?)i.Attribute("id") == coverId);
            cover ??= items.FirstOrDefault(i => ((string?)i.Attribute("media-type"))?.StartsWith("image/") == true &&
                (((string?)i.Attribute("id"))?.Contains("cover", StringComparison.OrdinalIgnoreCase) == true || ((string?)i.Attribute("href"))?.Contains("cover", StringComparison.OrdinalIgnoreCase) == true));
            var href = (string?)cover?.Attribute("href");
            if (href != null) coverEntry = NormalizePath(baseDir + Uri.UnescapeDataString(href));
        }

        coverEntry ??= FirstPicture(zip, manifest, spine, baseDir);

        var spineCount = spine?.Elements().Count(e => e.Name.LocalName == "itemref") ?? 0;
        return new EpubInfo(title, authors, summary, Dcv("publisher"), Dcv("language"), year, isbn, subjects, series, seriesIndex, coverEntry, spineCount) { Artists = Scanning.Opf.Artists(meta) };
    }

    private static readonly System.Text.RegularExpressions.Regex Picture = new(@"<(?:img|image)\b[^>]*?\b(?:src|href)\s*=\s*[""']([^""'#?]+\.(?:jpe?g|png|webp|gif))[""']", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>A book that names no cover often opens on it: a picture in the shape of one, alone on one of its first three pages.</summary>
    private static string? FirstPicture(ZipArchive zip, XElement? manifest, XElement? spine, string baseDir)
    {
        if (manifest == null || spine == null) return null;
        var hrefs = manifest.Elements().Where(e => e.Name.LocalName == "item").GroupBy(e => (string?)e.Attribute("id") ?? "").ToDictionary(g => g.Key, g => (string?)g.First().Attribute("href"));
        foreach (var id in spine.Elements().Where(e => e.Name.LocalName == "itemref").Select(e => (string?)e.Attribute("idref") ?? "").Take(3))
        {
            if (hrefs.GetValueOrDefault(id) is not { } href) continue;
            var page = NormalizePath(baseDir + Uri.UnescapeDataString(href));
            if (zip.GetEntry(page) is not { Length: < 400_000 } entry) continue;
            string html;
            using (var r = new StreamReader(entry.Open())) html = r.ReadToEnd();
            var found = Picture.Matches(html);
            // A page with several pictures, or with a text, is not a cover.
            if (found.Count != 1 || Metadata.ProviderBase.Plain(System.Text.RegularExpressions.Regex.Replace(html, @"<head\b.*?</head>", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Singleline)) is { Length: > 200 }) continue;
            var file = NormalizePath((page.Contains('/') ? page[..(page.LastIndexOf('/') + 1)] : "") + Uri.UnescapeDataString(found[0].Groups[1].Value));
            if (zip.GetEntry(file) is { } picture && Size(picture) is var (w, h) && w >= 300 && h >= 400 && w / (double)h is > .5 and < .95) return file;
        }
        return null;
    }

    /// <summary>The pictures inside a book that are large enough to be shown, in the order of the file.</summary>
    public static List<Metadata.InsidePicture> Pictures(string book)
    {
        try
        {
            using var zip = ZipFile.OpenRead(OtherBooks.Real(book));
            var list = new List<Metadata.InsidePicture>();
            foreach (var e in zip.Entries.Where(e => Path.GetExtension(e.FullName).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp" or ".gif"))
            {
                if (Size(e) is var (w, h) && w >= 200 && h >= 200) list.Add(new(e.FullName, w, h));
                if (list.Count == 600) break;
            }
            return list;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { return []; }
    }

    private static (int Width, int Height)? Size(ZipArchiveEntry e)
    {
        if (e.Length is 0 or > 60_000_000) return null;
        using var ms = new MemoryStream((int)e.Length);
        using (var s = e.Open()) s.CopyTo(ms);
        ms.Position = 0;
        return ImageService.SizeOf(ms);
    }

    public static byte[]? ReadEntry(string path, string entry)
    {
        using var zip = ZipFile.OpenRead(OtherBooks.Real(path));
        var e = zip.GetEntry(entry) ?? zip.Entries.FirstOrDefault(x => x.FullName.Equals(entry, StringComparison.OrdinalIgnoreCase));
        if (e == null) return null;
        using var s = e.Open();
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    private static string NormalizePath(string p)
    {
        var parts = new List<string>();
        foreach (var seg in p.Split('/'))
        {
            if (seg == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
            else if (seg is not ("." or "")) parts.Add(seg);
        }
        return string.Join('/', parts);
    }
}
