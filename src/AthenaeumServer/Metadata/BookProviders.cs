using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using static System.Uri;

namespace AthenaeumServer.Metadata;

// Free databases of books and audiobooks (server 2.2). What each allows is in ProviderTerms.

/// <summary>Small things the sources of this file share.</summary>
internal static class Read
{
    public static double? Number(string? s) => s != null && Regex.Match(s, @"\d+(\.\d+)?") is { Success: true } m && double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : null;
    /// <summary>"10:53:35" or a number of seconds.</summary>
    public static double? Seconds(string? s)
    {
        if (s == null) return null;
        var parts = s.Split(':');
        if (parts.Length is < 2 or > 3) return Number(s);
        double all = 0;
        foreach (var p in parts) { if (!double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return null; all = all * 60 + n; }
        return all;
    }
    /// <summary>"Verne, Jules, 1828-1905" to "Jules Verne".</summary>
    public static string Person(string s)
    {
        s = Regex.Replace(s, @",?\s*\(?\b\d{3,4}\??\s*(-|–)\s*(\d{3,4}\??)?\)?\.?$", "").Trim().TrimEnd(',');
        var parts = s.Split(',', 2, StringSplitOptions.TrimEntries);
        return parts.Length == 2 && parts[1].Length > 0 && !parts[1].StartsWith("Jr") ? $"{Regex.Replace(parts[1], @"\s*\(.*\)$", "")} {parts[0]}" : s;
    }
    /// <summary>The name of a licence from its address at Creative Commons.</summary>
    public static string? License(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        if (url.Contains("publicdomain/zero")) return "CC0";
        if (url.Contains("publicdomain")) return "Public domain";
        return Regex.Match(url, @"creativecommons\.org/licenses/([a-z\-]+)/(\d\.\d)") is { Success: true } m ? $"CC {m.Groups[1].Value.ToUpperInvariant()} {m.Groups[2].Value}" : null;
    }
}

// ============================================================================ BookBrainz (books, no key)

/// <summary>
/// BookBrainz, of the MusicBrainz family: works, editions, ISBN and series, corrected by everybody. An entry here is a group of editions
/// ("group:…"): its search answers name the authors, which those of the works do not.
/// </summary>
public class BookBrainzProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<BookBrainzProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(3000)), IMetadataProvider, IEditionProvider
{
    // A hundred requests in five minutes, then each one is made to wait: three seconds between two keeps under it.
    public string Key => "bookbrainz";
    public string Name => "BookBrainz";
    public string IdLabel => "BookBrainz id";
    public override string Description => "Base ouverte de livres, de la famille de MusicBrainz : éditions, ISBN, auteurs, éditeurs et séries. Sans clé, sans images.";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Book, MediaKind.Audiobook };
    protected override TimeSpan Keep => TimeSpan.FromDays(14);
    public string? UrlFor(string id) => $"https://bookbrainz.org/{(id.StartsWith("edition:") ? "edition" : "edition-group")}/{id.Split(':')[^1]}";

    private Task<JsonDocument?> Ask(string path, CancellationToken ct) => GetJsonAsync($"{Services.BookBrainz}/{path}", ct);
    private static bool Id(string id, out string kind, out string bbid)
    {
        var parts = id.Split(':');
        (kind, bbid) = parts.Length == 2 ? (parts[0], parts[1]) : ("group", id);
        return Guid.TryParse(bbid, out _) && kind is "group" or "edition";
    }

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        // An identifier is searched like a name; an edition has it, not the group.
        var type = q.Isbn != null ? "edition" : "edition-group";
        var doc = await Ask($"search?q={EscapeDataString(q.Isbn ?? q.Title)}&type={type}&size=10", ct);
        if (doc == null) return [];
        var list = new List<MetadataCandidate>();
        foreach (var r in Arr(doc.RootElement, "searchResult").Where(r => Str(r, "bbid") != null))
        {
            var bbid = Str(r, "bbid")!; var title = Str(r, "defaultAlias", "name") ?? "?";
            var authors = string.Join(", ", Arr(r, "authors").Select(a => a.ValueKind == JsonValueKind.String ? a.GetString() : Str(a, "name")).OfType<string>());
            if (q.Isbn != null)
            {
                // The search is a loose one: the number has to be on the edition.
                if (list.Count > 0) break;
                if (await Ask($"edition/{bbid}/identifiers", ct) is not { } ids || !Arr(ids.RootElement, "identifiers").Any(i => Isbn.Clean(Str(i, "value")) == q.Isbn)) continue;
            }
            list.Add(new MetadataCandidate(Key, $"{(q.Isbn != null ? "edition" : "group")}:{bbid}", title, null, authors is { Length: > 0 } ? authors : null, null, null, UrlFor($"{(q.Isbn != null ? "edition" : "group")}:{bbid}"),
                q.Isbn != null ? 1 : Score(q with { Year = null }, title, null)));
        }
        return list;
    }

    private static EditionInfo Edition(JsonElement e, string? isbn = null) => new(Str(e, "editionFormat")?.ToLowerInvariant() switch { "audiobook" => "audiobook", "ebook" => "ebook", _ => "print" })
    {
        ExternalId = Str(e, "bbid"), Title = Str(e, "defaultAlias", "name"), Isbn = isbn, Language = Arr(e, "languages").Select(l => l.GetString()).FirstOrDefault(), Pages = Int(e, "pages"), Year = Year(Str(e, "releaseEventDate")),
        Publisher = Arr(e, "publishers").Select(p => Str(p, "name")).FirstOrDefault(p => p != null), Url = $"https://bookbrainz.org/edition/{Str(e, "bbid")}",
    };

    /// <summary>"+002007-07-21"</summary>
    private static int? Year(string? date) => date != null && Regex.Match(date, @"^\+?0*(\d{4})\b") is { Success: true } m ? int.Parse(m.Groups[1].Value) : null;

    private async Task<List<JsonElement>> EditionsOf(string group, CancellationToken ct) =>
        await Ask($"edition?edition-group={group}", ct) is { } doc ? Arr(doc.RootElement, "editions").Select(x => x.TryGetProperty("entity", out var e) ? e : default).Where(e => e.ValueKind == JsonValueKind.Object).ToList() : [];

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        if (!Id(id, out var kind, out var bbid)) return null;
        if (await Ask($"{(kind == "edition" ? "edition" : "edition-group")}/{bbid}", ct) is not { } doc) return null;
        var editions = kind == "edition" ? [doc.RootElement] : await EditionsOf(bbid, ct);
        var lead = editions.OrderBy(e => Arr(e, "authorCredits", "names").Any() ? 0 : 1).ThenBy(e => Year(Str(e, "releaseEventDate")) ?? 9999).FirstOrDefault();
        var others = new Dictionary<string, string>();
        if (kind == "edition" && await Ask($"edition/{bbid}/identifiers", ct) is { } ids)
            foreach (var i in Arr(ids.RootElement, "identifiers"))
                if (Isbn.Clean(Str(i, "value")) is { } isbn) others.TryAdd("isbn", isbn);
                else if (Str(i, "type") is { } t && t.Contains("ASIN") && Str(i, "value") is { } asin && t.Contains("Audible")) others.TryAdd("audible", asin);
        var one = lead.ValueKind == JsonValueKind.Object ? Edition(lead) : null;
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = UrlFor(id), Title = Str(doc.RootElement, "defaultAlias", "name"),
            Authors = lead.ValueKind == JsonValueKind.Object ? Arr(lead, "authorCredits", "names").Select(n => Str(n, "name")).OfType<string>().ToList() : [],
            Publisher = one?.Publisher, Language = one?.Language, Year = editions.Select(e => Year(Str(e, "releaseEventDate"))).Where(y => y != null).Min(), OtherIds = others,
        };
    }

    public async Task<IReadOnlyList<EditionInfo>> GetEditionsAsync(string id, CancellationToken ct)
    {
        if (!Id(id, out var kind, out var bbid)) return [];
        if (kind == "edition")
        {
            // The group it is in, and the others with it.
            if (await Ask($"edition-group?edition={bbid}", ct) is not { } doc || Arr(doc.RootElement, "editionGroups").Select(x => Str(x, "entity", "bbid")).FirstOrDefault(x => x != null) is not { } group) return [];
            bbid = group;
        }
        return (await EditionsOf(bbid, ct)).Take(40).Select(e => Edition(e)).ToList();
    }
}

// ============================================================================ AudiobookDB (audiobooks, free key of one's own)

/// <summary>
/// AudiobookDB. Its conditions: everybody brings a key of their own; facts may be kept for one's own collection, but raw answers may not
/// (nothing goes in the cache here); its licence covers neither the covers nor the descriptions, which are only taken when the
/// administrator says so; "Metadata from AudiobookDB" is shown with a link.
/// </summary>
public class AudiobookDbProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<AudiobookDbProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(250)), IMetadataProvider, IEditionProvider, IPersonProvider
{
    public string Key => "audiobookdb";
    public string Name => "AudiobookDB";
    public string IdLabel => "AudiobookDB id";
    public override string Description => "Livres audio : éditions, narrateurs, durées, séries, ISBN et ASIN. Clé personnelle gratuite.";
    public override KeyNeed KeyNeed => KeyNeed.Required;
    public override string? SignupUrl => "https://audiobookdb.org/docs#authentication";
    public override IReadOnlyList<string> SettingKeys => ["audiobookdb.apiKey", "audiobookdb.pictures"];
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Setting("audiobookdb.apiKey"));
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Audiobook };
    protected override TimeSpan Keep => TimeSpan.Zero;
    public string? UrlFor(string id) => $"https://audiobookdb.org/books/{id.Split('.')[0]}";
    private bool Pictures => bool.TryParse(Setting("audiobookdb.pictures"), out var on) && on;

    private Dictionary<string, string> KeyHeaders() => new() { ["X-API-Key"] = Setting("audiobookdb.apiKey")!.Trim() };
    protected override HttpRequestMessage? CheckRequest() => PostJson($"{Services.AudiobookDb}/search", """{"q":"the martian","type":"books"}""", KeyHeaders());
    private Task<JsonDocument?> Ask(string path, CancellationToken ct) => GetJsonAsync($"{Services.AudiobookDb}/{path}", ct, null, KeyHeaders());

    private static IEnumerable<string> People(JsonElement e, string role) => Arr(e, "people").Where(p => string.Equals(Str(p, "role", "name"), role, StringComparison.OrdinalIgnoreCase)).Select(p => Str(p, "person", "name")).OfType<string>().Distinct();
    private static string? Picture(JsonElement e, params string[] path)
    {
        foreach (var p in path) if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out e)) return null;
        // Their address of a picture is a folder: the size is asked for at the end.
        return Str(e, "url") is { } url && url.StartsWith("https://") ? url + "/large.jpg" : null;
    }

    private MetadataCandidate Candidate(JsonElement b, string id, double score)
    {
        var title = Str(b, "title") ?? "?";
        return new MetadataCandidate(Key, id, title, YearOf(Str(b, "originallyPublishedAt")) ?? Int(b, "copyright"), string.Join(", ", People(b, "Author")) is { Length: > 0 } a ? a : null,
            Pictures ? Picture(b, "image") ?? Picture(b, "coverImage") : null, Pictures ? Plain(Str(b, "description")) : null, UrlFor(id), score);
    }

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (!IsConfigured) return [];
        // The number of the recording at Audible, or its ISBN: no search needed.
        if (q.Ids?.GetValueOrDefault("audible") is { } asin && Isbn.IsAsin(asin) && await Ask($"audiobooks/external/audible/{asin}", ct) is { } exact && Str(exact.RootElement, "id") is { } book)
            return [Candidate(exact.RootElement, Str(exact.RootElement, "matchedReleaseId") is { } release ? $"{book}.{release}" : book, 1)];
        if (q.Isbn != null)
        {
            if (await Ask($"releases?isbn={q.Isbn}&take=3", ct) is not { } found) return [];
            foreach (var r in Arr(found.RootElement).Where(r => Str(r, "id") != null))
            {
                // The list does not always name the book: its own page does.
                var owner = Str(r, "book", "id") ?? (await Ask($"releases/{Str(r, "id")}", ct) is { } page ? Str(page.RootElement, "book", "id") : null);
                if (owner != null) return [new MetadataCandidate(Key, $"{owner}.{Str(r, "id")}", Str(r, "title") ?? q.Title, YearOf(Str(r, "releaseDate")), null, null, null, UrlFor(owner), 1)];
            }
            return [];
        }
        var text = q.Author != null ? $"{q.Title} {q.Author}" : q.Title;
        if (text.Length < 3) return [];
        var doc = await GetJsonAsync($"{Services.AudiobookDb}/search", ct, new StringContent(new JsonObject { ["q"] = text, ["type"] = "books" }.ToJsonString(), System.Text.Encoding.UTF8, "application/json"), KeyHeaders());
        return doc == null ? [] : Arr(doc.RootElement).Where(b => Str(b, "id") != null && !(b.TryGetProperty("hidden", out var h) && h.ValueKind == JsonValueKind.True))
            .Select(b => Candidate(b, Str(b, "id")!, Score(q with { Year = null }, Str(b, "title") ?? "?", null, [$"{Str(b, "title")} {Str(b, "subtitle")}"]))).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        var parts = id.Split('.');
        if (!IsConfigured || !parts.All(p => Regex.IsMatch(p, @"^[\w\-]{6,40}$")) || await Ask($"books/{parts[0]}", ct) is not { } doc) return null;
        var b = doc.RootElement;
        var releases = Arr(b, "releases").ToList();
        var chosen = parts.Length > 1 ? parts[1] : MetadataContext.Best(releases, r => Read.Seconds(Str(r, "duration")) ?? 0, r => People(r, "Narrator"), r => (Str(r, "disambiguation") ?? "").StartsWith("abridged", StringComparison.OrdinalIgnoreCase), r => Arr(r, "images").Any()) is { } r1 ? Str(r1, "id") : null;
        var release = chosen != null && await Ask($"releases/{chosen}", ct) is { } rd ? rd.RootElement : default;
        var others = new Dictionary<string, string>();
        if (release.ValueKind == JsonValueKind.Object)
        {
            if (Isbn.Clean(Str(release, "isbn")) is { } isbn) others["isbn"] = isbn;
            if (Arr(release, "external").FirstOrDefault(x => Str(x, "category", "title") == "Audible") is { ValueKind: JsonValueKind.Object } audible && Str(audible, "itemId") is { } asin) others["audible"] = asin;
        }
        var from = release.ValueKind == JsonValueKind.Object ? release : b;
        var cover = Pictures ? Arr(from, "images").Concat(Arr(b, "images")).Select(i => (Url: Str(i, "url"), I: i)).FirstOrDefault(x => x.Url?.StartsWith("https://") == true) : default;
        return new MetadataResult
        {
            Provider = Key, ExternalId = chosen != null ? $"{parts[0]}.{chosen}" : id, Url = UrlFor(id), Title = Str(b, "title"), Summary = Pictures ? Plain(Str(b, "description")) : null,
            Authors = People(b, "Author").ToList(), Narrators = release.ValueKind == JsonValueKind.Object ? People(release, "Narrator").ToList() : [], Genres = Arr(b, "genres").Select(g => Str(g, "title")).OfType<string>().Take(6).ToList(), Tags = Arr(b, "tags").Select(g => Str(g, "title")).OfType<string>().Take(10).ToList(),
            Publisher = Str(from, "publisher", "name") ?? Arr(from, "publishers").Select(p => Str(p, "name") ?? Str(p, "publisher", "name")).FirstOrDefault(p => p != null), Language = Str(from, "language", "name") ?? Str(b, "originalLanguage", "name"),
            Year = YearOf(Str(b, "originallyPublishedAt")) ?? Int(b, "copyright") ?? YearOf(Str(from, "releaseDate")), OtherIds = others,
            InSeries = Arr(b, "series").Select(s => (Name: Str(s, "series", "title"), S: s)).Where(s => s.Name != null).Select(s => new SeriesPlace(s.Name!, Read.Number(Str(s.S, "position", "value") ?? Str(s.S, "ordinal")), Str(s.S, "series", "id"))).ToList(),
            Images = cover.Url != null ? [new RemoteImage(cover.Url + "/large.jpg", ImageKind.AudiobookCover, 768, 768) { Page = UrlFor(id), Author = Str(cover.I, "attribution") }] : [],
        };
    }

    public async Task<IReadOnlyList<EditionInfo>> GetEditionsAsync(string id, CancellationToken ct) =>
        !IsConfigured || await Ask($"books/{EscapeDataString(id.Split('.')[0])}", ct) is not { } doc ? [] : Arr(doc.RootElement, "releases").Take(40).Select(r => new EditionInfo("audiobook")
        {
            ExternalId = Str(r, "id"), Title = Str(r, "title"), Isbn = Isbn.Clean(Str(r, "isbn")), Publisher = Str(r, "publisher", "name"), Language = Str(r, "language", "name"), Year = YearOf(Str(r, "releaseDate")), Duration = Read.Seconds(Str(r, "duration")),
            Abridged = (Str(r, "disambiguation") ?? "").StartsWith("abridged", StringComparison.OrdinalIgnoreCase), Narrators = People(r, "Narrator").ToList(), Url = $"https://audiobookdb.org/releases/{Str(r, "id")}",
        }).ToList();

    public async Task<PersonInfo?> FindPersonAsync(PersonQuery q, CancellationToken ct)
    {
        if (!IsConfigured || q.Name.Length < 3) return null;
        var id = q.Ids?.GetValueOrDefault(Key);
        if (id == null && q.Role is "host" or "guest") return null;
        if (id == null)
        {
            var doc = await GetJsonAsync($"{Services.AudiobookDb}/search", ct, new StringContent(new JsonObject { ["q"] = q.Name, ["type"] = "people" }.ToJsonString(), System.Text.Encoding.UTF8, "application/json"), KeyHeaders());
            var same = doc == null ? [] : Arr(doc.RootElement).Where(p => NameParser.Normalize(Str(p, "name")) == NameParser.Normalize(q.Name)).ToList();
            // Known for one of the books that are here, or the only one of that name.
            var titles = q.Titles.Select(NameParser.Normalize).ToHashSet();
            var hit = same.FirstOrDefault(p => Arr(p, "roles").Any(r => titles.Contains(NameParser.Normalize(Str(r, "book", "title") ?? Str(r, "release", "title")))));
            if (hit.ValueKind != JsonValueKind.Object && same.Count == 1) hit = same[0];
            id = hit.ValueKind == JsonValueKind.Object ? Str(hit, "id") : null;
        }
        if (id == null || await Ask($"people/{EscapeDataString(id)}", ct) is not { } page) return null;
        var e = page.RootElement;
        var face = Pictures ? Arr(e, "images").FirstOrDefault(i => Str(i, "url")?.StartsWith("https://") == true) : default;
        return new PersonInfo(Key, id, Str(e, "name") ?? q.Name)
        {
            Born = YearOf(Str(e, "birthDate")), Died = YearOf(Str(e, "deathDate")), Url = $"https://audiobookdb.org/people/{id}", Summary = Pictures ? Plain(Str(e, "description")) : null, SummaryCredit = Pictures ? "AudiobookDB" : null,
            Portrait = face.ValueKind == JsonValueKind.Object ? new RemoteImage(Str(face, "url") + "/large.jpg", ImageKind.Portrait) { Page = $"https://audiobookdb.org/people/{id}", Author = Str(face, "attribution") } : null,
        };
    }
}

// ============================================================================ TheBookDB (books, free key)

/// <summary>TheBookDB. It says nothing of its licence, its limits or the rights on its pictures: never used unless an administrator adds it.</summary>
public class TheBookDbProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<TheBookDbProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(1000)), IMetadataProvider, IMetadataImageProvider
{
    public string Key => "thebookdb";
    public string Name => "TheBookDB";
    public string IdLabel => "TheBookDB id";
    public override string Description => "Livres : éditions, auteurs, séries, couvertures et couvertures en relief. Clé gratuite. Ses conditions ne sont pas écrites.";
    public override KeyNeed KeyNeed => KeyNeed.Required;
    public override string? SignupUrl => "https://www.thebookdb.net/api.php";
    public override IReadOnlyList<string> SettingKeys => ["thebookdb.apiKey"];
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Setting("thebookdb.apiKey"));
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Book };
    public string? UrlFor(string id) => $"https://www.thebookdb.net/book/{id}";

    private Dictionary<string, string> KeyHeaders() => new() { ["X-API-Key"] = Setting("thebookdb.apiKey")!.Trim() };
    protected override HttpRequestMessage? CheckRequest() => Get($"{Services.TheBookDb}/search?query=dune", KeyHeaders());
    private async Task<List<JsonElement>> Ask(string path, string list, CancellationToken ct)
    {
        if (await GetJsonAsync($"{Services.TheBookDb}/{path}", ct, null, KeyHeaders()) is not { } doc) return [];
        var root = doc.RootElement;
        // The list is under its own name, or it is the answer.
        if (Arr(root, list).ToList() is { Count: > 0 } named) return named;
        if (root.ValueKind == JsonValueKind.Array) return root.EnumerateArray().ToList();
        return Str(root, "idBook") != null || Str(root, "strBookCover") != null ? [root] : [];
    }
    private static string? Any(JsonElement e, params string[] names) => names.Select(n => Str(e, n)).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
    private static List<string> Names(JsonElement e) => (Any(e, "strAuthors", "strAuthor") ?? "").Split([',', ';', '&'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList() is { Count: > 0 } said ? said
        : Arr(e, "authorCredits").Where(a => Str(a, "role") is null or "author" or "Author").Select(a => Str(a, "strAuthor")).OfType<string>().ToList();

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (!IsConfigured) return [];
        var path = q.Isbn != null ? $"search?query={q.Isbn}" : $"search?query={EscapeDataString(q.Title)}" + (q.Author != null ? $"&author={EscapeDataString(q.Author)}" : "");
        return (await Ask(path, "books", ct)).Where(b => Str(b, "idBook") != null).Take(10).Select(b =>
        {
            var title = Any(b, "strBook") ?? "?"; var year = Int(b, "year") ?? YearOf(Str(b, "date_published")); var id = Str(b, "idBook")!;
            var exact = q.Isbn != null && (Isbn.Clean(Str(b, "idISBN13")) ?? Isbn.Clean(Str(b, "idISBN10"))) is var isbn && (isbn == null || isbn == q.Isbn);
            return new MetadataCandidate(Key, id, title, year, Names(b).FirstOrDefault(), Any(b, "strBookCoverThumb", "strBookCover"), Plain(Any(b, "strDescription", "strDescriptionEN")), UrlFor(id), exact ? 1 : q.Isbn != null ? 0 : Score(q, title, year));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        if (!IsConfigured || !Regex.IsMatch(id, @"^\d+$") || (await Ask($"lookup?id={id}", "books", ct)).FirstOrDefault() is not { ValueKind: JsonValueKind.Object } b) return null;
        var others = new Dictionary<string, string>();
        if ((Isbn.Clean(Str(b, "idISBN13")) ?? Isbn.Clean(Str(b, "idISBN10"))) is { } isbn) others["isbn"] = isbn;
        if (Str(b, "idWikidata") is { } wd && Regex.IsMatch(wd, @"^Q\d+$")) others["wikidata"] = wd;
        if (Str(b, "idOpenLibraryWork") is { } ol && ol.EndsWith('W')) others["openlibrary"] = ol;
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = UrlFor(id), Title = Any(b, "strBook"), Summary = Plain(Any(b, "strDescription", "strDescriptionEN")), Authors = Names(b), Language = Any(b, "strLanguage"), Year = Int(b, "year") ?? YearOf(Str(b, "date_published")),
            Genres = (Any(b, "strGenre", "strGenres") ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(6).ToList(), Publisher = Any(b, "strPublisher") ?? Arr(b, "publishers").Select(p => Str(p, "strPublisher")).FirstOrDefault(p => p != null),
            InSeries = Arr(b, "series").Select(s => (Name: Any(s, "strSeries", "name"), S: s)).Where(s => s.Name != null).Select(s => new SeriesPlace(s.Name!, Read.Number(Any(s.S, "position", "intPosition", "strPosition")), Any(s.S, "idSeries"))).ToList(),
            Images = Any(b, "strBookCover") is { } cover ? [new RemoteImage(cover) { Page = UrlFor(id) }] : [], OtherIds = others,
        };
    }

    public async Task<IReadOnlyList<RemoteImage>> GetImagesAsync(string id, CancellationToken ct)
    {
        if (!IsConfigured || (await Ask($"artwork?id={EscapeDataString(id)}", "artwork", ct)).FirstOrDefault() is not { ValueKind: JsonValueKind.Object } a) return [];
        var all = new List<RemoteImage>();
        void Add(string? url, string? label, ImageKind kind = ImageKind.Cover) { if (url?.StartsWith("https://") == true) all.Add(new RemoteImage(url, kind) { Label = label, Page = UrlFor(id) }); }
        Add(Str(a, "strBookCover"), null); Add(Str(a, "strCover3D"), "3D"); Add(Str(a, "strCoverKindle"), "Kindle");
        foreach (var x in Arr(a, "alternates"))
            Add(Str(x, "url"), Str(x, "type"), (Str(x, "type") ?? "").ToLowerInvariant() switch { var t when t.Contains("banner") => ImageKind.Banner, var t when t.Contains("fanart") || t.Contains("backdrop") => ImageKind.Backdrop, var t when t.Contains("poster") => ImageKind.Poster, _ => ImageKind.Cover });
        return all;
    }
}

// ============================================================================ Libex (audiobooks, no key)

/// <summary>Libex: a free program that gives the catalogue of Audible, on the server of its authors or on one's own. Never used unless added.</summary>
public class LibexProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<LibexProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(700)), IMetadataProvider
{
    public string Key => "libex";
    public string Name => "Libex";
    public string IdLabel => "ASIN (Libex)";
    public override string Description => "Livres audio : le catalogue d'Audible par un logiciel libre, sur le serveur de ses auteurs ou sur le vôtre. Sans clé.";
    public override IReadOnlyList<string> SettingKeys => ["libex.url", "audible.region"];
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Audiobook };
    private string Region => AudibleShop switch { "com" => "us", "co.uk" => "uk", "com.au" => "au", "co.jp" => "jp", "com.br" => "br", var r => r };
    private string Root => Setting("libex.url") is { Length: > 8 } own && own.StartsWith("http") ? own.TrimEnd('/') : Services.Libex;

    private MetadataCandidate Candidate(JsonElement b, double score) => new(Key, Str(b, "asin")!, Str(b, "title") ?? "?", YearOf(Str(b, "releaseDate")), Arr(b, "authors").Select(a => Str(a, "name")).FirstOrDefault(), Str(b, "imageUrl"), Plain(Str(b, "description")), Str(b, "link"), score);

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (q.Ids?.GetValueOrDefault("audible") is { } asin && Isbn.IsAsin(asin) && await GetJsonAsync($"{Root}/book/{asin}?region={Region}", ct) is { } one && Str(one.RootElement, "asin") != null) return [Candidate(one.RootElement, 1)];
        if (q.Isbn != null) return [];
        var doc = await GetJsonAsync($"{Root}/search?region={Region}&limit=10&title={EscapeDataString(q.Title)}" + (q.Author != null ? $"&author={EscapeDataString(q.Author)}" : ""), ct);
        return doc == null ? [] : Arr(doc.RootElement).Where(b => Str(b, "asin") != null).Select(b => Candidate(b, Score(q, Str(b, "title") ?? "?", YearOf(Str(b, "releaseDate"))))).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        if (!Isbn.IsAsin(id) || await GetJsonAsync($"{Root}/book/{id}?region={Region}", ct) is not { } doc) return null;
        var b = doc.RootElement;
        var others = new Dictionary<string, string> { ["audible"] = id };
        if (Isbn.Clean(Str(b, "isbn")) is { } isbn) others["isbn"] = isbn;
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = Str(b, "link"), Title = Str(b, "subtitle") is { Length: > 0 } sub ? $"{Str(b, "title")} : {sub}" : Str(b, "title"), Summary = Plain(Str(b, "summary") ?? Str(b, "description")),
            Authors = Arr(b, "authors").Select(a => Str(a, "name")).OfType<string>().ToList(), Narrators = Arr(b, "narrators").Select(a => Str(a, "name")).OfType<string>().ToList(), Genres = Arr(b, "genres").Select(g => Str(g, "name")).OfType<string>().Distinct().Take(6).ToList(),
            Publisher = Str(b, "publisher"), Language = Str(b, "language"), Year = YearOf(Str(b, "releaseDate")), Rating = Json.Number(Str(b, "rating")) is > 0 and var r ? Math.Round(r * 2, 1) : null, OtherIds = others,
            InSeries = Arr(b, "series").Where(s => Str(s, "name") != null).Select(s => new SeriesPlace(Str(s, "name")!, Read.Number(Str(s, "position")), Str(s, "asin"))).ToList(),
            Images = Str(b, "imageUrl") is { } cover ? [new RemoteImage(cover, ImageKind.AudiobookCover) { Page = Str(b, "link") }] : [],
        };
    }
}

// ============================================================================ Project Gutenberg, through Gutendex (books, no key)

/// <summary>The books of Project Gutenberg, in the public domain, through Gutendex: a small service that anybody can run at home.</summary>
public class GutenbergProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<GutenbergProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(1500)), IMetadataProvider
{
    public string Key => "gutenberg";
    // Gutendex is one volunteer's server: it can take twenty seconds.
    protected override TimeSpan Patience => TimeSpan.FromSeconds(35);
    protected override (string Title, string Author)? Sample => ("Dracula", "Bram Stoker");
    public string Name => "Project Gutenberg";
    public string IdLabel => "Gutenberg id";
    public override string Description => "Livres du domaine public : auteurs, sujets, résumés et une petite couverture. Sans clé.";
    public override IReadOnlyList<string> SettingKeys => ["gutendex.url"];
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Book, MediaKind.Audiobook };
    protected override TimeSpan Keep => TimeSpan.FromDays(30);
    public string? UrlFor(string id) => $"https://www.gutenberg.org/ebooks/{id}";
    private string Root => Setting("gutendex.url") is { Length: > 8 } own && own.StartsWith("http") ? own.TrimEnd('/') : Services.Gutendex;
    private static List<string> Authors(JsonElement b) => Arr(b, "authors").Select(a => Str(a, "name")).OfType<string>().Select(Read.Person).ToList();
    private static string? Picture(JsonElement b) => b.TryGetProperty("formats", out var f) && f.ValueKind == JsonValueKind.Object ? Str(f, "image/jpeg") : null;

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        // Nothing here is under copyright: without an author, the title of a novel of last year would find a sermon of 1810.
        if (q.Isbn != null || q.Author == null) return [];
        var doc = await GetJsonAsync($"{Root}/books/?search={EscapeDataString($"{q.Title} {q.Author.Split(' ')[^1]}")}{(MetadataContext.Chosen.Value is { } l ? $"&languages={l}" : "")}", ct);
        return doc == null ? [] : Arr(doc.RootElement, "results").Take(12).Where(b => Str(b, "id") != null).Select(b =>
        {
            var title = Str(b, "title") ?? "?"; var id = Str(b, "id")!;
            return new MetadataCandidate(Key, id, title, null, Authors(b) is { Count: > 0 } a ? string.Join(", ", a) : null, Picture(b), Arr(b, "summaries").Select(s => s.GetString()).FirstOrDefault(), UrlFor(id), Score(q with { Year = null }, title, null, [title.Split([';', ':'])[0]]));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        if (!Regex.IsMatch(id, @"^\d+$") || await GetJsonAsync($"{Root}/books/{id}/", ct) is not { } doc || Str(doc.RootElement, "id") == null) return null;
        var b = doc.RootElement;
        // "copyright": false means the public domain in the United States.
        var free = b.TryGetProperty("copyright", out var c) && c.ValueKind == JsonValueKind.False;
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = UrlFor(id), Title = Str(b, "title"), Authors = Authors(b), Language = Arr(b, "languages").Select(l => l.GetString()).FirstOrDefault(),
            Genres = GenreNames.FromSubjects(Arr(b, "subjects").Concat(Arr(b, "bookshelves")).Select(s => s.GetString() ?? "")),
            Images = Picture(b) is { } cover ? [new RemoteImage(cover) { License = free ? "Public domain (USA)" : null, Page = UrlFor(id) }] : [],
        };
    }
}

// ============================================================================ Internet Archive (scanned books and free recordings, no key)

/// <summary>The Internet Archive: scans of old books and free recordings. It is asked last: anybody can put anything there.</summary>
public class InternetArchiveProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<InternetArchiveProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(1200)), IMetadataProvider
{
    public string Key => "archive";
    protected override (string Title, string Author)? Sample => ("Dracula", "Bram Stoker");
    public string Name => "Internet Archive";
    public string IdLabel => "Internet Archive id";
    public override string Description => "Livres anciens numérisés et enregistrements libres : couvertures, dates et licence de chaque document. Sans clé.";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Book, MediaKind.Audiobook };
    protected override TimeSpan Keep => TimeSpan.FromDays(14);
    public string? UrlFor(string id) => $"https://archive.org/details/{id}";

    private static string? One(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(x => x.GetString()).FirstOrDefault() : Str(e, name) : null;
    private static List<string> All(JsonElement e, string name) => !e.TryGetProperty(name, out var v) ? [] : v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(x => x.GetString()).OfType<string>().ToList() : Str(e, name) is { } s ? s.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList() : [];
    private static string Term(string s) => $"\"{Regex.Replace(s, @"[""\\]", " ").Trim()}\"";

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (q.Isbn == null && q.Author == null) return [];
        // Texts that can be read by everybody, not the ones that are lent; and for the ear, the shelf of LibriVox and the other audiobooks.
        var shelf = q.Kind == MediaKind.Audiobook ? "mediatype:audio AND collection:(librivoxaudio OR audio_bookspoetry)" : "mediatype:texts AND NOT access-restricted-item:true";
        var what = q.Isbn != null ? $"isbn:{q.Isbn}" : $"title:({Term(q.Title)}) AND creator:({Term(q.Author!.Split(' ')[^1])})";
        var fields = string.Concat(new[] { "identifier", "title", "creator", "year", "description", "downloads" }.Select(f => $"&fl[]={f}"));
        var doc = await GetJsonAsync($"{Services.Archive}/advancedsearch.php?q={EscapeDataString($"{what} AND {shelf}{(MetadataContext.Chosen.Value is { } l ? $" AND language:({l} OR {Languages.Marc(l)} OR {Languages.English(l)})" : "")}")}{fields}&sort[]={EscapeDataString("downloads desc")}&rows=8&page=1&output=json", ct);
        return doc == null ? [] : Arr(doc.RootElement, "response", "docs").Where(d => Str(d, "identifier") != null).Select(d =>
        {
            var title = One(d, "title") ?? "?"; var id = Str(d, "identifier")!; var bare = Regex.Replace(title, @"\s*[\(\[].*$", "");
            return new MetadataCandidate(Key, id, title, null, One(d, "creator") is { } a ? Read.Person(a) : null, $"{Services.Archive}/services/img/{id}", Plain(One(d, "description")), UrlFor(id), q.Isbn != null ? 1 : Score(q with { Year = null }, bare, null));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        if (!Regex.IsMatch(id, @"^[\w.\-]{3,120}$") || await GetJsonAsync($"{Services.Archive}/metadata/{id}", ct) is not { } doc || !doc.RootElement.TryGetProperty("metadata", out var m) || m.ValueKind != JsonValueKind.Object) return null;
        var license = Read.License(One(m, "licenseurl")) ?? ((One(m, "possible-copyright-status") ?? One(m, "rights") ?? "").Contains("NOT_IN_COPYRIGHT") ? "Public domain" : null);
        var audio = One(m, "mediatype") == "audio";
        var kind = audio ? ImageKind.AudiobookCover : ImageKind.Cover;
        // For a scan, the page of the cover; for a recording, the picture its author sent; and then the small one of the site.
        var own = audio ? Arr(doc.RootElement, "files").Where(f => Str(f, "source") == "original" && Regex.IsMatch(Str(f, "name") ?? "", @"\.(jpe?g|png)$", RegexOptions.IgnoreCase)).OrderByDescending(f => Json.Number(Str(f, "size")) ?? 0).Select(f => Str(f, "name")).FirstOrDefault() : null;
        RemoteImage Of(string url) => new(url, kind) { License = license, LicenseUrl = One(m, "licenseurl"), Page = UrlFor(id) };
        var others = new Dictionary<string, string>();
        if (All(m, "isbn").Select(Isbn.Clean).FirstOrDefault(i => i != null) is { } isbn) others["isbn"] = isbn;
        if (One(m, "openlibrary_work") is { } work && work.EndsWith('W')) others["openlibrary"] = work;
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = UrlFor(id), Title = One(m, "title"), Summary = Plain(One(m, "description")) is { Length: > 80 } text ? text : null, Authors = All(m, "creator").Select(Read.Person).Take(4).ToList(),
            Genres = GenreNames.FromSubjects(All(m, "subject")), Publisher = One(m, "publisher"), Language = One(m, "language"), Year = YearOf(One(m, "year") ?? One(m, "date")), OtherIds = others,
            Images = audio ? [.. own != null ? [Of($"{Services.Archive}/download/{id}/{EscapeDataString(own)}")] : Array.Empty<RemoteImage>(), Of($"{Services.Archive}/services/img/{id}")] : [Of($"{Services.Archive}/download/{id}/page/cover_w800.jpg"), Of($"{Services.Archive}/services/img/{id}")],
        };
    }
}

// ============================================================================ Wikimedia Commons (pictures with their author and licence, no key)

/// <summary>
/// Wikimedia Commons: portraits of authors and old illustrations of the books. Each file has an author and a licence, which are kept with it
/// and shown; a file whose licence is not written, or not a free one, is left where it is.
/// </summary>
public partial class CommonsProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<CommonsProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(400)), IMetadataProvider, IMetadataImageProvider, IPictureSource
{
    public string Key => "commons";
    public string Name => "Wikimedia Commons";
    public string IdLabel => "Wikidata id (Q…)";
    public override string Description => "Portraits des auteurs et illustrations anciennes des livres, avec l'auteur et la licence de chaque image. Sans clé.";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind>();
    protected override TimeSpan Keep => TimeSpan.FromDays(14);
    protected override HttpRequestMessage? CheckRequest() => Get($"{Services.Commons}/w/api.php?action=query&format=json&meta=siteinfo");
    public Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, CancellationToken ct) => Task.FromResult<IReadOnlyList<MetadataCandidate>>([]);
    public Task<MetadataResult?> GetAsync(string externalId, CancellationToken ct) => Task.FromResult<MetadataResult?>(null);
    public string? UrlFor(string id) => $"https://www.wikidata.org/wiki/{id}";

    // Things a category holds that are not illustrations of the book.
    [GeneratedRegex(@"\b(map|mapa|carte|logo|signature|autograph|flag|grave|tomb|plaque|chart|diagram|stamp|coin|statue|bust|cemetery|title page|frontispiece|spine|manuscript|letter|book cover|trailer|premiere|cast|actor|actress)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Beside();

    private RemoteImage? Picture(JsonElement page, ImageKind? kind, string? label)
    {
        var info = Arr(page, "imageinfo").FirstOrDefault();
        if (info.ValueKind != JsonValueKind.Object || Str(info, "mime") is not ("image/jpeg" or "image/png" or "image/webp" or "image/tiff")) return null;
        string? Say(string name) => Plain(Str(info, "extmetadata", name, "value"))?.Replace('\n', ' ').Trim();
        var license = Say("LicenseShortName") ?? Say("UsageTerms");
        if (!ProviderTerms.IsFree(license) || Str(info, "extmetadata", "NonFree", "value") is "true" or "1") return null;
        int w = Int(info, "width") ?? 0, h = Int(info, "height") ?? 0;
        if (w == 0 || h == 0 || (Str(info, "thumburl") ?? Str(info, "url")) is not { } url) return null;
        var author = Say("Artist") ?? Say("Credit");
        return new RemoteImage(url, kind ?? (w > h * 2.8 ? ImageKind.Banner : w > h * 1.25 ? ImageKind.Backdrop : ImageKind.Cover), w, h)
        {
            Author = author is { Length: > 120 } ? author[..120] + "…" : author, License = license, LicenseUrl = Say("LicenseUrl"), Page = Str(info, "descriptionurl"), Label = label,
        };
    }

    // Wikimedia makes its small pictures in a few widths only: these are two of them.
    private static string Info(int width) => $"prop=imageinfo&iiprop={EscapeDataString("url|size|mime|extmetadata")}&iiurlwidth={width}&iiextmetadatafilter={EscapeDataString("Artist|Credit|LicenseShortName|LicenseUrl|UsageTerms|NonFree")}&iiextmetadatalanguage=en";

    /// <summary>One file by its name ("Jules Verne by Nadar.jpg"), or null when it may not be shown.</summary>
    public async Task<RemoteImage?> FileAsync(string name, ImageKind? kind, int width, string? label, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"{Services.Commons}/w/api.php?action=query&format=json&titles={EscapeDataString("File:" + name)}&{Info(width)}", ct);
        return doc != null && doc.RootElement.TryGetProperty("query", out var q) && q.TryGetProperty("pages", out var pages) && pages.ValueKind == JsonValueKind.Object && pages.EnumerateObject().Select(p => p.Value).FirstOrDefault() is { ValueKind: JsonValueKind.Object } page
            ? Picture(page, kind, label) : null;
    }

    public IReadOnlyList<ImageKind> PicturesFor(LibraryKind library) => library is LibraryKind.Book or LibraryKind.Comic ? [ImageKind.Cover, ImageKind.Backdrop, ImageKind.Banner, ImageKind.Poster] : [ImageKind.Backdrop, ImageKind.Banner, ImageKind.Poster];

    /// <summary>Under these words, and those of the work itself. Only what is under a free licence, and large.</summary>
    public async Task<IReadOnlyList<RemoteImage>> FindPicturesAsync(PictureQuery q, CancellationToken ct)
    {
        var list = new List<RemoteImage>();
        if (q.Ids.GetValueOrDefault("wikidata") is { } work) list.AddRange(await GetImagesAsync(work, ct));
        // A cover is not looked for by words: what comes back is anything.
        if (q.Kind == ImageKind.Cover) return list;
        var tall = q.Kind == ImageKind.Poster;
        var doc = await GetJsonAsync($"{Services.Commons}/w/api.php?action=query&format=json&generator=search&gsrnamespace=6&gsrlimit=40&gsrsearch={EscapeDataString($"filetype:bitmap {(tall ? "fileh:>1000" : "filew:>1500")} {q.Words}")}&{Info(1920)}", ct);
        if (doc != null && doc.RootElement.TryGetProperty("query", out var found) && found.TryGetProperty("pages", out var pages) && pages.ValueKind == JsonValueKind.Object)
            list.AddRange(pages.EnumerateObject().OrderBy(p => Int(p.Value, "index") ?? 99).Select(p => (Picture: Picture(p.Value, null, null), Title: Str(p.Value, "title"))).Where(x => x.Picture != null)
                .Select(x => x.Picture! with { Label = Regex.Replace(x.Title ?? "", @"^File:|\.\w{3,4}$", ""), Kind = x.Picture!.Height > x.Picture.Width * 1.15 ? ImageKind.Poster : x.Picture.Kind }));
        return list.GroupBy(i => i.Url).Select(g => g.First()).ToList();
    }

    /// <summary>The picture of the work, and the wide ones of its category.</summary>
    public async Task<IReadOnlyList<RemoteImage>> GetImagesAsync(string id, CancellationToken ct)
    {
        if (!Regex.IsMatch(id, @"^Q\d+$") || await GetJsonAsync($"{Services.Wikidata}/w/api.php?action=wbgetentities&format=json&ids={id}&props=claims", ct) is not { } doc || !doc.RootElement.TryGetProperty("entities", out var all) || !all.TryGetProperty(id, out var e)) return [];
        string? Claim(string p) => Arr(e, "claims", p).Select(c => Str(c, "mainsnak", "datavalue", "value")).FirstOrDefault(v => v != null);
        var list = new List<RemoteImage>();
        if (Claim("P18") is { } file && await FileAsync(file, null, 1920, null, ct) is { } own) list.Add(own);
        if (Claim("P373") is { } category)
        {
            var found = await GetJsonAsync($"{Services.Commons}/w/api.php?action=query&format=json&generator=categorymembers&gcmtype=file&gcmlimit=60&gcmtitle={EscapeDataString("Category:" + category)}&{Info(1920)}", ct);
            if (found != null && found.RootElement.TryGetProperty("query", out var q) && q.TryGetProperty("pages", out var pages) && pages.ValueKind == JsonValueKind.Object)
                list.AddRange(pages.EnumerateObject().Where(p => !Beside().IsMatch(Str(p.Value, "title") ?? "")).Select(p => Picture(p.Value, null, null)).OfType<RemoteImage>()
                    .Where(i => i.Kind != ImageKind.Cover && i.Width >= 1200).OrderByDescending(i => i.Width).Take(12));
        }
        return list.GroupBy(i => i.Url).Select(g => g.First()).ToList();
    }
}

// ============================================================================ The pictures of the people who use Athenaeum

/// <summary>
/// Banners, backdrops and posters made by the people who use Athenaeum: a list in the project's repository, each with its author and a free
/// licence. A picture is matched by an identifier, or by the title and the author.
/// </summary>
public class CommunityArtProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<CommunityArtProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(300)), IMetadataProvider
{
    public string Key => "community";
    public string Name => "Athenaeum Community";
    public string IdLabel => "";
    public override string Description => "Bannières, fonds et affiches faits par les utilisateurs d'Athenaeum, sous licence libre. Sans clé.";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind>();
    protected override TimeSpan Keep => TimeSpan.FromHours(12);
    protected override HttpRequestMessage? CheckRequest() => Get(Services.CommunityArt);
    public Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, CancellationToken ct) => Task.FromResult<IReadOnlyList<MetadataCandidate>>([]);
    public Task<MetadataResult?> GetAsync(string externalId, CancellationToken ct) => Task.FromResult<MetadataResult?>(null);

    public async Task<List<RemoteImage>> FindAsync(IReadOnlyDictionary<string, string> ids, string? isbn, string title, string? author, CancellationToken ct)
    {
        if (await GetJsonAsync(Services.CommunityArt, ct) is not { } doc) return [];
        var name = NameParser.Normalize(title);
        bool Fits(JsonElement m)
        {
            if (m.ValueKind != JsonValueKind.Object) return false;
            if (isbn != null && Arr(m, "isbn").Any(i => Isbn.Clean(i.GetString()) == isbn)) return true;
            foreach (var k in new[] { "wikidata", "openlibrary", "audiosilo", "bookbrainz", "anilist", "mangadex", "comicvine" }) if (Str(m, k) is { } v && ids.GetValueOrDefault(k) == v) return true;
            return Str(m, "title") is { } t && NameParser.Normalize(t) == name && MetadataService.SamePerson(author, Str(m, "author")) == true;
        }
        return Arr(doc.RootElement, "artwork").Where(a => a.TryGetProperty("match", out var m) && Fits(m)).Select(a =>
        {
            var url = Str(a, "url") ?? "";
            // Pictures of the repository are written without their address.
            if (!url.Contains("://")) url = new Uri(new Uri(Services.CommunityArt), url).ToString();
            return Enum.TryParse<ImageKind>(Str(a, "kind"), true, out var kind) && url.StartsWith("http") && Str(a, "author") is { Length: > 0 } by && ProviderTerms.IsFree(Str(a, "license"))
                ? new RemoteImage(url, kind, Int(a, "width"), Int(a, "height")) { Author = by, License = Str(a, "license"), LicenseUrl = Str(a, "licenseUrl"), Page = Str(a, "page") ?? ProviderTerms.Of("community")!.Site } : null;
        }).OfType<RemoteImage>().ToList();
    }
}
