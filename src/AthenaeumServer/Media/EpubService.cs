using System.IO.Compression;
using System.Xml.Linq;

namespace AthenaeumServer.Media;

public record EpubInfo(string? Title, List<string> Authors, string? Summary, string? Publisher, string? Language, int? Year,
    string? Isbn, List<string> Subjects, string? Series, double? SeriesIndex, string? CoverEntry, int SpineCount);

/// <summary>Reads EPUB metadata and the cover straight from the OPF package document.</summary>
public static class EpubService
{
    private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";

    public static EpubInfo? Read(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var container = zip.GetEntry("META-INF/container.xml");
        if (container == null) return null;
        string? opfPath;
        using (var cs = container.Open())
        {
            var cx = XDocument.Load(cs);
            opfPath = cx.Descendants().FirstOrDefault(e => e.Name.LocalName == "rootfile")?.Attribute("full-path")?.Value;
        }
        if (opfPath == null) return null;
        var opfEntry = zip.GetEntry(opfPath);
        if (opfEntry == null) return null;

        XDocument opf;
        using (var os = opfEntry.Open()) opf = XDocument.Load(os);
        var root = opf.Root!;
        var meta = root.Elements().FirstOrDefault(e => e.Name.LocalName == "metadata");
        var manifest = root.Elements().FirstOrDefault(e => e.Name.LocalName == "manifest");
        var spine = root.Elements().FirstOrDefault(e => e.Name.LocalName == "spine");
        if (meta == null) return null;

        string? Dcv(string n) => meta.Elements(Dc + n).Select(e => e.Value.Trim()).FirstOrDefault(v => v.Length > 0);
        var metas = meta.Elements().Where(e => e.Name.LocalName == "meta").ToList();
        string? MetaName(string n) => metas.FirstOrDefault(m => (string?)m.Attribute("name") == n)?.Attribute("content")?.Value;

        var title = Dcv("title");
        var authors = meta.Elements(Dc + "creator").Select(e => e.Value.Trim()).Where(v => v.Length > 0).Distinct().ToList();
        var summary = Dcv("description");
        summary = Metadata.ProviderBase.Plain(summary);
        int? year = null;
        var date = Dcv("date");
        if (date != null && date.Length >= 4 && int.TryParse(date[..4], out var y)) year = y;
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

        var spineCount = spine?.Elements().Count(e => e.Name.LocalName == "itemref") ?? 0;
        return new EpubInfo(title, authors, summary, Dcv("publisher"), Dcv("language"), year, isbn, subjects, series, seriesIndex, coverEntry, spineCount);
    }

    public static byte[]? ReadEntry(string path, string entry)
    {
        using var zip = ZipFile.OpenRead(path);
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
