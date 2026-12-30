using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace AthenaeumServer.Media;

/// <summary>The words of an EPUB, chapter by chapter, and the letter that a place in it ("/body/DocFragment[4]/body/p[12]/text()[1].5") stands for.</summary>
public static partial class BookText
{
    public sealed class Part(string file, string? title)
    {
        public string File { get; } = file;
        public string? Title { get; internal set; } = title;
        public string Text { get; internal set; } = "";
        /// <summary>Where each piece of text of the page begins in <see cref="Text"/>.</summary>
        internal List<(XText Node, int At)> Nodes { get; } = [];
        internal XElement? Body { get; set; }
    }

    private static readonly HashSet<string> Blocks = ["p", "h1", "h2", "h3", "h4", "h5", "h6", "li", "blockquote", "dt", "dd", "figcaption", "caption", "tr", "div", "section", "article", "aside", "table", "ul", "ol", "dl", "pre", "br", "hr", "header", "footer"];
    private static readonly HashSet<string> Left = ["script", "style", "svg", "math", "head", "title", "textarea", "audio", "video", "object", "iframe", "rt", "rp"];
    [GeneratedRegex(@"&([A-Za-z][A-Za-z0-9]*);")] private static partial Regex Named();
    [GeneratedRegex(@"<!DOCTYPE[^\[>]*(\[[^\]]*\])?[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex Doctype();
    [GeneratedRegex(@"encoding\s*=\s*[""']([\w-]+)[""']")] private static partial Regex Said();
    [GeneratedRegex(@"^/body/DocFragment(?:\[(\d+)\])?(.*)$")] private static partial Regex Fragment();
    [GeneratedRegex(@"^([\w:-]+|text\(\))(?:\[(\d+)\])?(?:\.(\d+))?$")] private static partial Regex Step();

    public static List<Part> Epub(string path)
    {
        using var stream = new FileStream(OtherBooks.Real(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite); using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        var opf = Load(zip, "META-INF/container.xml")?.Descendants().FirstOrDefault(e => e.Name.LocalName == "rootfile")?.Attribute("full-path")?.Value ?? throw new InvalidDataException("no container"); var book = Load(zip, opf) ?? throw new InvalidDataException("no package");
        var items = book.Descendants().Where(e => e.Name.LocalName == "item" && e.Attribute("id") != null && e.Attribute("href") != null).DistinctBy(e => e.Attribute("id")!.Value).ToDictionary(e => e.Attribute("id")!.Value); var names = Titles(zip, opf, items.Values);
        // Every page of the spine keeps its number, even one that cannot be read: a place counts them all.
        var parts = book.Descendants().Where(e => e.Name.LocalName == "itemref").Select(e => items.GetValueOrDefault(e.Attribute("idref")?.Value ?? "")).Select(e => e == null ? "" : Beside(opf, e.Attribute("href")!.Value)).Select(f => new Part(f, names.GetValueOrDefault(f))).ToList();
        foreach (var p in parts) if (p.File.Length > 0) Fill(p, Load(zip, p.File));
        return parts;
    }

    private static void Fill(Part part, XDocument? page)
    {
        part.Body = page?.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "body"); if (part.Body == null) return; var b = new StringBuilder(); string? head = null;
        void Line() { while (b.Length > 0 && b[^1] == ' ') b.Length--; if (b.Length > 0 && b[^1] != '\n') b.Append('\n'); }
        void Walk(XElement e, int deep)
        {
            if (deep > 200 || Left.Contains(e.Name.LocalName)) return; var block = Blocks.Contains(e.Name.LocalName); if (block) Line(); var from = b.Length;
            foreach (var n in e.Nodes())
                if (n is XText t) { part.Nodes.Add((t, b.Length)); foreach (var c in t.Value) if (char.IsWhiteSpace(c)) { if (b.Length > 0 && b[^1] is not (' ' or '\n')) b.Append(' '); } else b.Append(c); }
                else if (n is XElement child) Walk(child, deep + 1);
            if (block) { if (head == null && e.Name.LocalName is ['h', >= '1' and <= '3'] && b.Length > from) head = b.ToString(from, Math.Min(120, b.Length - from)).Trim(); Line(); }
        }
        Walk(part.Body, 0); part.Text = b.ToString().TrimEnd(); part.Title ??= head;
    }

    /// <summary>How many letters of a chapter come before this place. Null when the place is not one of this book.</summary>
    public static (int Part, int Letter)? Locate(IReadOnlyList<Part> parts, string? pointer)
    {
        if (pointer == null || Fragment().Match(pointer) is not { Success: true } m) return null; var n = (m.Groups[1].Success && int.TryParse(m.Groups[1].Value, out var k0) ? k0 : 1) - 1; if (n < 0 || n >= parts.Count) return null;
        var part = parts[n]; if (part.Body == null) return (n, 0); XNode at = part.Body; var letter = 0;
        foreach (var raw in m.Groups[2].Value.Split('/', StringSplitOptions.RemoveEmptyEntries).SkipWhile((s, i) => i == 0 && s.StartsWith("body", StringComparison.Ordinal)))
        {
            if (Step().Match(raw) is not { Success: true } s || at is not XElement el) break; var k = s.Groups[2].Success && int.TryParse(s.Groups[2].Value, out var k1) ? k1 : 1;
            XNode? next = s.Groups[1].Value == "text()" ? el.Nodes().OfType<XText>().Where(t => !string.IsNullOrWhiteSpace(t.Value)).ElementAtOrDefault(k - 1) : el.Elements().Where(e => string.Equals(e.Name.LocalName, s.Groups[1].Value, StringComparison.OrdinalIgnoreCase)).ElementAtOrDefault(k - 1);
            if (next == null) break; at = next; if (at is XText && s.Groups[3].Success && int.TryParse(s.Groups[3].Value, out var l)) letter = l;
        }
        if (at is XText text) { var i = part.Nodes.FindIndex(x => x.Node == text); if (i >= 0) return (n, Math.Min(part.Nodes[i].At + Read(part, part.Nodes[i].At, text.Value, Math.Min(letter, text.Value.Length)), i + 1 < part.Nodes.Count ? part.Nodes[i + 1].At : part.Text.Length)); }
        var first = part.Nodes.FirstOrDefault(x => at is XElement e ? x.Node.Ancestors().Contains(e) || x.Node.IsAfter(e) : x.Node.IsAfter(at)); return (n, first.Node == null ? part.Text.Length : first.At);
    }

    private static bool Gap(Part p, int at) => at == 0 || at <= p.Text.Length && p.Text[at - 1] is ' ' or '\n';
    /// <summary>How many letters are read for the first ones of a piece of text: several spaces are one, and those at the start of a line are none.</summary>
    private static int Read(Part p, int at, string raw, int letters)
    {
        var gap = Gap(p, at); var n = 0; for (var i = 0; i < letters; i++) if (char.IsWhiteSpace(raw[i])) { if (!gap) { n++; gap = true; } } else { n++; gap = false; }
        return n;
    }

    /// <summary>The place of a letter, as the readers write it: the other way round of <see cref="Locate"/>.</summary>
    public static string? Pointer(IReadOnlyList<Part> parts, int part, int letter)
    {
        var p = parts[part]; var i = p.Nodes.FindLastIndex(x => x.At <= letter && !string.IsNullOrWhiteSpace(x.Node.Value)); if (i < 0) i = p.Nodes.FindIndex(x => !string.IsNullOrWhiteSpace(x.Node.Value)); if (i < 0) return null; var (node, at) = p.Nodes[i];
        // Spaces that were left out count in the file.
        var n = 0; var seen = at; var gap = Gap(p, at);
        for (; n < node.Value.Length && seen < letter; n++) if (char.IsWhiteSpace(node.Value[n])) { if (!gap) { seen++; gap = true; } } else { seen++; gap = false; }
        while (n < node.Value.Length && char.IsWhiteSpace(node.Value[n])) n++;
        var same = node.Parent!.Nodes().OfType<XText>().Where(t => !string.IsNullOrWhiteSpace(t.Value)).ToList(); var steps = new List<string> { $"text()[{same.IndexOf(node) + 1}].{Math.Min(n, Math.Max(0, node.Value.Length - 1))}" };
        for (var e = node.Parent; e != null && e.Name.LocalName != "body"; e = e.Parent) steps.Add($"{e.Name.LocalName}[{e.ElementsBeforeSelf(e.Name).Count() + 1}]");
        steps.Reverse(); return $"/body/DocFragment[{part + 1}]/body/{string.Join('/', steps)}";
    }

    // ------------------------------------------------------------------ inside the file

    /// <summary>The names that the table of contents gives to the files. The first one of a file is the one of its beginning.</summary>
    private static Dictionary<string, string> Titles(ZipArchive zip, string opf, IEnumerable<XElement> items)
    {
        var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); var list = items.ToList(); static string Clean(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) is { Length: > 120 } l ? l[..120] : string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        try
        {
            if (list.FirstOrDefault(e => e.Attribute("properties")?.Value.Split(' ').Contains("nav") == true) is { } nav && Beside(opf, nav.Attribute("href")!.Value) is var file && Load(zip, file) is { } page)
                foreach (var a in (page.Descendants().FirstOrDefault(e => e.Name.LocalName == "nav" && e.Attributes().Any(x => x.Name.LocalName == "type" && x.Value == "toc")) ?? page.Root!).Descendants().Where(e => e.Name.LocalName == "a" && e.Attribute("href") != null)) if (Clean(a.Value) is { Length: > 0 } t) all.TryAdd(Beside(file, a.Attribute("href")!.Value), t);
            if (all.Count == 0 && list.FirstOrDefault(e => e.Attribute("media-type")?.Value == "application/x-dtbncx+xml") is { } ncx && Beside(opf, ncx.Attribute("href")!.Value) is var old && Load(zip, old) is { } toc)
                foreach (var p in toc.Descendants().Where(e => e.Name.LocalName == "navPoint")) if (p.Elements().FirstOrDefault(e => e.Name.LocalName == "content")?.Attribute("src")?.Value is { } src && Clean(p.Elements().FirstOrDefault(e => e.Name.LocalName == "navLabel")?.Value ?? "") is { Length: > 0 } t) all.TryAdd(Beside(old, src), t);
        }
        catch (Exception ex) when (ex is XmlException or InvalidDataException or UriFormatException) { }
        return all;
    }
    private static string Beside(string from, string href)
    {
        var steps = (from.Contains('/') ? from[..(from.LastIndexOf('/') + 1)] : "") + Uri.UnescapeDataString(href.Split('#')[0]); var all = new List<string>();
        foreach (var s in steps.Split('/')) if (s == "..") { if (all.Count > 0) all.RemoveAt(all.Count - 1); } else if (s is not ("" or ".")) all.Add(s);
        return string.Join('/', all);
    }
    private static XDocument? Load(ZipArchive zip, string name)
    {
        if ((zip.GetEntry(name) ?? zip.Entries.FirstOrDefault(e => string.Equals(e.FullName, name, StringComparison.OrdinalIgnoreCase))) is not { Length: > 0 and < 40_000_000 } entry) return null;
        using var s = entry.Open(); using var m = new MemoryStream(); s.CopyTo(m); var raw = m.ToArray(); var code = Encoding.UTF8;
        try { if (Said().Match(Encoding.Latin1.GetString(raw, 0, Math.Min(200, raw.Length))) is { Success: true } e && !e.Groups[1].Value.StartsWith("utf-16", StringComparison.OrdinalIgnoreCase)) code = Encoding.GetEncoding(e.Groups[1].Value); } catch (ArgumentException) { }
        using var reader = new StreamReader(new MemoryStream(raw), code, true); var text = reader.ReadToEnd().TrimStart('\ufeff', ' ', '\r', '\n', '\t');
        // Named letters belong to HTML; nothing is fetched from outside to know them.
        text = Named().Replace(Doctype().Replace(text, "", 1), n => n.Groups[1].Value is "amp" or "lt" or "gt" or "quot" or "apos" ? n.Value : WebUtility.HtmlDecode(n.Value) is var d && d != n.Value ? d : $"&amp;{n.Groups[1].Value};");
        try { using var x = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }); return XDocument.Load(x, LoadOptions.PreserveWhitespace); } catch (XmlException) { return null; }
    }
}
