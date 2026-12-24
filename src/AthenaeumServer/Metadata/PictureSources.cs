using System.Text.Json;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;
using AthenaeumServer.Data;
using static System.Uri;

namespace AthenaeumServer.Metadata;

// Sources that are asked for pictures only (server 2.5). They are in no order of metadata: they have no texts.

/// <summary>What pictures are looked for: for which kind of library, of which kind, and under which words. The ids and the ISBNs are there when the words are those of the book itself.</summary>
public record PictureQuery(LibraryKind Library, ImageKind Kind, string Words, string? Author)
{
    public IReadOnlyDictionary<string, string> Ids { get; init; } = new Dictionary<string, string>();
    public IReadOnlyList<string> Isbns { get; init; } = [];
}

/// <summary>A source that looks for pictures by words, and not only by the number of a book.</summary>
public interface IPictureSource
{
    /// <summary>The kinds of pictures it has for a library. Empty: none.</summary>
    IReadOnlyList<ImageKind> PicturesFor(LibraryKind library);
    Task<IReadOnlyList<RemoteImage>> FindPicturesAsync(PictureQuery q, CancellationToken ct);
}

/// <summary>A publisher that shows the cover of any of its books by ISBN, seven hundred points high. One picture stands for all those it does not have.</summary>
public class PenguinProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<PenguinProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(250)), IMetadataProvider, IPictureSource
{
    private readonly IHttpClientFactory _http = http;
    private long? _none;
    public string Key => "penguin";
    public string Name => "Penguin Random House";
    public string IdLabel => "ISBN";
    public override string Description => "Couvertures des livres de Penguin Random House et de ses maisons, par ISBN. Sans clé.";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind>();
    protected override HttpRequestMessage? CheckRequest() => null;
    public Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, CancellationToken ct) => Task.FromResult<IReadOnlyList<MetadataCandidate>>([]);
    public Task<MetadataResult?> GetAsync(string externalId, CancellationToken ct) => Task.FromResult<MetadataResult?>(null);
    public IReadOnlyList<ImageKind> PicturesFor(LibraryKind library) => library is LibraryKind.Book or LibraryKind.Comic or LibraryKind.Manga ? [ImageKind.Cover] : [];

    public override async Task<ProviderCheck> CheckAsync(CancellationToken ct)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        return await SizeAsync("9780593135204", ct) is > 0 ? new ProviderCheck(true, "ok", 200, watch.ElapsedMilliseconds) : new ProviderCheck(false, "unreachable");
    }

    private static string Address(string isbn) => $"{Services.Penguin}/cover/700jpg/{isbn}";

    /// <summary>Its size, which it does not say beforehand. Past that of the picture that stands for the missing ones, the rest is not read.</summary>
    private async Task<long?> SizeAsync(string isbn, CancellationToken ct)
    {
        try
        {
            using var client = _http.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(15);
            using var req = new HttpRequestMessage(HttpMethod.Get, Address(isbn));
            req.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            using var res = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!res.IsSuccessStatusCode || res.Content.Headers.ContentType?.MediaType?.StartsWith("image/") != true) return null;
            await using var body = await res.Content.ReadAsStreamAsync(ct);
            var buffer = new byte[8192]; long size = 0; int n;
            while ((n = await body.ReadAsync(buffer, ct)) > 0) if ((size += n) > (_none + 8192 ?? 200_000)) break;
            return size;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { return null; }
    }

    public async Task<IReadOnlyList<RemoteImage>> FindPicturesAsync(PictureQuery q, CancellationToken ct)
    {
        // Someone may type the ISBN of another edition in the place of the title.
        var isbns = (Isbn.Clean(q.Words) is { } typed ? [typed] : q.Isbns).Where(i => i.StartsWith("9780") || i.StartsWith("9781") || i.StartsWith("978")).Distinct().Take(24).ToList();
        if (isbns.Count == 0) return [];
        // What it shows for a book that does not exist.
        _none ??= await SizeAsync("9789999999991", ct);
        if (_none == null) return [];
        var sizes = await Task.WhenAll(isbns.Select(async i => (Isbn: i, Size: await SizeAsync(i, ct))));
        return sizes.Where(x => x.Size is > 4000 && x.Size != _none).Select(x => new RemoteImage(Address(x.Isbn)) { Label = $"ISBN {x.Isbn}", Page = $"https://www.penguinrandomhouse.com/search/{x.Isbn}" }).ToList();
    }
}

/// <summary>RanobeDB: the open database of light novels. The cover of each volume, in small.</summary>
public class RanobeDbProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<RanobeDbProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(1000)), IMetadataProvider, IPictureSource
{
    public string Key => "ranobedb";
    public string Name => "RanobeDB";
    public string IdLabel => "RanobeDB id";
    public override string Description => "Light novels : la couverture de chaque tome, en petite taille (240 points de large). Sans clé, usage non commercial.";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind>();
    protected override HttpRequestMessage? CheckRequest() => Get($"{Services.Ranobe}/api/v0/series?q=mushoku&limit=1");
    public Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, CancellationToken ct) => Task.FromResult<IReadOnlyList<MetadataCandidate>>([]);
    public Task<MetadataResult?> GetAsync(string externalId, CancellationToken ct) => Task.FromResult<MetadataResult?>(null);
    public IReadOnlyList<ImageKind> PicturesFor(LibraryKind library) => library == LibraryKind.Book ? [ImageKind.Cover] : [];

    public async Task<IReadOnlyList<RemoteImage>> FindPicturesAsync(PictureQuery q, CancellationToken ct)
    {
        if (await GetJsonAsync($"{Services.Ranobe}/api/v0/series?q={EscapeDataString(q.Words)}&limit=6", ct) is not { } doc) return [];
        var list = new List<RemoteImage>();
        foreach (var s in Arr(doc.RootElement, "series").Where(s => new[] { Str(s, "title"), Str(s, "romaji"), Str(s, "romaji_orig"), Str(s, "title_orig") }.OfType<string>().Any(t => TitleScore(q.Words, t) >= .5)).Take(2))
        {
            if (Str(s, "id") is not { } id || await GetJsonAsync($"{Services.Ranobe}/api/v0/series/{id}", ct) is not { } one || !one.RootElement.TryGetProperty("series", out var e)) continue;
            foreach (var b in Arr(e, "books"))
                if (b.TryGetProperty("image", out var i) && i.ValueKind == JsonValueKind.Object && Str(i, "filename") is { Length: > 0 } file && !(i.TryGetProperty("nsfw", out var adult) && adult.ValueKind == JsonValueKind.True))
                    list.Add(new RemoteImage($"{Services.RanobeImages}/{file}", ImageKind.Cover, Int(i, "width"), Int(i, "height"), Str(b, "lang")) { Label = Str(b, "title"), Page = $"https://ranobedb.org/series/{id}" });
        }
        return list;
    }
}

/// <summary>Deezer: square covers of audiobooks and podcasts, a thousand points wide.</summary>
public class DeezerProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<DeezerProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(200)), IMetadataProvider, IPictureSource
{
    public string Key => "deezer";
    public string Name => "Deezer";
    public string IdLabel => "Deezer id";
    public override string Description => "Pochettes carrées des livres audio et des podcasts, 1000 points de large. Sans clé.";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind>();
    protected override HttpRequestMessage? CheckRequest() => Get($"{Services.Deezer}/search/album?q=dune%20frank%20herbert&limit=1");
    public Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, CancellationToken ct) => Task.FromResult<IReadOnlyList<MetadataCandidate>>([]);
    public Task<MetadataResult?> GetAsync(string externalId, CancellationToken ct) => Task.FromResult<MetadataResult?>(null);
    public IReadOnlyList<ImageKind> PicturesFor(LibraryKind library) => library is LibraryKind.Audiobook or LibraryKind.Podcast ? [ImageKind.Cover] : [];

    public async Task<IReadOnlyList<RemoteImage>> FindPicturesAsync(PictureQuery q, CancellationToken ct)
    {
        if (q.Library == LibraryKind.Podcast)
            return await GetJsonAsync($"{Services.Deezer}/search/podcast?q={EscapeDataString(q.Words)}&limit=12", ct) is not { } shows ? []
                : Arr(shows.RootElement, "data").Where(p => Str(p, "picture_xl") != null && TitleScore(q.Words, Str(p, "title") ?? "") >= .5)
                    .Select(p => new RemoteImage(Str(p, "picture_xl")!, ImageKind.Cover, 1000, 1000) { Label = Str(p, "title"), Page = Str(p, "link") }).ToList();
        if (await GetJsonAsync($"{Services.Deezer}/search/album?q={EscapeDataString($"{q.Words} {q.Author}".Trim())}&limit=40", ct) is not { } doc) return [];
        // Among the records are those of the film: a book is read by its author's name, or has no kind of music at all.
        var author = Scanning.NameParser.Normalize(q.Author).Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        return Arr(doc.RootElement, "data").Where(a => Str(a, "cover_xl") != null && TitleScore(q.Words, Regex.Replace(Str(a, "title") ?? "", @"\s*[\(\[][^\)\]]*[\)\]]", "")) >= .45)
            .Where(a => { var by = Scanning.NameParser.Normalize($"{Str(a, "artist", "name")} {Str(a, "title")}"); return author != null ? $" {by} ".Contains($" {author} ") : Str(a, "genre_id") == "-1"; })
            .Select(a => new RemoteImage(Str(a, "cover_xl")!, ImageKind.AudiobookCover, 1000, 1000) { Label = $"{Str(a, "title")}, {Str(a, "artist", "name")}", Page = Str(a, "link") }).Take(24).ToList();
    }
}

/// <summary>Openverse: hundreds of millions of pictures under a free licence, found by words. Each comes with its author and its licence.</summary>
public class OpenverseProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<OpenverseProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(1100)), IMetadataProvider, IPictureSource
{
    private string? _token; private string? _for; private DateTime _until;
    public string Key => "openverse";
    public string Name => "Openverse";
    public string IdLabel => "";
    public override string Description => "Photos et illustrations sous licence libre, trouvées par mots : pour les fonds, les bandeaux et les affiches. Sans clé, jusqu'à une centaine de recherches par jour.";
    public override string? SignupUrl => "https://api.openverse.org/v1/#tag/auth";
    public override KeyNeed KeyNeed => KeyNeed.Optional;
    public override IReadOnlyList<string> SettingKeys => ["openverse.clientId", "openverse.clientSecret"];
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind>();
    protected override HttpRequestMessage? CheckRequest() => Get($"{Services.Openverse}/v1/images/?q=lighthouse&page_size=1");
    public Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, CancellationToken ct) => Task.FromResult<IReadOnlyList<MetadataCandidate>>([]);
    public Task<MetadataResult?> GetAsync(string externalId, CancellationToken ct) => Task.FromResult<MetadataResult?>(null);
    public IReadOnlyList<ImageKind> PicturesFor(LibraryKind library) => [ImageKind.Backdrop, ImageKind.Banner, ImageKind.Poster];

    private async Task<Dictionary<string, string>?> SignInAsync(CancellationToken ct)
    {
        if (Setting("openverse.clientId")?.Trim() is not { Length: > 0 } id || Setting("openverse.clientSecret")?.Trim() is not { Length: > 0 } secret) return null;
        if (_token == null || _for != id + secret || DateTime.UtcNow > _until)
        {
            var doc = await GetJsonAsync($"{Services.Openverse}/v1/auth_tokens/token/", ct, new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "client_credentials", ["client_id"] = id, ["client_secret"] = secret }));
            if (doc == null || Str(doc.RootElement, "access_token") is not { } token) return null;
            (_token, _for, _until) = (token, id + secret, DateTime.UtcNow.AddSeconds((Int(doc.RootElement, "expires_in") ?? 36000) - 300));
        }
        return new() { ["Authorization"] = "Bearer " + _token };
    }

    public async Task<IReadOnlyList<RemoteImage>> FindPicturesAsync(PictureQuery q, CancellationToken ct)
    {
        var tall = q.Kind == ImageKind.Poster;
        var doc = await GetJsonAsync($"{Services.Openverse}/v1/images/?q={EscapeDataString(q.Words)}&aspect_ratio={(tall ? "tall" : "wide")}&size=large&page_size=20&license_type=commercial,modification", ct, null, await SignInAsync(ct));
        if (doc == null) return [];
        return Arr(doc.RootElement, "results").Where(r => Str(r, "url")?.StartsWith("https://") == true && !(r.TryGetProperty("mature", out var adult) && adult.ValueKind == JsonValueKind.True) && (Int(r, "width") ?? 0) >= (tall ? 700 : 1200)).Select(r =>
        {
            int w = Int(r, "width") ?? 0, h = Int(r, "height") ?? 0; var license = Str(r, "license")?.ToLowerInvariant();
            return new RemoteImage(Str(r, "url")!, tall ? ImageKind.Poster : h > 0 && w > h * 2.8 ? ImageKind.Banner : ImageKind.Backdrop, w, h)
            {
                Label = Str(r, "title"), Author = Str(r, "creator") is { Length: > 120 } long_ ? long_[..120] + "…" : Str(r, "creator"), LicenseUrl = Str(r, "license_url"), Page = Str(r, "foreign_landing_url"),
                License = license switch { null => null, "cc0" => "CC0 1.0", "pdm" => "Public domain", _ => $"CC {license.ToUpperInvariant()} {Str(r, "license_version")}".Trim() },
            };
        }).ToList();
    }
}

/// <summary>fanart.tv: backdrops, banners and posters that people draw for films and series. With a key, which is free.</summary>
public class FanartTvProvider(IHttpClientFactory http, IPluginSettings settings, TmdbProvider tmdb, TvMazeProvider maze, ILogger<FanartTvProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(250)), IMetadataProvider, IPictureSource
{
    public string Key => "fanarttv";
    public string Name => "fanart.tv";
    public string IdLabel => "";
    public override string Description => "Fonds, bandeaux et affiches des films et des séries tirés de vos livres. Avec une clé gratuite ; les films demandent aussi la clé de TMDB.";
    public override string? SignupUrl => "https://fanart.tv/get-an-api-key/";
    public override KeyNeed KeyNeed => KeyNeed.Required;
    public override IReadOnlyList<string> SettingKeys => ["fanarttv.apiKey"];
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Setting("fanarttv.apiKey"));
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind>();
    private string Url(string path) => $"{Services.FanartTv}/v3/{path}?api_key={EscapeDataString(Setting("fanarttv.apiKey")!.Trim())}";
    protected override HttpRequestMessage? CheckRequest() => Get(Url("movies/120"));
    public Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, CancellationToken ct) => Task.FromResult<IReadOnlyList<MetadataCandidate>>([]);
    public Task<MetadataResult?> GetAsync(string externalId, CancellationToken ct) => Task.FromResult<MetadataResult?>(null);
    public IReadOnlyList<ImageKind> PicturesFor(LibraryKind library) => library == LibraryKind.Podcast ? [] : [ImageKind.Backdrop, ImageKind.Banner, ImageKind.Poster];

    public async Task<IReadOnlyList<RemoteImage>> FindPicturesAsync(PictureQuery q, CancellationToken ct)
    {
        var where = new List<(string Path, string? Name)>();
        // Series by their number at TheTVDB, which TVmaze knows; films by that of TMDB.
        foreach (var s in await maze.FindAsync(q, ct)) if (s.Tvdb != null) where.Add(($"tv/{s.Tvdb}", s.Name));
        if (tmdb.IsConfigured) foreach (var f in await tmdb.FindAsync(q, ct)) if (f.Id.StartsWith("movie/")) where.Add(($"movies/{f.Id[6..]}", f.Name));
        return await ReadAsync(where, ct);
    }

    /// <summary>Those of a series or of a film whose number is known for certain: "82" at TVmaze, "movie/438631" at TMDB.</summary>
    public async Task<IReadOnlyList<RemoteImage>> OfAsync(string? show, string? film, CancellationToken ct)
    {
        if (!IsConfigured) return [];
        var where = new List<(string Path, string? Name)>();
        if (film?.StartsWith("movie/") == true) where.Add(($"movies/{film[6..]}", null));
        if (show != null && await maze.TvdbAsync(show, ct) is { } number) where.Add(($"tv/{number}", null));
        return await ReadAsync(where, ct);
    }

    private async Task<IReadOnlyList<RemoteImage>> ReadAsync(List<(string Path, string? Name)> where, CancellationToken ct)
    {
        var list = new List<RemoteImage>();
        foreach (var (path, name) in where.Take(4))
        {
            if (await GetJsonAsync(Url(path), ct) is not { } doc) continue;
            void Add(string field, ImageKind kind, int w, int h) => list.AddRange(Arr(doc.RootElement, field).Where(i => Str(i, "url")?.StartsWith("http") == true).OrderByDescending(i => Int(i, "likes") ?? 0).Take(12)
                .Select(i => new RemoteImage(Str(i, "url")!.Replace("http://", "https://"), kind, w, h, Str(i, "lang") is { Length: 2 } l and not "00" ? l : null) { Label = name, Page = $"https://fanart.tv/{(path.StartsWith("tv/") ? "series" : "movie")}/{path.Split('/')[1]}" }));
            Add("showbackground", ImageKind.Backdrop, 1920, 1080); Add("moviebackground", ImageKind.Backdrop, 1920, 1080);
            Add("tvbanner", ImageKind.Banner, 1000, 185); Add("moviebanner", ImageKind.Banner, 1000, 185);
            Add("tvposter", ImageKind.Poster, 1000, 1426); Add("movieposter", ImageKind.Poster, 1000, 1426);
        }
        return list;
    }
}
