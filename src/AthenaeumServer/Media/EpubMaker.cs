using System.IO.Compression;
using System.Security;
using System.Text;

namespace AthenaeumServer.Media;

/// <summary>Writes a small, clean EPUB 3: what books that came in another format become, so that every reader and every app opens them the same way.</summary>
public sealed class EpubMaker
{
    public string? Title, Language, Summary, Publisher, Date, Isbn, Series; public double? Number; public List<string> Authors = [], Subjects = [];
    public string Css = "";
    private readonly List<(string File, string? Title, int Level, string Body)> _parts = [];
    private readonly Dictionary<string, (string Mime, byte[] Data)> _files = []; private string? _cover;

    public static string E(string? s) => SecurityElement.Escape(new string([.. (s ?? "").Where(c => c >= ' ' || c is '\t' or '\n' or '\r')])) ?? "";
    public string Part(string? title, int level, string body, string? file = null) { file ??= $"p{_parts.Count + 1:D4}.xhtml"; _parts.Add((file, title, level, body)); return file; }
    public void Picture(string name, string mime, byte[] data, bool cover = false) { _files[name] = (mime, data); if (cover) _cover = name; }
    public int Parts => _parts.Count;

    public void Save(string path)
    {
        using var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create);
        void Put(string name, string text, bool raw = false) { using var s = zip.CreateEntry(name, raw ? CompressionLevel.NoCompression : CompressionLevel.Optimal).Open(); s.Write(new UTF8Encoding(false).GetBytes(text)); }
        Put("mimetype", "application/epub+zip", true);
        Put("META-INF/container.xml", """<?xml version="1.0" encoding="utf-8"?><container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container"><rootfiles><rootfile full-path="OEBPS/book.opf" media-type="application/oebps-package+xml"/></rootfiles></container>""");
        Put("OEBPS/book.css", "body{margin:0 4%;line-height:1.5}p{margin:0;text-indent:1.4em}h1,h2,h3,h4,h5,h6{text-align:center;line-height:1.25;margin:2em 0 1.2em}h1+p,h2+p,h3+p,.first{text-indent:0}blockquote{margin:1em 8%}.epigraph,.sign{font-style:italic;text-align:right}.poem{margin:1em 8%}.poem p{text-indent:0}.stanza{margin:0 0 1em}.gap{height:1em}img{max-width:100%;height:auto}figure{margin:1em 0;text-align:center}table{border-collapse:collapse}td,th{border:1px solid;padding:.2em .5em}" + Css);
        foreach (var (file, title, _, body) in _parts) Put("OEBPS/" + file, $"""<?xml version="1.0" encoding="utf-8"?><!DOCTYPE html><html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops"><head><title>{E(title ?? Title)}</title><link rel="stylesheet" type="text/css" href="book.css"/></head><body>{body}</body></html>""");
        foreach (var (name, (_, data)) in _files) { using var s = zip.CreateEntry("OEBPS/" + name, CompressionLevel.NoCompression).Open(); s.Write(data); }
        var nav = new StringBuilder("<ol>"); var level = 1; var first = true;
        foreach (var (file, title, l, _) in _parts.Where(p => p.Title != null))
        {
            var want = first ? 1 : Math.Clamp(l, 1, level + 1);
            if (!first) { if (want > level) nav.Append("<ol>"); else { nav.Append("</li>"); for (; level > want; level--) nav.Append("</ol></li>"); } }
            nav.Append($"<li><a href=\"{E(file)}\">{E(title)}</a>"); level = want; first = false;
        }
        if (first) nav.Append($"<li><a href=\"{E(_parts.Count > 0 ? _parts[0].File : "")}\">{E(Title ?? "—")}</a>");
        nav.Append("</li>"); for (; level > 1; level--) nav.Append("</ol></li>"); nav.Append("</ol>");
        Put("OEBPS/nav.xhtml", $"""<?xml version="1.0" encoding="utf-8"?><!DOCTYPE html><html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops"><head><title>{E(Title)}</title></head><body><nav epub:type="toc">{nav}</nav></body></html>""");
        var m = new StringBuilder($"""<dc:identifier id="id">urn:athenaeum:{Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Title + string.Join(',', Authors) + _parts.Count)))[..32]}</dc:identifier><dc:language>{E(Language is { Length: >= 2 } ? Language : "und")}</dc:language><meta property="dcterms:modified">2000-01-01T00:00:00Z</meta>""");
        void Dc(string n, string? v) { if (!string.IsNullOrWhiteSpace(v)) m.Append($"<dc:{n}>{E(v.Trim())}</dc:{n}>"); }
        Dc("title", Title); foreach (var a in Authors) Dc("creator", a); foreach (var s in Subjects) Dc("subject", s); Dc("description", Summary); Dc("publisher", Publisher); Dc("date", Date); if (Isbn != null) Dc("identifier", "urn:isbn:" + Isbn);
        if (Series != null) m.Append($"<meta name=\"calibre:series\" content=\"{E(Series)}\"/>"); if (Series != null && Number is { } n) m.Append(System.Globalization.CultureInfo.InvariantCulture, $"<meta name=\"calibre:series_index\" content=\"{n}\"/>");
        var items = string.Concat(_parts.Select((p, i) => $"<item id=\"p{i}\" href=\"{E(p.File)}\" media-type=\"application/xhtml+xml\"/>")) + string.Concat(_files.Select((f, i) => $"<item id=\"f{i}\" href=\"{E(f.Key)}\" media-type=\"{E(f.Value.Mime)}\"{(f.Key == _cover ? " properties=\"cover-image\"" : "")}/>"));
        Put("OEBPS/book.opf", $"""<?xml version="1.0" encoding="utf-8"?><package xmlns="http://www.idpf.org/2007/opf" version="3.0" unique-identifier="id"><metadata xmlns:dc="http://purl.org/dc/elements/1.1/">{m}</metadata><manifest><item id="nav" href="nav.xhtml" media-type="application/xhtml+xml" properties="nav"/><item id="css" href="book.css" media-type="text/css"/>{items}</manifest><spine>{string.Concat(_parts.Select((_, i) => $"<itemref idref=\"p{i}\"/>"))}</spine></package>""");
    }
}
