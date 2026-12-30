using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace AthenaeumServer.Podcasts;

public record FeedItem(string Guid, string Title, string? Summary, DateTime? PublishedAt, string AudioUrl, string? Mime, long Size, double? Duration, string? Image, int? Number, int? Season)
{
    /// <summary>Its page on the site of the show.</summary>
    public string? Page { get; init; }
}
public record FeedData(string Title, string? Author, string? Summary, string? Image, string? Site, bool Explicit, List<FeedItem> Items);
/// <summary>What the address answered: the feed, or "nothing new since last time".</summary>
public record FeedAnswer(FeedData? Feed, string? ETag, DateTimeOffset? Modified);

public class FeedException(string message) : Exception(message);

/// <summary>Reads podcast feeds (RSS 2.0 with the iTunes tags) and downloads their episodes.</summary>
public partial class FeedReader
{
    private static readonly XNamespace It = "http://www.itunes.com/dtds/podcast-1.0.dtd";
    private readonly HttpClient _open = Client(true), _guarded = Client(false);

    /// <summary>
    /// The address of a feed is typed by an administrator: it may be on the home network. What a feed itself points to (episodes, pictures, another address)
    /// may not, unless the feed is there too: a feed from the internet has no business with the devices of the house.
    /// </summary>
    private static HttpClient Client(bool home, bool packed = true)
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = packed ? DecompressionMethods.All : DecompressionMethods.None, MaxAutomaticRedirections = 12, PooledConnectionLifetime = TimeSpan.FromMinutes(10), ConnectTimeout = TimeSpan.FromSeconds(20),
        };
        if (!home) handler.ConnectCallback = async (ctx, ct) =>
        {
            var found = await Dns.GetHostAddressesAsync(ctx.DnsEndPoint.Host, ct);
            // Behind a proxy it is the proxy that is called, and it may well be on the home network: then the address that is asked for is looked at.
            var allowed = IsProxy(ctx.DnsEndPoint) && !Home(ctx.InitialRequestMessage) ? found : found.Where(a => !IsHome(a)).ToArray();
            if (allowed.Length == 0) throw new HttpRequestException($"{ctx.DnsEndPoint.Host} is an address of the local network");
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try { await socket.ConnectAsync(allowed, ctx.DnsEndPoint.Port, ct); return new NetworkStream(socket, true); }
            catch { socket.Dispose(); throw; }
        };
        var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"AthenaeumServer/{Plugins.PluginManager.ServerVersion} (podcasts; +https://github.com/Synthmania89/athenaeum-server)");
        return client;
    }

    /// <summary>What a proxy is asked for is a device of the house. A tunnel is asked for to the proxy itself, and says where it leads in "Host".</summary>
    private static bool Home(HttpRequestMessage asked)
    {
        var host = asked.Headers.Host is { Length: > 0 } h ? Regex.Replace(h, @":\d+$", "") : asked.RequestUri?.Host ?? "";
        host = host.Trim('[', ']');
        return host.Length == 0 || host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) || (IPAddress.TryParse(host, out var ip) ? IsHome(ip) : !host.Contains('.'));
    }

    private static bool IsProxy(DnsEndPoint at) => new[] { "http://example.com", "https://example.com" }.Select(x => HttpClient.DefaultProxy.GetProxy(new Uri(x))).Any(p => p != null && p.Port == at.Port && p.Host.Trim('[', ']').Equals(at.Host, StringComparison.OrdinalIgnoreCase));

    public static bool IsHome(IPAddress a)
    {
        if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
        if (IPAddress.IsLoopback(a) || a.Equals(IPAddress.Any) || a.Equals(IPAddress.IPv6Any) || a.IsIPv6LinkLocal || a.IsIPv6UniqueLocal || a.IsIPv6SiteLocal) return true;
        if (a.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = a.GetAddressBytes();
        return b[0] is 10 or 0 || b[0] == 172 && b[1] is >= 16 and < 32 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254 || b[0] == 100 && b[1] is >= 64 and < 128;
    }

    private static async Task<bool> OnHomeNetwork(string url, CancellationToken ct)
    {
        try { return (await Dns.GetHostAddressesAsync(new Uri(url).IdnHost, ct)).Any(IsHome); } catch (Exception ex) when (ex is SocketException or UriFormatException) { return false; }
    }

    public async Task<FeedAnswer> ReadAsync(string url, string? etag, DateTimeOffset? modified, CancellationToken ct)
    {
        var (channel, tag, since) = await ChannelAsync(url, etag, modified, ct);
        return new(channel == null ? null : Parse(channel), tag, since);
    }

    /// <summary>
    /// The feed itself. Null: nothing new since last time. Big hosts keep copies in many places, and one of them may be cut or damaged while the others are
    /// whole: it is asked again, and once without being packed, before anybody is told that there is no feed there.
    /// </summary>
    public async Task<(XElement? Channel, string? ETag, DateTimeOffset? Modified)> ChannelAsync(string url, string? etag, DateTimeOffset? modified, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) throw new FeedException("Cette adresse n'est pas celle d'un flux.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(90));
        // One on the internet does not lead to a device of the house, even by sending the server on to another address.
        var home = await OnHomeNetwork(url, limit.Token);
        for (var attempt = 0; ; attempt++)
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, u);
                req.Headers.TryAddWithoutValidation("Accept", "application/rss+xml, application/xml;q=0.9, text/xml;q=0.9, */*;q=0.5");
                if (etag != null) req.Headers.TryAddWithoutValidation("If-None-Match", etag);
                if (modified != null) req.Headers.IfModifiedSince = modified;
                // By another line each time: the first one leads to the same copy.
                using var again = attempt == 0 ? null : Client(home, attempt % 2 == 0);
                using var res = await (again ?? (home ? _open : _guarded)).SendAsync(req, HttpCompletionOption.ResponseHeadersRead, limit.Token);
                if (res.StatusCode == HttpStatusCode.NotModified) return (null, etag, modified);
                if (!res.IsSuccessStatusCode)
                {
                    if ((int)res.StatusCode >= 500 && attempt < 2) { await Task.Delay(TimeSpan.FromSeconds(2), limit.Token); continue; }
                    throw new FeedException(res.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone ? "Ce flux n'existe plus à cette adresse." : "Le site du flux répond par une erreur.");
                }
                await using var body = await res.Content.ReadAsStreamAsync(limit.Token);
                using var copy = new MemoryStream();
                var buffer = new byte[81920]; int n;
                while ((n = await body.ReadAsync(buffer, limit.Token)) > 0)
                {
                    copy.Write(buffer, 0, n);
                    if (copy.Length > 80_000_000) throw new FeedException("Ce flux est trop gros.");
                }
                copy.Position = 0;
                return (Channel(copy), res.Headers.ETag?.ToString(), res.Content.Headers.LastModified);
            }
            catch (Exception ex) when (attempt < 4 && !limit.IsCancellationRequested && ex is InvalidDataException or XmlException or HttpIOException or HttpRequestException && !Page(ex)) { await Task.Delay(TimeSpan.FromMilliseconds(400 * (attempt + 1)), limit.Token); }
            catch (Exception ex) when (ex is XmlException or InvalidDataException) { throw new FeedException("Cette adresse ne donne pas un flux de podcast."); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new FeedException("Le site du flux ne répond pas."); }
            catch (Exception ex) when (ex is HttpRequestException or IOException) { throw new FeedException("Le site du flux ne répond pas."); }
    }

    /// <summary>It fails at the very beginning: a web page, and not a feed that was cut.</summary>
    private static bool Page(Exception ex) => ex is XmlException { LineNumber: <= 60, LinePosition: < 4000 } x && !x.Message.Contains("Unexpected end of file", StringComparison.OrdinalIgnoreCase);

    private static XElement Channel(Stream xml)
    {
        // The reader finds the encoding by itself (XML declaration or BOM).
        using var r = XmlReader.Create(xml, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, CheckCharacters = false });
        return XDocument.Load(r).Root?.Element("channel") ?? throw new FeedException("Cette adresse ne donne pas un flux de podcast.");
    }

    public static FeedData Parse(XElement channel)
    {
        var cover = channel.Element(It + "image")?.Attribute("href")?.Value ?? channel.Element("image")?.Element("url")?.Value;
        var site = Text(channel.Element("link")?.Value);
        var items = new List<FeedItem>(); var said = new List<FeedPictures.Said>();
        foreach (var e in channel.Elements("item"))
        {
            var sound = e.Elements("enclosure").FirstOrDefault(x => (x.Attribute("type")?.Value ?? "audio").StartsWith("audio", StringComparison.OrdinalIgnoreCase)) ?? e.Element("enclosure");
            var url = sound?.Attribute("url")?.Value.Trim();
            var type = sound?.Attribute("type")?.Value;
            if (string.IsNullOrEmpty(url) || type?.StartsWith("video", StringComparison.OrdinalIgnoreCase) == true || !Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) continue;
            var title = Text(e.Element("title")?.Value) ?? Text(e.Element(It + "title")?.Value) ?? "?";
            var guid = e.Element("guid")?.Value.Trim();
            var page = Text(e.Element("link")?.Value);
            said.Add(FeedPictures.Read(e));
            _ = long.TryParse(sound!.Attribute("length")?.Value, out var size);
            items.Add(new FeedItem(string.IsNullOrEmpty(guid) ? url : guid, title, Plain(e.Element(XName.Get("encoded", "http://purl.org/rss/1.0/modules/content/"))?.Value ?? e.Element("description")?.Value ?? e.Element(It + "summary")?.Value),
                Date(e.Element("pubDate")?.Value), url, type, size > 1000 ? size : 0, Seconds(e.Element(It + "duration")?.Value), null,
                Int(e.Element(It + "episode")?.Value), Int(e.Element(It + "season")?.Value)) { Page = page != null && page != site && page.StartsWith("http") ? page : null });
        }
        var pictures = FeedPictures.Choose(said, cover);
        for (var n = 0; n < items.Count; n++) if (pictures[n].Image is { } own) items[n] = items[n] with { Image = own };
        return new(Text(channel.Element("title")?.Value) ?? "?", Text(channel.Element(It + "author")?.Value), Plain(channel.Element("description")?.Value ?? channel.Element(It + "summary")?.Value),
            cover, site,
            channel.Element(It + "explicit")?.Value.Trim().ToLowerInvariant() is "yes" or "true", items.DistinctBy(x => x.Guid).ToList());
    }

    /// <summary>Downloads an episode to <paramref name="path"/> without its extension, which comes from what is received. Gives the full path.</summary>
    public async Task<string> DownloadAsync(string url, string feedUrl, string path, IProgress<(long Done, long Total)> progress, CancellationToken ct)
    {
        var client = await OnHomeNetwork(feedUrl, ct) ? _open : _guarded;
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stall.CancelAfter(TimeSpan.FromSeconds(60));
        var part = path + ".part";
        try
        {
            using var res = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, stall.Token);
            if (!res.IsSuccessStatusCode) throw new FeedException("Le site de l'épisode répond par une erreur.");
            var mime = res.Content.Headers.ContentType?.MediaType ?? "";
            if (mime.StartsWith("text/", StringComparison.OrdinalIgnoreCase) || mime.Contains("json") || mime.Contains("xml")) throw new FeedException("Le site a répondu une page au lieu du son.");
            var ext = Extension(mime, res.RequestMessage?.RequestUri?.AbsolutePath ?? url);
            var total = res.Content.Headers.ContentLength ?? 0;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await using (var from = await res.Content.ReadAsStreamAsync(stall.Token))
            await using (var to = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 17, true))
            {
                var buffer = new byte[1 << 17]; long done = 0; int n;
                while ((n = await from.ReadAsync(buffer, stall.Token)) > 0)
                {
                    stall.CancelAfter(TimeSpan.FromSeconds(60));
                    await to.WriteAsync(buffer.AsMemory(0, n), stall.Token);
                    done += n; progress.Report((done, total));
                    // The books are on the same disk: a download can wait for a page, not the other way round.
                    if (Background.Courtesy.Busy) await Task.Delay(60, ct);
                }
                if (total > 0 && done < total) throw new FeedException("Le téléchargement a été coupé.");
                if (done < 2000) throw new FeedException("Le fichier reçu est vide.");
            }
            File.Move(part, path + ext, true);
            return path + ext;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new FeedException("Le site ne répond plus."); }
        catch (HttpRequestException) { throw new FeedException("Le site de l'épisode ne répond pas."); }
        catch (UnauthorizedAccessException) { throw new FeedException("Le serveur n'a pas le droit d'écrire dans ce dossier."); }
        catch (IOException ex) when (ex is not HttpIOException) { throw new FeedException("Écriture impossible dans ce dossier : le disque est peut-être plein."); }
        catch (HttpIOException) { throw new FeedException("Le téléchargement a été coupé."); }
        finally { try { if (File.Exists(part)) File.Delete(part); } catch (IOException) { /* next time */ } }
    }

    /// <summary>What a feed leads to, read whole: a page of the site of the show, a picture. Null: nothing there, or more than <paramref name="max"/> bytes.</summary>
    public async Task<(byte[] Data, string Mime, Uri At)?> FetchAsync(string url, string? feedUrl, int max, CancellationToken ct, string accept = "*/*")
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return null;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(40));
        try
        {
            var client = feedUrl != null && await OnHomeNetwork(feedUrl, limit.Token) ? _open : _guarded;
            using var req = new HttpRequestMessage(HttpMethod.Get, u);
            req.Headers.TryAddWithoutValidation("Accept", accept);
            using var res = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (!res.IsSuccessStatusCode || res.Content.Headers.ContentLength > max) return null;
            await using var body = await res.Content.ReadAsStreamAsync(limit.Token);
            using var copy = new MemoryStream();
            var buffer = new byte[81920]; int n;
            while ((n = await body.ReadAsync(buffer, limit.Token)) > 0) { copy.Write(buffer, 0, n); if (copy.Length > max) return null; }
            return (copy.ToArray(), res.Content.Headers.ContentType?.MediaType ?? "", res.RequestMessage?.RequestUri ?? u);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is OperationCanceledException or HttpRequestException or IOException) { return null; }
    }

    private static string Extension(string mime, string path)
    {
        var own = Path.GetExtension(path).ToLowerInvariant();
        if (own is ".mp3" or ".m4a" or ".m4b" or ".ogg" or ".opus" or ".aac" or ".flac" or ".wav") return own;
        return mime.ToLowerInvariant() switch { "audio/mp4" or "audio/x-m4a" or "audio/m4a" => ".m4a", "audio/ogg" or "application/ogg" => ".ogg", "audio/opus" => ".opus", "audio/aac" or "audio/aacp" => ".aac", "audio/flac" or "audio/x-flac" => ".flac", "audio/wav" or "audio/x-wav" => ".wav", _ => ".mp3" };
    }

    /// <summary>A name both Windows and Linux accept.</summary>
    public static string FileName(string s, int max = 120)
    {
        s = Bad().Replace(s, m => m.Value is ":" or "/" or "\\" or "|" ? " - " : "");
        s = Spaces().Replace(s, " ").Trim(' ', '.', '-');
        if (s.Length > max) s = Scanning.NameParser.Whole(s[..max]).TrimEnd(' ', '.', '-');
        if (s.Length == 0) s = "Podcast";
        return Reserved().IsMatch(s) ? "_" + s : s;
    }

    private static string? Text(string? s) { s = s == null ? null : Spaces().Replace(WebUtility.HtmlDecode(s), " ").Trim(); return string.IsNullOrEmpty(s) ? null : s; }
    private static int? Int(string? s) => int.TryParse(s, out var n) && n > 0 ? n : null;

    /// <summary>The notes of an episode, without their HTML but with their paragraphs.</summary>
    private static string? Plain(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        var s = Breaks().Replace(html, "\n");
        s = WebUtility.HtmlDecode(Tags().Replace(s, ""));
        s = Many().Replace(string.Join('\n', s.Split('\n').Select(l => l.Trim())), "\n\n").Trim();
        return s.Length == 0 ? null : s.Length > 12000 ? s[..12000] : s;
    }

    private static DateTime? Date(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        // "Tue, 02 Jan 2024 05:00:00 PST": .NET knows GMT, not the letters of the American zones.
        s = Zones().Replace(s.Trim(), m => " " + m.Groups[1].Value switch { "EST" or "CDT" => "-0500", "EDT" => "-0400", "CST" or "MDT" => "-0600", "MST" or "PDT" => "-0700", "PST" => "-0800", _ => "+0000" });
        s = Weekday().Replace(s, "");
        return DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeUniversal, out var d) ? d.UtcDateTime : null;
    }

    private static double? Seconds(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        double total = 0;
        foreach (var p in s.Trim().Split(':')) { if (!double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || v < 0) return null; total = total * 60 + v; }
        return total > 0 ? total : null;
    }

    [GeneratedRegex("[<>:\"/\\\\|?*\\x00-\\x1f]")] private static partial Regex Bad();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)", RegexOptions.IgnoreCase)] private static partial Regex Reserved();
    [GeneratedRegex(@"<br\s*/?>|</p>|</div>|</li>|</h\d>", RegexOptions.IgnoreCase)] private static partial Regex Breaks();
    [GeneratedRegex("<[^>]*>")] private static partial Regex Tags();
    [GeneratedRegex(@"\n{3,}")] private static partial Regex Many();
    [GeneratedRegex(@"\s(EST|EDT|CST|CDT|MST|MDT|PST|PDT|UT|UTC|Z)$")] private static partial Regex Zones();
    [GeneratedRegex(@"^[A-Za-z]+,\s*")] private static partial Regex Weekday();
}
