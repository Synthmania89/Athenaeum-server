using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace AthenaeumServer.Media;

/// <summary>
/// Books of text that are not EPUB: MOBI, AZW, AZW3, KEPUB, FB2, TXT. The file stays as it is; an EPUB is made of it once, in the cache, and that is what is read, here and in the apps.
/// One that is sold with a lock is refused.
/// </summary>
public static partial class OtherBooks
{
    /// <summary>The best first: when a folder has the same book in several formats, only one is taken.</summary>
    public static readonly string[] Ways = [".epub", ".kepub", ".azw3", ".mobi", ".azw", ".prc", ".fb2", ".fbz", ".txt"];
    /// <summary>Set when the server starts.</summary>
    public static string Folder { get; set; } = Path.Combine(Path.GetTempPath(), "athenaeum-books");
    private static readonly ConcurrentDictionary<string, Lazy<string>> Making = new(); private static readonly ConcurrentDictionary<string, string> Failed = new();

    public static bool Is(string path) => Ways.Contains(Way(path));
    public static string Way(string path) => path.EndsWith(".fb2.zip", StringComparison.OrdinalIgnoreCase) ? ".fbz" : Path.GetExtension(path).ToLowerInvariant();
    /// <summary>An EPUB as it is.</summary>
    public static bool Straight(string path) => Way(path) is ".epub" or ".kepub";

    /// <summary>The file to read. Throws <see cref="InvalidDataException"/>, with "protected" or "damaged", when nothing can be made of it.</summary>
    public static string Real(string path)
    {
        if (Straight(path) || !Is(path)) return path;
        var f = new FileInfo(path); if (!f.Exists) throw new FileNotFoundException(path);
        var key = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"3|{f.FullName}|{f.Length}|{f.LastWriteTimeUtc.Ticks}")))[..32];
        if (Failed.TryGetValue(key, out var why)) throw new InvalidDataException(why);
        var made = Path.Combine(Folder, key[..2], key + ".epub");
        if (File.Exists(made)) { if (File.GetLastWriteTimeUtc(made) < DateTime.UtcNow.AddDays(-1)) try { File.SetLastWriteTimeUtc(made, DateTime.UtcNow); } catch (IOException) { } return made; }
        try { return Making.GetOrAdd(key, _ => new(() => Make(path, made))).Value; }
        catch (InvalidDataException ex) { if (Failed.Count > 5000) Failed.Clear(); Failed[key] = ex.Message; throw; }
        finally { Making.TryRemove(key, out _); }
    }

    private static string Make(string path, string made)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(made)!); var part = made + "." + Guid.NewGuid().ToString("N")[..6];
        try
        {
            switch (Way(path))
            {
                case ".fb2" or ".fbz": Fiction(path, part); break;
                case ".txt": Plain(path, part); break;
                default: Kindle(path, part); break;
            }
            if (EpubService.Problem(part) is { } wrong) throw new InvalidDataException(wrong);
            File.Move(part, made, true); return made;
        }
        catch (InvalidDataException) { throw; }
        catch (Exception ex) when (ex is not (IOException or UnauthorizedAccessException or OutOfMemoryException)) { throw new InvalidDataException("damaged", ex); }
        finally { if (File.Exists(part)) File.Delete(part); }
    }

    /// <summary>Those nobody opened for two months are made again if they are asked for.</summary>
    public static void Trim() { try { if (Directory.Exists(Folder)) foreach (var f in Directory.EnumerateFiles(Folder, "*.epub", SearchOption.AllDirectories)) if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-60)) File.Delete(f); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }

    // ================================================================== Kindle

    private static void Kindle(string path, string to)
    {
        // The lock is written in the first record of the text.
        using (var r = new BinaryReader(File.OpenRead(path)))
        {
            var head = r.ReadBytes(86); if (head.Length < 86 || Encoding.ASCII.GetString(head, 60, 8) is not ("BOOKMOBI" or "TEXtREAd")) throw new InvalidDataException("damaged");
            var first = (head[78] << 24) | (head[79] << 16) | (head[80] << 8) | head[81]; r.BaseStream.Position = first; var zero = r.ReadBytes(16); if (zero.Length == 16 && (zero[12] << 8 | zero[13]) != 0) throw new InvalidDataException("protected");
        }
        using var book = OfficeIMO.Mobi.MobiDocument.Load(path, new OfficeIMO.Mobi.MobiLoadOptions { MaxInputBytes = 600_000_000 });
        book.ToEpub(new OfficeIMO.Epub.EpubConversionOptions()).Save(to);
    }

    // ================================================================== FictionBook

    private static void Fiction(string path, string to)
    {
        XDocument doc;
        if (Way(path) == ".fbz") { using var zip = ZipFile.OpenRead(path); var e = zip.Entries.FirstOrDefault(x => x.FullName.EndsWith(".fb2", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException("damaged"); if (e.Length > 300_000_000) throw new InvalidDataException("damaged"); using var s = e.Open(); doc = Xml.Load(s); }
        else { using var s = File.OpenRead(path); doc = Xml.Load(s); }
        var root = doc.Root!; if (root.Name.LocalName != "FictionBook") throw new InvalidDataException("damaged");
        XElement? One(XElement? of, string n) => of?.Elements().FirstOrDefault(e => e.Name.LocalName == n); IEnumerable<XElement> All(XElement? of, string n) => of?.Elements().Where(e => e.Name.LocalName == n) ?? [];
        string? Href(XElement e) => e.Attributes().FirstOrDefault(a => a.Name.LocalName == "href")?.Value; string? Said(XElement? e) => Regex.Replace(e?.Value ?? "", @"\s+", " ").Trim() is { Length: > 0 } v ? v : null;
        var about = One(root, "description"); var info = One(about, "title-info"); var printed = One(about, "publish-info"); var maker = new EpubMaker { Title = Said(One(info, "book-title")), Language = Said(One(info, "lang")), Summary = Said(One(info, "annotation")), Publisher = Said(One(printed, "publisher")), Date = Said(One(printed, "year")) ?? (string?)One(info, "date")?.Attribute("value") ?? Said(One(info, "date")), Isbn = Said(One(printed, "isbn"))?.Replace("-", "") };
        foreach (var a in All(info, "author")) if (string.Join(' ', new[] { "first-name", "middle-name", "last-name" }.Select(n => Said(One(a, n))).Where(x => x != null)) is { Length: > 0 } name || (name = Said(One(a, "nickname")) ?? "").Length > 0) maker.Authors.Add(name);
        foreach (var g in All(info, "genre")) if (Said(g) is { } word) maker.Subjects.Add(Genres.GetValueOrDefault(word, word.Replace('_', ' ')));
        if (One(info, "sequence") is { } seq && (string?)seq.Attribute("name") is { Length: > 0 } saga) { maker.Series = saga; if (double.TryParse((string?)seq.Attribute("number"), System.Globalization.CultureInfo.InvariantCulture, out var n)) maker.Number = n; }

        var pictures = new Dictionary<string, string>(); var cover = Href(One(One(info, "coverpage"), "image") ?? new XElement("x"))?.TrimStart('#');
        foreach (var b in All(root, "binary"))
        {
            if ((string?)b.Attribute("id") is not { Length: > 0 } id) continue; byte[] data; try { data = Convert.FromBase64String(Regex.Replace(b.Value, @"\s+", "")); } catch (FormatException) { continue; }
            var mime = data.Length > 3 && data[0] == 0x89 ? "image/png" : data.Length > 3 && data[0] == 'G' ? "image/gif" : data.Length > 12 && data[8] == 'W' && data[9] == 'E' ? "image/webp" : "image/jpeg";
            var name = $"i{pictures.Count + 1:D3}{mime switch { "image/png" => ".png", "image/gif" => ".gif", "image/webp" => ".webp", _ => ".jpg" }}"; pictures[id] = name; maker.Picture(name, mime, data, id == cover);
        }

        // Where each anchor is, before the text that leads to it is written: files are decided first.
        var plan = new List<(string? Title, int Level, List<XElement> What)>(); var where = new Dictionary<string, string>();
        void Cut(XElement s, int level)
        {
            // Some converters write the title of a chapter as its first line.
            var title = Said(One(s, "title")) ?? (s.Elements().FirstOrDefault(e => e.Name.LocalName != "empty-line") is { Name.LocalName: "p" or "subtitle" } top && Said(top) is { Length: > 1 and < 60 } line && s.Name.LocalName == "section" ? line : null); var inside = All(s, "section").ToList(); var long_ = s.Value.Length > 60_000 || level == 1 && s.Name.LocalName == "body";
            if (inside.Count == 0 || !long_) { plan.Add((title, level, [s])); return; }
            var before = s.Elements().TakeWhile(e => e.Name.LocalName != "section").ToList(); if (before.Count > 0) plan.Add((title, level, before));
            foreach (var x in inside) Cut(x, before.Count > 0 && title != null ? level + 1 : level);
        }
        foreach (var body in All(root, "body")) Cut(body, 1);
        for (var i = 0; i < plan.Count; i++) foreach (var e in plan[i].What.SelectMany(w => w.DescendantsAndSelf())) if ((string?)e.Attribute("id") is { Length: > 0 } id) where.TryAdd(id, $"p{i + 1:D4}.xhtml");

        string Inside(XElement e, int h) => string.Concat(e.Nodes().Select(n => n switch { XText t => EpubMaker.E(t.Value), XElement x => Tell(x, h), _ => "" }));
        string Tell(XElement e, int h)
        {
            var id = (string?)e.Attribute("id") is { Length: > 0 } i ? $" id=\"{EpubMaker.E(i)}\"" : "";
            switch (e.Name.LocalName)
            {
                case "body" or "section": return $"<section{id}>{string.Concat(e.Elements().Select(x => Tell(x, x.Name.LocalName == "section" ? h + 1 : h)))}</section>";
                case "title": { var n = Math.Clamp(h, 1, 6); return $"<h{n}{id}>{string.Join("<br/>", e.Elements().Where(x => x.Name.LocalName == "p").Select(p => Inside(p, h)))}</h{n}>"; }
                case "subtitle": return $"<h5{id}>{Inside(e, h)}</h5>";
                case "p" or "v" or "date": return $"<p{id}>{Inside(e, h)}</p>";
                case "text-author": return $"<p{id} class=\"sign\">{Inside(e, h)}</p>";
                case "empty-line": return "<div class=\"gap\"></div>";
                case "epigraph": return $"<blockquote{id} class=\"epigraph\">{Inside(e, h)}</blockquote>";
                case "cite" or "annotation": return $"<blockquote{id}>{Inside(e, h)}</blockquote>";
                case "poem": return $"<div{id} class=\"poem\">{Inside(e, h + 1)}</div>";
                case "stanza": return $"<div{id} class=\"stanza\">{Inside(e, h + 1)}</div>";
                case "emphasis": return $"<em>{Inside(e, h)}</em>"; case "strong": return $"<strong>{Inside(e, h)}</strong>"; case "strikethrough": return $"<del>{Inside(e, h)}</del>";
                case "sub" or "sup" or "code" or "table" or "tr": return $"<{e.Name.LocalName}{id}>{Inside(e, h)}</{e.Name.LocalName}>";
                case "td" or "th": { string Span(string a) => int.TryParse((string?)e.Attribute(a), out var n) && n is > 1 and < 100 ? $" {a}=\"{n}\"" : ""; return $"<{e.Name.LocalName}{id}{Span("colspan")}{Span("rowspan")}>{Inside(e, h)}</{e.Name.LocalName}>"; }
                case "image": return Href(e)?.TrimStart('#') is { } p && pictures.TryGetValue(p, out var file) ? e.Parent?.Name.LocalName is "p" or "v" or "td" or "th" ? $"<img{id} src=\"{file}\" alt=\"\"/>" : $"<figure{id}><img src=\"{file}\" alt=\"{EpubMaker.E((string?)e.Attribute("alt"))}\"/></figure>" : "";
                case "a": { var to = Href(e) ?? ""; var note = (string?)e.Attribute("type") == "note" ? " epub:type=\"noteref\"" : ""; if (to.StartsWith('#')) return where.TryGetValue(to[1..], out var f) ? $"<a{id}{note} href=\"{f}#{EpubMaker.E(to[1..])}\">{Inside(e, h)}</a>" : Inside(e, h); return Uri.TryCreate(to, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? $"<a{id} href=\"{EpubMaker.E(to)}\">{Inside(e, h)}</a>" : Inside(e, h); }
                default: return Inside(e, h);
            }
        }
        foreach (var (title, level, what) in plan) maker.Part(title, level, string.Concat(what.Select(w => Tell(w, Math.Min(level, 3)))));
        if (maker.Parts == 0) throw new InvalidDataException("damaged"); maker.Save(to);
    }

    /// <summary>The genres of the format are codes; those that are met most.</summary>
    private static readonly Dictionary<string, string> Genres = new(StringComparer.OrdinalIgnoreCase)
    {
        ["sf"] = "Science Fiction", ["sf_space"] = "Space Opera", ["sf_action"] = "Science Fiction", ["sf_social"] = "Science Fiction", ["sf_cyberpunk"] = "Cyberpunk", ["sf_history"] = "Alternate History", ["sf_heroic"] = "Science Fiction", ["sf_humor"] = "Humor", ["sf_horror"] = "Horror", ["sf_fantasy"] = "Fantasy", ["fantasy"] = "Fantasy",
        ["det_classic"] = "Mystery", ["detective"] = "Mystery", ["det_police"] = "Crime", ["det_action"] = "Thriller", ["det_history"] = "Historical Mystery", ["thriller"] = "Thriller", ["prose_classic"] = "Classics", ["prose_contemporary"] = "Fiction", ["prose_history"] = "Historical Fiction", ["prose_military"] = "War", ["prose_rus_classic"] = "Classics",
        ["love_contemporary"] = "Romance", ["love_history"] = "Romance", ["adventure"] = "Adventure", ["adv_history"] = "Adventure", ["adv_maritime"] = "Adventure", ["child_tale"] = "Fairy Tales", ["child_prose"] = "Children", ["child_sf"] = "Children", ["poetry"] = "Poetry", ["dramaturgy"] = "Drama", ["humor"] = "Humor", ["sci_history"] = "History", ["sci_psychology"] = "Psychology", ["sci_philosophy"] = "Philosophy", ["nonf_biography"] = "Biography", ["nonfiction"] = "Nonfiction", ["religion"] = "Religion",
    };

    // ================================================================== plain text

    [GeneratedRegex(@"^\s*(?:(?:chapter|chapitre|cap[ií]tulo|capitolo|kapitel|глава|часть|part|partie|parte|teil|livre|libro|buch|book|volume|tome)\s+[\p{L}\d]+.{0,80}|(?:prologue?|epilogue?|[ée]pilogue|prólogo|epílogo|prologo|epilogo|prolog|epilog|introduction|foreword|préface|preface|avant-propos|пролог|эпилог|第.{1,8}[章回節巻卷].{0,40})[\s.:—-]*.{0,60}|[IVXLC]{1,7}\.?)\s*$", RegexOptions.IgnoreCase)] private static partial Regex Heading();

    public static string Decode(byte[] raw)
    {
        if (raw is [0xEF, 0xBB, 0xBF, ..]) return Encoding.UTF8.GetString(raw, 3, raw.Length - 3); if (raw is [0xFF, 0xFE, ..]) return Encoding.Unicode.GetString(raw, 2, raw.Length - 2); if (raw is [0xFE, 0xFF, ..]) return Encoding.BigEndianUnicode.GetString(raw, 2, raw.Length - 2);
        try { return new UTF8Encoding(false, true).GetString(raw); } catch (DecoderFallbackException) { }
        // Without a mark: Cyrillic is nearly all high letters, the languages of the west have a few accents among plain ones.
        int high = raw.Count(b => b >= 0xC0), low = raw.Count(b => b is >= (byte)'A' and <= (byte)'z'); Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(high > low ? 1251 : 1252).GetString(raw);
    }

    private static void Plain(string path, string to)
    {
        var f = new FileInfo(path); if (f.Length is 0 or > 60_000_000) throw new InvalidDataException("damaged"); var raw = File.ReadAllBytes(path); if (raw.Take(4000).Any(b => b == 0) && raw is not ([0xFF, 0xFE, ..] or [0xFE, 0xFF, ..])) throw new InvalidDataException("damaged");
        var lines = Decode(raw).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'); var full = lines.Where(l => l.Trim().Length > 0).ToList(); if (full.Count == 0) throw new InvalidDataException("damaged");
        // Lines cut at the same width belong together; else each line is a paragraph.
        var blank = lines.Length - full.Count; var width = full.Select(l => l.TrimEnd().Length).Order().ElementAt(full.Count * 9 / 10); var wrapped = width is > 40 and < 110 && blank > full.Count / 60 && full.Count > 20;
        var maker = new EpubMaker(); var body = new StringBuilder(); string? title = null; var size = 0; var para = new StringBuilder(); var gaps = 0;
        void Flush() { if (para.Length > 0) { body.Append("<p>").Append(EpubMaker.E(para.ToString().Trim())).Append("</p>"); size += para.Length; para.Clear(); } }
        void Close() { Flush(); if (body.Length > 0) maker.Part(title, 1, (title != null ? $"<h2>{EpubMaker.E(title)}</h2>" : "") + body); body.Clear(); size = 0; title = null; }
        foreach (var l in lines)
        {
            var t = l.Trim(); if (t.Length == 0) { Flush(); gaps++; continue; }
            if (gaps > 0 || maker.Parts + body.Length == 0) if (Heading().IsMatch(t) && t.Length < 100) { Close(); title = t; gaps = 0; continue; }
            if (size > 45_000 && gaps > 0) Close();
            if (gaps > 2 && body.Length > 0) body.Append("<div class=\"gap\"></div>"); gaps = 0;
            if (!wrapped || l.StartsWith("   ") || l.StartsWith('\t')) Flush(); if (para.Length > 0) para.Append(' '); para.Append(t); if (!wrapped) Flush();
        }
        Close(); if (maker.Parts == 0) throw new InvalidDataException("damaged"); maker.Save(to);
    }
}
