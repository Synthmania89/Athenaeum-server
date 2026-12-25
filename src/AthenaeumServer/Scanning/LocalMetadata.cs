using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;

namespace AthenaeumServer.Scanning;

public record LocalMeta
{
    public string? Title { get; init; }
    public string? Subtitle { get; init; }
    public List<string> Authors { get; init; } = [];
    public List<string> Artists { get; init; } = [];
    public List<string> Narrators { get; init; } = [];
    public string? Series { get; init; }
    public double? SeriesIndex { get; init; }
    public List<string> Genres { get; init; } = [];
    public List<string> Tags { get; init; } = [];
    public int? Year { get; init; }
    public string? Publisher { get; init; }
    public string? Description { get; init; }
    public string? Isbn { get; init; }
    public string? Asin { get; init; }
    public string? Language { get; init; }
    public List<(string Title, double Start, double End)> Chapters { get; init; } = [];
}

/// <summary>
/// Reads metadata files that sit next to the media: metadata.json and
/// metadata.opf. Both are common in existing collections.
/// </summary>
public static class LocalMetadata
{
    public static LocalMeta? ReadFolder(string folder)
    {
        var json = Path.Combine(folder, "metadata.json");
        if (File.Exists(json)) { var m = ReadAbsJson(json); if (m != null) return m; }
        var opf = Path.Combine(folder, "metadata.opf");
        if (File.Exists(opf)) return ReadOpf(opf);
        return null;
    }

    public static LocalMeta? ReadAbsJson(string path)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var r = doc.RootElement;
            // Some keep the book's fields at the root; others nest them in "metadata".
            if (r.TryGetProperty("metadata", out var nested) && nested.ValueKind == JsonValueKind.Object) r = nested;

            string? S(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString()) ? v.GetString()!.Trim() : null;
            List<string> L(string n)
            {
                if (!r.TryGetProperty(n, out var v)) return [];
                if (v.ValueKind == JsonValueKind.String) return string.IsNullOrWhiteSpace(v.GetString()) ? [] : [v.GetString()!.Trim()];
                if (v.ValueKind != JsonValueKind.Array) return [];
                return v.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.String ? e.GetString() : e.TryGetProperty("name", out var nm) ? nm.GetString() : null)
                    .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()).ToList();
            }

            string? series = null; double? seq = null;
            var seriesList = L("series");
            if (seriesList.Count > 0)
            {
                var s0 = seriesList[0];
                var hash = s0.LastIndexOf(" #", StringComparison.Ordinal);
                if (hash > 0 && double.TryParse(s0[(hash + 2)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var q)) { series = s0[..hash].Trim(); seq = q; }
                else series = s0;
            }
            if (r.TryGetProperty("series", out var sArr) && sArr.ValueKind == JsonValueKind.Array && sArr.GetArrayLength() > 0 && sArr[0].ValueKind == JsonValueKind.Object)
            {
                var o = sArr[0];
                if (o.TryGetProperty("sequence", out var sq) && double.TryParse(sq.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var q2)) seq = q2;
            }

            var yearText = S("publishedYear") ?? S("publishedDate");
            var year = Opf.Year(yearText);

            var chapters = new List<(string, double, double)>();
            if (doc.RootElement.TryGetProperty("chapters", out var ch) && ch.ValueKind == JsonValueKind.Array)
                foreach (var c in ch.EnumerateArray())
                {
                    var t = c.TryGetProperty("title", out var tt) ? tt.GetString() ?? "" : "";
                    var st = c.TryGetProperty("start", out var s1) && s1.TryGetDouble(out var a) ? a : 0;
                    var en = c.TryGetProperty("end", out var e1) && e1.TryGetDouble(out var b) ? b : 0;
                    chapters.Add((t, st, en));
                }

            return new LocalMeta
            {
                Title = S("title"), Subtitle = S("subtitle"), Authors = L("authors"), Artists = L("artists"), Narrators = L("narrators"),
                Series = series, SeriesIndex = seq, Genres = L("genres"), Tags = L("tags"), Year = year,
                Publisher = S("publisher"), Description = Metadata.ProviderBase.Plain(S("description")), Isbn = S("isbn"), Asin = S("asin"), Language = S("language"),
                Chapters = chapters,
            };
        }
        catch { return null; }
    }

    public static LocalMeta? ReadOpf(string path)
    {
        try
        {
            var x = Media.Xml.Load(path);
            XNamespace dc = "http://purl.org/dc/elements/1.1/";
            var meta = x.Descendants().FirstOrDefault(e => e.Name.LocalName == "metadata");
            if (meta == null) return null;
            string? D(string n) => meta.Elements(dc + n).Select(e => e.Value.Trim()).FirstOrDefault(v => v.Length > 0);
            List<string> Ds(string n) => meta.Elements(dc + n).Select(e => e.Value.Trim()).Where(v => v.Length > 0).Distinct().ToList();
            string? M(string n) => meta.Elements().FirstOrDefault(e => e.Name.LocalName == "meta" && (string?)e.Attribute("name") == n)?.Attribute("content")?.Value;
            var year = Opf.Year(D("date"));
            var desc = Metadata.ProviderBase.Plain(D("description"));
            if (desc != null) desc = System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(desc, "<[^>]+>", " ")).Trim();
            return new LocalMeta
            {
                Title = D("title"), Authors = Opf.Authors(meta), Artists = Opf.Artists(meta), Description = desc, Publisher = D("publisher"), Language = D("language"),
                Year = year, Genres = Ds("subject"), Series = M("calibre:series"),
                SeriesIndex = double.TryParse(M("calibre:series_index"), NumberStyles.Float, CultureInfo.InvariantCulture, out var si) ? si : null,
            };
        }
        catch { return null; }
    }
}

/// <summary>
/// The people of a package document. "creator" and "contributor" may say what they did, with the codes of the Library of Congress: "ill" drew it,
/// "nrt" reads it, "trl" translated it. In EPUB 2 it is an attribute, in EPUB 3 another element that points to the first.
/// </summary>
public static class Opf
{
    /// <summary>The year of a date. Calibre writes 0101-01-01 when nobody knows it.</summary>
    public static int? Year(string? date) => date is { Length: >= 4 } && int.TryParse(date[..4], out var y) && y is not (0 or 101) ? y : null;

    private static readonly string[] Writers = ["", "aut", "aqt", "cre", "edt", "com", "lyr", "aui"], Drawers = ["ill", "art", "clr", "cov", "pht", "drm", "penciller", "inker"];
    private static List<(string Name, string Role)> People(XElement meta, string element)
    {
        var refined = meta.Elements().Where(e => e.Name.LocalName == "meta" && (string?)e.Attribute("property") == "role" && e.Attribute("refines") != null)
            .GroupBy(e => ((string)e.Attribute("refines")!).TrimStart('#')).ToDictionary(g => g.Key, g => g.First().Value.Trim().ToLowerInvariant());
        return meta.Elements().Where(e => e.Name.LocalName == element && e.Name.NamespaceName == "http://purl.org/dc/elements/1.1/" && e.Value.Trim().Length > 0)
            .Select(e => (e.Value.Trim(), (e.Attributes().FirstOrDefault(a => a.Name.LocalName == "role")?.Value.Trim().ToLowerInvariant() ?? refined.GetValueOrDefault((string?)e.Attribute("id") ?? "-")) ?? "")).ToList();
    }
    public static List<string> Authors(XElement meta)
    {
        var all = People(meta, "creator");
        var writers = all.Where(p => Writers.Contains(p.Role)).Select(p => p.Name).Distinct().ToList();
        // Nobody wrote it: a picture book by its illustrator, or a role that nobody knows.
        return writers.Count > 0 ? writers : all.Where(p => !Drawers.Contains(p.Role) && p.Role is not ("nrt" or "trl")).Select(p => p.Name).Distinct().ToList();
    }
    public static List<string> Artists(XElement meta) => People(meta, "creator").Concat(People(meta, "contributor")).Where(p => Drawers.Contains(p.Role)).Select(p => p.Name).Distinct().ToList();
}
