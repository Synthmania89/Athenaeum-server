using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Athenaeum.Plugins;
using AthenaeumServer.Podcasts;

namespace AthenaeumServer.Metadata;

/// <summary>A show, to ask for all its episodes at once.</summary>
public record ShowQuery(string Show, string? Feed, IReadOnlyDictionary<string, string> Ids)
{
    /// <summary>When the newest of the episodes that are looked for came out: what was read before is too old for it.</summary>
    public DateTime? Newest { get; init; }
}

/// <summary>A source that lists everything a show has made, with the pictures: its own site, its channel.</summary>
public interface IEpisodeCatalogue
{
    Task<IReadOnlyList<EpisodeResult>> EpisodesAsync(ShowQuery show, CancellationToken ct);
    /// <summary>For an episode that was listed without a picture: that of its page.</summary>
    Task<string?> PictureAsync(EpisodeResult episode, ShowQuery show, CancellationToken ct) => Task.FromResult<string?>(null);
}

// ============================================================================ the site of the show (podcasts, no key)

/// <summary>
/// The site that a feed names. Many shows put a picture for each episode there, and none in the feed. It is read as search engines read it: the list
/// of its pages (sitemap), its own news feeds, and the picture a page gives to whoever shares it. What robots.txt closes stays closed.
/// </summary>
public partial class ShowSiteProvider(IHttpClientFactory http, IPluginSettings settings, FeedReader reader, RssPodcastProvider rss, ILogger<ShowSiteProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(400)), IMetadataProvider, IEpisodeProvider, IEpisodeCatalogue
{
    public string Key => "showsite";
    public string Name => "Site du podcast";
    public string IdLabel => "Adresse du site";
    public override string Description => "Podcasts : la page de chaque épisode sur le site de l'émission, avec son image. Le site est celui que donne le flux.";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Podcast };
    public string? UrlFor(string id) => id.StartsWith("http") ? id : null;
    /// <summary>It has no directory: a show leads to it.</summary>
    public Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct) => Task.FromResult<IReadOnlyList<MetadataCandidate>>([]);
    public Task<MetadataResult?> GetAsync(string id, CancellationToken ct) => Task.FromResult<MetadataResult?>(null);
    public override Task<ProviderCheck> CheckAsync(CancellationToken ct) => Task.FromResult(new ProviderCheck(true, "ok"));

    /// <summary>Everything a site told.</summary>
    public sealed record Site(string Address, DateTime At, List<EpisodeResult> Episodes, string? Channel);
    private readonly ConcurrentDictionary<string, Site> _known = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _one = new(1, 1);
    private readonly ConcurrentDictionary<string, string?> _pages = new();

    // Places where a show has a page but that are not its site: directories, networks, hosts.
    [GeneratedRegex(@"(?:^|\.)(?:youtube|youtu|apple|spotify|google|facebook|instagram|twitter|x|tiktok|patreon|linktr|beacons|discord|twitch|reddit|spreaker|anchor|megaphone|soundcloud|iheart|stitcher|audible|amazon|deezer|castbox|podchaser|podlink|pod|linkedin|threads|t|bit|lnk)\.(?:com|be|fm|ee|ai|tv|co|link|gg|me|to|net|ly|bio)$", RegexOptions.IgnoreCase)] private static partial Regex Elsewhere();

    /// <summary>The site of a show: the one an administrator wrote, else that of the feed.</summary>
    public async Task<Site?> SiteAsync(ShowQuery q, CancellationToken ct)
    {
        var address = q.Ids.GetValueOrDefault(Key) ?? (q.Feed == null ? null : (await rss.ShowAsync(q.Feed, ct))?.Site);
        if (address == null || !Uri.TryCreate(address, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https") || Elsewhere().IsMatch(u.Host)) return null;
        address = u.GetLeftPart(UriPartial.Path).TrimEnd('/');
        await _one.WaitAsync(ct);
        try
        {
            // Twice a day; sooner when an episode came out since.
            if (_known.TryGetValue(address, out var k) && k.At > DateTime.UtcNow.AddHours(-12) && !(q.Newest > k.At.AddHours(-6) && k.At < DateTime.UtcNow.AddHours(-1))) return k;
            MetadataContext.Fresh.Value = false;
            var site = await ReadAsync(u, q.Feed, ct);
            log.LogInformation("Site of {Show} ({Address}): {Count} pages, {Pictures} with a picture", q.Show, address, site.Episodes.Count, site.Episodes.Count(e => e.Image != null));
            return _known[address] = site;
        }
        finally { _one.Release(); }
    }

    public async Task<IReadOnlyList<EpisodeResult>> EpisodesAsync(ShowQuery show, CancellationToken ct) => (await SiteAsync(show, ct))?.Episodes ?? [];

    public async Task<IReadOnlyList<EpisodeResult>> FindEpisodesAsync(EpisodeQuery q, CancellationToken ct)
    {
        var show = new ShowQuery(q.Show, q.Feed, q.ShowIds) { Newest = q.PublishedAt };
        var best = MetadataService.Alike(await EpisodesAsync(show, ct), q).Take(12).ToList();
        for (var n = 0; n < Math.Min(best.Count, 4); n++) if (best[n].Image == null && await PictureAsync(best[n], show, ct) is { } own) best[n] = best[n] with { Image = own };
        return best;
    }

    // ------------------------------------------------------------------ reading a site

    private const int Page = 6_000_000, List = 12_000_000;
    private async Task<string?> TextAsync(Robots robots, Uri u, string? feed, int max, CancellationToken ct)
    {
        if (!robots.Allows(u.PathAndQuery)) return null;
        await Task.Delay(250, ct);
        var got = await reader.FetchAsync(u.AbsoluteUri, feed, max, ct, "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.5");
        return got == null || got.Value.Mime.StartsWith("image/") || got.Value.Mime.StartsWith("audio/") ? null : Decode(got.Value.Data);
    }
    /// <summary>A sitemap may be packed.</summary>
    private static string Decode(byte[] b)
    {
        if (b is [0x1f, 0x8b, ..])
        {
            using var z = new System.IO.Compression.GZipStream(new MemoryStream(b), System.IO.Compression.CompressionMode.Decompress);
            using var all = new MemoryStream(); var some = new byte[81920]; int n;
            while ((n = z.Read(some)) > 0 && all.Length < 40_000_000) all.Write(some, 0, n);
            b = all.ToArray();
        }
        return Encoding.UTF8.GetString(b).TrimStart('\uFEFF');
    }

    private async Task<Site> ReadAsync(Uri home, string? feed, CancellationToken ct)
    {
        var root = new Uri(home.GetLeftPart(UriPartial.Authority));
        var robots = Robots.Parse(await TextAsync(Robots.Open, new Uri(root, "/robots.txt"), feed, 500_000, ct));
        var found = new Dictionary<string, EpisodeResult>(StringComparer.OrdinalIgnoreCase);
        void Add(string? title, string? image, string? page, DateTime? at)
        {
            title = WebUtility.HtmlDecode(title ?? "").Trim();
            var key = page?.Split('#')[0].TrimEnd('/') ?? title;
            if (key.Length == 0) return;
            if (title.Length == 0 && page != null) title = Slug(page);
            if (title.Length < 3) return;
            found[key] = found.TryGetValue(key, out var e)
                ? e with { Image = e.Image ?? image, PublishedAt = e.PublishedAt ?? at, Title = e.Title.Length >= title.Length ? e.Title : title }
                : new EpisodeResult(Key, key, title) { Image = image, Url = page, PublishedAt = at };
        }

        var html = await TextAsync(robots, home, feed, Page, ct) ?? "";
        // The feeds of its news, written by the site or known from the shape of its addresses.
        var feeds = Alternates().Matches(html).Select(m => Attribute(m.Value, "href")).OfType<string>().Concat(Blogs().Matches(html).Select(m => m.Groups[1].Value + ".atom"))
            .Select(x => Uri.TryCreate(home, WebUtility.HtmlDecode(x), out var a) ? a : null).OfType<Uri>().Where(a => a.Host == home.Host && !a.AbsolutePath.Contains("comment", StringComparison.OrdinalIgnoreCase) && a.AbsoluteUri != feed).DistinctBy(a => a.AbsoluteUri).Take(4);
        foreach (var a in feeds)
            try
            {
                if (await TextAsync(robots, a, feed, List, ct) is not { } xml || Load(xml)?.Root is not { } x) continue;
                XNamespace atom = "http://www.w3.org/2005/Atom";
                var entries = x.Name == atom + "feed" ? x.Elements(atom + "entry").ToList() : x.Element("channel")?.Elements("item").ToList() ?? [];
                var pictures = FeedPictures.Choose(entries.Select(FeedPictures.Read).ToList(), null);
                foreach (var (e, n) in entries.Select((e, n) => (e, n)))
                {
                    var link = e.Elements(atom + "link").FirstOrDefault(l => l.Attribute("rel")?.Value is null or "alternate")?.Attribute("href")?.Value ?? e.Element("link")?.Value.Trim();
                    var day = (e.Element(atom + "published") ?? e.Element("pubDate") ?? e.Element(atom + "updated"))?.Value;
                    Add((e.Element(atom + "title") ?? e.Element("title"))?.Value, pictures[n].Image ?? (pictures[n].Video is { } v ? YouTubeProvider.Picture(v) : null), link, DateTimeOffset.TryParse(day, out var d) ? d.UtcDateTime : null);
                }
            }
            catch (System.Xml.XmlException) { /* not a feed after all */ }

        // The list of its pages, with the picture and the title of each when the site is made for search engines.
        var lists = new List<Uri>(robots.Sitemaps.Select(x => Uri.TryCreate(root, x, out var a) ? a : null).OfType<Uri>().Where(a => a.Host == home.Host));
        if (lists.Count == 0) lists = [new Uri(root, "/sitemap.xml"), new Uri(root, "/sitemap_index.xml"), new Uri(root, "/wp-sitemap.xml")];
        var guessed = robots.Sitemaps.Count == 0; var read = 0; var seen = new HashSet<string>();
        var queue = new Queue<Uri>(lists);
        while (queue.Count > 0 && read < 10 && found.Count < 30_000)
        {
            var at = queue.Dequeue();
            if (!seen.Add(at.AbsoluteUri)) continue;
            read++;
            try
            {
                if (await TextAsync(robots, at, feed, List, ct) is not { } xml || Load(xml)?.Root is not { } x) continue;
                var children = x.Elements().Where(e => e.Name.LocalName == "sitemap").Select(e => e.Elements().FirstOrDefault(l => l.Name.LocalName == "loc")?.Value.Trim()).OfType<string>().ToList();
                foreach (var c in children.Where(c => !Shelves().IsMatch(c.Split('?')[0])).OrderByDescending(c => Talks().IsMatch(c.Split('?')[0])))
                    if (Uri.TryCreate(c, UriKind.Absolute, out var a) && a.Host == home.Host) queue.Enqueue(a);
                foreach (var e in x.Elements().Where(e => e.Name.LocalName == "url"))
                {
                    var page = e.Elements().FirstOrDefault(l => l.Name.LocalName == "loc")?.Value.Trim();
                    if (page == null || page.TrimEnd('/') == root.AbsoluteUri.TrimEnd('/')) continue;
                    string? In(string box, string field) => e.Elements().FirstOrDefault(l => l.Name.LocalName == box)?.Elements().FirstOrDefault(l => l.Name.LocalName == field)?.Value.Trim();
                    var image = In("video", "thumbnail_loc") ?? In("image", "loc");
                    // "lastmod" is the day of a correction: it says nothing of when the episode came out.
                    Add(In("video", "title") ?? In("image", "title") ?? In("news", "title"), image?.StartsWith("http") == true ? image : null, page, null);
                }
                // One of the usual names answered: the others are the same list.
                if (guessed && (children.Count > 0 || found.Count > 0)) { guessed = false; while (queue.Count > 0 && lists.Contains(queue.Peek())) queue.Dequeue(); }
            }
            catch (System.Xml.XmlException) { /* a page that says "not found" politely */ }
        }

        // One picture for the whole site is not that of an episode.
        var common = found.Values.Where(e => e.Image != null).GroupBy(e => e.Image!.Split('?')[0]).Where(g => g.Count() > 2).Select(g => g.Key).ToHashSet();
        var all = found.Values.Select(e => e.Image != null && common.Contains(e.Image.Split('?')[0]) ? e with { Image = null } : e).ToList();
        return new(home.GetLeftPart(UriPartial.Path).TrimEnd('/'), DateTime.UtcNow, all, YouTubeProvider.ChannelOn(html));
    }

    private static XDocument? Load(string xml)
    {
        using var r = System.Xml.XmlReader.Create(new StringReader(xml), new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore, XmlResolver = null, CheckCharacters = false });
        return XDocument.Load(r);
    }

    /// <summary>"srs-367-taylor-sheridan" is "srs 367 taylor sheridan".</summary>
    private static string Slug(string page) => Uri.TryCreate(page, UriKind.Absolute, out var u) ? Uri.UnescapeDataString(u.Segments.LastOrDefault()?.Trim('/') ?? "").Replace('-', ' ').Replace('_', ' ').Split('.')[0] : "";

    /// <summary>The picture a page gives to whoever shares it, or that of the video it shows.</summary>
    public async Task<string?> PictureAsync(EpisodeResult e, ShowQuery show, CancellationToken ct)
    {
        if (e.Url == null || !Uri.TryCreate(e.Url, UriKind.Absolute, out var u)) return null;
        if (_pages.TryGetValue(e.Url, out var known)) return known;
        var robots = Robots.Parse(await TextAsync(Robots.Open, new Uri(u, "/robots.txt"), show.Feed, 500_000, ct));
        if (await TextAsync(robots, u, show.Feed, Page, ct) is not { } html) return null;
        if (_pages.Count > 5000) _pages.Clear();
        // The one that every page of the site gives is its logo.
        var given = Metas().Matches(html).Where(m => Regex.IsMatch(Attribute(m.Value, "property") ?? Attribute(m.Value, "name") ?? "", @"^(?:og:image(?::secure_url|:url)?|twitter:image(?::src)?)$", RegexOptions.IgnoreCase))
            .Select(m => Attribute(m.Value, "content")).OfType<string>().Select(x => Uri.TryCreate(u, WebUtility.HtmlDecode(x), out var a) ? a.AbsoluteUri : null).FirstOrDefault(x => x != null);
        var video = FeedPictures.Videos(html) is { Count: 1 } one ? YouTubeProvider.Picture(one[0]) : null;
        if (given != null && (Regex.IsMatch(given, @"logo|default|favicon|\.svg", RegexOptions.IgnoreCase) || _pages.Values.Count(p => p == given) > 1)) given = null;
        return _pages[e.Url] = given ?? video;
    }

    [GeneratedRegex(@"<link\b[^>]*application/(?:rss|atom)\+xml[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex Alternates();
    [GeneratedRegex(@"href\s*=\s*[""'](/blogs/[\w\-]+)[""'/?#]", RegexOptions.IgnoreCase)] private static partial Regex Blogs();
    [GeneratedRegex(@"<meta\b[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex Metas();
    [GeneratedRegex(@"article|post|episode|podcast|blog|show|video|news|page|entr", RegexOptions.IgnoreCase)] private static partial Regex Talks();
    [GeneratedRegex(@"product|collection|categor|[/_\-]tags?[_\-.]|author|agentic|image-?sitemap|users?[_\-.]|taxonom", RegexOptions.IgnoreCase)] private static partial Regex Shelves();
    private static string? Attribute(string tag, string name) => Regex.Match(tag, $@"\b{name}\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase) is { Success: true } m ? m.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value : null;

    /// <summary>What a site lets everybody read.</summary>
    public sealed class Robots
    {
        public static readonly Robots Open = new([], []);
        private readonly List<(bool Allow, string Path, Regex Rule)> _rules;
        public IReadOnlyList<string> Sitemaps { get; }
        private Robots(List<(bool, string, Regex)> rules, List<string> maps) => (_rules, Sitemaps) = (rules, maps);

        public static Robots Parse(string? text)
        {
            if (text == null || text.TrimStart().StartsWith('<')) return Open;
            var groups = new List<(List<string> Agents, List<(bool, string, Regex)> Rules)>(); var maps = new List<string>(); var head = false;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Split('#')[0].Trim(); var at = line.IndexOf(':');
                if (at < 1) continue;
                var (field, value) = (line[..at].Trim().ToLowerInvariant(), line[(at + 1)..].Trim());
                if (field == "sitemap") { maps.Add(value); continue; }
                if (field == "user-agent") { if (!head) groups.Add(([], [])); head = true; groups[^1].Agents.Add(value.ToLowerInvariant()); continue; }
                head = false;
                if (groups.Count == 0 || field is not ("allow" or "disallow") || value.Length == 0) continue;
                groups[^1].Rules.Add((field == "allow", value, new Regex("^" + Regex.Escape(value).Replace(@"\*", ".*").Replace(@"\$", "$"), RegexOptions.None, TimeSpan.FromMilliseconds(200))));
            }
            var mine = groups.Where(g => g.Agents.Any(a => a.Length > 3 && "athenaeumserver".Contains(a))).ToList();
            if (mine.Count == 0) mine = groups.Where(g => g.Agents.Contains("*")).ToList();
            return new(mine.SelectMany(g => g.Rules).ToList(), maps);
        }

        /// <summary>The most precise rule decides, and a permission wins over a ban of the same length.</summary>
        public bool Allows(string path)
        {
            try { return _rules.Where(r => r.Rule.IsMatch(path)).OrderByDescending(r => r.Path.Length).ThenByDescending(r => r.Allow).Select(r => (bool?)r.Allow).FirstOrDefault() ?? true; }
            catch (RegexMatchTimeoutException) { return false; }
        }
    }
}

// ============================================================================ YouTube (podcasts, optional free key)

/// <summary>
/// Shows that are filmed have a picture for each episode on their channel. Without a key, the last fifteen videos are known, and those that the notes
/// of an episode lead to; with one, the whole channel.
/// </summary>
public partial class YouTubeProvider(IHttpClientFactory http, IPluginSettings settings, ShowSiteProvider sites, RssPodcastProvider rss, ILogger<YouTubeProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(120)), IMetadataProvider, IEpisodeProvider, IEpisodeCatalogue
{
    public string Key => "youtube";
    public string Name => "YouTube";
    public string IdLabel => "Chaîne YouTube (UC… ou @nom)";
    public override string Description => "Podcasts filmés : l'image de chaque épisode sur la chaîne de l'émission. Sans clé, les dernières vidéos seulement.";
    public override KeyNeed KeyNeed => KeyNeed.Optional;
    public override string? SignupUrl => "https://console.cloud.google.com/apis/library/youtube.googleapis.com";
    public override IReadOnlyList<string> SettingKeys => ["youtube.apiKey"];
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Podcast };
    public string? UrlFor(string id) => Handle(id) is { } h ? h.StartsWith('@') ? $"https://www.youtube.com/{h}" : $"https://www.youtube.com/channel/{h}" : null;
    protected override TimeSpan Keep => TimeSpan.Zero;
    private string? ApiKey => Setting("youtube.apiKey") is { Length: > 10 } k ? k.Trim() : null;
    protected override HttpRequestMessage? CheckRequest() => ApiKey is { } k ? Get($"{Api}/channels?part=id&id=UCBR8-60-B28hp2BmDPdntcQ&key={Uri.EscapeDataString(k)}") : Get("https://www.youtube.com/oembed?format=json&url=https%3A%2F%2Fwww.youtube.com%2Fwatch%3Fv%3DjNQXAC9IVRw");
    private static string Api => Environment.GetEnvironmentVariable("ATHENAEUM_YOUTUBE") is { Length: > 0 } other ? other : "https://www.googleapis.com/youtube/v3";
    private const string Web = "https://www.youtube.com";

    public Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct) => Task.FromResult<IReadOnlyList<MetadataCandidate>>([]);
    public Task<MetadataResult?> GetAsync(string id, CancellationToken ct) => Task.FromResult<MetadataResult?>(null);

    /// <summary>The largest picture of a video. Old ones do not have it: <see cref="Smaller"/> says what to ask for instead.</summary>
    public static string Picture(string video) => $"https://i.ytimg.com/vi/{video}/maxresdefault.jpg";
    public static string? Smaller(string url) => !url.StartsWith("https://i.ytimg.com/vi/") ? null : url.EndsWith("/maxresdefault.jpg") ? url.Replace("/maxresdefault.jpg", "/hq720.jpg") : url.EndsWith("/hq720.jpg") ? url.Replace("/hq720.jpg", "/mqdefault.jpg") : null;

    [GeneratedRegex(@"youtube\.com/(channel/UC[\w\-]{22}|@[\w.\-]{3,30}|(?:c|user)/[\w.\-]{3,40})(?![\w\-])", RegexOptions.IgnoreCase)] private static partial Regex Channels();
    /// <summary>The channel that a feed leads to under one episode in ten: that of the show, and not that of a guest.</summary>
    public static string? ChannelIn(IReadOnlyList<string> texts)
    {
        // The first one is the text of the show itself.
        if (texts.Count > 0 && Channels().Matches(texts[0]).Select(m => Handle(m.Groups[1].Value)).OfType<string>().Distinct().ToList() is [var only]) return only;
        var top = texts.SelectMany(t => Channels().Matches(t).Select(m => Handle(m.Groups[1].Value)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)).GroupBy(x => x, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).FirstOrDefault();
        return top != null && top.Count() >= Math.Max(5, texts.Count * .1) ? top.Key : null;
    }
    /// <summary>The channel that a site leads to.</summary>
    public static string? ChannelOn(string html) => Channels().Matches(html).Select(m => Handle(m.Groups[1].Value)).OfType<string>().GroupBy(x => x, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Key.StartsWith("UC")).ThenByDescending(g => g.Count()).FirstOrDefault()?.Key;
    private static string? Handle(string s)
    {
        s = Regex.Replace(s.Trim(), @"^(?:https?://)?(?:www\.|m\.)?youtube\.com/|/$", "", RegexOptions.IgnoreCase);
        if (Regex.Match(s, @"(?:^|channel/)(UC[\w\-]{22})(?:$|[/?])") is { Success: true } id) return id.Groups[1].Value;
        // The old names of channels became their handles.
        return Regex.Match(s, @"^(?:@|c/|user/)?([\w.\-]{3,40})(?:$|[/?])", RegexOptions.IgnoreCase) is { Success: true } m ? "@" + m.Groups[1].Value : null;
    }

    private readonly ConcurrentDictionary<string, (DateTime At, List<EpisodeResult> Videos)> _known = new(StringComparer.OrdinalIgnoreCase);

    public async Task<IReadOnlyList<EpisodeResult>> EpisodesAsync(ShowQuery q, CancellationToken ct)
    {
        var list = new List<EpisodeResult>();
        var show = q.Feed == null ? null : await rss.ShowAsync(q.Feed, ct);
        // The notes of an episode lead to its video.
        if (show != null) list.AddRange(show.Episodes.Where(e => e.Video != null).Select(e => new EpisodeResult(Key, e.Video!, e.Title) { Image = Picture(e.Video!), Url = $"https://www.youtube.com/watch?v={e.Video}", PublishedAt = e.PublishedAt, Guid = e.Guid }));
        var channel = q.Ids.GetValueOrDefault(Key) is { } written ? Handle(written) : show?.Channel ?? (await sites.SiteAsync(q, ct))?.Channel;
        if (channel == null) return list;
        var full = ApiKey != null;
        if (!_known.TryGetValue(channel + full, out var k) || k.At < DateTime.UtcNow.AddHours(-12) || (q.Newest > k.At.AddHours(-6) && k.At < DateTime.UtcNow.AddHours(-1)))
        {
            var videos = full ? await AllAsync(channel, ct) : await LastAsync(channel, ct);
            // Nothing this time: what was known stays.
            if (videos.Count == 0 && k.Videos is { Count: > 0 }) videos = k.Videos;
            k = _known[channel + full] = (DateTime.UtcNow, videos);
            log.LogInformation("YouTube channel {Channel} of {Show}: {Count} videos", channel, q.Show, videos.Count);
        }
        list.AddRange(k.Videos);
        return list;
    }

    public async Task<IReadOnlyList<EpisodeResult>> FindEpisodesAsync(EpisodeQuery q, CancellationToken ct) =>
        MetadataService.Alike(await EpisodesAsync(new ShowQuery(q.Show, q.Feed, q.ShowIds) { Newest = q.PublishedAt }, ct), q).Take(12).ToList();

    /// <summary>The feed that YouTube gives to anybody: the last fifteen videos.</summary>
    private async Task<List<EpisodeResult>> LastAsync(string channel, CancellationToken ct)
    {
        if (!channel.StartsWith("UC") || await GetTextAsync($"{Web}/feeds/videos.xml?channel_id={channel}", ct) is not { } xml) return [];
        try
        {
            XNamespace atom = "http://www.w3.org/2005/Atom", yt = "http://www.youtube.com/xml/schemas/2015";
            return XDocument.Parse(xml).Root!.Elements(atom + "entry").Select(e => Video(e.Element(yt + "videoId")?.Value, e.Element(atom + "title")?.Value, e.Element(atom + "published")?.Value, null)).OfType<EpisodeResult>().ToList();
        }
        catch (System.Xml.XmlException) { return []; }
    }

    private async Task<List<EpisodeResult>> AllAsync(string channel, CancellationToken ct)
    {
        var key = "&key=" + Uri.EscapeDataString(ApiKey!);
        if (!channel.StartsWith("UC"))
        {
            using var who = await GetJsonAsync($"{Api}/channels?part=id&forHandle={Uri.EscapeDataString(channel)}{key}", ct);
            if (who == null || Arr(who.RootElement, "items").Select(i => Str(i, "id")).FirstOrDefault(x => x != null) is not { } id) return [];
            channel = id;
        }
        var list = new List<EpisodeResult>(); string? next = null;
        // "UU…" is the list of everything the channel UC… has put online; fifty for each question, and a hundred questions for the longest shows.
        for (var n = 0; n < 100; n++)
        {
            using var doc = await GetJsonAsync($"{Api}/playlistItems?part=snippet,contentDetails&maxResults=50&playlistId=UU{channel[2..]}{(next == null ? "" : "&pageToken=" + Uri.EscapeDataString(next))}{key}", ct);
            if (doc == null) break;
            foreach (var i in Arr(doc.RootElement, "items"))
                if (Video(Str(i, "snippet", "resourceId", "videoId"), Str(i, "snippet", "title"), Str(i, "contentDetails", "videoPublishedAt") ?? Str(i, "snippet", "publishedAt"), Str(i, "snippet", "thumbnails", "maxres", "url") ?? Str(i, "snippet", "thumbnails", "medium", "url")) is { } v) list.Add(v);
            if ((next = Str(doc.RootElement, "nextPageToken")) == null) break;
        }
        return list;
    }

    private EpisodeResult? Video(string? id, string? title, string? day, string? picture) => id == null || string.IsNullOrWhiteSpace(title) || title is "Private video" or "Deleted video" ? null
        : new EpisodeResult(Key, id, title) { Image = picture ?? Picture(id), Url = $"https://www.youtube.com/watch?v={id}", PublishedAt = DateTimeOffset.TryParse(day, out var d) ? d.UtcDateTime : null };
}
