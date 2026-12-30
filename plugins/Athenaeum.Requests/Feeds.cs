using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Athenaeum.Requests;

/// <summary>A book, a strip or an episode that a feed announces.</summary>
/// <param name="Key">What tells it from the others, for good.</param>
/// <param name="File">Its file. Null with <paramref name="Images"/>: its pages, one by one. Null with <paramref name="Detail"/>: another page of the catalogue has the file.</param>
public record FeedEntry(string Key, string Title, string? Author, string? Summary, string? Cover, DateTime? At, string? Page, string? File, string? FileType, List<string> Images, string? Detail)
{
    public double? Number { get; init; }
    public bool Has => File != null || Images.Count > 0 || Detail != null;
}

/// <summary>A page of a catalogue: shelves that lead to other pages, and books.</summary>
public record FeedPage(string Title, string? Author, string? Image, bool Catalogue, List<Shelf> Shelves, List<FeedEntry> Entries, string? Next, string? Search);
public record Shelf(string Title, string Url, string? Summary);
/// <summary>The name and password that a catalogue asks for: they only go to its own address.</summary>
public record Pass(string Host, string User, string Password);

/// <summary>
/// Reads the feeds that announce books: OPDS catalogues (1 and 2), Atom and RSS with files, and the RSS of web comics, whose pictures are in the text.
/// Then fetches what they announce, and checks that it is what it says.
/// </summary>
public partial class FeedClient
{
    private static readonly XNamespace A = "http://www.w3.org/2005/Atom", Media = "http://search.yahoo.com/mrss/", Content = "http://purl.org/rss/1.0/modules/content/", Dc = "http://purl.org/dc/elements/1.1/", Itunes = "http://www.itunes.com/dtds/podcast-1.0.dtd";
    private const string Acquire = "http://opds-spec.org/acquisition";
    private readonly HttpClient _open = Client(true), _guarded = Client(false);

    // ------------------------------------------------------------------ the network

    /// <summary>
    /// The address of a feed is typed by an administrator: it may be on the home network. What a feed itself points to may not, unless the feed
    /// is there too: a feed from the internet has no business with the devices of the house.
    /// </summary>
    private static HttpClient Client(bool home)
    {
        var handler = new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, MaxAutomaticRedirections = 10, PooledConnectionLifetime = TimeSpan.FromMinutes(10), ConnectTimeout = TimeSpan.FromSeconds(20) };
        if (!home) handler.ConnectCallback = async (ctx, ct) =>
        {
            var found = await Dns.GetHostAddressesAsync(ctx.DnsEndPoint.Host, ct);
            // Through a proxy, the proxy is what is called: the address that is asked for is what counts.
            var proxied = IsProxy(ctx.DnsEndPoint);
            if (proxied && await AtHome((ctx.InitialRequestMessage.Headers.Host ?? ctx.InitialRequestMessage.RequestUri?.Host ?? "").Split(':')[0], ct)) throw new HttpRequestException("an address of the local network");
            var allowed = proxied ? found : found.Where(a => !IsHome(a)).ToArray();
            if (allowed.Length == 0) throw new HttpRequestException($"{ctx.DnsEndPoint.Host} is an address of the local network");
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try { await socket.ConnectAsync(allowed, ctx.DnsEndPoint.Port, ct); return new NetworkStream(socket, true); }
            catch { socket.Dispose(); throw; }
        };
        var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"AthenaeumRequests/{typeof(FeedClient).Assembly.GetName().Version!.ToString(3)} (+https://github.com/Synthmania89/Athenaeum-server)");
        return client;
    }

    private static bool IsProxy(DnsEndPoint at) => new[] { "http://example.com", "https://example.com" }.Select(x => HttpClient.DefaultProxy.GetProxy(new Uri(x))).Any(p => p != null && p.Port == at.Port && p.Host.Equals(at.Host, StringComparison.OrdinalIgnoreCase));

    private static bool IsHome(IPAddress a)
    {
        if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
        if (IPAddress.IsLoopback(a) || a.Equals(IPAddress.Any) || a.Equals(IPAddress.IPv6Any) || a.IsIPv6LinkLocal || a.IsIPv6UniqueLocal || a.IsIPv6SiteLocal) return true;
        if (a.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = a.GetAddressBytes();
        return b[0] is 10 or 0 || b[0] == 172 && b[1] is >= 16 and < 32 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254 || b[0] == 100 && b[1] is >= 64 and < 128;
    }

    private static async Task<bool> AtHome(string host, CancellationToken ct)
    {
        try { return (await Dns.GetHostAddressesAsync(host, ct)).Any(IsHome); } catch (Exception e) when (e is SocketException or ArgumentException) { return false; }
    }

    /// <summary>Asks for an address. <paramref name="from"/>: the feed that gave it; null when a person did.</summary>
    private async Task<HttpResponseMessage> Get(string url, string? from, Pass? pass, string accept, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) throw new ServiceException("Cette adresse n'est pas valide.", url);
        // One on the internet does not lead to a device of the house, even by sending the server on to another address.
        var client = await AtHome(new Uri(from ?? url).IdnHost, ct) ? _open : _guarded;
        using var m = new HttpRequestMessage(HttpMethod.Get, u);
        m.Headers.TryAddWithoutValidation("Accept", accept);
        if (pass != null && u.Host.Equals(pass.Host, StringComparison.OrdinalIgnoreCase)) m.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{pass.User}:{pass.Password}")));
        try
        {
            var r = await client.SendAsync(m, HttpCompletionOption.ResponseHeadersRead, ct);
            if (r.IsSuccessStatusCode) return r;
            var code = (int)r.StatusCode;
            r.Dispose();
            throw code is 401 or 403 ? new ServiceException("Ce site demande un nom et un mot de passe, ou refuse les programmes.", $"HTTP {code}")
                : code is 404 or 410 ? new NotFoundException(u.Host, $"HTTP {code}") : new ServiceException("Ce site répond par une erreur.", $"HTTP {code}");
        }
        catch (HttpRequestException e) { throw new ServiceException("Ce site ne répond pas.", $"{u.Host}: {e.Message}"); }
    }

    public async Task<byte[]> BytesAsync(string url, string? from, Pass? pass, int max, string accept, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(90));
        try
        {
            using var r = await Get(url, from, pass, accept, limit.Token);
            await using var body = await r.Content.ReadAsStreamAsync(limit.Token);
            using var copy = new MemoryStream();
            var buffer = new byte[81920]; int n;
            while ((n = await body.ReadAsync(buffer, limit.Token)) > 0) { copy.Write(buffer, 0, n); if (copy.Length > max) throw new ServiceException("Ce fichier est trop gros.", url); }
            return copy.ToArray();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new ServiceException("Ce site ne répond pas.", url); }
        catch (Exception e) when (e is IOException or HttpRequestException) { throw new ServiceException("Ce site ne répond pas.", e.Message); }
    }

    /// <summary>A file on the disk, at most 2 GB. It stops when nothing has come for a minute.</summary>
    public async Task DownloadAsync(string url, string? from, Pass? pass, string path, CancellationToken ct)
    {
        using var stalled = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stalled.CancelAfter(TimeSpan.FromSeconds(60));
        try
        {
            using var r = await Get(url, from, pass, "*/*", stalled.Token);
            await using var body = await r.Content.ReadAsStreamAsync(stalled.Token);
            await using var file = File.Create(path);
            var buffer = new byte[131072]; int n; long all = 0;
            while ((n = await body.ReadAsync(buffer, stalled.Token)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, n), stalled.Token);
                if ((all += n) > 2_000_000_000) throw new ServiceException("Ce fichier est trop gros.", url);
                stalled.CancelAfter(TimeSpan.FromSeconds(60));
            }
            if (r.Content.Headers.ContentLength is { } said && said != all) throw new ServiceException("Le téléchargement s'est arrêté en route.", url);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new ServiceException("Le téléchargement s'est arrêté en route.", url); }
        catch (Exception e) when (e is IOException or HttpRequestException) { throw new ServiceException("Le téléchargement s'est arrêté en route.", e.Message); }
    }

    // ------------------------------------------------------------------ the feeds

    public async Task<FeedPage> OpenAsync(string url, Pass? pass, CancellationToken ct, string? from = null)
    {
        var data = await BytesAsync(url, from, pass, 30_000_000, "application/atom+xml, application/rss+xml, application/opds+json;q=0.9, application/xml;q=0.8, */*;q=0.5", ct);
        try { return Parse(data, new Uri(url)); }
        catch (Exception e) when (e is XmlException or JsonException or InvalidOperationException) { throw new ServiceException("Cette adresse ne donne ni un catalogue ni un flux.", e.Message); }
    }

    public static FeedPage Parse(byte[] data, Uri at)
    {
        var first = data.SkipWhile(b => b is 0xEF or 0xBB or 0xBF or 32 or 9 or 10 or 13).FirstOrDefault();
        if (first == '{') return Json(JsonNode.Parse(data)!, at);
        using var x = XmlReader.Create(new MemoryStream(data), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, CheckCharacters = false });
        var root = XDocument.Load(x).Root!;
        if (root.Name == A + "feed" || root.Name == A + "entry") return Atom(root, at);
        return Rss(root.Element("channel") ?? throw new XmlException("neither a feed nor a channel"), at);
    }

    private static string? Text(XElement? e) => e?.Value.Trim() is { Length: > 0 } s ? s : null;
    private static string? Url(Uri at, string? href) => href is { Length: > 0 } && Uri.TryCreate(at, WebUtility.HtmlDecode(href.Trim()), out var u) && u.Scheme is "http" or "https" ? u.AbsoluteUri : null;
    private static DateTime? Date(string? s) => DateTimeOffset.TryParse(s?.Replace(" EST", " -0500").Replace(" EDT", " -0400").Replace(" PST", " -0800").Replace(" PDT", " -0700"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.UtcDateTime : null;
    /// <summary>Text without its markup, short enough to be read at a glance.</summary>
    private static string? Plain(string? html, int max = 500)
    {
        if (html == null) return null;
        var s = Spaces().Replace(WebUtility.HtmlDecode(Tags().Replace(html, " ")), " ").Trim();
        return s.Length == 0 ? null : s.Length > max ? s[..max].TrimEnd() + "…" : s;
    }

    /// <summary>The kinds of files that a library can hold, best first.</summary>
    private static int Rank(string? type, string href)
    {
        var t = (type ?? "").Split(';')[0].Trim().ToLowerInvariant();
        var end = Path.GetExtension(href.Split('?', '#')[0]).ToLowerInvariant();
        return t == "application/epub+zip" || end == ".epub" ? 1 : t is "application/vnd.comicbook+zip" or "application/x-cbz" || end == ".cbz" ? 2 : t is "application/vnd.comicbook-rar" or "application/x-cbr" || end is ".cbr" or ".cb7" ? 3
            : t == "application/pdf" || end == ".pdf" ? 4 : 0;
    }

    private static FeedPage Atom(XElement root, Uri at)
    {
        var alone = root.Name == A + "entry";
        List<Shelf> shelves = [];
        List<FeedEntry> entries = [];
        foreach (var e in alone ? [root] : root.Elements(A + "entry"))
        {
            var links = e.Elements(A + "link").Select(l => (Rel: (string?)l.Attribute("rel") ?? "alternate", Type: (string?)l.Attribute("type") ?? "", Href: (string?)l.Attribute("href") ?? "")).ToList();
            var title = Plain(Text(e.Element(A + "title")), 300) ?? "?";
            var about = Text(e.Element(A + "summary")) ?? Text(e.Element(A + "content"));
            // Bought, borrowed and samples are not for a program to take.
            var file = links.Where(l => l.Rel is "enclosure" or Acquire or Acquire + "/open-access").Select(l => (l, Rank: Rank(l.Type, l.Href))).Where(l => l.Rank > 0).OrderBy(l => l.Rank).Select(l => l.l).FirstOrDefault();
            var page = Url(at, links.FirstOrDefault(l => l.Rel == "alternate" && l.Type.Contains("html")).Href);
            var into = links.FirstOrDefault(l => l.Type.Contains("application/atom+xml") && l.Rel is not ("self" or "alternate" or "related")).Href;
            var cover = Url(at, links.FirstOrDefault(l => l.Rel is "http://opds-spec.org/image" or "http://opds-spec.org/cover").Href ?? links.FirstOrDefault(l => l.Rel is "http://opds-spec.org/image/thumbnail" or "http://opds-spec.org/thumbnail").Href)
                ?? Url(at, (string?)e.Element(Media + "thumbnail")?.Attribute("url"));
            var author = string.Join(", ", e.Elements(A + "author").Select(a => Text(a.Element(A + "name"))).OfType<string>().Distinct()) is { Length: > 0 } by ? by : null;
            var key = Text(e.Element(A + "id")) ?? page ?? file.Href ?? title;
            var when = Date(Text(e.Element(A + "published")) ?? Text(e.Element(A + "updated")));
            if (Url(at, file.Href) is { } book) entries.Add(new FeedEntry(key, title, author, Plain(about), cover, when, page, book, file.Type, [], null));
            // Project Gutenberg: the list says who wrote it, and the page of the book has the file.
            else if (into != null && GutenbergPage().IsMatch(into)) entries.Add(new FeedEntry(key, title, author ?? Plain(about, 120), null, cover, when, null, null, null, [], Url(at, into)));
            else if (Url(at, into) is { } shelf) shelves.Add(new Shelf(title, shelf, Plain(about, 160)));
            else if (Pictures(about, at) is { Count: > 0 } pictures) entries.Add(new FeedEntry(key, title, author, null, pictures[0], when, page ?? Url(at, links.FirstOrDefault().Href), null, null, pictures, null) { Number = NumberOf(page, title) });
        }
        string? Link(string rel) => Url(at, (string?)root.Elements(A + "link").FirstOrDefault(l => (string?)l.Attribute("rel") == rel)?.Attribute("href"));
        var search = root.Elements(A + "link").Where(l => (string?)l.Attribute("rel") == "search").Select(l => (string?)l.Attribute("href")).FirstOrDefault(h => h?.Contains("{searchTerms}") == true);
        return new FeedPage(Plain(Text(root.Element(A + "title")), 200) ?? at.Host, Text(root.Element(A + "author")?.Element(A + "name")), Url(at, Text(root.Element(A + "icon")) ?? Text(root.Element(A + "logo"))),
            shelves.Count > 0 || root.ToString().Contains("opds-spec.org"), shelves, entries, alone ? null : Link("next"), search == null ? null : new Uri(at, search.Replace("{searchTerms}", "ATHENAEUM")).AbsoluteUri.Replace("ATHENAEUM", "{searchTerms}"));
    }

    private static FeedPage Rss(XElement c, Uri at)
    {
        List<FeedEntry> entries = [];
        foreach (var i in c.Elements("item"))
        {
            var html = Text(i.Element(Content + "encoded")) is { } full && full.Contains("<img", StringComparison.OrdinalIgnoreCase) ? full : Text(i.Element("description")) ?? Text(i.Element(Content + "encoded"));
            var page = Url(at, Text(i.Element("link")));
            var title = Plain(Text(i.Element("title")), 300) ?? "?";
            var files = i.Elements("enclosure").Concat(i.Descendants(Media + "content")).Select(e => (Type: (string?)e.Attribute("type") ?? ((string?)e.Attribute("medium") == "image" ? "image/*" : ""), Href: Url(at, (string?)e.Attribute("url")))).Where(e => e.Href != null).ToList();
            var file = files.Select(f => (f, Rank: Rank(f.Type, f.Href!))).Where(f => f.Rank > 0).OrderBy(f => f.Rank).Select(f => f.f).FirstOrDefault();
            // The picture itself first, then those of the text: the strip is often only there.
            var pictures = file.Href != null ? [] : Pictures(html, at);
            if (file.Href == null && pictures.Count == 0) pictures = files.Where(f => f.Type.StartsWith("image/")).Select(f => f.Href!).Distinct().Take(60).ToList();
            var cover = Url(at, (string?)i.Descendants(Media + "thumbnail").FirstOrDefault()?.Attribute("url")) ?? pictures.FirstOrDefault();
            entries.Add(new FeedEntry(Text(i.Element("guid")) ?? page ?? title, title, Text(i.Element(Dc + "creator")) ?? Text(i.Element("author")), Plain(html), cover, Date(Text(i.Element("pubDate")) ?? Text(i.Element(Dc + "date"))), page, file.Href, file.Type, pictures, null)
            { Number = NumberOf(page, title) });
        }
        return new FeedPage(Plain(Text(c.Element("title")), 200) ?? at.Host, Text(c.Element(Itunes + "author")) ?? Text(c.Element(Dc + "creator")), Url(at, Text(c.Element("image")?.Element("url"))), false, [], entries, null, null);
    }

    /// <summary>OPDS 2: the same, in JSON.</summary>
    private static FeedPage Json(JsonNode root, Uri at)
    {
        static string? S(JsonNode? n) => n is JsonValue v ? v.ToString() : n is JsonArray a ? S(a.FirstOrDefault()) : n is JsonObject o ? S(o["name"]) ?? S(o.FirstOrDefault().Value) : null;
        var publications = (root["publications"] as JsonArray ?? []).Concat((root["groups"] as JsonArray ?? []).SelectMany(g => g?["publications"] as JsonArray ?? [])).OfType<JsonObject>();
        var entries = publications.Select(p =>
        {
            var file = (p["links"] as JsonArray ?? []).Where(l => S(l?["rel"]) is Acquire or Acquire + "/open-access" or "enclosure").Select(l => (Type: S(l!["type"]), Href: S(l["href"]) ?? "")).Select(l => (l, Rank: Rank(l.Type, l.Href))).Where(l => l.Rank > 0).OrderBy(l => l.Rank).Select(l => l.l).FirstOrDefault();
            var title = S(p["metadata"]?["title"]) ?? "?";
            return new FeedEntry(S(p["metadata"]?["identifier"]) ?? file.Href ?? title, title, S(p["metadata"]?["author"]), Plain(S(p["metadata"]?["description"])), Url(at, S((p["images"] as JsonArray)?.FirstOrDefault()?["href"])),
                Date(S(p["metadata"]?["published"]) ?? S(p["metadata"]?["modified"])), null, Url(at, file.Href), file.Type, [], null);
        }).Where(e => e.File != null).ToList();
        var shelves = (root["navigation"] as JsonArray ?? []).Select(n => (Title: S(n?["title"]) ?? "?", Href: Url(at, S(n?["href"])))).Where(n => n.Href != null).Select(n => new Shelf(n.Title, n.Href!, null)).ToList();
        string? Link(string rel) => S((root["links"] as JsonArray ?? []).FirstOrDefault(l => S(l?["rel"]) == rel)?["href"]);
        var search = Link("search");
        return new FeedPage(S(root["metadata"]?["title"]) ?? at.Host, null, null, true, shelves, entries, Url(at, Link("next")),
            search == null ? null : new Uri(at, Template().Replace(search, "?query=ATHENAEUM").Replace("{searchTerms}", "ATHENAEUM")).AbsoluteUri.Replace("ATHENAEUM", "{searchTerms}"));
    }

    /// <summary>The pictures of a text, without those that only count the readers or show a button.</summary>
    private static List<string> Pictures(string? html, Uri at)
    {
        if (html == null) return [];
        List<string> list = [];
        foreach (Match m in Img().Matches(html))
        {
            var tag = m.Value;
            if (Tiny().IsMatch(tag)) continue;
            var src = Src().Match(tag) is { Success: true } s ? Url(at, s.Groups[1].Value) : null;
            if (src == null || Counters().IsMatch(src) || list.Contains(src)) continue;
            list.Add(src);
            if (list.Count == 60) break;
        }
        return list;
    }

    /// <summary>The number of a strip: at the end of its address, or in its title.</summary>
    private static double? NumberOf(string? page, string title) =>
        page != null && Last().Match(new Uri(page).AbsolutePath) is { Success: true } m ? double.Parse(m.Groups[1].Value)
            : Named().Match(title) is { Success: true } t ? double.Parse(t.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    [GeneratedRegex(@"<[^>]+>")] private static partial Regex Tags();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"<img\b[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex Img();
    [GeneratedRegex(@"\bsrc\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase)] private static partial Regex Src();
    [GeneratedRegex(@"\b(?:width|height)\s*[=:]\s*[""']?[01](?:px)?\b", RegexOptions.IgnoreCase)] private static partial Regex Tiny();
    [GeneratedRegex(@"feedburner|feedsportal|doubleclick|gravatar|/emoji/|pixel\.|/pixel|stats\.|badge|button|share|\bads?\.", RegexOptions.IgnoreCase)] private static partial Regex Counters();
    [GeneratedRegex(@"/(\d{1,6})/?$")] private static partial Regex Last();
    [GeneratedRegex(@"(?:#|\b(?:episode|épisode|ep\.?|chapter|chapitre|ch\.?|strip|page|part|partie|no\.?)\s*)(\d{1,6}(?:\.\d{1,2})?)\b", RegexOptions.IgnoreCase)] private static partial Regex Named();
    [GeneratedRegex(@"/ebooks/\d+\.opds$")] private static partial Regex GutenbergPage();
    [GeneratedRegex(@"\{\?[^}]*\}")] private static partial Regex Template();
}

/// <summary>Puts what was fetched where the library looks: the right folder, the right name, and only files that are books.</summary>
public static class Shelving
{
    /// <summary>A name that Windows and Linux both accept.</summary>
    public static string Name(string s, int max = 110)
    {
        var bad = Path.GetInvalidFileNameChars().Concat("<>:\"/\\|?*").ToHashSet();
        var t = string.Concat(s.Replace(": ", " - ").Select(c => c < 32 ? ' ' : bad.Contains(c) ? '_' : c));
        t = string.Join(' ', t.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim('.', ' ', '_');
        if (t.Length > max) t = t[..max].TrimEnd('.', ' ');
        return t.Length == 0 || new[] { "CON", "PRN", "AUX", "NUL", "COM1", "LPT1" }.Contains(t.ToUpperInvariant()) ? "_" + t : t;
    }

    /// <summary>What the file really is, by its first bytes: ".epub", ".cbz", ".pdf", ".cbr", ".cb7", or "zip" for a bundle of sounds.</summary>
    public static string Kind(string path)
    {
        var head = new byte[8];
        using (var f = File.OpenRead(path)) _ = f.ReadAtLeast(head, 8, false);
        if (head.AsSpan().StartsWith("%PDF"u8)) return ".pdf";
        if (head.AsSpan().StartsWith("Rar!"u8)) return ".cbr";
        if (head.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x37, 0x7A, 0xBC, 0xAF])) return ".cb7";
        if (head.AsSpan().StartsWith("PK"u8))
            try
            {
                using var zip = ZipFile.OpenRead(path);
                if (zip.GetEntry("META-INF/container.xml") != null) return ".epub";
                if (zip.Entries.Any(e => Sound(e.Name))) return "zip";
                if (zip.Entries.Any(e => Path.GetExtension(e.Name).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp" or ".avif" or ".gif")) return ".cbz";
            }
            catch (InvalidDataException) { }
        throw new ServiceException("Ce qui est arrivé n'est pas un livre.");
    }

    public static bool Sound(string name) => Path.GetExtension(name).ToLowerInvariant() is ".mp3" or ".m4b" or ".m4a" or ".ogg" or ".opus" or ".flac";

    /// <summary>What a picture is, by its first bytes. Null: not a picture (a page that says "not found", for instance).</summary>
    public static string? Picture(byte[] d) => d.Length < 16 ? null : d.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8]) ? ".jpg" : d.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]) ? ".png"
        : d.AsSpan().StartsWith("GIF8"u8) ? ".gif" : d.AsSpan(8).StartsWith("WEBP"u8) ? ".webp" : d.AsSpan(4).StartsWith("ftypavif"u8) ? ".avif" : null;

    /// <summary>Written beside its place first, so that a scan never sees half a book. False: it was there already.</summary>
    public static bool Place(string temp, string target)
    {
        if (File.Exists(target)) { File.Delete(temp); return false; }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var near = Path.Combine(Path.GetDirectoryName(target)!, "." + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4)) + ".part");
            File.Copy(temp, near, true);
            File.Move(near, target);
            File.Delete(temp);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new ServiceException("Athenaeum ne peut pas écrire dans le dossier de cette bibliothèque.", e.Message); }
    }

    /// <summary>The pages of an episode as a CBZ, with what is known about it inside.</summary>
    public static void Bind(string path, List<(byte[] Data, string Kind)> pages, string series, double number, FeedEntry e)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        for (var i = 0; i < pages.Count; i++)
        {
            using var s = zip.CreateEntry($"{i + 1:000}{pages[i].Kind}", CompressionLevel.NoCompression).Open();
            s.Write(pages[i].Data);
        }
        var info = new XElement("ComicInfo", new XElement("Title", e.Title), new XElement("Series", series), new XElement("Number", number.ToString(CultureInfo.InvariantCulture)),
            e.Summary is { } about ? new XElement("Summary", about) : null, e.Author is { } by ? new XElement("Writer", by) : null, e.Page is { } web ? new XElement("Web", web) : null,
            e.At is { } d ? new object[] { new XElement("Year", d.Year), new XElement("Month", d.Month), new XElement("Day", d.Day) } : null, new XElement("PageCount", pages.Count));
        using var x = zip.CreateEntry("ComicInfo.xml").Open();
        new XDocument(new XDeclaration("1.0", "utf-8", null), info).Save(x);
    }

    /// <summary>The sounds of a bundle, each beside the others in the folder of the audiobook.</summary>
    public static int Unpack(string temp, string folder)
    {
        var n = 0;
        try
        {
            Directory.CreateDirectory(folder);
            using var zip = ZipFile.OpenRead(temp);
            foreach (var e in zip.Entries.Where(e => Sound(e.Name)).Take(2000))
            {
                var to = Path.Combine(folder, Name(Path.GetFileNameWithoutExtension(e.Name)) + Path.GetExtension(e.Name).ToLowerInvariant());
                if (File.Exists(to) || e.Length > 2_000_000_000) continue;
                e.ExtractToFile(to + ".part", true);
                File.Move(to + ".part", to);
                n++;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new ServiceException("Athenaeum ne peut pas écrire dans le dossier de cette bibliothèque.", e.Message); }
        File.Delete(temp);
        return n;
    }
}
