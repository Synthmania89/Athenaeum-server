using System.Text;
using System.Text.Json;
using Athenaeum.Plugins;
using static System.Uri;

namespace AthenaeumServer.Metadata;

// ============================================================================ AniList (manga, no key)

public class AniListProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<AniListProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(2100)), IMetadataProvider
{
    // AniList allows ~30 requests a minute: search results carry every field, so keep them for the GetAsync that follows.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _recent = new();

    private const string Fields = """
        id idMal siteUrl title { romaji english native } synonyms startDate { year } description(asHtml: true)
        coverImage { extraLarge large } bannerImage genres tags { name rank isMediaSpoiler }
        staff(perPage: 8, sort: RELEVANCE) { edges { role node { name { full } } } }
        status volumes chapters averageScore format countryOfOrigin isAdult
        """;

    public string Key => "anilist";
    public override string Description => "Mangas, manhwas et light novels : résumés en anglais, genres, tags, notes et bannières.";
    public override IReadOnlyList<string> SettingKeys => ["anilist.title"];
    public string Name => "AniList";
    public string IdLabel => "AniList id";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Manga };
    public string? UrlFor(string id) => $"https://anilist.co/manga/{id}";

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        var doc = await Query($"query ($s: String) {{ Page(perPage: 10) {{ media(search: $s, type: MANGA{(q.Kind == MediaKind.Book ? ", format_in: [NOVEL]" : "")}, sort: SEARCH_MATCH) {{ {Fields} }} }} }}", new { s = q.Title }, ct);
        if (doc == null) return [];
        if (_recent.Count > 300) _recent.Clear();
        foreach (var m in Arr(doc.RootElement, "data", "Page", "media")) if (Str(m, "id") is { } mid) _recent[mid] = m.GetRawText();
        return Arr(doc.RootElement, "data", "Page", "media").Select(m =>
        {
            var titles = new[] { Str(m, "title", "english"), Str(m, "title", "romaji"), Str(m, "title", "native") }.Where(t => t != null).Select(t => t!).ToList();
            titles.AddRange(Arr(m, "synonyms").Select(x => x.GetString() ?? ""));
            var year = Int(m, "startDate", "year");
            return new MetadataCandidate(Key, Str(m, "id")!, PickTitle(m), year, Staff(m, "Story").FirstOrDefault(),
                Str(m, "coverImage", "large"), Plain(Str(m, "description")), Str(m, "siteUrl"), Score(q, titles[0], year, titles));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        JsonElement m;
        if (_recent.TryRemove(id, out var cached)) m = JsonDocument.Parse(cached).RootElement;
        else
        {
            if (!int.TryParse(id, out var numeric)) return null;
            var doc = await Query($"query ($id: Int) {{ Media(id: $id, type: MANGA) {{ {Fields} }} }}", new { id = numeric }, ct);
            if (doc == null || !doc.RootElement.TryGetProperty("data", out var data) || data.GetProperty("Media").ValueKind != JsonValueKind.Object) return null;
            m = data.GetProperty("Media");
        }
        var images = new List<RemoteImage>();
        if (Str(m, "coverImage", "extraLarge") is { } cover) images.Add(new RemoteImage(cover));
        if (Str(m, "bannerImage") is { } banner) images.Add(new RemoteImage(banner, ImageKind.Backdrop));
        var others = new Dictionary<string, string>();
        if (Str(m, "idMal") is { } mal) others["mal"] = mal;
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = Str(m, "siteUrl"), Title = PickTitle(m), OriginalTitle = Str(m, "title", "native"),
            Summary = Plain(Str(m, "description")), Authors = Staff(m, "Story"), Artists = Staff(m, "Art"),
            Genres = Arr(m, "genres").Select(g => g.GetString()!).ToList(),
            Tags = Arr(m, "tags").Where(t => t.GetProperty("rank").GetInt32() >= 60 && !t.GetProperty("isMediaSpoiler").GetBoolean()).Select(t => t.GetProperty("name").GetString()!).Take(12).ToList(),
            Year = Int(m, "startDate", "year"), Status = Str(m, "status") switch { "FINISHED" => "ended", "RELEASING" => "ongoing", "HIATUS" => "hiatus", "CANCELLED" => "cancelled", _ => null },
            AgeRating = m.TryGetProperty("isAdult", out var adult) && adult.GetBoolean() ? "18+" : null,
            Rating = Int(m, "averageScore") is { } sc ? sc / 10.0 : null, TotalVolumes = Int(m, "volumes"), TotalChapters = Int(m, "chapters"),
            Images = images, OtherIds = others, Origin = Str(m, "countryOfOrigin"),
            LongStrip = Arr(m, "tags").Any(t => Str(t, "name") is "Long Strip" or "Webtoon") ? true : null,
        };
    }

    private string PickTitle(JsonElement m) => (Setting("anilist.title") ?? "english") switch
    {
        "romaji" => Str(m, "title", "romaji") ?? Str(m, "title", "english")!,
        "native" => Str(m, "title", "native") ?? Str(m, "title", "romaji")!,
        _ => Str(m, "title", "english") ?? Str(m, "title", "romaji")!,
    };

    private static List<string> Staff(JsonElement m, string role) => Arr(m, "staff", "edges")
        .Where(e => (Str(e, "role") ?? "").Contains(role, StringComparison.OrdinalIgnoreCase))
        .Select(e => Str(e, "node", "name", "full")!).Where(n => n != null).Distinct().ToList();

    private Task<JsonDocument?> Query(string query, object variables, CancellationToken ct) =>
        GetJsonAsync("https://graphql.anilist.co", ct, new StringContent(JsonSerializer.Serialize(new { query, variables }), Encoding.UTF8, "application/json"));
}

// ============================================================================ MangaDex (manga, no key, French descriptions)

public class MangaDexProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<MangaDexProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(250)), IMetadataProvider, IMetadataImageProvider
{
    /// <summary>Every volume cover, in volume order.</summary>
    public async Task<IReadOnlyList<RemoteImage>> GetImagesAsync(string id, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"https://api.mangadex.org/cover?manga[]={id}&limit=100&order[volume]=asc", ct);
        if (doc == null) return [];
        return Arr(doc.RootElement, "data")
            .Select(c => (vol: Str(c, "attributes", "volume"), file: Str(c, "attributes", "fileName"), lang: Str(c, "attributes", "locale")))
            .Where(c => c.file != null)
            .Select(c => new RemoteImage($"https://uploads.mangadex.org/covers/{id}/{c.file}", ImageKind.Cover, null, null, c.lang) { Label = c.vol != null ? $"Volume {c.vol}" : null })
            .ToList();
    }

    private const string Includes = "includes[]=cover_art&includes[]=author&includes[]=artist";
    private const string Ratings = "contentRating[]=safe&contentRating[]=suggestive&contentRating[]=erotica&contentRating[]=pornographic";

    public string Key => "mangadex";
    public override string Description => "Mangas, manhwas et webtoons : résumés en plusieurs langues (dont le français) et la couverture de chaque tome.";
    public string Name => "MangaDex";
    public string IdLabel => "MangaDex id (UUID)";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Manga };
    public string? UrlFor(string id) => $"https://mangadex.org/title/{id}";

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"https://api.mangadex.org/manga?title={EscapeDataString(q.Title)}&limit=10&{Includes}&{Ratings}&order[relevance]=desc", ct);
        if (doc == null) return [];
        return Arr(doc.RootElement, "data").Select(m =>
        {
            var a = m.GetProperty("attributes");
            var titles = Titles(a);
            var year = Int(a, "year");
            return new MetadataCandidate(Key, Str(m, "id")!, titles[0], year, Rel(m, "author").FirstOrDefault(), CoverUrl(m, ".512.jpg"),
                Desc(a), UrlFor(Str(m, "id")!), Score(q, titles[0], year, titles));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"https://api.mangadex.org/manga/{id}?{Includes}", ct);
        if (doc == null || !doc.RootElement.TryGetProperty("data", out var m)) return null;
        var a = m.GetProperty("attributes");
        var others = new Dictionary<string, string>();
        if (a.TryGetProperty("links", out var links) && links.ValueKind == JsonValueKind.Object)
        {
            if (Str(links, "al") is { } al) others["anilist"] = al;
            if (Str(links, "mal") is { } mal) others["mal"] = mal;
            if (Str(links, "mu") is { } mu) others["mangaupdates"] = mu;
        }
        var cover = CoverUrl(m, "");
        // Its ratings are kept apart from its pages. "Bayesian": with few votes, not far from the average.
        var opinion = await GetJsonAsync($"https://api.mangadex.org/statistics/manga/{id}", ct);
        var rating = opinion != null && opinion.RootElement.TryGetProperty("statistics", out var all) && all.TryGetProperty(id, out var mine) ? Json.Number(Str(mine, "rating", "bayesian")) : null;
        return new MetadataResult
        {
            Rating = rating is > 0 ? Math.Round(rating.Value, 1) : null,
            Provider = Key, ExternalId = id, Url = UrlFor(id), Title = Titles(a)[0],
            OriginalTitle = Arr(a, "altTitles").Select(t => Str(t, "ja")).FirstOrDefault(t => t != null),
            Summary = Desc(a), Authors = Rel(m, "author"), Artists = Rel(m, "artist"),
            Genres = Arr(a, "tags").Where(t => Str(t, "attributes", "group") == "genre").Select(t => Str(t, "attributes", "name", "en")!).ToList(),
            Tags = Arr(a, "tags").Where(t => Str(t, "attributes", "group") == "theme").Select(t => Str(t, "attributes", "name", "en")!).ToList(),
            Year = Int(a, "year"), Status = Str(a, "status"),
            AgeRating = Str(a, "contentRating") is "erotica" or "pornographic" ? "18+" : null,
            TotalVolumes = int.TryParse(Str(a, "lastVolume"), out var lv) ? lv : null,
            Images = cover != null ? [new RemoteImage(cover)] : [], OtherIds = others,
            Origin = Str(a, "originalLanguage") switch { "ja" => "JP", "ko" => "KR", "zh" or "zh-hk" => "CN", "en" => "US", "fr" => "FR", _ => null },
            LongStrip = Arr(a, "tags").Any(t => Str(t, "attributes", "name", "en") == "Long Strip"),
        };
    }

    private List<string> Titles(JsonElement a)
    {
        var list = new List<string>();
        if (a.TryGetProperty("title", out var t)) list.AddRange(t.EnumerateObject().Select(p => p.Value.GetString()!).Where(x => x != null));
        var alt = Arr(a, "altTitles").SelectMany(x => x.EnumerateObject()).ToList();
        var preferred = alt.Where(p => p.Name == Language).Select(p => p.Value.GetString()!).FirstOrDefault();
        if (preferred != null) list.Insert(0, preferred);
        list.AddRange(alt.Where(p => p.Name is "en" or "fr" or "ja-ro" || p.Name == Language).Select(p => p.Value.GetString()!));
        return list.Count > 0 ? list : ["?"];
    }

    private string? Desc(JsonElement a) => a.TryGetProperty("description", out var d) && d.ValueKind == JsonValueKind.Object
        ? Plain((Str(d, Language) ?? Str(d, "en"))?.Replace("\n", "<br>")) : null;

    private static List<string> Rel(JsonElement m, string type) => Arr(m, "relationships")
        .Where(r => Str(r, "type") == type).Select(r => Str(r, "attributes", "name")).Where(n => n != null).Select(n => n!).Distinct().ToList();

    private static string? CoverUrl(JsonElement m, string suffix)
    {
        var file = Arr(m, "relationships").Where(r => Str(r, "type") == "cover_art").Select(r => Str(r, "attributes", "fileName")).FirstOrDefault();
        return file == null ? null : $"https://uploads.mangadex.org/covers/{Str(m, "id")}/{file}{suffix}";
    }
}

// ============================================================================ ComicVine (comics, API key)

public class ComicVineProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<ComicVineProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(1100)), IMetadataProvider
{
    private const string VolumeFields = "id,name,start_year,publisher,image,deck,description,count_of_issues,site_detail_url";

    public string Key => "comicvine";
    public override string Description => "Comics et BD traduites : volumes, éditeurs, auteurs, couvertures. Clé gratuite (200 requêtes par heure).";
    public override KeyNeed KeyNeed => KeyNeed.Required;
    public override string? SignupUrl => "https://comicvine.gamespot.com/api/";
    public override IReadOnlyList<string> SettingKeys => ["comicvine.apiKey"];
    protected override HttpRequestMessage? CheckRequest() => Get($"https://comicvine.gamespot.com/api/publishers/?api_key={ApiKey}&format=json&limit=1&field_list=id");
    // ComicVine answers 200 with { "status_code": 100, "error": "Invalid API Key" }.
    protected override string? CheckBody(string body)
    {
        try { using var d = JsonDocument.Parse(body); return Int(d.RootElement, "status_code") is 1 ? null : Str(d.RootElement, "error") ?? "error"; }
        catch (JsonException) { return "error"; }
    }
    public string Name => "ComicVine";
    public string IdLabel => "ComicVine volume id";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Comic };
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
    private string? ApiKey => Setting("comicvine.apiKey");

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (!IsConfigured) return [];
        var doc = await GetJsonAsync($"https://comicvine.gamespot.com/api/search/?api_key={ApiKey}&format=json&resources=volume&limit=10&query={EscapeDataString(q.Title)}&field_list={VolumeFields}", ct);
        if (doc == null) return [];
        return Arr(doc.RootElement, "results").Select(v =>
        {
            var name = Str(v, "name") ?? "?";
            var year = Int(v, "start_year");
            return new MetadataCandidate(Key, Str(v, "id")!, name, year, Str(v, "publisher", "name"), Str(v, "image", "medium_url"),
                Plain(Str(v, "deck")) ?? Plain(Str(v, "description")), Str(v, "site_detail_url"), Score(q, name, year));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        if (!IsConfigured) return null;
        var doc = await GetJsonAsync($"https://comicvine.gamespot.com/api/volume/4050-{id}/?api_key={ApiKey}&format=json&field_list={VolumeFields},people", ct);
        if (doc == null || !doc.RootElement.TryGetProperty("results", out var v) || v.ValueKind != JsonValueKind.Object) return null;
        var image = Str(v, "image", "original_url");
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = Str(v, "site_detail_url"), Title = Str(v, "name"),
            Summary = Plain(Str(v, "description")) ?? Plain(Str(v, "deck")),
            Authors = Arr(v, "people").Select(p => Str(p, "name")!).Where(n => n != null).Take(6).ToList(),
            Publisher = Str(v, "publisher", "name"), Year = Int(v, "start_year"), TotalVolumes = Int(v, "count_of_issues"),
            Images = image != null ? [new RemoteImage(image)] : [],
        };
    }
}

// ============================================================================ Google Books (books, optional key)

public class GoogleBooksProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<GoogleBooksProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(400)), IMetadataProvider
{
    public string Key => "googlebooks";
    // Google lets its answers be kept for the time they carry, about an hour.
    protected override TimeSpan Keep => TimeSpan.FromHours(1);
    public override string Description => "Livres et BD avec ISBN : résumés, éditeurs, notes et couvertures. Google ne répond plus sans clé ; elle est gratuite.";
    public override KeyNeed KeyNeed => KeyNeed.Required;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Setting("googlebooks.apiKey"));
    public override string? SignupUrl => "https://console.cloud.google.com/apis/library/books.googleapis.com";
    public override IReadOnlyList<string> SettingKeys => ["googlebooks.apiKey"];
    protected override HttpRequestMessage? CheckRequest() => Get($"{Services.GoogleBooks}/volumes?q=isbn:9780441013593{KeyParam}");
    public string Name => "Google Books";
    public string IdLabel => "Google Books id";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Book, MediaKind.Audiobook, MediaKind.Comic };
    private string KeyParam => Setting("googlebooks.apiKey") is { Length: > 0 } k ? $"&key={k}" : "";

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        var term = q.Isbn != null ? $"isbn:{q.Isbn}" : $"intitle:{q.Title}" + (q.Author != null ? $"+inauthor:{q.Author}" : "");
        var only = q.Isbn == null && MetadataContext.Chosen.Value is { } l ? $"&langRestrict={l}" : "";
        var doc = await GetJsonAsync($"{Services.GoogleBooks}/volumes?q={EscapeDataString(term)}&maxResults=10&printType=books{only}{KeyParam}", ct);
        if (doc == null) return [];
        return Arr(doc.RootElement, "items").Where(b => q.Kind != MediaKind.Comic || b.TryGetProperty("volumeInfo", out var i) && Arr(i, "categories").Any(c => (c.GetString() ?? "").Contains("Comic", StringComparison.OrdinalIgnoreCase))).Select(b =>
        {
            var v = b.GetProperty("volumeInfo");
            var title = Str(v, "title") ?? "?";
            var year = YearOf(Str(v, "publishedDate"));
            return new MetadataCandidate(Key, Str(b, "id")!, title, year, Arr(v, "authors").Select(a => a.GetString()).FirstOrDefault(),
                Str(v, "imageLinks", "thumbnail")?.Replace("http://", "https://"), Plain(Str(v, "description")), Str(v, "canonicalVolumeLink"),
                q.Isbn != null ? 1 : Score(q, title, year, [$"{title} {Str(v, "subtitle")}"]));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"{Services.GoogleBooks}/volumes/{id}?{KeyParam.TrimStart('&')}", ct);
        if (doc == null || !doc.RootElement.TryGetProperty("volumeInfo", out var v)) return null;
        var links = v.TryGetProperty("imageLinks", out var il) ? il : default;
        var cover = links.ValueKind == JsonValueKind.Object
            ? (Str(links, "extraLarge") ?? Str(links, "large") ?? Str(links, "medium") ?? (Str(links, "thumbnail") is { } t ? t + "&fife=w800-h1200" : null))
            : null;
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = Str(v, "canonicalVolumeLink"),
            Title = Str(v, "subtitle") is { } sub ? $"{Str(v, "title")} : {sub}" : Str(v, "title"),
            Summary = Plain(Str(v, "description")), Authors = Arr(v, "authors").Select(a => a.GetString()!).ToList(),
            Genres = Arr(v, "categories").SelectMany(c => c.GetString()!.Split(" / ")).Distinct().Take(6).ToList(),
            Publisher = Str(v, "publisher"), Language = Str(v, "language"), Year = YearOf(Str(v, "publishedDate")),
            Rating = v.TryGetProperty("averageRating", out var r) ? r.GetDouble() * 2 : null,
            Images = cover != null ? [new RemoteImage(cover.Replace("http://", "https://").Replace("&edge=curl", "")) { Page = Str(v, "canonicalVolumeLink") }] : [],
            OtherIds = Arr(v, "industryIdentifiers").Select(i => Isbn.Clean(Str(i, "identifier"))).FirstOrDefault(i => i != null) is { } isbn ? new Dictionary<string, string> { ["isbn"] = isbn } : new Dictionary<string, string>(),
        };
    }
}

// ============================================================================ Open Library (books, no key)

public class OpenLibraryProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<OpenLibraryProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(1000)), IMetadataProvider, IMetadataImageProvider, IEditionProvider, IPersonProvider, IPersonSearch, IRatingSource
{
    public string Key => "openlibrary";
    // One request a second, and the answers are kept: what they ask of programs that do not leave an address.
    protected override TimeSpan Keep => TimeSpan.FromDays(14);
    public override string Description => "Livres : éditions, ISBN, auteurs et couvertures (Internet Archive). Sans clé.";
    public string Name => "Open Library";
    public string IdLabel => "Open Library id (OL…W)";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Book, MediaKind.Audiobook, MediaKind.Comic };
    public string? UrlFor(string id) => $"https://openlibrary.org/works/{id}";

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (q.Isbn == null && MetadataContext.Chosen.Value is { } wanted) return await SearchInAsync(wanted, q, ct);
        var url = q.Isbn != null
            ? $"{Services.OpenLibrary}/search.json?isbn={EscapeDataString(q.Isbn)}&limit=5&fields=key,title,author_name,first_publish_year,cover_i"
            : $"{Services.OpenLibrary}/search.json?title={EscapeDataString(q.Title)}&limit=10&fields=key,title,author_name,first_publish_year,cover_i"
              + (q.Author != null ? $"&author={EscapeDataString(q.Author)}" : "");
        var doc = await GetJsonAsync(url, ct);
        if (doc == null) return [];
        return Arr(doc.RootElement, "docs").Select(d =>
        {
            var title = Str(d, "title") ?? "?";
            var year = Int(d, "first_publish_year");
            var id = Str(d, "key")!.Replace("/works/", "");
            return new MetadataCandidate(Key, id, title, year, Arr(d, "author_name").Select(a => a.GetString()).FirstOrDefault(),
                Int(d, "cover_i") is { } c ? $"{Services.OpenLibraryCovers}/b/id/{c}-M.jpg" : null, null, UrlFor(id), q.Isbn != null ? 1 : Score(q, title, year));
        }).ToList();
    }

    /// <summary>In one language: each work under the title, and with the cover, of its edition in that language. Works known not to have one are left out.</summary>
    private async Task<IReadOnlyList<MetadataCandidate>> SearchInAsync(string wanted, MetadataQuery q, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"{Services.OpenLibrary}/search.json?title={EscapeDataString(q.Title)}{(q.Author != null ? $"&author={EscapeDataString(q.Author)}" : "")}&lang={wanted}&limit=20&fields=key,title,author_name,first_publish_year,cover_i,language,editions,editions.title,editions.language,editions.cover_i", ct);
        if (doc == null) return [];
        return Arr(doc.RootElement, "docs").Select(d =>
        {
            var edition = Arr(d, "editions", "docs").FirstOrDefault();
            var said = Arr(d, "language").Select(l => Languages.Two(l.GetString())).OfType<string>().ToList();
            var here = edition.ValueKind == JsonValueKind.Object ? Arr(edition, "language").Select(l => Languages.Two(l.GetString())).OfType<string>().ToList() : [];
            var mine = here.Contains(wanted);
            if (!mine && said.Count > 0 && !said.Contains(wanted)) return null;
            var (work, title) = (Str(d, "title") ?? "?", mine ? Str(edition, "title") ?? Str(d, "title") ?? "?" : Str(d, "title") ?? "?");
            var cover = (mine ? Int(edition, "cover_i") : null) ?? Int(d, "cover_i"); var id = Str(d, "key")!.Replace("/works/", ""); var year = Int(d, "first_publish_year");
            return new MetadataCandidate(Key, id, title, year, Arr(d, "author_name").Select(a => a.GetString()).FirstOrDefault(), cover != null ? $"{Services.OpenLibraryCovers}/b/id/{cover}-M.jpg" : null, null, UrlFor(id), Score(q, title, year, [work]));
        }).OfType<MetadataCandidate>().ToList();
    }

    /// <summary>What its readers think of the books of that title: every work, with its votes.</summary>
    public async Task<IReadOnlyList<RatedTitle>> RatingsAsync(MetadataQuery q, CancellationToken ct)
    {
        const string fields = "&fields=key,title,author_name,ratings_average,ratings_count,editions,editions.title";
        async Task<List<RatedTitle>> Ask(string what)
        {
            var doc = await GetJsonAsync($"{Services.OpenLibrary}/search.json?{what}&limit=25{fields}", ct);
            return doc == null ? [] : Arr(doc.RootElement, "docs").Where(d => Int(d, "ratings_count") > 0 && Json.Number(Str(d, "ratings_average")) is > 0)
                .Select(d => new RatedTitle(Str(d, "title") ?? "", string.Join(", ", Arr(d, "author_name").Select(a => a.GetString()).OfType<string>().Take(4)) is { Length: > 0 } who ? who : null, Json.Number(Str(d, "ratings_average"))!.Value * 2, Int(d, "ratings_count")!.Value)
                    // The edition that has the title that was asked for, when the work has another one.
                    { OtherTitles = Arr(d, "editions", "docs").Select(e => Str(e, "title")).OfType<string>().ToList() }).ToList();
        }
        // The number of the work, when it is known, needs no guess: its title is the one that was asked for.
        if (q.Ids?.GetValueOrDefault(Key) is { } id && (await Ask($"q=key:/works/{EscapeDataString(id)}")).FirstOrDefault() is { Votes: >= 20 } own) return [own with { Title = q.Title, Author = q.Author ?? own.Author }];
        var by = q.Author != null ? $"&author={EscapeDataString(q.Author)}" : "";
        var list = await Ask($"title={EscapeDataString(MetadataService.Bare(q.Title))}{by}");
        // "Mistborn: The Final Empire" is there under its own name.
        if (list.Count == 0 && q.Title.Split(": ", 2) is [_, { Length: > 3 } last]) list = await Ask($"title={EscapeDataString(last)}{by}");
        return list;
    }

    /// <summary>Year of the first edition, and the rating out of ten when at least three people gave their opinion: the page of a work has neither.</summary>
    private async Task<(int? Year, double? Rating, SeriesPlace? Series)> Facts(string id, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"{Services.OpenLibrary}/search.json?q=key:/works/{EscapeDataString(id)}&fields=key,first_publish_year,ratings_average,ratings_count,series_name,series_position&limit=1", ct);
        if (doc == null || Arr(doc.RootElement, "docs").FirstOrDefault() is not { ValueKind: JsonValueKind.Object } d) return (null, null, null);
        var series = Arr(d, "series_name").Select(s => s.GetString()).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));
        return (Int(d, "first_publish_year"), Int(d, "ratings_count") >= 3 && Json.Number(Str(d, "ratings_average")) is { } average ? Math.Round(average * 2, 1) : null,
            series == null ? null : new SeriesPlace(series, Json.Number(Arr(d, "series_position").Select(s => s.ValueKind == JsonValueKind.String ? s.GetString() : s.ToString()).FirstOrDefault())));
    }

    /// <summary>The publisher of the edition that is here, when its ISBN is known and it is one of this work.</summary>
    private async Task<string?> PublisherOf(string id, CancellationToken ct) =>
        MetadataContext.Isbn.Value is { } isbn && await GetJsonAsync($"{Services.OpenLibrary}/isbn/{isbn}.json", ct) is { } doc && Arr(doc.RootElement, "works").Any(w => Str(w, "key") == $"/works/{id}")
            ? Arr(doc.RootElement, "publishers").Select(p => p.GetString()).FirstOrDefault(p => !string.IsNullOrWhiteSpace(p)) : null;

    /// <summary>Descriptions are written in Markdown, often with their source and a list of other editions under a line.</summary>
    private static string? Markdown(string? s)
    {
        if (s == null) return null;
        s = System.Text.RegularExpressions.Regex.Split(s, @"\n\s*-{4,}")[0];
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\(\s*\[?source:?\]?[^)]*\)?(\[\d+\]|\([^)]*\))?\)?", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"^\s*\[\d+\]:.*$", "", System.Text.RegularExpressions.RegexOptions.Multiline);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\[([^\]]+)\](\[\d+\]|\([^)]*\))", "$1");
        return s.Replace("**", "").Replace("__", "").Trim();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"{Services.OpenLibrary}/works/{id}.json", ct);
        if (doc == null) return null;
        var w = doc.RootElement;
        var desc = w.TryGetProperty("description", out var d) ? d.ValueKind == JsonValueKind.String ? d.GetString() : Str(d, "value") : null;
        var authors = new List<string>();
        foreach (var a in Arr(w, "authors").Take(3))
        {
            var key = Str(a, "author", "key");
            if (key == null) continue;
            var ad = await GetJsonAsync($"{Services.OpenLibrary}{key}.json", ct);
            if (ad != null && Str(ad.RootElement, "name") is { } n) authors.Add(n);
        }
        var covers = Arr(w, "covers").Select(c => c.GetInt32()).Where(c => c > 0).ToList();
        var (year, rating, series) = await Facts(id, ct);
        // The two do not always agree: a book does not come out twice for the first time.
        year = new[] { YearOf(Str(w, "first_publish_date")), year }.Min();
        // Its number at Wikidata, when somebody wrote it down: no need to look for it there by the title.
        var others = new Dictionary<string, string>();
        if (w.TryGetProperty("identifiers", out var known) && known.ValueKind == JsonValueKind.Object && Arr(known, "wikidata").Select(x => x.GetString()).FirstOrDefault(x => x?.StartsWith('Q') == true) is { } wikidata) others["wikidata"] = wikidata;
        // In a language somebody chose: the title, the cover and the text of an edition in that language.
        string? title = Str(w, "title"), publisher = null;
        var list = MetadataContext.Chosen.Value != null || covers.Count > 1 ? await GetJsonAsync($"{Services.OpenLibrary}/works/{id}/editions.json?limit=50", ct) : null;
        Dictionary<int, string> spoken = [];
        if (list != null)
        {
            // The first cover of a work is that of any edition, in any language: one in the language of the book comes before it, and then one in English.
            spoken = Arr(list.RootElement, "entries").SelectMany(e => Arr(e, "covers").Where(c => c.ValueKind == JsonValueKind.Number).Select(c => (Cover: c.GetInt32(), Language: Languages.Two(Lang(e))))).Where(x => x.Language != null).GroupBy(x => x.Cover).ToDictionary(g => g.Key, g => g.First().Language!);
            var mother = MetadataContext.Chosen.Value ?? MetadataContext.Written.Value ?? Language.Split('-')[0];
            covers = covers.OrderBy(c => spoken.GetValueOrDefault(c) is not { } l ? 1 : l == mother ? 0 : l == "en" ? 1 : 2).ToList();
        }
        if (MetadataContext.Chosen.Value is { } wanted && list != null
            && Arr(list.RootElement, "entries").Where(e => Languages.Two(Lang(e)) == wanted).OrderBy(e => Arr(e, "covers").Any() ? 0 : 1).ToList() is { Count: > 0 } mine)
        {
            title = Str(mine[0], "title") ?? title; publisher = Arr(mine[0], "publishers").Select(p => p.GetString()).FirstOrDefault(p => !string.IsNullOrWhiteSpace(p));
            covers = [.. mine.SelectMany(e => Arr(e, "covers").Take(1).Where(c => c.ValueKind == JsonValueKind.Number).Select(c => c.GetInt32())).Where(c => c > 0), .. covers];
            if (desc == null || TextLanguage.IsNot(desc, wanted)) desc = mine.Select(e => Str(e, "description") ?? Str(e, "description", "value")).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t) && !TextLanguage.IsNot(t, wanted)) ?? desc;
        }
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = UrlFor(id), Title = title, Summary = Plain(Markdown(desc)?.Replace("\n", "<br>")), Authors = authors,
            Genres = GenreNames.FromSubjects(Arr(w, "subjects").Select(s => s.GetString() ?? "")), Rating = rating, Year = year, InSeries = series == null ? [] : [series], Publisher = await PublisherOf(id, ct) ?? publisher, OtherIds = others,
            Images = covers.Distinct().Select(c => Cover(c, id) with { Language = spoken.GetValueOrDefault(c) }).Take(3).ToList(),
        };
    }

    private RemoteImage Cover(int number, string id) => new($"{Services.OpenLibraryCovers}/b/id/{number}-L.jpg") { Page = UrlFor(id) };

    /// <summary>The covers of the work and of its editions, for the "Images" window.</summary>
    public async Task<IReadOnlyList<RemoteImage>> GetImagesAsync(string id, CancellationToken ct) =>
        await GetJsonAsync($"{Services.OpenLibrary}/works/{id}/editions.json?limit=50", ct) is not { } doc ? []
            : Arr(doc.RootElement, "entries").SelectMany(e => Arr(e, "covers").Take(1).Where(c => c.ValueKind == JsonValueKind.Number && c.GetInt32() > 0).Select(c => Cover(c.GetInt32(), id) with { Label = Str(e, "publish_date"), Language = Lang(e) })).DistinctBy(i => i.Url).Take(30).ToList();

    private static string? Lang(JsonElement e) => Arr(e, "languages").Select(l => Str(l, "key")?.Split('/')[^1]).FirstOrDefault(l => l != null);

    public async Task<IReadOnlyList<EditionInfo>> GetEditionsAsync(string id, CancellationToken ct) =>
        await GetJsonAsync($"{Services.OpenLibrary}/works/{id}/editions.json?limit=50", ct) is not { } doc ? [] : Arr(doc.RootElement, "entries").Select(e =>
        {
            var format = (Str(e, "physical_format") ?? "").ToLowerInvariant();
            return new EditionInfo(format.Contains("audio") || format.Contains("cd") ? "audiobook" : format.Contains("ebook") || format.Contains("electronic") || format.Contains("kindle") ? "ebook" : "print")
            {
                ExternalId = Str(e, "key")?.Split('/')[^1], Title = Str(e, "title"), Isbn = Arr(e, "isbn_13").Concat(Arr(e, "isbn_10")).Select(i => Isbn.Clean(i.GetString())).FirstOrDefault(i => i != null), Publisher = Arr(e, "publishers").Select(p => p.GetString()).FirstOrDefault(),
                Year = System.Text.RegularExpressions.Regex.Match(Str(e, "publish_date") ?? "", @"\b(1[4-9]|20)\d\d\b") is { Success: true } m ? int.Parse(m.Value) : null, Pages = Int(e, "number_of_pages"), Language = Lang(e), Url = $"https://openlibrary.org{Str(e, "key")}",
            };
        }).ToList();

    public async Task<IReadOnlyList<PersonCandidate>> SearchPeopleAsync(string name, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"{Services.OpenLibrary}/search/authors.json?limit=12&q={EscapeDataString(name)}", ct);
        static int? Year(string? s) => s != null && System.Text.RegularExpressions.Regex.Match(s, @"\d{4}") is { Success: true } m ? int.Parse(m.Value) : null;
        return doc == null ? [] : Arr(doc.RootElement, "docs").Where(d => Str(d, "key") != null && Str(d, "name") != null).Select(d =>
        {
            var id = Str(d, "key")!.Split('/')[^1];
            return new PersonCandidate(Key, id, Str(d, "name")!)
            {
                Born = Year(Str(d, "birth_date")), Died = Year(Str(d, "death_date")), Books = Int(d, "work_count"), KnownFor = Str(d, "top_work"), Url = $"https://openlibrary.org/authors/{id}",
                // Without a picture it answers 404, and the page shows the initials.
                Portrait = $"{Services.OpenLibraryCovers}/a/olid/{id}-M.jpg?default=false",
            };
        }).OrderByDescending(p => p.Books ?? 0).ToList();
    }

    /// <summary>Somebody by the books that are here: the title says which of the people of that name it is.</summary>
    public async Task<PersonInfo?> FindPersonAsync(PersonQuery q, CancellationToken ct)
    {
        var id = q.Ids?.GetValueOrDefault(Key);
        if (id == null && q.Role is not ("narrator" or "host" or "guest"))
            foreach (var title in q.Titles.Take(2))
            {
                var found = await GetJsonAsync($"{Services.OpenLibrary}/search.json?title={EscapeDataString(title)}&author={EscapeDataString(q.Name)}&limit=5&fields=key,title,author_key,author_name", ct);
                if (found == null) continue;
                foreach (var d in Arr(found.RootElement, "docs"))
                {
                    var names = Arr(d, "author_name").Select(n => Scanning.NameParser.Normalize(n.GetString())).ToList();
                    var at = names.IndexOf(Scanning.NameParser.Normalize(q.Name));
                    if (at >= 0 && Arr(d, "author_key").Select(k => k.GetString()).ElementAtOrDefault(at) is { } key) { id = key; break; }
                }
                if (id != null) break;
            }
        if (id == null || await GetJsonAsync($"{Services.OpenLibrary}/authors/{id}.json", ct) is not { } doc) return null;
        var a = doc.RootElement;
        var bio = a.TryGetProperty("bio", out var b) ? b.ValueKind == JsonValueKind.String ? b.GetString() : Str(b, "value") : null;
        var others = new Dictionary<string, string>();
        if (Str(a, "remote_ids", "wikidata") is { } wd) others["wikidata"] = wd;
        static int? Year(string? s) => s != null && System.Text.RegularExpressions.Regex.Match(s, @"\d{4}") is { Success: true } m ? int.Parse(m.Value) : null;
        return new PersonInfo(Key, id, Str(a, "name") ?? q.Name)
        {
            Summary = Plain(Markdown(bio)?.Replace("\n", "<br>")), SummaryCredit = "Open Library", SummaryUrl = $"https://openlibrary.org/authors/{id}", Url = $"https://openlibrary.org/authors/{id}", Born = Year(Str(a, "birth_date")), Died = Year(Str(a, "death_date")), OtherIds = others,
            Portrait = Arr(a, "photos").Where(p => p.ValueKind == JsonValueKind.Number && p.GetInt32() > 0).Select(p => new RemoteImage($"{Services.OpenLibraryCovers}/a/id/{p.GetInt32()}-L.jpg", ImageKind.Portrait) { Page = $"https://openlibrary.org/authors/{id}" }).FirstOrDefault(),
        };
    }
}

// ============================================================================ Audible (audiobooks, no key)

public class AudibleProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<AudibleProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(400)), IMetadataProvider, IBookSeriesProvider
{
    private const string Groups = "contributors,media,product_attrs,product_desc,product_extended_attrs,series,category_ladders,rating";

    public string Key => "audible";
    public override string Description => "Livres audio : résumés, narrateurs, séries, genres et couvertures 2400 px, dans le catalogue de la région choisie.";
    public override IReadOnlyList<string> SettingKeys => ["audible.region"];
    public string Name => "Audible";
    public string IdLabel => "ASIN Audible";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Audiobook };
    private string Region => AudibleShop;
    public string? UrlFor(string id) => $"https://www.audible.{Region}/pd/{id}";

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        var keywords = q.Author != null ? $"{q.Title} {q.Author}" : q.Title;
        var doc = await GetJsonAsync($"{Services.Audible(Region)}/1.0/catalog/products?keywords={EscapeDataString(keywords)}&num_results=10&products_sort_by=Relevance&response_groups={Groups}", ct);
        if (doc == null) return [];
        // The French shop sells English books too: in a language somebody chose, those come only when there is nothing else.
        var products = Arr(doc.RootElement, "products").ToList();
        if (MetadataContext.Chosen.Value is { } wanted && products.Where(p => Languages.Two(Str(p, "language")) == wanted).ToList() is { Count: > 0 } mine) products = mine;
        return products.Select(p =>
        {
            var title = Str(p, "title") ?? "?";
            var year = YearOf(Str(p, "release_date"));
            return new MetadataCandidate(Key, Str(p, "asin")!, title, year, Arr(p, "authors").Select(a => Str(a, "name")).FirstOrDefault(),
                Image(p, "500"), Plain(Str(p, "merchandising_summary") ?? Str(p, "publisher_summary")), UrlFor(Str(p, "asin")!), Score(q, title, year));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string asin, CancellationToken ct)
    {
        // A recording chosen in another language is not sold in the shop of the settings: that one knows its number, and nothing else.
        JsonElement p = default;
        foreach (var shop in new[] { Region, "com", "fr", "de" }.Distinct())
            if (await GetJsonAsync($"{Services.Audible(shop)}/1.0/catalog/products/{asin}?response_groups={Groups}", ct) is { } doc && doc.RootElement.TryGetProperty("product", out p) && Str(p, "title") != null) break;
        if (p.ValueKind != JsonValueKind.Object || Str(p, "title") == null) return null;
        var cover = Image(p, "2400") ?? Image(p, "1024") ?? Image(p, "500");
        return new MetadataResult
        {
            Provider = Key, ExternalId = asin, Url = UrlFor(asin),
            Title = Str(p, "subtitle") is { } sub ? $"{Str(p, "title")} : {sub}" : Str(p, "title"),
            Summary = Plain(Str(p, "publisher_summary")), Authors = Arr(p, "authors").Select(a => Str(a, "name")!).Where(n => n != null).ToList(),
            Narrators = Arr(p, "narrators").Select(a => Str(a, "name")!).Where(n => n != null).ToList(),
            // Skip each ladder's broad top level ("Science Fiction & Fantasy") when it has finer ones.
            Genres = Arr(p, "category_ladders").SelectMany(l => { var steps = Arr(l, "ladder").ToList(); return steps.Count > 1 ? steps.Skip(1) : steps; })
                .Select(c => Str(c, "name")!).Where(n => n != null).Distinct().Take(6).ToList(),
            Publisher = Str(p, "publisher_name"), Language = Str(p, "language"), Year = YearOf(Str(p, "release_date")),
            Rating = double.TryParse(Str(p, "rating", "overall_distribution", "display_average_rating"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r) ? r * 2 : null,
            Images = cover != null ? [new RemoteImage(cover, ImageKind.AudiobookCover) { Page = UrlFor(asin) }] : [],
            InSeries = Arr(p, "series").Where(x => Str(x, "title") != null).Select(x => new SeriesPlace(Str(x, "title")!, Read.Number(Str(x, "sequence")), Str(x, "asin"))).ToList(),
            OtherIds = new Dictionary<string, string> { ["audnexus"] = asin },
        };
    }

    /// <summary>The series are said on their books: those whose name is looked for, with the cover of one of them.</summary>
    public async Task<IReadOnlyList<MetadataCandidate>> SearchSeriesAsync(MetadataQuery q, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"{Services.Audible(Region)}/1.0/catalog/products?keywords={EscapeDataString(q.Author != null ? $"{q.Title} {q.Author}" : q.Title)}&num_results=25&products_sort_by=Relevance&response_groups=series,contributors,media", ct);
        if (doc == null) return [];
        return Arr(doc.RootElement, "products").SelectMany(p => Arr(p, "series").Select(x => (Id: Str(x, "asin"), Title: Str(x, "title"), At: Read.Number(Str(x, "sequence")), Book: p))).Where(x => x.Id != null && x.Title != null)
            .GroupBy(x => x.Id!)
            // "Mistborn" and "The Mistborn Saga": one of the two has the books.
            .GroupBy(g => MetadataService.SagaKey(g.First().Title)).SelectMany(same => same.OrderByDescending(g => g.Count()).Select((g, n) => (g, Less: n == 0 ? 0 : .03))).Select(x =>
            {
                var (g, less) = x;
                var first = g.OrderBy(x => x.At ?? 999).First().Book;
                return new MetadataCandidate(Key, g.Key, g.First().Title!, null, Arr(first, "authors").Select(a => Str(a, "name")).FirstOrDefault(), Image(first, "500"), null, SeriesUrlFor(g.Key), MetadataService.SagaScore(q, [g.First().Title!]) - less);
            })
            // The other series of the author are worth showing, as elsewhere; those of others are not.
            .Select(c => c.Score < .4 && q.Author != null && MetadataService.SamePerson(c.Author, q.Author) == true ? c with { Score = .4 } : c).Where(c => c.Score >= .4).ToList();
    }

    public string? SeriesUrlFor(string id) => $"https://www.audible.{Region}/series/{id}";

    public async Task<BookSeriesResult?> GetSeriesAsync(string asin, CancellationToken ct)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(asin, "^[A-Z0-9]{10}$")) return null;
        var doc = await GetJsonAsync($"{Services.Audible(Region)}/1.0/catalog/products/{asin}?response_groups=contributors,product_desc,product_attrs,relationships", ct);
        if (doc == null || !doc.RootElement.TryGetProperty("product", out var p) || Str(p, "content_delivery_type") != "BookSeries") return null;
        // Several recordings of one volume: one in the right language, then the first that is sold here, has the word.
        var places = Arr(p, "relationships").Where(r => Str(r, "relationship_to_product") == "child" && Str(r, "asin") != null).Select(r => (Id: Str(r, "asin")!, At: Read.Number(Str(r, "sequence")))).DistinctBy(x => x.Id).Take(100).ToList();
        var books = new Dictionary<string, JsonElement>();
        foreach (var some in places.Select(x => x.Id).Chunk(50))
            if (await GetJsonAsync($"{Services.Audible(Region)}/1.0/catalog/products?asins={string.Join(',', some)}&response_groups=product_desc,media,contributors,category_ladders,product_attrs", ct) is { } more)
                foreach (var b in Arr(more.RootElement, "products")) if (Str(b, "asin") is { } id && Str(b, "title") != null) books[id] = b;
        var volumes = places.Where(x => books.ContainsKey(x.Id)).OrderBy(x => x.At ?? 999).Select(x => (x.At, x.Id, B: books[x.Id])).ToList();
        if (volumes.Count == 0) return null;
        var mine = Language.Split('-')[0] is { Length: 2 } l ? System.Globalization.CultureInfo.GetCultureInfo(l).EnglishName : "";
        var numbered = volumes.Where(v => v.At != null).GroupBy(v => v.At).Select(g => g.FirstOrDefault(v => mine.Equals(Str(v.B, "language"), StringComparison.OrdinalIgnoreCase)) is { Id: not null } right ? right : g.First()).ToList();
        if (numbered.Count == 0) numbered = volumes.DistinctBy(v => Str(v.B, "title")).ToList();
        var authors = Arr(p, "authors").Select(a => Str(a, "name")).OfType<string>().ToList();
        return new BookSeriesResult(new MetadataResult
        {
            Provider = Key, ExternalId = asin, Url = SeriesUrlFor(asin), Title = Str(p, "title"), Summary = Plain(Str(p, "publisher_summary")),
            Authors = authors.Count > 0 ? authors : volumes.SelectMany(v => Arr(v.B, "authors").Select(a => Str(a, "name")).OfType<string>()).GroupBy(n => n).OrderByDescending(g => g.Count()).Take(2).Select(g => g.Key).ToList(),
            Genres = volumes.SelectMany(v => Arr(v.B, "category_ladders").SelectMany(l => { var steps = Arr(l, "ladder").ToList(); return steps.Count > 1 ? steps.Skip(1) : steps; }).Select(c => Str(c, "name")).OfType<string>().Distinct()).GroupBy(n => n).OrderByDescending(g => g.Count()).Take(6).Select(g => g.Key).ToList(),
            Images = numbered.Select(v => Image(v.B, "2400") ?? Image(v.B, "1024") ?? Image(v.B, "500")).OfType<string>().Distinct().Take(12).Select(u => new RemoteImage(u, ImageKind.AudiobookCover) { Page = SeriesUrlFor(asin) }).ToList(),
            TotalVolumes = numbered.Count,
        }, // The day it was recorded is not the year of the book.
        numbered.Select(v => new SeriesVolume(Str(v.B, "title")!, v.At, null, v.Id) { Summary = Plain(Str(v.B, "publisher_summary")) }).ToList());
    }

    private static string? Image(JsonElement p, string size) => p.TryGetProperty("product_images", out var imgs) && imgs.ValueKind == JsonValueKind.Object ? Str(imgs, size) : null;
}

// ============================================================================ iTunes (books, audiobooks and podcasts, no key)

public partial class ITunesProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<ITunesProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(3400)), IMetadataProvider, IEpisodeProvider, IRatingSource
{
    public string Key => "itunes";
    public override string Description => "Apple Books et Apple Podcasts : livres, livres audio et podcasts, avec résumés, notes et couvertures haute résolution. Sans clé.";
    public string Name => "Apple (iTunes)";
    public string IdLabel => "Apple id";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Book, MediaKind.Comic, MediaKind.Audiobook, MediaKind.Podcast };
    // Apple says it with an empty 403, now and then, even at the pace that it asks for.
    protected override bool TooFast(System.Net.HttpStatusCode status) => status is System.Net.HttpStatusCode.TooManyRequests or System.Net.HttpStatusCode.Forbidden;
    protected override TimeSpan Breath => TimeSpan.FromSeconds(10);
    private static string Service => Environment.GetEnvironmentVariable("ATHENAEUM_ITUNES") is { Length: > 0 } other ? other : "https://itunes.apple.com";
    /// <summary>The shop that has books in this language.</summary>
    private string Country => Language.Split('-')[0] switch { "fr" => "fr", "en" => "us", "es" => "es", "it" => "it", "pt" => "br", "de" => "de", "ru" => "ru", "ja" => "jp", "ar" => "ae", _ => "us" };

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        var media = q.Kind switch { MediaKind.Podcast => "podcast", MediaKind.Audiobook => "audiobook", _ => "ebook" };
        var term = media == "podcast" || q.Author == null ? q.Title : $"{q.Title} {q.Author}";
        var list = await Shop(Country);
        // Books in another language than the interface: the American shop has nearly everything.
        if (Country != "us" && MetadataContext.Chosen.Value == null && !list.Any(c => c.Score >= 0.85)) list.AddRange(await Shop("us"));
        return list;

        async Task<List<MetadataCandidate>> Shop(string country)
        {
        var doc = await GetJsonAsync($"{Service}/search?term={EscapeDataString(term)}&media={media}&limit=15&country={country}", ct);
        if (doc == null) return [];
        // 9026 is the shelf of comics, in every shop. A name alone would bring back novels and study guides.
        return Arr(doc.RootElement, "results").Where(r => q.Kind != MediaKind.Comic || Arr(r, "genreIds").Any(g => g.GetString() == "9026")).Select(r =>
        {
            var title = Str(r, "collectionName") ?? Str(r, "trackName") ?? "?";
            var year = YearOf(Str(r, "releaseDate"));
            if (q.Kind == MediaKind.Comic)
            {
                // "Saga, Vol. 1" is how the series Saga begins; its first volume is the one that tells what it is about.
                var v = Volume().Match(title);
                var number = !v.Success ? 1 : int.TryParse(v.Groups[1].Value, out var n) ? n : 1;
                var whole = v.Success ? title[..v.Index].TrimEnd(' ', ',', ':', '-', '(') : title;
                var points = Math.Max(Score(q with { Year = null }, title, null), Score(q with { Year = null }, whole, null)) - Math.Min(number - 1, 40) * 0.001;
                return new MetadataCandidate(Key, $"{Str(r, "trackId")}@{country}", title, year, Str(r, "artistName"), Big(Str(r, "artworkUrl100"), 300), Plain(Str(r, "description")), Str(r, "trackViewUrl"), points);
            }
            return new MetadataCandidate(Key, $"{Str(r, "collectionId") ?? Str(r, "trackId")}@{country}", title, year, Str(r, "artistName"), Big(Str(r, "artworkUrl100"), 300),
                Plain(Str(r, "description")), Str(r, "collectionViewUrl") ?? Str(r, "trackViewUrl"), Score(q, title, year));
        }).ToList();
        }
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        // "597944491@us": each shop has its own books. The ids from before 2.0 have no shop, and came from the Canadian one.
        var parts = id.Split('@');
        var doc = await GetJsonAsync($"{Service}/lookup?id={parts[0]}&country={(parts.Length > 1 ? parts[1] : "ca")}", ct);
        var r = doc == null ? default : Arr(doc.RootElement, "results").FirstOrDefault();
        if (r.ValueKind != JsonValueKind.Object) return null;
        var others = new Dictionary<string, string>();
        if (Str(r, "feedUrl") is { } feed) others["rss"] = feed;
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = Str(r, "collectionViewUrl") ?? Str(r, "trackViewUrl"), Title = Str(r, "collectionName") ?? Str(r, "trackName"), Summary = Plain(Str(r, "description")),
            Authors = Str(r, "artistName") is { } a ? a.Split([',', '&'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [], Genres = Str(r, "primaryGenreName") is { } g ? [g] : Arr(r, "genres").Select(x => x.GetString()).OfType<string>().Where(x => x is not ("Books" or "Livres" or "Libros" or "Libri" or "Livros" or "Bücher" or "Книги" or "ブック" or "الكتب")).Take(5).ToList(),
            // Out of five, and only when enough people gave their opinion.
            Rating = Json.Number(Str(r, "averageUserRating")) is { } stars && Int(r, "userRatingCount") >= 3 ? Math.Round(stars * 2, 1) : null,
            Year = YearOf(Str(r, "releaseDate")), Images = Big(Str(r, "artworkUrl100"), 1400) is { } img ? [new RemoteImage(img, Str(r, "wrapperType") == "audiobook" ? ImageKind.AudiobookCover : ImageKind.Cover) { Page = Str(r, "collectionViewUrl") ?? Str(r, "trackViewUrl") }] : [], OtherIds = others,
        };
    }

    /// <summary>What the readers of Apple Books think of the books of that title, in the shop of the language and in the American one.</summary>
    public async Task<IReadOnlyList<RatedTitle>> RatingsAsync(MetadataQuery q, CancellationToken ct)
    {
        var list = new List<RatedTitle>();
        foreach (var country in new[] { Country, "us" }.Distinct())
        {
            var doc = await GetJsonAsync($"{Service}/search?term={EscapeDataString($"{q.Title} {q.Author}".Trim())}&media=ebook&limit=30&country={country}", ct);
            if (doc != null)
                list.AddRange(Arr(doc.RootElement, "results").Where(r => Int(r, "userRatingCount") > 0 && Json.Number(Str(r, "averageUserRating")) is > 0)
                    .Where(r => q.Kind != MediaKind.Comic || Arr(r, "genreIds").Any(g => g.GetString() == "9026"))
                    .Select(r => new RatedTitle(Str(r, "trackName") ?? "", Str(r, "artistName"), Json.Number(Str(r, "averageUserRating"))!.Value * 2, Int(r, "userRatingCount")!.Value)));
        }
        return list;
    }

    /// <summary>What the last five hundred people who wrote about a show gave it, in the shop it was found in, or else in the American one. Null: fewer than ten did.</summary>
    public async Task<RatedTitle?> ReviewsAsync(string id, CancellationToken ct)
    {
        var parts = id.Split('@');
        if (!parts[0].All(char.IsAsciiDigit)) return null;
        foreach (var country in new[] { parts.Length > 1 ? parts[1] : Country, "us" }.Distinct())
        {
            var stars = new List<double>();
            for (var page = 1; page <= 10; page++)
            {
                var doc = await GetJsonAsync($"{Service}/{country}/rss/customerreviews/page={page}/id={parts[0]}/sortby=mostrecent/json", ct);
                var there = doc == null ? [] : Arr(doc.RootElement, "feed", "entry").Select(e => Json.Number(Str(e, "im:rating", "label"))).OfType<double>().ToList();
                stars.AddRange(there);
                if (there.Count < 49) break;
            }
            if (stars.Count >= 10) return new RatedTitle(id, null, stars.Average() * 2, stars.Count);
        }
        return null;
    }

    /// <summary>Single episodes, of any age: the directory is searched by the name of the show and that of the episode.</summary>
    public async Task<IReadOnlyList<EpisodeResult>> FindEpisodesAsync(EpisodeQuery q, CancellationToken ct)
    {
        var words = $"{q.Show} {q.Title}".Trim();
        var doc = await GetJsonAsync($"{Service}/search?term={EscapeDataString(words.Length > 150 ? words[..150] : words)}&media=podcast&entity=podcastEpisode&limit=25&country={Country}", ct);
        // The shop of the country may not have the show.
        if ((doc == null || !Arr(doc.RootElement, "results").Any()) && Country != "us") doc = await GetJsonAsync($"{Service}/search?term={EscapeDataString(words.Length > 150 ? words[..150] : words)}&media=podcast&entity=podcastEpisode&limit=25&country=us", ct);
        if (doc == null) return [];
        static string? Art(JsonElement r) => Str(r, "artworkUrl600") ?? Str(r, "artworkUrl160");
        var all = Arr(doc.RootElement, "results").Where(r => Str(r, "trackId") != null).ToList();
        // An episode without a picture has that of its show: the one several of them share.
        var shared = all.GroupBy(r => (Str(r, "collectionId"), Art(r))).Where(g => g.Count() > 2).Select(g => g.Key.Item2).ToHashSet();
        return all.Select(r =>
        {
            var art = Art(r) is { } own && !shared.Contains(own) ? own : null;
            return new EpisodeResult(Key, Str(r, "trackId")!, Str(r, "trackName") ?? "?")
            {
                Show = Str(r, "collectionName"), Feed = Str(r, "feedUrl"), Guid = Str(r, "episodeGuid"), Summary = Podcasts.EpisodeText.WithoutAds(Plain(Str(r, "description") ?? Str(r, "shortDescription"))),
                PublishedAt = DateTimeOffset.TryParse(Str(r, "releaseDate"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d.UtcDateTime : null,
                Duration = Json.Number(Str(r, "trackTimeMillis")) is { } ms ? ms / 1000 : null, Image = art?.Replace("600x600bb", "1200x1200bb").Replace("160x160bb", "1200x1200bb"), Url = Str(r, "trackViewUrl"),
            };
        }).ToList();
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"[\s,:\-(]+(?:vol(?:ume)?\.?|tome|t\.?|book|livre|band|tomo|#|n°|issue|том)\s*(\d+|one|un|first)\b.*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex Volume();

    private static string? Big(string? url, int size) => url?.Replace("100x100bb", $"{size}x{size}bb");
}

// ============================================================================ RSS feed (podcasts, no key)

public record FeedEpisode(string Title, string? Guid, string? Summary, DateTime? PublishedAt, string? AudioUrl, string? ImageUrl, double? Duration)
{
    public string? Page { get; init; }
    /// <summary>Its video, when the notes lead to one that no other episode leads to.</summary>
    public string? Video { get; init; }
    public List<string> Hosts { get; init; } = [];
    public List<string> Guests { get; init; } = [];
}
/// <summary>A show and all its episodes, as the feed has them.</summary>
public record FeedShow(string Title, string? Image, List<string> Hosts, List<FeedEpisode> Episodes)
{
    public string? Site { get; init; }
    /// <summary>Its channel on YouTube, when the feed leads to it under many episodes.</summary>
    public string? Channel { get; init; }
}

/// <summary>
/// A podcast's own RSS feed: show description, author, categories, artwork, and every episode's
/// notes and date. The external id is the feed URL (Apple's lookup gives it).
/// </summary>
public class RssPodcastProvider(IHttpClientFactory http, IPluginSettings settings, Podcasts.FeedReader reader, ILogger<RssPodcastProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(500)), IMetadataProvider, IEpisodeProvider
{
    private static readonly System.Xml.Linq.XNamespace It = "http://www.itunes.com/dtds/podcast-1.0.dtd";
    public string Key => "rss";
    public override string Description => "Podcasts : lit le flux RSS lui-même (titre, auteur, catégories, image).";
    protected override HttpRequestMessage? CheckRequest() => Get("https://feeds.simplecast.com/xl36XBC2");
    public string Name => "RSS";
    public string IdLabel => "URL du flux RSS";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Podcast };
    public string? UrlFor(string id) => id;

    /// <summary>No search: a feed is found through Apple or pasted by the admin. A URL typed as the name is used as is.</summary>
    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (!Uri.TryCreate(q.Title, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return [];
        var r = await GetAsync(q.Title, ct);
        return r == null ? [] : [new MetadataCandidate(Key, q.Title, r.Title ?? q.Title, r.Year, r.Authors.FirstOrDefault(), r.Images.FirstOrDefault()?.Url, r.Summary, q.Title, 1)];
    }

    public async Task<MetadataResult?> GetAsync(string feedUrl, CancellationToken ct)
    {
        var channel = await ChannelAsync(feedUrl, ct);
        if (channel == null) return null;
        var image = channel.Element(It + "image")?.Attribute("href")?.Value ?? channel.Element("image")?.Element("url")?.Value;
        var episodes = channel.Elements("item").ToList();
        return new MetadataResult
        {
            Provider = Key, ExternalId = feedUrl, Url = channel.Element("link")?.Value ?? feedUrl,
            Title = channel.Element("title")?.Value.Trim(),
            Summary = Plain(channel.Element(It + "summary")?.Value ?? channel.Element("description")?.Value),
            Authors = Hosts(channel),
            Genres = channel.Descendants(It + "category").Select(c => c.Attribute("text")?.Value).Where(c => c != null).Select(c => c!).Distinct().Take(6).ToList(),
            Language = channel.Element("language")?.Value,
            Year = episodes.Select(e => Date(e.Element("pubDate")?.Value)).Where(d => d != null).Select(d => (int?)d!.Value.Year).DefaultIfEmpty(null).Min(),
            AgeRating = channel.Element(It + "explicit")?.Value is "yes" or "true" ? "explicit" : null,
            Images = [.. image != null ? new[] { new RemoteImage(image) } : [], .. Wide(channel).Take(3).Select(u => new RemoteImage(u, ImageKind.Backdrop))],
            TotalChapters = episodes.Count,
        };
    }

    private static readonly System.Xml.Linq.XNamespace Podcasting = "https://podcastindex.org/namespace/1.0";

    /// <summary>The wide pictures a show gives in its feed (podcast:image, Podcasting 2.0): those made to be a banner first, then any wide one.</summary>
    private static IEnumerable<string> Wide(System.Xml.Linq.XElement channel)
    {
        static double Ratio(System.Xml.Linq.XElement e)
        {
            double N(string? v) => double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0;
            var parts = (e.Attribute("aspect-ratio")?.Value ?? "").Split('/', ':');
            var (w, h) = parts.Length == 2 ? (N(parts[0]), N(parts[1])) : (N(e.Attribute("width")?.Value), N(e.Attribute("height")?.Value));
            return h > 0 ? w / h : 1;
        }
        return channel.Elements(Podcasting + "image").Where(e => e.Attribute("href")?.Value.StartsWith("http") == true && e.Attribute("type")?.Value.StartsWith("video") != true)
            .Select(e => (Url: e.Attribute("href")!.Value, Banner: e.Attribute("purpose")?.Value.Contains("banner", StringComparison.OrdinalIgnoreCase) == true, Ratio: Ratio(e)))
            .Where(e => e.Banner || e.Ratio >= 1.5).OrderBy(e => e.Banner ? 0 : 1).Select(e => e.Url);
    }

    /// <summary>The people of a show or of an episode (podcast:person, Podcasting 2.0). Without a role, they are hosts.</summary>
    private static List<string> People(System.Xml.Linq.XElement e, bool guests) => e.Elements(Podcasting + "person")
        .Where(p => (p.Attribute("group")?.Value.Trim().ToLowerInvariant() ?? "cast") == "cast" && (p.Attribute("role")?.Value.Trim().ToLowerInvariant() ?? "host") is var role && (guests ? role == "guest" : role is "host" or "co-host" or "guest host"))
        .Select(p => p.Value.Trim()).Where(n => n.Length is > 1 and < 80).Distinct().Take(8).ToList();

    private static List<string> Hosts(System.Xml.Linq.XElement channel) =>
        People(channel, false) is { Count: > 0 } named ? named : channel.Element(It + "author")?.Value.Trim() is { Length: > 0 } a ? [a] : [];

    /// <summary>The last download: a show of three thousand episodes is several megabytes, and a dialog asks for it more than once.</summary>
    private sealed record Kept(string Url, DateTime At, FeedShow Show);
    private volatile Kept? _last;

    /// <summary>Everything the feed says. Null: it does not answer, or it is not a feed.</summary>
    public async Task<FeedShow?> ShowAsync(string feedUrl, CancellationToken ct)
    {
        if (_last is { } l && l.Url == feedUrl && l.At > DateTime.UtcNow.AddMinutes(-5)) return l.Show;
        var channel = await ChannelAsync(feedUrl, ct);
        if (channel == null) return null;
        System.Xml.Linq.XNamespace content = "http://purl.org/rss/1.0/modules/content/";
        var image = channel.Element(It + "image")?.Attribute("href")?.Value ?? channel.Element("image")?.Element("url")?.Value;
        var items = channel.Elements("item").ToList();
        var pictures = Podcasts.FeedPictures.Choose(items.Select(Podcasts.FeedPictures.Read).ToList(), image);
        var site = channel.Element("link")?.Value.Trim() is { } link && link.StartsWith("http") ? link : null;
        var show = new FeedShow(channel.Element("title")?.Value.Trim() ?? "", image, Hosts(channel), items.Select((e, n) => new FeedEpisode(
            e.Element("title")?.Value.Trim() ?? e.Element(It + "title")?.Value.Trim() ?? "",
            e.Element("guid")?.Value.Trim(),
            // The notes are in one of these, and the others have the beginning of them.
            Podcasts.EpisodeText.WithoutAds(new[] { e.Element(content + "encoded")?.Value, e.Element("description")?.Value, e.Element(It + "summary")?.Value }.Select(Plain).OfType<string>().OrderByDescending(x => Math.Min(x.Length, 8000)).FirstOrDefault()),
            Date(e.Element("pubDate")?.Value),
            e.Element("enclosure")?.Attribute("url")?.Value,
            pictures[n].Image,
            Seconds(e.Element(It + "duration")?.Value))
            {
                Page = e.Element("link")?.Value.Trim() is { } page && page.StartsWith("http") && page != site ? page : null, Video = pictures[n].Video, Hosts = People(e, false), Guests = People(e, true),
            }).Where(e => e.Title.Length > 0).ToList()) { Site = site, Channel = YouTubeProvider.ChannelIn([channel.Element("description")?.Value ?? "", .. items.Select(e => $"{e.Element(content + "encoded")?.Value} {e.Element("description")?.Value}")]) };
        _last = new(feedUrl, DateTime.UtcNow, show);
        return show;
    }

    /// <summary>The episodes of the feed that look like this one, the best first.</summary>
    public async Task<IReadOnlyList<EpisodeResult>> FindEpisodesAsync(EpisodeQuery q, CancellationToken ct)
    {
        if (q.Feed == null || await ShowAsync(q.Feed, ct) is not { } show) return [];
        var file = Podcasts.EpisodeText.Read(q.Title, q.Show);
        return show.Episodes.Select(e => (E: e, Score: Podcasts.EpisodeText.Score(file, Podcasts.EpisodeText.Read(e.Title, q.Show), q.PublishedAt, e.PublishedAt, q.Duration, e.Duration)))
            .Where(x => x.Score > .15).OrderByDescending(x => x.Score).ThenByDescending(x => x.E.PublishedAt).Take(24).Select(x => Of(x.E, show, q.Feed)).ToList();
    }

    public static EpisodeResult Of(FeedEpisode e, FeedShow show, string feed) => new("rss", e.Guid ?? e.AudioUrl ?? e.Title, e.Title)
    {
        Show = show.Title, Feed = feed, Guid = e.Guid, Summary = e.Summary, PublishedAt = e.PublishedAt, Duration = e.Duration, Image = e.ImageUrl, Url = e.Page, Hosts = e.Hosts, Guests = e.Guests,
    };

    private async Task<System.Xml.Linq.XElement?> ChannelAsync(string url, CancellationToken ct)
    {
        try { return (await reader.ChannelAsync(url, null, null, ct)).Channel; }
        catch (Podcasts.FeedException ex) { log.LogInformation("Feed {Url}: {Message}", url.OneLine(), ex.Message); MetadataContext.Miss(); return null; }
    }

    private static DateTime? Date(string? s) => DateTimeOffset.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AllowWhiteSpaces, out var d)
        ? d.UtcDateTime : null;

    private static double? Seconds(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        if (double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) return v;
        return TimeSpan.TryParse(s.Count(c => c == ':') == 1 ? "0:" + s : s, System.Globalization.CultureInfo.InvariantCulture, out var t) ? t.TotalSeconds : null;
    }
}
