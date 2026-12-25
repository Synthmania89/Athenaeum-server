using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Athenaeum.Plugins;
using AthenaeumServer.Data;
using static System.Uri;

namespace AthenaeumServer.Metadata;

/// <summary>
/// Language a metadata operation should prefer. Set by MetadataService for the library being
/// worked on (a library can override the server default), read by every provider.
/// </summary>
public static class MetadataContext
{
    public static readonly AsyncLocal<string?> Language = new();
    /// <summary>The language an administrator chose for this very search, two letters. Null: nobody chose, and each source answers as it is set up.</summary>
    public static readonly AsyncLocal<string?> Chosen = new();
    /// <summary>An administrator asked for everything again: the answers kept from last time are not used.</summary>
    public static readonly AsyncLocal<bool> Fresh = new();
    /// <summary>Set by who wants to know whether a source had no answer because it did not have one, or because it could not give it now.</summary>
    public static readonly AsyncLocal<System.Runtime.CompilerServices.StrongBox<bool>?> Missed = new();
    public static void Miss() { if (Missed.Value is { } box) box.Value = true; }
    /// <summary>Length and reader of the recording being worked on: the same book is often read by several people.</summary>
    public static readonly AsyncLocal<(double Duration, string? Narrators)> Recording = new();
    /// <summary>ISBN of the file being worked on: tells its publisher, when the source answers about the work.</summary>
    public static readonly AsyncLocal<string?> Isbn = new();
    /// <summary>The language that book is written in, two letters: its cover is that of an edition in this language.</summary>
    public static readonly AsyncLocal<string?> Written = new();

    /// <summary>Which of the recordings of a book is this one: the reader first, then the length, then a complete one with a picture.</summary>
    public static T? Best<T>(IEnumerable<T> all, Func<T, double> duration, Func<T, IEnumerable<string>> narrators, Func<T, bool> abridged, Func<T, bool> picture) where T : struct
    {
        var (length, readers) = Recording.Value;
        double Far(T x) => length > 0 && duration(x) > 0 ? Math.Abs(duration(x) - length) / length : .5;
        return all.Select(x => (T?)x).OrderBy(x => MetadataService.SamePerson(readers, string.Join(' ', narrators(x!.Value))) == true && Far(x.Value) < .6 ? 0 : 1)
            .ThenBy(x => Far(x!.Value) switch { < .03 => 0, < .1 => 1, _ => 2 }).ThenBy(x => abridged(x!.Value) ? 1 : 0).ThenBy(x => picture(x!.Value) ? 0 : 1).ThenBy(x => Far(x!.Value)).FirstOrDefault();
    }
}

// ============================================================================ MyAnimeList through Jikan (manga, no key)

public class JikanProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<JikanProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(1100)), IMetadataProvider
{
    public string Key => "mal";
    public override string Description => "Mangas : fiche MyAnimeList (genres, thèmes, note). Sans clé par Jikan ; avec un Client ID, par l'API officielle.";
    public override KeyNeed KeyNeed => KeyNeed.Optional;
    public override string? SignupUrl => "https://myanimelist.net/apiconfig";
    public override IReadOnlyList<string> SettingKeys => ["mal.clientId"];
    protected override HttpRequestMessage? CheckRequest() => MalHeaders is { } h
        ? Get("https://api.myanimelist.net/v2/manga?q=berserk&limit=1", h) : Get("https://api.jikan.moe/v4/manga?q=berserk&limit=1");
    public string Name => "MyAnimeList";
    public string IdLabel => "MyAnimeList id";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Manga };
    public string? UrlFor(string id) => $"https://myanimelist.net/manga/{id}";

    private const string MalFields = "id,title,alternative_titles,start_date,synopsis,main_picture,genres,authors{first_name,last_name},num_volumes,num_chapters,status,mean,serialization{name}";
    private Dictionary<string, string>? MalHeaders => Setting("mal.clientId") is { Length: > 0 } c ? new() { ["X-MAL-CLIENT-ID"] = c.Trim() } : null;

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (MalHeaders is { } h)
        {
            var off = await GetJsonAsync($"https://api.myanimelist.net/v2/manga?q={EscapeDataString(q.Title.Length > 64 ? q.Title[..64] : q.Title)}&limit=10&fields=id,title,alternative_titles,start_date,synopsis,main_picture", ct, null, h);
            if (off != null)
                return Arr(off.RootElement, "data").Select(d => d.GetProperty("node")).Select(m =>
                {
                    var alt = AltTitles(m).ToList();
                    var title = Str(m, "alternative_titles", "en") is { Length: > 0 } en ? en : Str(m, "title") ?? "?";
                    var year = YearOf(Str(m, "start_date"));
                    return new MetadataCandidate(Key, Str(m, "id")!, title, year, null, Str(m, "main_picture", "medium"), Plain(Str(m, "synopsis")), UrlFor(Str(m, "id")!), Score(q, title, year, alt));
                }).ToList();
        }
        var doc = await GetJsonAsync($"https://api.jikan.moe/v4/manga?q={EscapeDataString(q.Title)}&limit=10", ct);
        if (doc == null) return [];
        return Arr(doc.RootElement, "data").Select(m =>
        {
            var titles = Arr(m, "titles").Select(t => Str(t, "title")).Where(t => t != null).Select(t => t!).ToList();
            var title = Str(m, "title_english") ?? Str(m, "title") ?? "?";
            var year = YearOf(Str(m, "published", "from"));
            return new MetadataCandidate(Key, Str(m, "mal_id")!, title, year, Arr(m, "authors").Select(a => Str(a, "name")).FirstOrDefault(),
                Str(m, "images", "jpg", "image_url"), Plain(Str(m, "synopsis")), Str(m, "url"), Score(q, title, year, titles));
        }).ToList();
    }

    private static IEnumerable<string> AltTitles(JsonElement m) =>
        new[] { Str(m, "title"), Str(m, "alternative_titles", "en"), Str(m, "alternative_titles", "ja") }
            .Concat(Arr(m, "alternative_titles", "synonyms").Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() : null))
            .Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!);

    private async Task<MetadataResult?> GetOfficialAsync(string id, Dictionary<string, string> h, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"https://api.myanimelist.net/v2/manga/{EscapeDataString(id)}?fields={MalFields}", ct, null, h);
        if (doc == null) return null;
        var m = doc.RootElement;
        var cover = Str(m, "main_picture", "large") ?? Str(m, "main_picture", "medium");
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = UrlFor(id),
            Title = Str(m, "alternative_titles", "en") is { Length: > 0 } en ? en : Str(m, "title"), OriginalTitle = Str(m, "alternative_titles", "ja"),
            Summary = Plain(Str(m, "synopsis")?.Replace("\n", "<br>")),
            Authors = Arr(m, "authors").Select(a => $"{Str(a, "node", "first_name")} {Str(a, "node", "last_name")}".Trim()).Where(n => n.Length > 0).ToList(),
            Genres = Arr(m, "genres").Select(g => Str(g, "name")!).Where(n => n != null).ToList(),
            Publisher = Arr(m, "serialization").Select(s => Str(s, "node", "name")).FirstOrDefault(),
            Year = YearOf(Str(m, "start_date")),
            Status = Str(m, "status") switch { "finished" => "ended", "currently_publishing" => "ongoing", "on_hiatus" => "hiatus", "discontinued" => "cancelled", _ => null },
            Rating = double.TryParse(Str(m, "mean"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : null,
            TotalVolumes = Int(m, "num_volumes") is > 0 and var v ? v : null, TotalChapters = Int(m, "num_chapters") is > 0 and var c ? c : null, Origin = Media.Reading.Country(Str(m, "media_type")),
            Images = cover != null ? [new RemoteImage(cover)] : [],
        };
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        if (MalHeaders is { } h && await GetOfficialAsync(id, h, ct) is { } official) return official;
        var doc = await GetJsonAsync($"https://api.jikan.moe/v4/manga/{id}/full", ct);
        if (doc == null || !doc.RootElement.TryGetProperty("data", out var m)) return null;
        var cover = Str(m, "images", "jpg", "large_image_url") ?? Str(m, "images", "jpg", "image_url");
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = Str(m, "url"), Title = Str(m, "title_english") ?? Str(m, "title"), OriginalTitle = Str(m, "title_japanese"),
            Summary = Plain(Str(m, "synopsis")?.Replace("\n", "<br>")),
            // Jikan writes "Lastname, Firstname".
            Authors = Arr(m, "authors").Select(a => Str(a, "name")).Where(n => n != null).Select(n => string.Join(' ', n!.Split(", ").Reverse())).ToList(),
            Genres = Arr(m, "genres").Concat(Arr(m, "demographics")).Select(g => Str(g, "name")!).Where(n => n != null).ToList(),
            Tags = Arr(m, "themes").Select(g => Str(g, "name")!).Where(n => n != null).ToList(),
            Publisher = Arr(m, "serializations").Select(s => Str(s, "name")).FirstOrDefault(),
            Year = YearOf(Str(m, "published", "from")),
            Status = Str(m, "status") switch { "Finished" => "ended", "Publishing" => "ongoing", "On Hiatus" => "hiatus", "Discontinued" => "cancelled", _ => null },
            Rating = double.TryParse(Str(m, "score"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : null,
            TotalVolumes = Int(m, "volumes"), TotalChapters = Int(m, "chapters"),
            Images = cover != null ? [new RemoteImage(cover)] : [], Origin = Media.Reading.Country(Str(m, "type")),
        };
    }
}

// ============================================================================ MangaUpdates (manga, no key)

public class MangaUpdatesProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<MangaUpdatesProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(700)), IMetadataProvider
{
    public string Key => "mangaupdates";
    public override string Description => "Mangas : éditeurs, statut, catégories et séries liées (base Baka-Updates). Sans clé.";
    public string Name => "MangaUpdates";
    public string IdLabel => "MangaUpdates id";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Manga };
    public string? UrlFor(string id) => long.TryParse(id, out var n) ? $"https://www.mangaupdates.com/series/{ToBase36(n)}" : $"https://www.mangaupdates.com/series/{id}";

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        var body = new StringContent(JsonSerializer.Serialize(new { search = q.Title, perpage = 10 }), Encoding.UTF8, "application/json");
        var doc = await GetJsonAsync("https://api.mangaupdates.com/v1/series/search", ct, body);
        if (doc == null) return [];
        return Arr(doc.RootElement, "results").Select(r =>
        {
            var rec = r.GetProperty("record");
            var title = Plain(Str(rec, "title")) ?? "?";
            var year = Int(rec, "year");
            return new MetadataCandidate(Key, Str(rec, "series_id")!, title, year, null, Str(rec, "image", "url", "original"),
                Plain(Str(rec, "description")), Str(rec, "url"), Score(q, title, year, [Plain(Str(r, "hit_title")) ?? title]));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        // MangaDex links give the new base-36 id ("pb8uwds"); the API wants the number.
        var numeric = long.TryParse(id, out var n) ? n : FromBase36(id);
        if (numeric is null or <= 0) return null;
        var doc = await GetJsonAsync($"https://api.mangaupdates.com/v1/series/{numeric}", ct);
        if (doc == null) return null;
        var m = doc.RootElement;
        var cover = Str(m, "image", "url", "original");
        var status = Str(m, "status") ?? "";
        return new MetadataResult
        {
            Provider = Key, ExternalId = numeric.ToString()!, Url = Str(m, "url"), Title = Plain(Str(m, "title")),
            Summary = Plain(Bbcode(Str(m, "description"))),
            Authors = Arr(m, "authors").Where(a => Str(a, "type") == "Author").Select(a => Str(a, "name")!).Where(x => x != null).ToList(),
            Artists = Arr(m, "authors").Where(a => Str(a, "type") == "Artist").Select(a => Str(a, "name")!).Where(x => x != null).ToList(),
            Genres = Arr(m, "genres").Select(g => Str(g, "genre")!).Where(x => x != null).ToList(),
            Tags = Arr(m, "categories").OrderByDescending(c => Int(c, "votes") ?? 0).Take(12).Select(c => Str(c, "category")!).Where(x => x != null).ToList(),
            Publisher = Arr(m, "publishers").Where(p => Str(p, "type") == "Original").Select(p => Str(p, "publisher_name")).FirstOrDefault(),
            Year = int.TryParse(Str(m, "year"), out var y) ? y : null,
            Status = status.Contains("Complete", StringComparison.OrdinalIgnoreCase) ? "ended" : status.Contains("Ongoing", StringComparison.OrdinalIgnoreCase) ? "ongoing"
                : status.Contains("Hiatus", StringComparison.OrdinalIgnoreCase) ? "hiatus" : null,
            Rating = double.TryParse(Str(m, "bayesian_rating"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r) ? Math.Round(r, 1) : null,
            Images = cover != null ? [new RemoteImage(cover)] : [], Origin = Media.Reading.Country(Str(m, "type")),
        };
    }

    private static string? Bbcode(string? s) => s == null ? null : System.Text.RegularExpressions.Regex.Replace(s, @"\[/?[a-z]+(=[^\]]*)?\]", "");
    private static long? FromBase36(string s)
    {
        long v = 0;
        foreach (var c in s.ToLowerInvariant())
        {
            var d = char.IsDigit(c) ? c - '0' : c is >= 'a' and <= 'z' ? c - 'a' + 10 : -1;
            if (d < 0) return null;
            v = v * 36 + d;
        }
        return v;
    }
    private static string ToBase36(long v)
    {
        const string digits = "0123456789abcdefghijklmnopqrstuvwxyz";
        var sb = new StringBuilder();
        while (v > 0) { sb.Insert(0, digits[(int)(v % 36)]); v /= 36; }
        return sb.Length == 0 ? "0" : sb.ToString();
    }
}

// ============================================================================ Audnexus (audiobooks by ASIN, no key)

/// <summary>Community mirror of Audible data. Looks up by ASIN only.</summary>
public class AudnexusProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<AudnexusProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(300)), IMetadataProvider
{
    public string Key => "audnexus";
    protected override HttpRequestMessage? CheckRequest() => Get("https://api.audnex.us/books/B08G9PRS1K?region=us");
    public override string Description => "Livres audio par ASIN : narrateurs, genres, séries (miroir communautaire d'Audible). Sans clé.";
    public string Name => "Audnexus";
    public string IdLabel => "ASIN (Audnexus)";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Audiobook };
    private string Region => AudibleShop switch { "com" => "us", "co.uk" => "uk", "com.au" => "au", "co.jp" => "jp", "com.br" => "br", var r => r };

    public Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<MetadataCandidate>>([]);

    public async Task<MetadataResult?> GetAsync(string asin, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"https://api.audnex.us/books/{EscapeDataString(asin)}?region={Region}", ct);
        if (doc == null) return null;
        var b = doc.RootElement;
        var image = Str(b, "image");
        return new MetadataResult
        {
            Provider = Key, ExternalId = asin, Url = $"https://audible.{(Region == "us" ? "com" : Region)}/pd/{asin}",
            Title = Str(b, "subtitle") is { } sub ? $"{Str(b, "title")} : {sub}" : Str(b, "title"),
            Summary = Plain(Str(b, "summary") ?? Str(b, "description")),
            Authors = Arr(b, "authors").Select(a => Str(a, "name")!).Where(n => n != null).ToList(),
            Narrators = Arr(b, "narrators").Select(a => Str(a, "name")!).Where(n => n != null).ToList(),
            Genres = Arr(b, "genres").Where(g => Str(g, "type") == "genre").Select(g => Str(g, "name")!).Where(n => n != null).ToList(),
            Tags = Arr(b, "genres").Where(g => Str(g, "type") == "tag").Select(g => Str(g, "name")!).Where(n => n != null).ToList(),
            Publisher = Str(b, "publisherName"), Language = Str(b, "language"), Year = YearOf(Str(b, "releaseDate")),
            Rating = double.TryParse(Str(b, "rating"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r) ? r * 2 : null,
            Images = image != null ? [new RemoteImage(image, ImageKind.AudiobookCover)] : [],
            InSeries = new[] { "seriesPrimary", "seriesSecondary" }.Where(x => Str(b, x, "name") != null).Select(x => new SeriesPlace(Str(b, x, "name")!, Read.Number(Str(b, x, "position")), Str(b, x, "asin"))).ToList(),
            OtherIds = Str(b, "isbn") is { Length: > 0 } isbn ? new Dictionary<string, string> { ["isbn"] = isbn } : new Dictionary<string, string>(),
        };
    }
}

// ============================================================================ Podcast Index (podcasts, free key)

public class PodcastIndexProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<PodcastIndexProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(300)), IMetadataProvider, IEpisodeProvider
{
    public string Key => "podcastindex";
    public override string Description => "Podcasts : index ouvert de plus de 4 millions de flux, catégories et nombre d'épisodes. Clé et secret gratuits.";
    public override KeyNeed KeyNeed => KeyNeed.Required;
    public override string? SignupUrl => "https://api.podcastindex.org/signup";
    public override IReadOnlyList<string> SettingKeys => ["podcastindex.apiKey", "podcastindex.apiSecret"];
    protected override HttpRequestMessage? CheckRequest() => Get("https://api.podcastindex.org/api/1.0/search/byterm?q=serial&max=1", KeyHeaders());
    public string Name => "Podcast Index";
    public string IdLabel => "Podcast Index feed id";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Podcast };
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Setting("podcastindex.apiKey")) && !string.IsNullOrWhiteSpace(Setting("podcastindex.apiSecret"));
    public string? UrlFor(string id) => $"https://podcastindex.org/podcast/{id}";

    private Dictionary<string, string> KeyHeaders()
    {
        var key = Setting("podcastindex.apiKey")!; var secret = Setting("podcastindex.apiSecret")!;
        var date = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var hash = Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(key + secret + date)));
        return new() { ["X-Auth-Key"] = key, ["X-Auth-Date"] = date, ["Authorization"] = hash };
    }

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (!IsConfigured) return [];
        var doc = await GetJsonAsync($"https://api.podcastindex.org/api/1.0/search/byterm?q={EscapeDataString(q.Title)}&max=10", ct, null, KeyHeaders());
        if (doc == null) return [];
        return Arr(doc.RootElement, "feeds").Select(f =>
        {
            var title = Str(f, "title") ?? "?";
            return new MetadataCandidate(Key, Str(f, "id")!, title, null, Str(f, "author"), Str(f, "artwork") ?? Str(f, "image"),
                Plain(Str(f, "description")), UrlFor(Str(f, "id")!), Score(q, title, null));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        if (!IsConfigured) return null;
        var doc = await GetJsonAsync($"https://api.podcastindex.org/api/1.0/podcasts/byfeedid?id={EscapeDataString(id)}", ct, null, KeyHeaders());
        if (doc == null || !doc.RootElement.TryGetProperty("feed", out var f) || f.ValueKind != JsonValueKind.Object) return null;
        var others = new Dictionary<string, string>();
        if (Str(f, "url") is { } url) others["rss"] = url;
        if (Str(f, "itunesId") is { Length: > 0 } it) others["itunes"] = it;
        var art = Str(f, "artwork") ?? Str(f, "image");
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = Str(f, "link") ?? UrlFor(id), Title = Str(f, "title"), Summary = Plain(Str(f, "description")),
            Authors = Str(f, "author") is { Length: > 0 } a ? [a] : [],
            Genres = f.TryGetProperty("categories", out var c) && c.ValueKind == JsonValueKind.Object ? c.EnumerateObject().Select(x => x.Value.GetString()!).Take(6).ToList() : [],
            Language = Str(f, "language"), AgeRating = f.TryGetProperty("explicit", out var e) && e.ValueKind == JsonValueKind.True ? "explicit" : null,
            TotalChapters = Int(f, "episodeCount"), Images = art != null ? [new RemoteImage(art)] : [], OtherIds = others,
        };
    }

    /// <summary>The index keeps the episodes a feed no longer lists, when the feed itself keeps only the last hundred.</summary>
    public async Task<IReadOnlyList<EpisodeResult>> FindEpisodesAsync(EpisodeQuery q, CancellationToken ct)
    {
        if (!IsConfigured || (q.Feed == null && !q.ShowIds.ContainsKey(Key))) return [];
        var show = q.ShowIds.TryGetValue(Key, out var id) ? $"byfeedid?id={EscapeDataString(id)}" : $"byfeedurl?url={EscapeDataString(q.Feed!)}";
        var doc = await GetJsonAsync($"https://api.podcastindex.org/api/1.0/episodes/{show}&max=1000&fulltext", ct, null, KeyHeaders());
        if (doc == null) return [];
        static List<string> People(JsonElement e, bool guests) => Arr(e, "persons").Where(p => (Str(p, "role")?.ToLowerInvariant() == "guest") == guests).Select(p => Str(p, "name")).OfType<string>().Take(8).ToList();
        var file = Podcasts.EpisodeText.Read(q.Title, q.Show);
        return Arr(doc.RootElement, "items").Select(e => (E: e, Score: Podcasts.EpisodeText.Score(file, Podcasts.EpisodeText.Read(Str(e, "title") ?? "", q.Show), q.PublishedAt, When(e), q.Duration, Int(e, "duration"))))
            .Where(x => x.Score > .3).OrderByDescending(x => x.Score).Take(12).Select(x => new EpisodeResult(Key, Str(x.E, "id")!, Str(x.E, "title") ?? "?")
            {
                Show = q.Show, Feed = q.Feed, Guid = Str(x.E, "guid"), Summary = Podcasts.EpisodeText.WithoutAds(Plain(Str(x.E, "description"))), PublishedAt = When(x.E), Duration = Int(x.E, "duration"),
                Image = Str(x.E, "image") is { Length: > 0 } own && own != Str(x.E, "feedImage") ? own : null, Url = Str(x.E, "link"), Hosts = People(x.E, false), Guests = People(x.E, true),
            }).ToList();
        static DateTime? When(JsonElement e) => e.TryGetProperty("datePublished", out var d) && d.TryGetInt64(out var n) && n > 0 ? DateTimeOffset.FromUnixTimeSeconds(n).UtcDateTime : null;
    }
}

// ============================================================================ Custom providers

/// <summary>One custom source declared in the admin page.</summary>
public record CustomProviderConfig(string Key, string Name, string Url, string? Auth, List<string>? Kinds);

/// <summary>
/// A metadata source speaking the "custom metadata provider" API:
/// GET {url}/search?mediaType=book&amp;query=&amp;author= → { matches: [ { title, author, narrator, description,
/// cover, isbn, asin, genres, tags, publisher, publishedYear, language, series } ] }. The community
/// already publishes such servers (Goodreads, Storytel, Audioteka, BookBeat...).
/// </summary>
public class CustomAbsProvider(CustomProviderConfig cfg, IHttpClientFactory http, IPluginSettings settings, ILogger log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(250)), IMetadataProvider
{
    private static readonly ConcurrentDictionary<string, MetadataResult> Seen = new();
    public string Key => cfg.Key;
    public override string Description => cfg.Url;
    protected override HttpRequestMessage? CheckRequest() => Get($"{cfg.Url.TrimEnd('/')}/search?mediaType=book&query=dune", Headers);
    public string Name => cfg.Name;
    public string IdLabel => $"{cfg.Name} id";
    public IReadOnlySet<MediaKind> Supports { get; } = (cfg.Kinds ?? ["book", "audiobook"])
        .Select(k => Enum.TryParse<MediaKind>(k, true, out var m) ? m : (MediaKind?)null).Where(m => m != null).Select(m => m!.Value).ToHashSet();

    private Dictionary<string, string>? Headers => string.IsNullOrWhiteSpace(cfg.Auth) ? null : new() { ["Authorization"] = cfg.Auth! };

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        var url = $"{cfg.Url.TrimEnd('/')}/search?mediaType=book&query={EscapeDataString(q.Isbn ?? q.Title)}" + (q.Author != null ? $"&author={EscapeDataString(q.Author)}" : "");
        var doc = await GetJsonAsync(url, ct, null, Headers);
        if (doc == null) return [];
        if (Seen.Count > 2000) Seen.Clear();
        var list = new List<MetadataCandidate>();
        foreach (var m in Arr(doc.RootElement, "matches"))
        {
            var title = Str(m, "title") ?? "?";
            int? year = int.TryParse(Str(m, "publishedYear"), out var y) ? y : null;
            var id = Str(m, "asin") ?? Str(m, "isbn") ?? Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes($"{title}|{Str(m, "author")}")))[..16];
            var cover = Str(m, "cover");
            Seen[$"{Key}:{id}"] = new MetadataResult
            {
                Provider = Key, ExternalId = id, Title = Str(m, "subtitle") is { Length: > 0 } sub ? $"{title} : {sub}" : title,
                Summary = Plain(Str(m, "description")), Authors = Split(Str(m, "author")), Narrators = Split(Str(m, "narrator")),
                Genres = Arr(m, "genres").Select(g => g.GetString()!).Where(g => g != null).ToList(),
                Tags = Arr(m, "tags").Select(g => g.GetString()!).Where(g => g != null).ToList(),
                Publisher = Str(m, "publisher"), Language = Str(m, "language"), Year = year,
                Images = cover != null ? [new RemoteImage(cover)] : [],
                InSeries = Arr(m, "series").Where(x => Str(x, "series") != null).Select(x => new SeriesPlace(Str(x, "series")!, Read.Number(Str(x, "sequence")))).ToList(),
                OtherIds = new[] { ("isbn", Str(m, "isbn")), ("audible", Str(m, "asin")) }.Where(x => x.Item2 != null).ToDictionary(x => x.Item1, x => x.Item2!),
            };
            list.Add(new MetadataCandidate(Key, id, title, year, Str(m, "author"), cover, Plain(Str(m, "description")), null, q.Isbn != null ? 1 : Score(q, title, year)));
        }
        return list;
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        if (Seen.TryGetValue($"{Key}:{id}", out var hit)) return hit;
        await SearchAsync(new MetadataQuery(MediaKind.Book, id), ct);   // ASIN / ISBN searches resolve directly
        return Seen.GetValueOrDefault($"{Key}:{id}");
    }

    private static List<string> Split(string? s) => s?.Split([',', '&', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList() ?? [];
}

/// <summary>Builds the custom providers from the "metadata.custom" setting (JSON list), rebuilt when it changes.</summary>
public class CustomProviderRegistry(SettingsService settings, IHttpClientFactory http, IPluginSettings pluginSettings, ILoggerFactory logs)
{
    private string? _raw;
    private IReadOnlyList<IMetadataProvider> _current = [];

    public IReadOnlyList<IMetadataProvider> Current
    {
        get
        {
            var raw = settings.Get("metadata.custom");
            if (raw == _raw) return _current;
            try
            {
                var list = JsonSerializer.Deserialize<List<CustomProviderConfig>>(raw, UserServiceJson.Options) ?? [];
                _current = list.Where(c => !string.IsNullOrWhiteSpace(c.Url) && !string.IsNullOrWhiteSpace(c.Key))
                    .Select(c => (IMetadataProvider)new CustomAbsProvider(c with { Key = c.Key.StartsWith("custom-") ? c.Key : "custom-" + c.Key }, http, pluginSettings, logs.CreateLogger("CustomProvider")))
                    .ToList();
            }
            catch (JsonException) { _current = []; }
            _raw = raw;
            return _current;
        }
    }
}

internal static class UserServiceJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
