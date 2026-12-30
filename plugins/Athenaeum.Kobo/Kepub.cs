using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Athenaeum.Kobo;

/// <summary>
/// An EPUB as a Kobo likes it best: each sentence in a numbered span, which is how the device says where one is, what was marked and how long it takes. The
/// numbers are the same each time for the same file, so a place on the device is a place in the book, and the other way round.
/// </summary>
public static partial class Kepub
{
    private static readonly XNamespace X = "http://www.w3.org/1999/xhtml";
    private static readonly HashSet<string> Blocks = ["p", "h1", "h2", "h3", "h4", "h5", "h6", "li", "blockquote", "dt", "dd", "figcaption", "caption", "td", "th", "div", "section", "aside", "table", "ul", "ol", "dl", "pre"];
    private static readonly HashSet<string> Left = ["script", "style", "svg", "math", "head", "title", "textarea", "audio", "video", "object", "iframe"];
    [GeneratedRegex(@"[.!?…:]+[""'”’»)\]]*\s+")] private static partial Regex End();
    [GeneratedRegex(@"&([A-Za-z][A-Za-z0-9]*);")] private static partial Regex Named();
    [GeneratedRegex(@"<!DOCTYPE[^\[>]*(\[[^\]]*\])?[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex Doctype();
    [GeneratedRegex(@"encoding\s*=\s*[""']([\w-]+)[""']")] private static partial Regex Said();

    /// <summary>A sentence: its number, and the letters it takes in a piece of text.</summary>
    public sealed record Span(string Id, XText Node, int From, int To, int Flat);
    public sealed record Part(string File, XDocument? Page);

    // ------------------------------------------------------------------ the files of a book

    public static List<Part> Parts(ZipArchive zip)
    {
        var box = Load(zip, "META-INF/container.xml") ?? throw new InvalidDataException("no container");
        var opf = box.Descendants().First(e => e.Name.LocalName == "rootfile").Attribute("full-path")!.Value; var book = Load(zip, opf) ?? throw new InvalidDataException("no package");
        var files = book.Descendants().Where(e => e.Name.LocalName == "item" && e.Attribute("id") != null && e.Attribute("href") != null).GroupBy(e => e.Attribute("id")!.Value).ToDictionary(g => g.Key, g => Beside(opf, g.First().Attribute("href")!.Value));
        return [.. book.Descendants().Where(e => e.Name.LocalName == "itemref").Select(e => files.GetValueOrDefault(e.Attribute("idref")?.Value ?? "")).OfType<string>().Select(f => new Part(f, Load(zip, f)))];
    }
    private static string Beside(string opf, string href)
    {
        var steps = (opf.Contains('/') ? opf[..(opf.LastIndexOf('/') + 1)] : "") + Uri.UnescapeDataString(href.Split('#')[0]); var all = new List<string>();
        foreach (var s in steps.Split('/')) if (s == "..") { if (all.Count > 0) all.RemoveAt(all.Count - 1); } else if (s is not ("" or ".")) all.Add(s);
        return string.Join('/', all);
    }
    private static ZipArchiveEntry? Find(ZipArchive zip, string name) => zip.GetEntry(name) ?? zip.Entries.FirstOrDefault(e => string.Equals(e.FullName, name, StringComparison.OrdinalIgnoreCase));

    private static XDocument? Load(ZipArchive zip, string name)
    {
        if (Find(zip, name) is not { Length: > 0 and < 40_000_000 } entry) return null;
        using var s = entry.Open(); using var m = new MemoryStream(); s.CopyTo(m); var raw = m.ToArray();
        var code = Encoding.UTF8; try { if (Said().Match(Encoding.Latin1.GetString(raw, 0, Math.Min(200, raw.Length))) is { Success: true } e && !e.Groups[1].Value.StartsWith("utf-16", StringComparison.OrdinalIgnoreCase)) code = Encoding.GetEncoding(e.Groups[1].Value); } catch (ArgumentException) { }
        using var reader = new StreamReader(new MemoryStream(raw), code, true); var text = reader.ReadToEnd().TrimStart('\ufeff', ' ', '\r', '\n', '\t');
        // Named letters belong to HTML; nothing is fetched from outside to know them.
        text = Named().Replace(Doctype().Replace(text, "", 1), n => n.Groups[1].Value is "amp" or "lt" or "gt" or "quot" or "apos" ? n.Value : WebUtility.HtmlDecode(n.Value) is var d && d != n.Value ? d : $"&amp;{n.Groups[1].Value};");
        try { using var x = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }); return XDocument.Load(x, LoadOptions.PreserveWhitespace); } catch (XmlException) { return null; }
    }

    // ------------------------------------------------------------------ the numbers

    private static XElement? Body(XDocument? page) => page?.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "body");

    /// <summary>The sentences of a page, in order. Pictures have a number too, without letters.</summary>
    public static List<Span> Spans(XDocument? page)
    {
        var all = new List<Span>(); if (Body(page) is not { } body) return all;
        int block = 0, piece = 0, flat = 0;
        void Walk(XElement el)
        {
            foreach (var n in el.Nodes())
            {
                if (n is XText { } t)
                {
                    if (!string.IsNullOrWhiteSpace(t.Value))
                    {
                        if (block == 0) block = 1; var at = 0;
                        foreach (var to in End().Matches(t.Value).Select(m => m.Index + m.Length).Append(t.Value.Length))
                        {
                            if (to <= at) continue; if (string.IsNullOrWhiteSpace(t.Value[at..to])) { if (all.Count > 0 && all[^1].Node == t) all[^1] = all[^1] with { To = to }; at = to; continue; }
                            all.Add(new($"kobo.{block}.{++piece}", t, at, to, flat + at)); at = to;
                        }
                    }
                    flat += t.Value.Length; continue;
                }
                if (n is not XElement e || Left.Contains(e.Name.LocalName)) continue;
                if (Blocks.Contains(e.Name.LocalName)) { block++; piece = 0; }
                Walk(e);
            }
        }
        Walk(body); return all;
    }

    /// <summary>Writes the book again with its numbers. What cannot be read is copied as it is.</summary>
    public static void Make(string from, string to)
    {
        using var zip = ZipFile.OpenRead(from); var pages = Parts(zip).Where(p => p.Page != null).GroupBy(p => p.File).ToDictionary(g => g.Key, g => g.First().Page!, StringComparer.OrdinalIgnoreCase);
        var part = to + ".part"; Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        using (var made = new ZipArchive(File.Create(part), ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(made.CreateEntry("mimetype", CompressionLevel.NoCompression).Open(), new UTF8Encoding(false))) w.Write("application/epub+zip");
            foreach (var e in zip.Entries)
            {
                if (e.FullName is "mimetype" || e.FullName.EndsWith('/')) continue;
                using var o = made.CreateEntry(e.FullName, CompressionLevel.Fastest).Open();
                if (pages.TryGetValue(e.FullName, out var page) && Number(page)) { using var w = XmlWriter.Create(o, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false }); page.Save(w); }
                else { using var i = e.Open(); i.CopyTo(o); }
            }
        }
        File.Move(part, to, true);
    }

    private static bool Number(XDocument page)
    {
        if (Body(page) is not { } body) return false; var ns = body.Name.Namespace; var spans = Spans(page); if (spans.Count == 0 || body.Descendants().Any(e => (string?)e.Attribute("class") == "koboSpan")) return false;
        foreach (var g in spans.GroupBy(s => s.Node).ToList())
        {
            var text = g.Key.Value; var made = new List<object>(); var at = 0;
            foreach (var s in g) { if (s.From > at) made.Add(new XText(text[at..s.From])); made.Add(new XElement(ns + "span", new XAttribute("class", "koboSpan"), new XAttribute("id", s.Id), new XText(text[s.From..s.To]))); at = s.To; }
            if (at < text.Length) made.Add(new XText(text[at..]));
            g.Key.ReplaceWith([.. made]);
        }
        var inside = body.Nodes().ToList(); body.RemoveNodes(); body.Add(new XElement(ns + "div", new XAttribute("id", "book-columns"), new XElement(ns + "div", new XAttribute("id", "book-inner"), inside)));
        page.Root!.Elements().FirstOrDefault(e => e.Name.LocalName == "head")?.Add(new XElement(ns + "style", new XAttribute("type", "text/css"), new XAttribute("class", "kobostylehacks"), "div#book-inner { margin-top: 0; margin-bottom: 0; }"));
        return true;
    }

    // ------------------------------------------------------------------ from a place on the device to a place in the book, and back

    /// <summary>"/body/DocFragment[3]/body/p[4]/text()[1].12": the letter of a text, as KOReader and the web reader write it.</summary>
    public static string Pointer(int part, XText node, int letter)
    {
        var steps = new List<string>(); var same = node.Parent!.Nodes().OfType<XText>().Where(t => !string.IsNullOrWhiteSpace(t.Value)).ToList(); steps.Add($"text()[{same.IndexOf(node) + 1}].{letter}");
        for (var e = node.Parent; e != null && e.Name.LocalName != "body"; e = e.Parent) steps.Add($"{e.Name.LocalName}[{e.ElementsBeforeSelf(e.Name).Count() + 1}]");
        steps.Reverse(); return $"/body/DocFragment[{part + 1}]/body/{string.Join('/', steps)}";
    }

    [GeneratedRegex(@"^/body/DocFragment(?:\[(\d+)\])?(.*)$")] private static partial Regex Fragment();
    [GeneratedRegex(@"^([\w:-]+|text\(\))(?:\[(\d+)\])?(?:\.(\d+))?$")] private static partial Regex Step();

    /// <summary>The part of the book, the sentence, and the letter in that sentence.</summary>
    public static (int Part, Span Span, int Letter)? Locate(IReadOnlyList<Part> parts, string? pointer)
    {
        if (pointer == null || Fragment().Match(pointer) is not { Success: true } m) return null;
        var n = (m.Groups[1].Success ? int.Parse(m.Groups[1].Value) : 1) - 1; if (n < 0 || n >= parts.Count || Spans(parts[n].Page) is not { Count: > 0 } spans) return null;
        XNode at = parts[n].Page!.Root!; var letter = 0;
        foreach (var raw in m.Groups[2].Value.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Step().Match(raw) is not { Success: true } s || at is not XElement el) break; var k = s.Groups[2].Success ? int.Parse(s.Groups[2].Value) : 1;
            XNode? next = s.Groups[1].Value == "text()" ? el.Nodes().OfType<XText>().Where(t => !string.IsNullOrWhiteSpace(t.Value)).ElementAtOrDefault(k - 1) : el.Elements().Where(e => string.Equals(e.Name.LocalName, s.Groups[1].Value, StringComparison.OrdinalIgnoreCase)).ElementAtOrDefault(k - 1);
            if (next == null) break; at = next; if (at is XText) letter = s.Groups[3].Success ? int.Parse(s.Groups[3].Value) : 0;
        }
        if (at is XText text) { var one = spans.LastOrDefault(s => s.Node == text && s.From <= letter) ?? spans.FirstOrDefault(s => s.Node == text); if (one != null) return (n, one, Math.Clamp(letter - one.From, 0, one.To - one.From)); }
        var first = at is XElement e2 ? spans.FirstOrDefault(s => s.Node.Ancestors().Contains(e2)) : null;
        return (n, first ?? spans.FirstOrDefault(s => s.Node.IsAfter(at)) ?? spans[0], 0);
    }

    /// <summary>What the device calls a chapter: "OEBPS/Text/c1.xhtml", sometimes with "!!" in it, or only its end.</summary>
    public static int PartOf(IReadOnlyList<Part> parts, string? file)
    {
        if (string.IsNullOrEmpty(file)) return -1; var f = Uri.UnescapeDataString(file.Split('#')[0]).Replace("!!", "/").TrimStart('/');
        for (var i = 0; i < parts.Count; i++) if (string.Equals(parts[i].File, f, StringComparison.OrdinalIgnoreCase)) return i;
        for (var i = 0; i < parts.Count; i++) if (parts[i].File.EndsWith("/" + f, StringComparison.OrdinalIgnoreCase) || f.EndsWith("/" + parts[i].File, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }
    [GeneratedRegex(@"kobo\\?\.(\d+)\\?\.(\d+)")] private static partial Regex SpanId();
    public static string? IdIn(string? path) => path != null && SpanId().Match(path) is { Success: true } m ? $"kobo.{m.Groups[1].Value}.{m.Groups[2].Value}" : null;

    /// <summary>How far in the book, by its letters.</summary>
    public static double Share(IReadOnlyList<Part> parts, int part, int flat)
    {
        long before = 0, all = 0; for (var i = 0; i < parts.Count; i++) { long n = Body(parts[i].Page)?.DescendantNodes().OfType<XText>().Sum(t => (long)t.Value.Length) ?? 0; if (i < part) before += n; all += n; }
        return all == 0 ? 0 : Math.Clamp((before + flat) / (double)all, 0, 1);
    }
}
