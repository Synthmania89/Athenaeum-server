using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;
using static System.Uri;

namespace AthenaeumServer.Metadata;

// More sources of metadata: manga, comics, books and podcasts.

internal static class Json
{
    public static double? Number(string? s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;

    public static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public static IEnumerable<string> Strings(JsonElement e) =>
        e.ValueKind == JsonValueKind.Array ? e.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).Where(x => x.Length > 0) : [];
}

// ============================================================================ Kitsu (manga, no key)

public class KitsuProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<KitsuProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(400)), IMetadataProvider
{
    public string Key => "kitsu";
    public string Name => "Kitsu";
    public string IdLabel => "Kitsu id";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Manga };
    public string? UrlFor(string id) => $"https://kitsu.app/manga/{id}";
    public override string Description => "Mangas et light novels : synopsis anglais, catégories, note, affiche et bannière. Sans clé.";
    private static readonly Dictionary<string, string> JsonApi = new() { ["Accept"] = "application/vnd.api+json" };
    protected override HttpRequestMessage? CheckRequest() => Get("https://kitsu.io/api/edge/manga?filter%5Btext%5D=berserk&page%5Blimit%5D=1", JsonApi);

    private static string TitleOf(JsonElement a) => Str(a, "titles", "en") ?? Str(a, "canonicalTitle") ?? Str(a, "titles", "en_jp") ?? "?";

    private static IEnumerable<string> AllTitles(JsonElement a)
    {
        if (Str(a, "canonicalTitle") is { } c) yield return c;
        if (a.TryGetProperty("titles", out var t) && t.ValueKind == JsonValueKind.Object)
            foreach (var p in t.EnumerateObject()) if (p.Value.ValueKind == JsonValueKind.String) yield return p.Value.GetString()!;
        if (a.TryGetProperty("abbreviatedTitles", out var ab)) foreach (var s in Json.Strings(ab)) yield return s;
    }

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"https://kitsu.io/api/edge/manga?filter%5Btext%5D={EscapeDataString(q.Title)}{(q.Kind == MediaKind.Book ? "&filter%5Bsubtype%5D=novel" : "")}&page%5Blimit%5D=10", ct, null, JsonApi);
        if (doc == null) return [];
        return Arr(doc.RootElement, "data").Select(m =>
        {
            var a = m.GetProperty("attributes");
            var title = TitleOf(a);
            var year = YearOf(Str(a, "startDate"));
            var id = Str(m, "id")!;
            return new MetadataCandidate(Key, id, title, year, null, Str(a, "posterImage", "small"), Plain(Str(a, "synopsis")), UrlFor(id), Score(q, title, year, AllTitles(a)));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"https://kitsu.io/api/edge/manga/{EscapeDataString(id)}?include=categories,staff.person", ct, null, JsonApi);
        if (doc == null || !doc.RootElement.TryGetProperty("data", out var m) || !m.TryGetProperty("attributes", out var a)) return null;
        var included = Arr(doc.RootElement, "included").ToList();
        var images = new List<RemoteImage>();
        if (Str(a, "posterImage", "original") is { } poster) images.Add(new RemoteImage(poster));
        if (Str(a, "coverImage", "original") is { } banner) images.Add(new RemoteImage(banner, ImageKind.Backdrop));
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = UrlFor(id), Title = TitleOf(a), OriginalTitle = Str(a, "titles", "ja_jp"),
            Summary = Plain(Str(a, "synopsis")?.Replace("\n", "<br>")),
            Authors = included.Where(i => Str(i, "type") == "people").Select(i => Str(i, "attributes", "name")!).Where(n => n != null).Distinct().Take(6).ToList(),
            Genres = included.Where(i => Str(i, "type") == "categories").Select(i => Str(i, "attributes", "title")!).Where(n => n != null).Take(8).ToList(),
            Publisher = Str(a, "serialization"), Year = YearOf(Str(a, "startDate")),
            Status = Str(a, "status") switch { "finished" => "ended", "current" => "ongoing", _ => null },
            AgeRating = Str(a, "ageRating") == "R18" ? "adult" : Str(a, "ageRating"),
            Rating = Json.Number(Str(a, "averageRating")) is { } r ? Math.Round(r / 10, 1) : null,
            TotalVolumes = Int(a, "volumeCount"), TotalChapters = Int(a, "chapterCount"),
            Images = images, Origin = Media.Reading.Country(Str(a, "subtype")),
        };
    }
}

// ============================================================================ MangaBaka (manga, no key)

/// <summary>Open manga database that also links every other site's id.</summary>
public class MangaBakaProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<MangaBakaProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(300)), IMetadataProvider
{
    private static readonly Dictionary<string, string> SourceKeys = new()
    {
        ["anilist"] = "anilist", ["my_anime_list"] = "mal", ["mangadex"] = "mangadex", ["manga_updates"] = "mangaupdates", ["kitsu"] = "kitsu",
    };

    public string Key => "mangabaka";
    public string Name => "MangaBaka";
    public string IdLabel => "MangaBaka id";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Manga };
    public string? UrlFor(string id) => $"https://mangabaka.org/manga/{id}";
    public override string Description => "Mangas, manhwas, manhuas : base ouverte qui relie AniList, MyAnimeList, MangaDex et MangaUpdates. Sans clé.";

    /// <summary>The official title in the preferred language when there is one ("L'Attaque des Titans").</summary>
    private string TitleOf(JsonElement m)
    {
        var lang = Language.Split('-')[0];
        var local = Arr(m, "titles").FirstOrDefault(t => Str(t, "language") == lang && t.TryGetProperty("traits", out var tr) && Json.Strings(tr).Contains("official"));
        return (local.ValueKind == JsonValueKind.Object ? Str(local, "title") : null) ?? Str(m, "title") ?? Str(m, "romanized_title") ?? "?";
    }

    private static IEnumerable<string> AllTitles(JsonElement m) =>
        new[] { Str(m, "title"), Str(m, "native_title"), Str(m, "romanized_title") }.Where(t => t != null).Select(t => t!)
            .Concat(Arr(m, "titles").Select(t => Str(t, "title")).Where(t => t != null).Select(t => t!));

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"https://api.mangabaka.org/v1/series/search?q={EscapeDataString(q.Title)}&limit=10", ct);
        if (doc == null) return [];
        return Arr(doc.RootElement, "data").Select(m =>
        {
            var title = TitleOf(m);
            var year = Int(m, "year");
            var id = Str(m, "id")!;
            return new MetadataCandidate(Key, id, title, year, Arr(m, "authors").Select(x => x.GetString()).FirstOrDefault(), Str(m, "cover", "raw", "url"),
                Plain(Str(m, "description")), UrlFor(id), Score(q, title, year, AllTitles(m)));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"https://api.mangabaka.org/v1/series/{EscapeDataString(id)}", ct);
        if (doc == null || !doc.RootElement.TryGetProperty("data", out var m) || m.ValueKind != JsonValueKind.Object) return null;
        var others = new Dictionary<string, string>();
        if (m.TryGetProperty("source", out var src) && src.ValueKind == JsonValueKind.Object)
            foreach (var p in src.EnumerateObject())
                if (SourceKeys.TryGetValue(p.Name, out var key) && Str(p.Value, "id") is { Length: > 0 } sid) others[key] = sid;
        var cover = Str(m, "cover", "raw", "url");
        static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = Str(m, "canonical_url") ?? UrlFor(id), Title = TitleOf(m), OriginalTitle = Str(m, "native_title"),
            Summary = Plain(Str(m, "description")?.Replace("\n", "<br>")),
            Authors = Arr(m, "authors").Select(x => x.GetString()!).Where(x => x != null).ToList(),
            Artists = Arr(m, "artists").Select(x => x.GetString()!).Where(x => x != null).ToList(),
            Genres = Arr(m, "genres").Select(x => x.GetString()!).Where(x => x != null).Select(Cap).Take(8).ToList(),
            Tags = Arr(m, "tags").Select(x => x.GetString()!).Where(x => x != null).Take(12).ToList(),
            Publisher = Arr(m, "publishers").Select(p => Str(p, "name")).FirstOrDefault(), Year = Int(m, "year"),
            Status = Str(m, "status") switch { "completed" => "ended", "releasing" => "ongoing", "hiatus" => "hiatus", "cancelled" => "cancelled", _ => null },
            AgeRating = Str(m, "content_rating") is "erotica" or "pornographic" ? "adult" : null,
            Rating = Json.Number(Str(m, "rating")) is { } r ? Math.Round(r / 10, 1) : null,
            TotalVolumes = Int(m, "final_volume"), TotalChapters = Int(m, "total_chapters"),
            Images = cover != null ? [new RemoteImage(cover)] : [], OtherIds = others, Origin = Media.Reading.Country(Str(m, "type")),
        };
    }
}

// ============================================================================ Bangumi (manga, optional token)

public class BangumiProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<BangumiProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(500)), IMetadataProvider
{
    public string Key => "bangumi";
    public string Name => "Bangumi";
    public string IdLabel => "Bangumi id";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Manga };
    public string? UrlFor(string id) => $"https://bgm.tv/subject/{id}";
    public override string Description => "Mangas et light novels (base chinoise et japonaise) : titres originaux, couvertures, tags. Résumés en chinois. Jeton facultatif pour le contenu adulte.";
    public override KeyNeed KeyNeed => KeyNeed.Optional;
    public override string? SignupUrl => "https://next.bgm.tv/demo/access-token";
    public override IReadOnlyList<string> SettingKeys => ["bangumi.token"];

    private Dictionary<string, string>? Headers => Setting("bangumi.token") is { Length: > 0 } t ? new() { ["Authorization"] = $"Bearer {t.Trim()}" } : null;
    protected override HttpRequestMessage? CheckRequest() => Headers is { } h ? Get("https://api.bgm.tv/v0/me", h) : Get("https://api.bgm.tv/v0/subjects/9640");

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        var body = new JsonObject { ["keyword"] = q.Title, ["filter"] = new JsonObject { ["type"] = new JsonArray(1), ["nsfw"] = Headers != null } };
        var doc = await GetJsonAsync("https://api.bgm.tv/v0/search/subjects?limit=10", ct, new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"), Headers);
        if (doc == null) return [];
        return Arr(doc.RootElement, "data").Select(m =>
        {
            var title = Str(m, "name") ?? "?";
            var year = YearOf(Str(m, "date"));
            var id = Str(m, "id")!;
            return new MetadataCandidate(Key, id, title, year, null, Str(m, "images", "common"), Plain(Str(m, "summary")), UrlFor(id),
                Score(q, title, year, [Str(m, "name_cn") ?? ""]));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"https://api.bgm.tv/v0/subjects/{EscapeDataString(id)}", ct, null, Headers);
        if (doc == null) return null;
        var m = doc.RootElement;
        string? Info(params string[] keys) => Arr(m, "infobox").Where(i => keys.Contains(Str(i, "key"))).Select(i => Str(i, "value")).FirstOrDefault(v => v != null);
        var cover = Str(m, "images", "large");
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = UrlFor(id), Title = Str(m, "name"), OriginalTitle = Str(m, "name"),
            Summary = Plain(Str(m, "summary")?.Replace("\n", "<br>")),
            Authors = Info("作者", "原作") is { } au ? au.Split(['、', '/', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList() : [],
            Artists = Info("作画") is { } ar ? [ar] : [],
            Tags = Arr(m, "tags").Select(t => Str(t, "name")!).Where(n => n != null).Take(10).ToList(),
            Publisher = Info("出版社"), Year = YearOf(Str(m, "date")),
            AgeRating = m.TryGetProperty("nsfw", out var n) && n.ValueKind == JsonValueKind.True ? "adult" : null,
            Rating = Json.Number(Str(m, "rating", "score")) is > 0 and var r ? r : null,
            TotalVolumes = Int(m, "volumes") is > 0 and var v ? v : null, TotalChapters = Int(m, "eps") is > 0 and var e ? e : null,
            Images = cover != null ? [new RemoteImage(cover)] : [],
        };
    }
}

// ============================================================================ Metron (comics, account)

public class MetronProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<MetronProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(2100)), IMetadataProvider
{
    public string Key => "metron";
    public string Name => "Metron";
    public string IdLabel => "Metron series id";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Comic };
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Setting("metron.username")) && !string.IsNullOrWhiteSpace(Setting("metron.password"));
    public string? UrlFor(string id) => $"https://metron.cloud/series/{id}/";
    public override string Description => "Comics : base ouverte avec éditeurs, genres, statut et couvertures. Compte gratuit.";
    public override KeyNeed KeyNeed => KeyNeed.Required;
    public override string? SignupUrl => "https://metron.cloud/accounts/signup/";
    public override IReadOnlyList<string> SettingKeys => ["metron.username", "metron.password"];

    private Dictionary<string, string> KeyHeaders() => new()
    {
        ["Authorization"] = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Setting("metron.username")?.Trim()}:{Setting("metron.password")}")),
    };
    protected override HttpRequestMessage? CheckRequest() => Get("https://metron.cloud/api/publisher/?page=1", KeyHeaders());

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (!IsConfigured) return [];
        var doc = await GetJsonAsync($"https://metron.cloud/api/series/?name={EscapeDataString(q.Title)}", ct, null, KeyHeaders());
        if (doc == null) return [];
        return Arr(doc.RootElement, "results").Take(10).Select(s =>
        {
            var title = Str(s, "series") ?? "?";
            var year = Int(s, "year_began");
            var id = Str(s, "id")!;
            return new MetadataCandidate(Key, id, title, year, null, null, null, UrlFor(id), Score(q, Regex.Replace(title, @"\s*\(\d{4}\)$", ""), year));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        if (!IsConfigured) return null;
        var doc = await GetJsonAsync($"https://metron.cloud/api/series/{EscapeDataString(id)}/", ct, null, KeyHeaders());
        if (doc == null) return null;
        var s = doc.RootElement;
        var issues = await GetJsonAsync($"https://metron.cloud/api/issue/?series_id={EscapeDataString(id)}", ct, null, KeyHeaders());
        var first = issues == null ? default : Arr(issues.RootElement, "results").FirstOrDefault();
        var cover = first.ValueKind == JsonValueKind.Object ? Str(first, "image") : null;
        var others = new Dictionary<string, string>();
        if (Str(s, "cv_id") is { Length: > 0 } cv) others["comicvine"] = cv;
        if (Str(s, "gcd_id") is { Length: > 0 } gcd) others["gcd"] = gcd;
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = Str(s, "resource_url") ?? UrlFor(id), Title = Str(s, "name"), Summary = Plain(Str(s, "desc")),
            Genres = Arr(s, "genres").Select(g => Str(g, "name")!).Where(n => n != null).ToList(),
            Publisher = Str(s, "publisher", "name"), Year = Int(s, "year_began"),
            Status = Str(s, "status")?.ToLowerInvariant() switch { "completed" => "ended", "ongoing" => "ongoing", "hiatus" => "hiatus", "cancelled" => "cancelled", _ => Int(s, "year_end") != null ? "ended" : null },
            TotalVolumes = Int(s, "issue_count"),
            Images = cover != null ? [new RemoteImage(cover)] : [], OtherIds = others,
        };
    }
}

// ============================================================================ Grand Comics Database (comics, no key)

public partial class GcdProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<GcdProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(1000)), IMetadataProvider
{
    public string Key => "gcd";
    public string Name => "Grand Comics Database";
    public string IdLabel => "GCD series id";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Comic };
    public string? UrlFor(string id) => $"https://www.comics.org/series/{id}/";
    public override string Description => "Comics et BD du monde entier (dont franco-belges) : éditeur, années, auteurs, couverture du premier numéro. Sans clé.";

    [GeneratedRegex(@"/series/(\d+)/")] private static partial Regex SeriesId();
    [GeneratedRegex(@"\s*\([^)]*\)|\?")] private static partial Regex CreditNotes();

    private static IEnumerable<string> Credits(string? s) =>
        string.IsNullOrWhiteSpace(s) ? [] : CreditNotes().Replace(s, "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(c => c is not ("None" or "none" or "?" or "various" or "Various"));

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"https://www.comics.org/api/series/name/{EscapeDataString(q.Title)}/?format=json", ct);
        if (doc == null) return [];
        var lang = Language.Split('-')[0];
        return Arr(doc.RootElement, "results").Select(s =>
        {
            var id = SeriesId().Match(Str(s, "api_url") ?? "") is { Success: true } m ? m.Groups[1].Value : null;
            var title = Str(s, "name") ?? "?";
            var year = Int(s, "year_began");
            // Same name in many languages: prefer the library's language.
            var score = Score(q, title, year) + (Str(s, "language") == lang ? 0.05 : 0);
            return id == null ? null : new MetadataCandidate(Key, id, title, year, null, null, Str(s, "language") is { Length: > 0 } l ? $"[{l}]" : null, UrlFor(id), Math.Min(1, score));
        }).Where(c => c != null).Select(c => c!).OrderByDescending(c => c.Score).Take(10).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"https://www.comics.org/api/series/{EscapeDataString(id)}/?format=json", ct);
        if (doc == null) return null;
        var s = doc.RootElement;
        string? publisher = null;
        if (Str(s, "publisher") is { } pubUrl && await GetJsonAsync(pubUrl.Contains("format=") ? pubUrl : pubUrl + "?format=json", ct) is { } pub) publisher = Str(pub.RootElement, "name");
        var issues = Arr(s, "active_issues").Select(i => i.GetString()).Where(u => u != null).ToList();
        string? cover = null; var authors = new List<string>(); var artists = new List<string>(); var genres = new List<string>();
        if (issues.Count > 0 && await GetJsonAsync(issues[0]!, ct) is { } first)
        {
            cover = Str(first.RootElement, "cover");
            foreach (var story in Arr(first.RootElement, "story_set"))
            {
                authors.AddRange(Credits(Str(story, "script")));
                artists.AddRange(Credits(Str(story, "pencils")));
                genres.AddRange(Credits(Str(story, "genre")));
            }
        }
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = UrlFor(id), Title = Str(s, "name"), Summary = Plain(Str(s, "notes")),
            Authors = authors.Distinct().Take(6).ToList(), Artists = artists.Distinct().Take(6).ToList(),
            Genres = genres.Select(g => char.ToUpperInvariant(g[0]) + g[1..]).Distinct().Take(6).ToList(),
            Publisher = publisher, Language = Str(s, "language"), Year = Int(s, "year_began"),
            Status = Int(s, "year_ended") != null ? "ended" : null, TotalVolumes = issues.Count > 0 ? issues.Count : null,
            Images = cover != null ? [new RemoteImage(cover.Replace("/w100/", "/w400/"))] : [],
        };
    }
}

// ============================================================================ Hardcover (books and audiobooks, token)

public class HardcoverProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<HardcoverProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(1100)), IMetadataProvider, IBookSeriesProvider
{
    private static readonly string Endpoint = Services.Hardcover;

    public string Key => "hardcover";
    public string Name => "Hardcover";
    public string IdLabel => "Hardcover book id";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Book, MediaKind.Audiobook };
    public bool PerItem => true;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Setting("hardcover.token"));
    public override string Description => "Livres et livres audio : la base qui remplace Goodreads (résumés, séries, genres, notes). Jeton gratuit dans les réglages du compte.";
    public override KeyNeed KeyNeed => KeyNeed.Required;
    public override string? SignupUrl => "https://hardcover.app/account/api";
    public override IReadOnlyList<string> SettingKeys => ["hardcover.token"];

    private Dictionary<string, string> KeyHeaders()
    {
        var token = Setting("hardcover.token")!.Trim();
        return new() { ["Authorization"] = token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? token : $"Bearer {token}" };
    }

    private static StringContent Query(string query, JsonObject variables) =>
        new(new JsonObject { ["query"] = query, ["variables"] = variables }.ToJsonString(), Encoding.UTF8, "application/json");

    protected override HttpRequestMessage? CheckRequest() =>
        PostJson(Endpoint, new JsonObject { ["query"] = "query { me { username } }" }.ToJsonString(), KeyHeaders());

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (!IsConfigured) return [];
        var term = q.Isbn ?? (q.Author != null ? $"{q.Title} {q.Author}" : q.Title);
        var doc = await GetJsonAsync(Endpoint, ct,
            Query("query($q: String!) { search(query: $q, query_type: \"Book\", per_page: 10, page: 1) { results } }", new JsonObject { ["q"] = term }), KeyHeaders());
        if (doc == null || !doc.RootElement.TryGetProperty("data", out var data)) return [];
        var results = data.GetProperty("search").GetProperty("results");
        // "results" is a Typesense answer, sometimes sent as a JSON string.
        if (results.ValueKind == JsonValueKind.String) results = JsonDocument.Parse(results.GetString()!).RootElement;
        return Arr(results, "hits").Select(h => h.GetProperty("document")).Select(d =>
        {
            var title = Str(d, "title") ?? "?";
            var year = Int(d, "release_year");
            var id = Str(d, "id")!;
            return new MetadataCandidate(Key, id, title, year, Arr(d, "author_names").Select(a => a.GetString()).FirstOrDefault(), Str(d, "image", "url"),
                Plain(Str(d, "description")), Str(d, "slug") is { } slug ? $"https://hardcover.app/books/{slug}" : null, Score(q, title, year));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        if (!IsConfigured || !int.TryParse(id, out var bookId)) return null;
        var doc = await GetJsonAsync(Endpoint, ct, Query(
            "query($id: Int!) { books_by_pk(id: $id) { id title subtitle description release_year rating slug image { url } cached_contributors cached_tags } }",
            new JsonObject { ["id"] = bookId }), KeyHeaders());
        if (doc == null || !doc.RootElement.TryGetProperty("data", out var data) || !data.TryGetProperty("books_by_pk", out var b) || b.ValueKind != JsonValueKind.Object) return null;
        var contributors = Arr(b, "cached_contributors").ToList();
        var genres = b.TryGetProperty("cached_tags", out var tags) && tags.ValueKind == JsonValueKind.Object && tags.TryGetProperty("Genre", out var g)
            ? g.EnumerateArray().Select(x => Str(x, "tag")!).Where(x => x != null).Take(6).ToList() : [];
        var cover = Str(b, "image", "url");
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = Str(b, "slug") is { } slug ? $"https://hardcover.app/books/{slug}" : null,
            Title = Str(b, "subtitle") is { Length: > 0 } sub ? $"{Str(b, "title")} : {sub}" : Str(b, "title"), Summary = Plain(Str(b, "description")?.Replace("\n", "<br>")),
            Authors = contributors.Where(c => Str(c, "contribution") is null or "Author").Select(c => Str(c, "author", "name")!).Where(n => n != null).Distinct().ToList(),
            Artists = contributors.Where(c => Str(c, "contribution") is "Illustrator" or "Artist" or "Penciller" or "Colorist" or "Inker").Select(c => Str(c, "author", "name")!).Where(n => n != null).Distinct().Take(6).ToList(),
            Narrators = contributors.Where(c => Str(c, "contribution") == "Narrator").Select(c => Str(c, "author", "name")!).Where(n => n != null).Distinct().ToList(),
            Genres = genres, Year = Int(b, "release_year"),
            Rating = Json.Number(Str(b, "rating")) is { } r ? Math.Round(r * 2, 1) : null,
            Images = cover != null ? [new RemoteImage(cover)] : [],
        };
    }

    public async Task<IReadOnlyList<MetadataCandidate>> SearchSeriesAsync(MetadataQuery q, CancellationToken ct)
    {
        if (!IsConfigured) return [];
        var doc = await GetJsonAsync(Endpoint, ct, Query("query($q: String!) { search(query: $q, query_type: \"Series\", per_page: 10, page: 1) { results } }", new JsonObject { ["q"] = q.Title }), KeyHeaders());
        if (doc == null || !doc.RootElement.TryGetProperty("data", out var data) || !data.TryGetProperty("search", out var search) || !search.TryGetProperty("results", out var results)) return [];
        if (results.ValueKind == JsonValueKind.String) results = JsonDocument.Parse(results.GetString()!).RootElement;
        return Arr(results, "hits").Where(h => Str(h, "document", "id") != null && Str(h, "document", "name") != null).Select(h => h.GetProperty("document")).Select(d =>
            new MetadataCandidate(Key, Str(d, "id")!, Str(d, "name")!, null, Str(d, "author_name") ?? Str(d, "author", "name"), null, null, Str(d, "slug") is { } slug ? $"https://hardcover.app/series/{slug}" : null, MetadataService.SagaScore(q, [Str(d, "name")!]))).ToList();
    }

    public async Task<BookSeriesResult?> GetSeriesAsync(string id, CancellationToken ct)
    {
        if (!IsConfigured || !int.TryParse(id, out var seriesId)) return null;
        var doc = await GetJsonAsync(Endpoint, ct, Query("query($id: Int!) { series_by_pk(id: $id) { id name slug description primary_books_count author { name } book_series(order_by: {position: asc}, limit: 100) { position book { id title release_year users_count image { url } } } } }",
            new JsonObject { ["id"] = seriesId }), KeyHeaders());
        if (doc == null || !doc.RootElement.TryGetProperty("data", out var data) || !data.TryGetProperty("series_by_pk", out var s) || s.ValueKind != JsonValueKind.Object) return null;
        // Translations and boxes stand at the same place as the book: the one people read has the word.
        var books = Arr(s, "book_series").Where(b => Str(b, "book", "title") != null).Select(b => (At: Json.Number(Str(b, "position")), B: b.GetProperty("book"))).Where(b => b.At != null).GroupBy(b => b.At).Select(g => g.OrderByDescending(b => Int(b.B, "users_count") ?? 0).First()).OrderBy(b => b.At).ToList();
        return new BookSeriesResult(new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = Str(s, "slug") is { } slug ? $"https://hardcover.app/series/{slug}" : null, Title = Str(s, "name"), Summary = Plain(Str(s, "description")?.Replace("\n", "<br>")),
            Authors = Str(s, "author", "name") is { } who ? [who] : [], Year = books.Select(b => Int(b.B, "release_year")).Where(y => y != null).Min(), TotalVolumes = Int(s, "primary_books_count") ?? books.Count,
            Images = books.Select(b => Str(b.B, "image", "url")).OfType<string>().Distinct().Take(12).Select(u => new RemoteImage(u)).ToList(),
        }, books.Select(b => new SeriesVolume(Str(b.B, "title")!, b.At, Int(b.B, "release_year"), Str(b.B, "id"))).ToList());
    }
}

// ============================================================================ ISBNdb (books, paid key)

public class IsbnDbProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<IsbnDbProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(1100)), IMetadataProvider
{
    public string Key => "isbndb";
    public string Name => "ISBNdb";
    public string IdLabel => "ISBN-13";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Book };
    public bool PerItem => true;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Setting("isbndb.apiKey"));
    public string? UrlFor(string id) => $"https://isbndb.com/book/{id}";
    public override string Description => "Livres : plus de 100 millions d'ISBN avec éditeur, date, résumé et couverture. Abonnement payant.";
    public override KeyNeed KeyNeed => KeyNeed.Required;
    public override string? SignupUrl => "https://isbndb.com/isbn-database";
    public override IReadOnlyList<string> SettingKeys => ["isbndb.apiKey"];

    private Dictionary<string, string> KeyHeaders() => new() { ["Authorization"] = Setting("isbndb.apiKey")!.Trim() };
    protected override HttpRequestMessage? CheckRequest() => Get("https://api2.isbndb.com/book/9780441013593", KeyHeaders());

    private MetadataCandidate Candidate(JsonElement b, MetadataQuery q)
    {
        var title = Str(b, "title") ?? "?";
        var year = YearOf(Str(b, "date_published"));
        var id = Str(b, "isbn13") ?? Str(b, "isbn")!;
        return new MetadataCandidate(Key, id, title, year, Arr(b, "authors").Select(a => a.GetString()).FirstOrDefault(), Str(b, "image"),
            Plain(Str(b, "synopsis") ?? Str(b, "overview")), UrlFor(id), q.Isbn != null ? 1 : Score(q, title, year, [Str(b, "title_long") ?? ""]));
    }

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (!IsConfigured) return [];
        if (q.Isbn != null)
        {
            var one = await GetJsonAsync($"https://api2.isbndb.com/book/{EscapeDataString(q.Isbn)}", ct, null, KeyHeaders());
            return one != null && one.RootElement.TryGetProperty("book", out var b) ? [Candidate(b, q)] : [];
        }
        var doc = await GetJsonAsync($"https://api2.isbndb.com/books/{EscapeDataString(q.Title)}?page=1&pageSize=10&column=title", ct, null, KeyHeaders());
        return doc == null ? [] : Arr(doc.RootElement, "books").Select(b => Candidate(b, q)).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        if (!IsConfigured) return null;
        var doc = await GetJsonAsync($"https://api2.isbndb.com/book/{EscapeDataString(id)}", ct, null, KeyHeaders());
        if (doc == null || !doc.RootElement.TryGetProperty("book", out var b)) return null;
        var cover = Str(b, "image");
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = UrlFor(id), Title = Str(b, "title"), Summary = Plain(Str(b, "synopsis") ?? Str(b, "overview")),
            Authors = Arr(b, "authors").Select(a => a.GetString()!).Where(a => a != null).ToList(),
            Genres = Arr(b, "subjects").Select(a => a.GetString()!).Where(a => a != null).Take(6).ToList(),
            Publisher = Str(b, "publisher"), Language = Str(b, "language"), Year = YearOf(Str(b, "date_published")),
            Images = cover != null ? [new RemoteImage(cover)] : [],
            OtherIds = new Dictionary<string, string> { ["isbn"] = id },
        };
    }
}

// ============================================================================ FantLab (books, no key)

public class FantLabProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<FantLabProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(500)), IMetadataProvider
{
    public string Key => "fantlab";
    public string Name => "FantLab";
    public string IdLabel => "FantLab work id";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Book, MediaKind.Audiobook };
    public bool PerItem => true;
    public string? UrlFor(string id) => $"https://fantlab.ru/work{id}";
    public override string Description => "Science-fiction et fantasy (base russe) : titres originaux, notes, couvertures. Résumés en russe.";

    private static string? Cover(string? editionId) => string.IsNullOrEmpty(editionId) || editionId == "0" ? null : $"https://fantlab.ru/images/editions/big/{editionId}";

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"https://api.fantlab.ru/search-works?q={EscapeDataString(q.Title)}&page=1", ct);
        if (doc == null) return [];
        return Arr(doc.RootElement, "matches").Take(10).Select(w =>
        {
            var title = Json.Clean(Str(w, "name")) ?? Str(w, "rusname") ?? "?";
            var year = Int(w, "year");
            var id = Str(w, "work_id")!;
            return new MetadataCandidate(Key, id, title, year, Str(w, "all_autor_name"), Cover(Str(w, "pic_edition_id")), null, UrlFor(id),
                Score(q, title, year, [Str(w, "rusname") ?? "", .. (Str(w, "altname") ?? "").Split(';', StringSplitOptions.TrimEntries)]));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"https://api.fantlab.ru/work/{EscapeDataString(id)}?extended=1", ct);
        if (doc == null) return null;
        var w = doc.RootElement;
        var image = Str(w, "image") is { Length: > 0 } img ? (img.StartsWith("http") ? img : $"https://fantlab.ru{img}") : null;
        if (image == null && w.TryGetProperty("editions_blocks", out var blocks) && blocks.ValueKind == JsonValueKind.Object)
            image = blocks.EnumerateObject().SelectMany(b => Arr(b.Value, "list")).Select(e => Cover(Str(e, "edition_id"))).FirstOrDefault(c => c != null);
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = UrlFor(id), Title = Json.Clean(Str(w, "work_name_orig")) ?? Str(w, "work_name"), OriginalTitle = Str(w, "work_name"),
            Summary = Plain(Str(w, "work_description")),
            Authors = Arr(w, "authors").Select(a => Json.Clean(Str(a, "name_orig")) ?? Str(a, "name")!).Where(n => n != null).ToList(),
            Language = Str(w, "lang_code"), Year = Int(w, "work_year"),
            Rating = Json.Number(Str(w, "rating", "rating")),
            Images = image != null ? [new RemoteImage(image)] : [],
        };
    }
}

// ============================================================================ Taddy (podcasts, free key)

public class TaddyProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<TaddyProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(300)), IMetadataProvider
{
    private const string Endpoint = "https://api.taddy.org";
    private const string Fields = "uuid name description imageUrl authorName rssUrl itunesId genres language totalEpisodesCount websiteUrl";

    public string Key => "taddy";
    public string Name => "Taddy";
    public string IdLabel => "Taddy uuid";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Podcast };
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Setting("taddy.userId")) && !string.IsNullOrWhiteSpace(Setting("taddy.apiKey"));
    public string? UrlFor(string id) => $"https://taddy.org/p/{id}";
    public override string Description => "Podcasts : 4 millions d'émissions avec genres, langue et nombre d'épisodes. Clé gratuite (500 requêtes par mois).";
    public override KeyNeed KeyNeed => KeyNeed.Required;
    public override string? SignupUrl => "https://taddy.org/developers";
    public override IReadOnlyList<string> SettingKeys => ["taddy.userId", "taddy.apiKey"];

    private Dictionary<string, string> KeyHeaders() => new() { ["X-USER-ID"] = Setting("taddy.userId")!.Trim(), ["X-API-KEY"] = Setting("taddy.apiKey")!.Trim() };
    private static StringContent Query(string query, JsonObject variables) =>
        new(new JsonObject { ["query"] = query, ["variables"] = variables }.ToJsonString(), Encoding.UTF8, "application/json");
    protected override HttpRequestMessage? CheckRequest() =>
        PostJson(Endpoint, new JsonObject { ["query"] = "{ getPodcastSeries(name: \"Serial\") { uuid } }" }.ToJsonString(), KeyHeaders());

    private static string Pretty(string genre) =>
        CultureInfo.InvariantCulture.TextInfo.ToTitleCase(genre.Replace("PODCASTSERIES_", "").Replace('_', ' ').ToLowerInvariant());

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (!IsConfigured) return [];
        var doc = await GetJsonAsync(Endpoint, ct, Query("query($t: String!) { search(term: $t, filterForTypes: [PODCASTSERIES], limitPerPage: 10) { podcastSeries { uuid name description imageUrl authorName } } }",
            new JsonObject { ["t"] = q.Title }), KeyHeaders());
        if (doc == null || !doc.RootElement.TryGetProperty("data", out var data) || !data.TryGetProperty("search", out var s) || s.ValueKind != JsonValueKind.Object) return [];
        return Arr(s, "podcastSeries").Select(p =>
        {
            var title = Str(p, "name") ?? "?";
            var id = Str(p, "uuid")!;
            return new MetadataCandidate(Key, id, title, null, Str(p, "authorName"), Str(p, "imageUrl"), Plain(Str(p, "description")), UrlFor(id), Score(q, title, null));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        if (!IsConfigured) return null;
        var doc = await GetJsonAsync(Endpoint, ct, Query($"query($u: ID!) {{ getPodcastSeries(uuid: $u) {{ {Fields} }} }}", new JsonObject { ["u"] = id }), KeyHeaders());
        if (doc == null || !doc.RootElement.TryGetProperty("data", out var data) || !data.TryGetProperty("getPodcastSeries", out var p) || p.ValueKind != JsonValueKind.Object) return null;
        var others = new Dictionary<string, string>();
        if (Str(p, "rssUrl") is { Length: > 0 } rss) others["rss"] = rss;
        if (Str(p, "itunesId") is { Length: > 0 } it) others["itunes"] = it;
        var art = Str(p, "imageUrl");
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = Str(p, "websiteUrl") ?? UrlFor(id), Title = Str(p, "name"), Summary = Plain(Str(p, "description")),
            Authors = Str(p, "authorName") is { Length: > 0 } a ? [a] : [],
            Genres = Arr(p, "genres").Select(g => g.GetString()!).Where(g => g != null).Select(Pretty).Take(6).ToList(),
            Language = Str(p, "language")?.ToLowerInvariant(), TotalChapters = Int(p, "totalEpisodesCount"),
            Images = art != null ? [new RemoteImage(art)] : [], OtherIds = others,
        };
    }
}

// ============================================================================ Listen Notes (podcasts, free key)

public class ListenNotesProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<ListenNotesProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(300)), IMetadataProvider
{
    public string Key => "listennotes";
    public string Name => "Listen Notes";
    public string IdLabel => "Listen Notes id";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Podcast };
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Setting("listennotes.apiKey"));
    public string? UrlFor(string id) => $"https://www.listennotes.com/podcasts/{id}/";
    public override string Description => "Podcasts : moteur de recherche de 3 millions d'émissions, éditeur, langue, nombre d'épisodes. Clé gratuite (300 requêtes par mois).";
    public override KeyNeed KeyNeed => KeyNeed.Required;
    public override string? SignupUrl => "https://www.listennotes.com/api/pricing/";
    public override IReadOnlyList<string> SettingKeys => ["listennotes.apiKey"];

    private Dictionary<string, string> KeyHeaders() => new() { ["X-ListenAPI-Key"] = Setting("listennotes.apiKey")!.Trim() };
    protected override HttpRequestMessage? CheckRequest() => Get("https://listen-api.listennotes.com/api/v2/genres", KeyHeaders());

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (!IsConfigured) return [];
        var doc = await GetJsonAsync($"https://listen-api.listennotes.com/api/v2/search?q={EscapeDataString(q.Title)}&type=podcast&page_size=10", ct, null, KeyHeaders());
        if (doc == null) return [];
        return Arr(doc.RootElement, "results").Select(p =>
        {
            var title = Str(p, "title_original") ?? "?";
            var id = Str(p, "id")!;
            return new MetadataCandidate(Key, id, title, null, Str(p, "publisher_original"), Str(p, "thumbnail") ?? Str(p, "image"),
                Plain(Str(p, "description_original")), UrlFor(id), Score(q, title, null));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        if (!IsConfigured) return null;
        var doc = await GetJsonAsync($"https://listen-api.listennotes.com/api/v2/podcasts/{EscapeDataString(id)}?sort=recent_first", ct, null, KeyHeaders());
        if (doc == null) return null;
        var p = doc.RootElement;
        var others = new Dictionary<string, string>();
        if (Str(p, "rss") is { Length: > 0 } rss) others["rss"] = rss;
        if (Str(p, "itunes_id") is { Length: > 0 } it && it != "0") others["itunes"] = it;
        var art = Str(p, "image");
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = Str(p, "website") ?? UrlFor(id), Title = Str(p, "title"), Summary = Plain(Str(p, "description")),
            Authors = Str(p, "publisher") is { Length: > 0 } a ? [a] : [], Language = Str(p, "language"),
            AgeRating = p.TryGetProperty("explicit_content", out var e) && e.ValueKind == JsonValueKind.True ? "explicit" : null,
            TotalChapters = Int(p, "total_episodes"), Images = art != null ? [new RemoteImage(art)] : [], OtherIds = others,
        };
    }
}

// ============================================================================ fyyd (podcasts, no key)

public class FyydProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<FyydProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(300)), IMetadataProvider
{
    public string Key => "fyyd";
    public string Name => "fyyd";
    public string IdLabel => "fyyd id";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Podcast };
    public string? UrlFor(string id) => $"https://fyyd.de/podcast/{id}";
    public override string Description => "Podcasts : annuaire ouvert (flux, auteur, langue, pochette). Sans clé.";

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"https://api.fyyd.de/0.2/search/podcast?title={EscapeDataString(q.Title)}&count=10", ct);
        if (doc == null) return [];
        return Arr(doc.RootElement, "data").Select(p =>
        {
            var title = Str(p, "title") ?? "?";
            var id = Str(p, "id")!;
            return new MetadataCandidate(Key, id, title, null, Str(p, "author"), Str(p, "smallImageURL") ?? Str(p, "imgURL"), Plain(Str(p, "description")),
                Str(p, "url_fyyd") ?? UrlFor(id), Score(q, title, null));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"https://api.fyyd.de/0.2/podcast?podcast_id={EscapeDataString(id)}", ct);
        if (doc == null || !doc.RootElement.TryGetProperty("data", out var p) || p.ValueKind != JsonValueKind.Object) return null;
        var others = new Dictionary<string, string>();
        if (Str(p, "xmlURL") is { Length: > 0 } rss) others["rss"] = rss;
        var art = Str(p, "imgURL") ?? Str(p, "layoutImageURL");
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = Str(p, "htmlURL") ?? UrlFor(id), Title = Str(p, "title"), Summary = Plain(Str(p, "description")),
            Authors = Str(p, "author") is { Length: > 0 } a ? [a] : [], Language = Str(p, "language"),
            TotalChapters = Int(p, "episode_count"), Images = art != null ? [new RemoteImage(art)] : [], OtherIds = others,
        };
    }
}
