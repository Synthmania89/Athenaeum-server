using System.Text.Json;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using static System.Uri;

namespace AthenaeumServer.Metadata;

// Open and community databases (server 2.1). None of them needs a key, except Podchaser.

/// <summary>Where the services of this file answer. A test server can take their place: ATHENAEUM_WIKIDATA=http://127.0.0.1:9000/wikidata.</summary>
internal static class Services
{
    private static string At(string name, string real) => Environment.GetEnvironmentVariable("ATHENAEUM_" + name) is { Length: > 0 } other ? other.TrimEnd('/') : real;
    public static readonly string Wikidata = At("WIKIDATA", "https://www.wikidata.org");
    public static string Wikipedia(string lang) => Environment.GetEnvironmentVariable("ATHENAEUM_WIKIPEDIA") is { Length: > 0 } other ? $"{other.TrimEnd('/')}/{lang}" : $"https://{lang}.wikipedia.org";
    public static readonly string Inventaire = At("INVENTAIRE", "https://inventaire.io");
    public static readonly string AudioSilo = At("AUDIOSILO", "https://meta.audiosilo.app");
    public static readonly string MusicBrainz = At("MUSICBRAINZ", "https://musicbrainz.org");
    public static readonly string CoverArt = At("COVERART", "https://coverartarchive.org");
    public static readonly string LibriVox = At("LIBRIVOX", "https://librivox.org");
    public static readonly string Podchaser = At("PODCHASER", "https://api.podchaser.com");
    public static readonly string Tmdb = At("TMDB", "https://api.themoviedb.org");
    public static readonly string TmdbImages = At("TMDB_IMAGES", "https://image.tmdb.org");
    public static readonly string TvMaze = At("TVMAZE", "https://api.tvmaze.com");
    // Server 2.2.
    public static readonly string OpenLibrary = At("OPENLIBRARY", "https://openlibrary.org");
    public static readonly string OpenLibraryCovers = At("OPENLIBRARY_COVERS", "https://covers.openlibrary.org");
    public static readonly string GoogleBooks = At("GOOGLEBOOKS", "https://www.googleapis.com/books/v1");
    public static string Audible(string region) => At("AUDIBLE", $"https://api.audible.{region}").Replace("{region}", region);
    public static readonly string BookBrainz = At("BOOKBRAINZ", "https://api.bookbrainz.org/1");
    public static readonly string AudiobookDb = At("AUDIOBOOKDB", "https://api.audiobookdb.org/api");
    public static readonly string TheBookDb = At("THEBOOKDB", "https://www.thebookdb.net/api/json/v2");
    public static readonly string Hardcover = At("HARDCOVER", "https://api.hardcover.app/v1/graphql");
    public static readonly string Libex = At("LIBEX", "https://libexdb.com");
    public static readonly string Gutendex = At("GUTENDEX", "https://gutendex.com");
    public static readonly string Archive = At("ARCHIVE", "https://archive.org");
    public static readonly string Commons = At("COMMONS", "https://commons.wikimedia.org");
    // Server 2.5.
    public static readonly string Penguin = At("PENGUIN", "https://images.penguinrandomhouse.com");
    public static readonly string Ranobe = At("RANOBEDB", "https://ranobedb.org");
    public static readonly string RanobeImages = At("RANOBEDB_IMAGES", "https://images.ranobedb.org");
    public static readonly string Deezer = At("DEEZER", "https://api.deezer.com");
    public static readonly string Openverse = At("OPENVERSE", "https://api.openverse.org");
    public static readonly string FanartTv = At("FANARTTV", "https://webservice.fanart.tv");
    public static readonly string CommunityArt = At("COMMUNITY_ART", "https://raw.githubusercontent.com/Synthmania89/athenaeum-server/main/artwork/index.json");
}

// ============================================================================ Wikidata and Wikipedia

/// <summary>A film or a series made from a book, by its IMDb number.</summary>
public record Adaptation(string WikidataId, string Imdb, string? Title);

/// <summary>
/// The crossroads of every database: one entry gives the ids of a book at Goodreads, LibraryThing, Open Library, the BnF, Babelio...
/// and the films made from it. The text is the beginning of the article in Wikipedia.
/// </summary>
public partial class WikidataProvider(IHttpClientFactory http, IPluginSettings settings, CommonsProvider commons, ILogger<WikidataProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(200)), IMetadataProvider, IPersonProvider, IPersonSearch, IBookSeriesProvider
{
    public string Key => "wikidata";
    protected override TimeSpan Keep => TimeSpan.FromDays(14);
    public string Name => "Wikidata";
    public string IdLabel => "Wikidata id (Q…)";
    public override string Description => "Wikidata et Wikipédia : texte de l'article, genres, année, identifiants des autres bases (Goodreads, LibraryThing, Babelio…) et films tirés du livre. Sans clé.";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Book, MediaKind.Audiobook, MediaKind.Comic, MediaKind.Manga };
    public string? UrlFor(string id) => $"https://www.wikidata.org/wiki/{id}";

    /// <summary>Property of Wikidata, the name Athenaeum gives to that id, and what it looks like.</summary>
    private static readonly (string Property, string Key, string Shape)[] KnownIds =
    [
        ("P648", "openlibrary", @"^OL\d+W$"), ("P8383", "goodreads", @"^\d+$"), ("P1085", "librarything", @"^\d+$"), ("P1274", "isfdb", @"^\d+$"),
        ("P3631", "babelio", @"^\d+$"), ("P268", "bnf", @"^[0-9a-z]+$"), ("P4087", "mal", @"^\d+$"),
    ];

    private string[] Languages => Language.Split('-')[0] is var l && l == "en" ? ["en"] : [l, "en"];

    private async Task<Dictionary<string, JsonElement>> EntitiesAsync(IEnumerable<string> ids, string props, CancellationToken ct)
    {
        var found = new Dictionary<string, JsonElement>();
        foreach (var some in ids.Distinct().Chunk(50))
        {
            var doc = await GetJsonAsync($"{Services.Wikidata}/w/api.php?action=wbgetentities&format=json&ids={string.Join('|', some)}&props={EscapeDataString(props)}&languages={string.Join('|', Languages.Append("mul"))}&languagefallback=1", ct);
            if (doc == null || !doc.RootElement.TryGetProperty("entities", out var all) || all.ValueKind != JsonValueKind.Object) continue;
            foreach (var e in all.EnumerateObject()) if (!e.Value.TryGetProperty("missing", out _)) found[e.Name] = e.Value;
        }
        return found;
    }

    private async Task<List<string>> FindAsync(string query, int limit, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"{Services.Wikidata}/w/api.php?action=query&list=search&format=json&srlimit={limit}&srsearch={EscapeDataString(query)}", ct);
        return doc == null ? [] : Arr(doc.RootElement, "query", "search").Select(r => Str(r, "title")).OfType<string>().Where(t => t.StartsWith('Q')).ToList();
    }

    private string? Text(JsonElement e, string what)
    {
        foreach (var l in Languages.Append("mul")) if (Str(e, what, l, "value") is { } v) return v;
        return null;
    }

    private static IEnumerable<string> Aliases(JsonElement e) =>
        (e.TryGetProperty("aliases", out var all) && all.ValueKind == JsonValueKind.Object ? all.EnumerateObject().SelectMany(l => Arr(l.Value)) : []).Select(a => Str(a, "value")).OfType<string>()
        .Concat(e.TryGetProperty("labels", out var labels) && labels.ValueKind == JsonValueKind.Object ? labels.EnumerateObject().Select(l => Str(l.Value, "value")).OfType<string>() : []);

    /// <summary>The values of a property, best rank first: ids of other entries, texts or dates.</summary>
    private static IEnumerable<string> Values(JsonElement e, string property)
    {
        var claims = Arr(e, "claims", property).Where(c => Str(c, "rank") != "deprecated").ToList();
        if (claims.Any(c => Str(c, "rank") == "preferred")) claims = claims.Where(c => Str(c, "rank") == "preferred").ToList();
        foreach (var c in claims)
        {
            if (!c.TryGetProperty("mainsnak", out var snak) || !snak.TryGetProperty("datavalue", out var d) || !d.TryGetProperty("value", out var v)) continue;
            if ((v.ValueKind == JsonValueKind.String ? v.GetString() : Str(v, "id") ?? Str(v, "time") ?? Str(v, "text")) is { Length: > 0 } text) yield return text;
        }
    }

    // Authors of a book; for a comic also those who wrote the script, drew it or created it.
    private static readonly string[] Makers = ["P50", "P58", "P110", "P170"];

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (q.Isbn != null || q.Title.Trim().Length < 2) return [];
        var title = q.Title.Replace("\"", " ").Trim();
        // Only entries that somebody wrote: a dune, a town or a film of that name are not books.
        var who = q.Kind is MediaKind.Comic or MediaKind.Manga ? "haswbstatement:P50|P58|P110|P170" : "haswbstatement:P50";
        var ids = await FindAsync($"inlabel:\"{title}\" {who}", 12, ct);
        if (ids.Count == 0) return [];
        var entries = await EntitiesAsync(ids, "labels|aliases|descriptions|claims", ct);
        // Films have an author too when they come from a book, and an edition (P629) is not the work.
        var works = ids.Where(entries.ContainsKey).Select(id => (Id: id, E: entries[id])).Where(x => !Values(x.E, "P345").Any(v => v.StartsWith("tt")) && !Values(x.E, "P144").Any() && !Values(x.E, "P629").Any()).ToList();
        var people = await NamesAsync(works.SelectMany(x => Makers.SelectMany(p => Values(x.E, p)).Take(3)), ct);
        return works.Select(x =>
        {
            var name = Text(x.E, "labels") ?? title;
            var year = Values(x.E, "P577").Select(Year).Where(y => y != null).Min();
            var authors = string.Join(", ", Makers.SelectMany(p => Values(x.E, p)).Distinct().Take(3).Select(p => people.GetValueOrDefault(p)).OfType<string>());
            // The year of the first edition: an old book printed again is not another one.
            return new MetadataCandidate(Key, x.Id, name, year, authors is { Length: > 0 } ? authors : null, null, Text(x.E, "descriptions"), UrlFor(x.Id), Score(q with { Year = null }, name, null, Aliases(x.E)));
        }).ToList();
    }

    // Series of books and of novels, trilogies, tetralogies, cycles, and the worlds that several of them share.
    private static readonly string[] Sagas = ["Q277759", "Q1667921", "Q13593966", "Q17710980", "Q17710986", "Q53843792", "Q1194480", "Q559618", "Q20087698", "Q21191270"];
    [GeneratedRegex(@"\b(series|trilogy|tetralogy|quartet|pentalogy|cycle|saga|universe|sequence|série|trilogie|tétralogie|univers|reihe|zyklus|serie|trilogia|ciclo)\b", RegexOptions.IgnoreCase)] private static partial Regex SaysSeries();

    // Not a film, nor a series on television.
    private bool IsSaga(JsonElement e) => (Values(e, "P31").Any(Sagas.Contains) || Values(e, "P527").Any() || SaysSeries().IsMatch(Text(e, "descriptions") ?? "")) && !Values(e, "P345").Any(v => v.StartsWith("tt"));

    /// <summary>A series of books, by its name in any language, or by the article that has this name.</summary>
    public async Task<IReadOnlyList<MetadataCandidate>> SearchSeriesAsync(MetadataQuery q, CancellationToken ct)
    {
        var title = q.Title.Replace("\"", " ").Trim();
        if (title.Length < 2) return [];
        var kinds = string.Join('|', Sagas.Select(k => "P31=" + k));
        var ids = await FindAsync($"inlabel:\"{title}\" haswbstatement:{kinds}", 10, ct);
        if (ids.Count == 0) ids = await FindAsync($"inlabel:\"{title}\" haswbstatement:P50|P170", 10, ct);
        // "Millennium trilogy" where Wikidata says "Millennium": the search of Wikipedia knows both.
        if (ids.Count == 0)
            foreach (var lang in Languages)
            {
                var doc = await GetJsonAsync($"{Services.Wikipedia(lang)}/w/api.php?action=query&format=json&generator=search&gsrlimit=6&prop=pageprops&ppprop=wikibase_item&gsrsearch={EscapeDataString($"{title} {q.Author}".Trim())}", ct);
                if (doc != null && doc.RootElement.TryGetProperty("query", out var found) && found.TryGetProperty("pages", out var pages) && pages.ValueKind == JsonValueKind.Object)
                    ids.AddRange(pages.EnumerateObject().Select(p => Str(p.Value, "pageprops", "wikibase_item")).OfType<string>());
            }
        if (ids.Count == 0) return [];
        var entries = await EntitiesAsync(ids.Distinct(), "labels|aliases|descriptions|claims", ct);
        var list = entries.Where(e => IsSaga(e.Value)).ToList();
        var people = await NamesAsync(list.SelectMany(e => Makers.SelectMany(p => Values(e.Value, p)).Take(3)), ct);
        return list.Select(e =>
        {
            var authors = Makers.SelectMany(p => Values(e.Value, p)).Distinct().Take(3).Select(p => people.GetValueOrDefault(p)).OfType<string>().ToList();
            return new MetadataCandidate(Key, e.Key, Text(e.Value, "labels") ?? title, Values(e.Value, "P577").Concat(Values(e.Value, "P571")).Select(Year).Where(y => y != null).Min(), authors.Count > 0 ? string.Join(", ", authors) : null, null,
                Text(e.Value, "descriptions"), UrlFor(e.Key), MetadataService.SagaScore(q, Aliases(e.Value).Prepend(Text(e.Value, "labels") ?? title)));
        }).ToList();
    }

    public async Task<BookSeriesResult?> GetSeriesAsync(string id, CancellationToken ct)
    {
        if (!Regex.IsMatch(id, @"^Q\d+$") || (await EntitiesAsync([id], "labels|descriptions|claims", ct)).GetValueOrDefault(id) is not { ValueKind: JsonValueKind.Object } e || !IsSaga(e) || await GetAsync(id, ct) is not { } entry) return null;
        // Its volumes say that they belong to it, and in which place.
        var ids = await FindAsync($"haswbstatement:P179={id}", 50, ct);
        var books = ids.Count == 0 ? [] : await EntitiesAsync(ids, "labels|aliases|claims", ct);
        var volumes = books.Where(b => Text(b.Value, "labels") != null).Select(b => new SeriesVolume(Text(b.Value, "labels")!,
            Arr(b.Value, "claims", "P179").Where(c => Str(c, "mainsnak", "datavalue", "value", "id") == id).SelectMany(c => Arr(c, "qualifiers", "P1545")).Select(x => Read.Number(Str(x, "datavalue", "value"))).FirstOrDefault(n => n != null),
            Values(b.Value, "P577").Select(Year).Where(y => y != null).Min(), b.Key) { OtherTitles = Aliases(b.Value).Distinct().Take(100).ToList() }).OrderBy(v => v.Number ?? 999).ThenBy(v => v.Year ?? 9999).ToList();
        return new BookSeriesResult(entry with { Year = entry.Year ?? volumes.Select(v => v.Year).Where(y => y != null).Min(), TotalVolumes = volumes.Count > 0 ? volumes.Count : null }, volumes);
    }

    private async Task<Dictionary<string, string>> NamesAsync(IEnumerable<string> ids, CancellationToken ct)
    {
        var wanted = ids.Where(i => i.StartsWith('Q')).Distinct().ToList();
        return wanted.Count == 0 ? [] : (await EntitiesAsync(wanted, "labels", ct)).Select(e => (e.Key, Name: Text(e.Value, "labels"))).Where(e => e.Name != null).ToDictionary(e => e.Key, e => e.Name!);
    }

    private static int? Year(string time) => Regex.Match(time, @"^\+?(\d{4})-") is { Success: true } m && int.Parse(m.Groups[1].Value) is > 0 and var y ? y : null;

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        if (!Regex.IsMatch(id, @"^Q\d+$") || (await EntitiesAsync([id], "labels|claims|sitelinks", ct)).GetValueOrDefault(id) is not { ValueKind: JsonValueKind.Object } e) return null;
        var names = await NamesAsync(new[] { "P50", "P110", "P136", "P123", "P179" }.SelectMany(p => Values(e, p).Take(5)), ct);
        List<string> Named(string p) => Values(e, p).Take(5).Select(v => names.GetValueOrDefault(v)).OfType<string>().ToList();

        var others = new Dictionary<string, string>();
        foreach (var (property, key, shape) in KnownIds)
            if (Values(e, property).FirstOrDefault(v => Regex.IsMatch(v, shape)) is { } v) others[key] = v;

        string? summary = null;
        foreach (var lang in Languages)
        {
            if (Str(e, "sitelinks", $"{lang}wiki", "title") is not { } page) continue;
            others.TryAdd("wikipedia", $"{lang}:{page.Replace(' ', '_')}");
            var doc = await GetJsonAsync($"{Services.Wikipedia(lang)}/api/rest_v1/page/summary/{EscapeDataString(page.Replace(' ', '_'))}", ct);
            // The licence of these texts asks for their origin.
            if (doc != null && Str(doc.RootElement, "type") != "disambiguation" && Str(doc.RootElement, "extract") is { Length: > 60 } text) { summary = $"{text.Trim()}\n\nWikipedia (CC BY-SA)"; break; }
        }
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = UrlFor(id), Title = Text(e, "labels"), Summary = summary, Authors = Named("P50"), Artists = Named("P110"),
            Genres = Named("P136").Select(g => char.ToUpperInvariant(g[0]) + g[1..]).ToList(), Publisher = Named("P123").FirstOrDefault(),
            Year = Values(e, "P577").Select(Year).Where(y => y != null).Min(), OtherIds = others,
            // "Part of the series": Dune, with the number of the book as a qualifier.
            InSeries = Arr(e, "claims", "P179").Select(c => (Id: Str(c, "mainsnak", "datavalue", "value", "id"), At: Arr(c, "qualifiers", "P1545").Select(x => Str(x, "datavalue", "value")).FirstOrDefault()))
                .Where(x => x.Id != null && names.ContainsKey(x.Id)).Take(2).Select(x => new SeriesPlace(names[x.Id!], Read.Number(x.At), x.Id)).ToList(),
        };
    }

    // Writer, author, novelist, playwright, poet, journalist, illustrator, comics artist, mangaka, science fiction writer, essayist, historian.
    private const string Writers = "Q36180|Q482980|Q6625963|Q214917|Q49757|Q1930187|Q644687|Q715301|Q191633|Q18844224|Q11774202|Q201788";
    // Voice actor, actor, film actor, television actor, presenter, narrator.
    private const string Readers = "Q2405480|Q33999|Q10800557|Q10798782|Q947873|Q15077007";

    public async Task<IReadOnlyList<PersonCandidate>> SearchPeopleAsync(string name, CancellationToken ct)
    {
        name = name.Replace("\"", " ").Trim();
        if (name.Length < 2) return [];
        // Those who write or read aloud first, then anybody of that name: a painter who made one book is still its author.
        var ids = await FindAsync($"inlabel:\"{name}\" haswbstatement:P31=Q5 haswbstatement:{string.Join('|', (Writers + "|" + Readers).Split('|').Select(j => "P106=" + j))}", 8, ct);
        if (ids.Count < 4) ids = ids.Concat(await FindAsync($"inlabel:\"{name}\" haswbstatement:P31=Q5", 6, ct)).Distinct().ToList();
        if (ids.Count == 0) return [];
        var people = await EntitiesAsync(ids, "labels|descriptions|claims", ct);
        return ids.Where(people.ContainsKey).Select(id =>
        {
            var e = people[id];
            return new PersonCandidate(Key, id, Text(e, "labels") ?? name)
            {
                Description = Text(e, "descriptions"), Born = Values(e, "P569").Select(Year).FirstOrDefault(y => y != null), Died = Values(e, "P570").Select(Year).FirstOrDefault(y => y != null), Url = UrlFor(id),
                Portrait = Values(e, "P18").FirstOrDefault() is { } file ? $"https://commons.wikimedia.org/wiki/Special:FilePath/{EscapeDataString(file)}?width=200" : null,
                OtherIds = Values(e, "P648").FirstOrDefault(v => v.EndsWith('A')) is { } ol ? new Dictionary<string, string> { ["openlibrary"] = ol } : new Dictionary<string, string>(),
            };
        }).ToList();
    }

    /// <summary>
    /// Somebody by name, only when it is certainly that person: the author of one of the books that are here, or the only writer of that name with an
    /// article in Wikipedia. The portrait comes from Wikimedia Commons, with its photographer and its licence.
    /// </summary>
    public async Task<PersonInfo?> FindPersonAsync(PersonQuery q, CancellationToken ct)
    {
        var id = q.Ids?.GetValueOrDefault(Key);
        if (id == null)
        {
            var name = q.Name.Replace("\"", " ").Trim();
            if (name.Length < 4 || !name.Contains(' ') && q.Role is "narrator" or "host" or "guest") return null;
            if (q.Role is "host" or "guest") { if ((id = await KnownForAsync(name, q.About ?? "", ct)) == null) return null; }
            else {
            var jobs = string.Join('|', (q.Role == "narrator" ? Readers : Writers).Split('|').Select(j => "P106=" + j));
            var ids = await FindAsync($"inlabel:\"{name}\" haswbstatement:P31=Q5 haswbstatement:{jobs}", 8, ct);
            if (ids.Count == 0) return null;
            var people = await EntitiesAsync(ids, "labels|aliases|descriptions|sitelinks", ct);
            var same = ids.Where(people.ContainsKey).Where(i => Aliases(people[i]).Any(a => NameParser.Normalize(a) == NameParser.Normalize(name))).ToList();
            if (q.Role != "narrator" && same.Count > 0)
                foreach (var title in q.Titles.Where(t => t.Length > 2).Take(3))
                    if ((id = same.Count == 0 ? null : await AuthorOfAsync(same, title, ct)) != null) break;
            if (id == null)
            {
                // Nothing proves it: the only one of that name, and known enough to have an article.
                if (same.Count != 1 || Languages.All(l => Str(people[same[0]], "sitelinks", $"{l}wiki", "title") == null)) return null;
                if (q.Role == "narrator" && !Regex.IsMatch(string.Join(' ', Arr2(people[same[0]], "descriptions")), @"narrat|voice|voix|stimme|synchron|audiobook|livre audio", RegexOptions.IgnoreCase)) return null;
                id = same[0];
            }
            }
        }
        if (!Regex.IsMatch(id, @"^Q\d+$") || (await EntitiesAsync([id], "labels|descriptions|claims|sitelinks", ct)).GetValueOrDefault(id) is not { ValueKind: JsonValueKind.Object } e) return null;
        var (text, credit, page) = await ArticleAsync(e, ct);
        var others = new Dictionary<string, string>();
        if (Values(e, "P648").FirstOrDefault(v => v.EndsWith('A')) is { } ol) others["openlibrary"] = ol;
        return new PersonInfo(Key, id, Text(e, "labels") ?? q.Name)
        {
            Summary = text ?? (Text(e, "descriptions") is { } d ? char.ToUpper(d[0]) + d[1..] + "." : null), SummaryCredit = credit ?? "Wikidata", SummaryUrl = page ?? UrlFor(id), Url = UrlFor(id), OtherIds = others,
            Born = Values(e, "P569").Select(Year).FirstOrDefault(y => y != null), Died = Values(e, "P570").Select(Year).FirstOrDefault(y => y != null),
            Portrait = Values(e, "P18").FirstOrDefault() is { } file ? await commons.FileAsync(file, ImageKind.Portrait, 960, null, ct) : null,
        };
    }

    /// <summary>
    /// The host or the guest of a podcast can be anybody: a boxer, a physicist. It is the person of that name with an article whose description has a
    /// word in common with what the show says of them ("comedian", "neuroscientist"), when there is only one.
    /// </summary>
    private async Task<string?> KnownForAsync(string name, string about, CancellationToken ct)
    {
        var ids = await FindAsync($"inlabel:\"{name}\" haswbstatement:P31=Q5", 10, ct);
        if (ids.Count == 0) return null;
        var people = await EntitiesAsync(ids, "labels|aliases|descriptions|sitelinks", ct);
        var said = Words(about.Replace(name, " ", StringComparison.OrdinalIgnoreCase)).ToHashSet();
        var fit = ids.Where(people.ContainsKey).Where(i => Aliases(people[i]).Any(a => NameParser.Normalize(a) == NameParser.Normalize(name)) && Languages.Any(l => Str(people[i], "sitelinks", $"{l}wiki", "title") != null))
            .Where(i => Arr2(people[i], "descriptions").SelectMany(Words).Any(said.Contains)).ToList();
        return fit.Count == 1 ? fit[0] : null;
        // "comedian" and "comedians", "journaliste" and "journalistes" are one word.
        static IEnumerable<string> Words(string s) => NameParser.Normalize(s).Split(' ').Where(w => w.Length > 4 && w is not ("american" or "british" or "canadian" or "french" or "english" or "former" or "people" or "person" or "known" or "professional" or "world")).Select(w => w.TrimEnd('s'));
    }

    private static IEnumerable<string> Arr2(JsonElement e, string what) => e.TryGetProperty(what, out var all) && all.ValueKind == JsonValueKind.Object ? all.EnumerateObject().Select(x => Str(x.Value, "value")).OfType<string>() : [];

    /// <summary>Which of these people wrote a book of that title.</summary>
    private async Task<string?> AuthorOfAsync(List<string> people, string title, CancellationToken ct)
    {
        var books = await FindAsync($"inlabel:\"{title.Replace("\"", " ")}\" haswbstatement:{string.Join('|', people.Select(p => "P50=" + p))}", 3, ct);
        if (books.Count == 0) return null;
        var found = await EntitiesAsync(books, "claims", ct);
        return found.Values.SelectMany(b => Values(b, "P50")).FirstOrDefault(people.Contains);
    }

    /// <summary>The beginning of the article, its credit as the licence asks for it, and its address.</summary>
    private async Task<(string? Text, string? Credit, string? Page)> ArticleAsync(JsonElement e, CancellationToken ct)
    {
        foreach (var lang in Languages)
        {
            if (Str(e, "sitelinks", $"{lang}wiki", "title") is not { } page) continue;
            var doc = await GetJsonAsync($"{Services.Wikipedia(lang)}/api/rest_v1/page/summary/{EscapeDataString(page.Replace(' ', '_'))}", ct);
            if (doc != null && Str(doc.RootElement, "type") != "disambiguation" && Str(doc.RootElement, "extract") is { Length: > 60 } text) return (text.Trim(), "Wikipedia (CC BY-SA 4.0)", $"https://{lang}.wikipedia.org/wiki/{EscapeDataString(page.Replace(' ', '_'))}");
        }
        return default;
    }

    /// <summary>The films and series made from this book, or from the series of books it belongs to.</summary>
    public async Task<List<Adaptation>> AdaptationsAsync(string id, CancellationToken ct)
    {
        if (!Regex.IsMatch(id, @"^Q\d+$")) return [];
        var from = new List<string> { id };
        if ((await EntitiesAsync([id], "claims", ct)).GetValueOrDefault(id) is { ValueKind: JsonValueKind.Object } e) from.AddRange(Values(e, "P179").Take(2));
        var ids = await FindAsync($"haswbstatement:{string.Join('|', from.Select(f => $"P144={f}"))}", 25, ct);
        if (ids.Count == 0) return [];
        var all = await EntitiesAsync(ids, "labels|claims", ct);
        return ids.Where(all.ContainsKey).Select(x => new Adaptation(x, Values(all[x], "P345").FirstOrDefault(v => v.StartsWith("tt")) ?? "", Text(all[x], "labels"))).Where(a => a.Imdb != "").ToList();
    }
}

// ============================================================================ Inventaire (books)

/// <summary>Inventaire: a community database of books, on top of Wikidata, whose entries anybody can correct (CC0).</summary>
public class InventaireProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<InventaireProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(400)), IMetadataProvider, IPersonSearch, IBookSeriesProvider
{
    public string Key => "inventaire";
    protected override TimeSpan Keep => TimeSpan.FromDays(14);
    public string Name => "Inventaire";
    public string IdLabel => "Inventaire id (wd:Q…, inv:…)";
    public override string Description => "Base communautaire et libre de livres, que chacun peut compléter : éditions, ISBN, auteurs, genres et couvertures. Sans clé.";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Book, MediaKind.Audiobook, MediaKind.Comic };
    public string? UrlFor(string id) => $"https://inventaire.io/entity/{id}";
    private string Lang => Language.Split('-')[0];

    private string? Text(JsonElement e, string what)
    {
        if (!e.TryGetProperty(what, out var all) || all.ValueKind != JsonValueKind.Object) return null;
        return Str(all, Lang) ?? Str(all, "en") ?? Str(all, "fromclaims") ?? all.EnumerateObject().Select(x => x.Value.ValueKind == JsonValueKind.String ? x.Value.GetString() : null).FirstOrDefault(x => x != null);
    }

    private static string? Picture(string? path) => path is not { Length: > 0 } ? null : path.StartsWith("http") ? path : Services.Inventaire + (path.StartsWith('/') ? path : "/img/entities/" + path);

    /// <summary>Claims are lists of texts, or of objects with a value.</summary>
    private static IEnumerable<string> Claims(JsonElement e, string property) =>
        Arr(e, "claims", property).Select(c => c.ValueKind == JsonValueKind.String ? c.GetString() : Str(c, "value")).OfType<string>();

    private async Task<Dictionary<string, JsonElement>> ByUriAsync(IEnumerable<string> uris, CancellationToken ct, string relatives = "")
    {
        var list = uris.Distinct().Take(30).ToList();
        if (list.Count == 0) return [];
        var doc = await GetJsonAsync($"{Services.Inventaire}/api/entities?action=by-uris&uris={EscapeDataString(string.Join('|', list))}{relatives}", ct);
        return doc != null && doc.RootElement.TryGetProperty("entities", out var all) && all.ValueKind == JsonValueKind.Object
            ? all.EnumerateObject().ToDictionary(x => x.Name, x => x.Value.Clone()) : [];
    }

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (q.Isbn != null)
        {
            // An edition: the work it is an edition of is what we look for.
            var found = await ByUriAsync([$"isbn:{q.Isbn.Replace("-", "")}"], ct);
            return found.Values.SelectMany(e => Claims(e, "wdt:P629").Take(1).Select(work => new MetadataCandidate(Key, work, Claims(e, "wdt:P1476").FirstOrDefault() ?? q.Title, null, null,
                Picture(Str(e, "image", "url")), null, UrlFor(work), 1))).ToList();
        }
        var doc = await GetJsonAsync($"{Services.Inventaire}/api/search?types=works&limit=8&lang={Lang}&search={EscapeDataString(q.Author != null ? $"{q.Title} {q.Author}" : q.Title)}", ct);
        if (doc == null) return [];
        var hits = Arr(doc.RootElement, "results").Where(r => Str(r, "uri") != null).ToList();
        var works = await ByUriAsync(hits.Select(r => Str(r, "uri")!), ct);
        var people = await ByUriAsync(works.Values.SelectMany(w => Claims(w, "wdt:P50").Take(2)), ct);
        return hits.Select(r =>
        {
            var uri = Str(r, "uri")!; var title = Str(r, "label") ?? "?";
            var work = works.GetValueOrDefault(uri);
            var authors = work.ValueKind == JsonValueKind.Object ? string.Join(", ", Claims(work, "wdt:P50").Take(2).Select(a => people.TryGetValue(a, out var p) ? Text(p, "labels") : null).OfType<string>()) : "";
            var others = work.ValueKind == JsonValueKind.Object && work.TryGetProperty("labels", out var l) && l.ValueKind == JsonValueKind.Object ? l.EnumerateObject().Select(x => x.Value.GetString() ?? "") : [];
            return new MetadataCandidate(Key, uri, title, null, authors is { Length: > 0 } ? authors : null, Picture(Str(r, "image")), Str(r, "description"), UrlFor(uri), Score(q with { Year = null }, title, null, others));
        }).ToList();
    }

    /// <summary>The names an entry has, in every language: a series is looked for in one and written in another.</summary>
    private static IEnumerable<string> Labels(JsonElement e)
    {
        if (e.TryGetProperty("labels", out var l) && l.ValueKind == JsonValueKind.Object) foreach (var x in l.EnumerateObject()) if (x.Value.ValueKind == JsonValueKind.String) yield return x.Value.GetString()!;
        if (e.TryGetProperty("aliases", out var a) && a.ValueKind == JsonValueKind.Object) foreach (var x in a.EnumerateObject()) foreach (var y in Arr(x.Value)) if (y.ValueKind == JsonValueKind.String) yield return y.GetString()!;
    }

    /// <summary>Series of books, by their name; and those of the author, for a shelf that has a name of its own.</summary>
    public async Task<IReadOnlyList<MetadataCandidate>> SearchSeriesAsync(MetadataQuery q, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"{Services.Inventaire}/api/search?types=series&limit=8&lang={Lang}&search={EscapeDataString(q.Title)}", ct);
        var hits = doc == null ? [] : Arr(doc.RootElement, "results").Where(r => Str(r, "uri") != null && Str(r, "type") == "serie").ToDictionary(r => Str(r, "uri")!, r => r);
        var theirs = new List<string>();
        if (q.Author != null && await GetJsonAsync($"{Services.Inventaire}/api/search?types=humans&limit=3&lang={Lang}&search={EscapeDataString(q.Author)}", ct) is { } who
            && Arr(who.RootElement, "results").FirstOrDefault(r => NameParser.Normalize(Str(r, "label")) == NameParser.Normalize(q.Author)) is { ValueKind: JsonValueKind.Object } author
            && await GetJsonAsync($"{Services.Inventaire}/api/entities?action=author-works&uri={EscapeDataString(Str(author, "uri")!)}", ct) is { } works)
            theirs = Arr(works.RootElement, "series").Select(x => Str(x, "uri")).OfType<string>().Take(15).ToList();
        var entries = await ByUriAsync(hits.Keys.Concat(theirs), ct);
        var people = await ByUriAsync(entries.Values.SelectMany(w => Claims(w, "wdt:P50").Take(2)), ct);
        var pictures = await PicturesAsync(entries.Keys.Where(k => !hits.ContainsKey(k)), ct);
        return entries.Select(e =>
        {
            var authors = string.Join(", ", Claims(e.Value, "wdt:P50").Take(2).Select(a => people.TryGetValue(a, out var p) ? Text(p, "labels") : null).OfType<string>());
            if (authors.Length == 0 && theirs.Contains(e.Key)) authors = q.Author!;
            var score = MetadataService.SagaScore(q, Labels(e.Value));
            // Another series of the same author: worth showing, never taken without asking.
            if (theirs.Contains(e.Key)) score = Math.Max(score, .4);
            else if (q.Author != null && authors.Length > 0 && MetadataService.SamePerson(authors, q.Author) == false) score *= .6;
            return new MetadataCandidate(Key, e.Key, Text(e.Value, "labels") ?? "?", Claims(e.Value, "wdt:P577").Select(YearOf).FirstOrDefault(), authors is { Length: > 0 } ? authors : null,
                hits.TryGetValue(e.Key, out var h) ? Picture(Str(h, "image")) : pictures.GetValueOrDefault(e.Key)?.FirstOrDefault(), Text(e.Value, "descriptions"), UrlFor(e.Key), Math.Round(score, 3));
        }).Where(c => c.Score >= .4).ToList();
    }

    /// <summary>The covers of the books of a series, those in the right language first.</summary>
    private async Task<Dictionary<string, List<string>>> PicturesAsync(IEnumerable<string> uris, CancellationToken ct)
    {
        var list = uris.Take(15).ToList();
        if (list.Count == 0 || await GetJsonAsync($"{Services.Inventaire}/api/entities?action=images&uris={EscapeDataString(string.Join('|', list))}", ct) is not { } doc || !doc.RootElement.TryGetProperty("images", out var all) || all.ValueKind != JsonValueKind.Object) return [];
        return all.EnumerateObject().Where(x => x.Value.ValueKind == JsonValueKind.Object).ToDictionary(x => x.Name, x => x.Value.EnumerateObject().Where(l => l.Value.ValueKind == JsonValueKind.Array).OrderBy(l => l.Name == Lang ? 0 : l.Name == "en" ? 1 : 2)
            .SelectMany(l => Arr(l.Value)).Where(p => p.ValueKind == JsonValueKind.String).Select(p => Picture(p.GetString())).OfType<string>().Distinct().Take(12).ToList());
    }

    public async Task<BookSeriesResult?> GetSeriesAsync(string id, CancellationToken ct)
    {
        var uri = Regex.IsMatch(id, @"^Q\d+$") ? $"wd:{id}" : id;
        if ((await ByUriAsync([uri], ct)).Values.FirstOrDefault() is not { ValueKind: JsonValueKind.Object } self || Str(self, "type") != "serie" || await GetAsync(uri, ct) is not { } entry) return null;
        var parts = await GetJsonAsync($"{Services.Inventaire}/api/entities?action=serie-parts&uri={EscapeDataString(entry.ExternalId)}", ct) is { } doc ? Arr(doc.RootElement, "parts").Where(p => Str(p, "uri") != null).Take(90).ToList() : [];
        var books = new Dictionary<string, JsonElement>();
        foreach (var some in parts.Select(p => Str(p, "uri")!).Chunk(30)) foreach (var (k, v) in await ByUriAsync(some, ct)) books[k] = v;
        var volumes = parts.Where(p => Str(p, "type") != "serie" && books.ContainsKey(Str(p, "uri")!)).Select(p => (P: p, B: books[Str(p, "uri")!])).Where(x => Text(x.B, "labels") != null)
            .Select(x => new SeriesVolume(Text(x.B, "labels")!, Read.Number(Str(x.P, "ordinal")), YearOf(Str(x.P, "date")), Str(x.P, "uri")) { OtherTitles = Labels(x.B).Distinct().Take(100).ToList() })
            .OrderBy(v => v.Number ?? 999).ThenBy(v => v.Year ?? 9999).ToList();
        var covers = (await PicturesAsync([entry.ExternalId], ct)).Values.FirstOrDefault() ?? [];
        return new BookSeriesResult(entry with
        {
            Year = entry.Year ?? volumes.Select(v => v.Year).Where(y => y != null).Min(), TotalVolumes = volumes.Count > 0 ? volumes.Count : null,
            // What it has of a series itself is most often a photograph of the books on a shelf.
            Images = [.. covers.Select(u => new RemoteImage(u) { Page = UrlFor(entry.ExternalId) }), .. entry.Images],
        }, volumes);
    }

    public async Task<IReadOnlyList<PersonCandidate>> SearchPeopleAsync(string name, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"{Services.Inventaire}/api/search?types=humans&limit=10&lang={Lang}&search={EscapeDataString(name)}", ct);
        return doc == null ? [] : Arr(doc.RootElement, "results").Where(r => Str(r, "uri") != null && Str(r, "label") != null).Select(r =>
        {
            var uri = Str(r, "uri")!;
            return new PersonCandidate(Key, uri, Str(r, "label")!)
            {
                Description = Str(r, "description"), Portrait = Picture(Str(r, "image")), Url = UrlFor(uri),
                OtherIds = uri.StartsWith("wd:") ? new Dictionary<string, string> { ["wikidata"] = uri[3..] } : new Dictionary<string, string>(),
            };
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        var uri = Regex.IsMatch(id, @"^Q\d+$") ? $"wd:{id}" : id;
        if (!Regex.IsMatch(uri, @"^(wd|inv|isbn):[A-Za-z0-9]+$")) return null;
        var found = await ByUriAsync([uri], ct);
        var w = found.GetValueOrDefault(uri) is { ValueKind: JsonValueKind.Object } direct ? direct : found.Values.FirstOrDefault();
        if (w.ValueKind != JsonValueKind.Object) return null;
        var names = await ByUriAsync(new[] { "wdt:P50", "wdt:P110", "wdt:P136", "wdt:P179" }.SelectMany(p => Claims(w, p).Take(5)), ct);
        List<string> Named(string p) => Claims(w, p).Take(5).Select(v => names.TryGetValue(v, out var n) ? Text(n, "labels") : null).OfType<string>().ToList();

        // Texts of the libraries and encyclopaedias it is linked to, in the right language when there is one.
        var texts = await GetJsonAsync($"{Services.Inventaire}/api/data?action=summaries&uri={EscapeDataString(uri)}&langs={Lang}|en", ct);
        var summary = texts == null ? null : Arr(texts.RootElement, "summaries").Where(s => Str(s, "text") is { Length: > 60 })
            .OrderBy(s => Str(s, "lang") == Lang ? 0 : 1).Select(s => $"{Plain(Str(s, "text"))}{(Str(s, "name") is { } from ? $"\n\n{from}" : "")}").FirstOrDefault();
        // Of an article it gives only the title, and its beginning at another address.
        foreach (var s in texts == null || summary != null ? [] : Arr(texts.RootElement, "summaries").Where(s => Str(s, "sitelink", "title") != null).OrderBy(s => Str(s, "lang") == Lang ? 0 : 1).Take(2))
            if (await GetJsonAsync($"{Services.Inventaire}/api/data/wp-extract?lang={Str(s, "sitelink", "lang")}&title={EscapeDataString(Str(s, "sitelink", "title")!)}", ct) is { } doc && Str(doc.RootElement, "extract") is { Length: > 60 } text) { summary = $"{text.Trim()}\n\nWikipedia (CC BY-SA)"; break; }

        var others = new Dictionary<string, string>();
        if (uri.StartsWith("wd:")) others["wikidata"] = uri[3..];
        foreach (var (p, key) in new[] { ("wdt:P648", "openlibrary"), ("wdt:P8383", "goodreads"), ("wdt:P1085", "librarything"), ("wdt:P1274", "isfdb"), ("wdt:P3631", "babelio"), ("wdt:P268", "bnf") })
            if (Claims(w, p).FirstOrDefault() is { } v && (key != "openlibrary" || v.EndsWith('W'))) others[key] = v;
        return new MetadataResult
        {
            Provider = Key, ExternalId = uri, Url = UrlFor(uri), Title = Text(w, "labels"), Summary = summary, Authors = Named("wdt:P50"), Artists = Named("wdt:P110"), Genres = Named("wdt:P136").Select(g => char.ToUpperInvariant(g[0]) + g[1..]).ToList(),
            Year = YearOf(Claims(w, "wdt:P577").FirstOrDefault()), Images = Picture(Str(w, "image", "url")) is { } image ? [new RemoteImage(image) { Page = Str(w, "image", "credits", "url") ?? UrlFor(uri), Author = Str(w, "image", "credits", "text") }] : [], OtherIds = others,
            InSeries = Named("wdt:P179").Take(1).Select(n => new SeriesPlace(n, Read.Number(Claims(w, "wdt:P1545").FirstOrDefault()))).ToList(),
        };
    }
}

// ============================================================================ AudioSilo Meta (audiobooks)

/// <summary>
/// AudioSilo Meta: a community database of audiobooks, with their narrators, their recordings and their ids elsewhere. The facts are CC0. An
/// ISBN or an ASIN finds the recording itself: "work#recording" is that one, "work" lets the length and the reader of the file decide.
/// </summary>
public class AudioSiloProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<AudioSiloProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(400)), IMetadataProvider, IEditionProvider
{
    public string Key => "audiosilo";
    public string Name => "AudioSilo Meta";
    public string IdLabel => "AudioSilo id";
    public override string Description => "Base communautaire de livres audio : narrateurs, éditions, durées, séries, ISBN et ASIN. Sans clé.";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Audiobook };
    protected override TimeSpan Keep => TimeSpan.FromDays(14);
    public string? UrlFor(string id) => $"https://meta.audiosilo.app/works/{id.Split('#')[0]}";

    private static string? Names(JsonElement e, string list) => string.Join(", ", Arr(e, list).Select(a => Str(a, "name")).OfType<string>()) is { Length: > 0 } a ? a : null;

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        var asin = q.Ids?.GetValueOrDefault("audible");
        foreach (var number in new[] { Isbn.IsAsin(asin) ? $"asin={asin}" : null, q.Isbn != null ? $"isbn={q.Isbn}" : null }.OfType<string>())
            if (await GetJsonAsync($"{Services.AudioSilo}/api/v1/lookup?{number}", ct) is { } exact && Str(exact.RootElement, "work", "id") is { } work)
            {
                var w = exact.RootElement.GetProperty("work");
                return [new MetadataCandidate(Key, Str(exact.RootElement, "recording_id") is { } rec ? $"{work}#{rec}" : work, Str(w, "title") ?? q.Title, null, Names(w, "authors"), Str(w, "cover_url"), null, UrlFor(work), 1)];
            }
        if (q.Isbn != null) return [];
        var doc = await GetJsonAsync($"{Services.AudioSilo}/api/v1/works/search?q={EscapeDataString(q.Title)}&limit=10", ct);
        return doc == null ? [] : Arr(doc.RootElement, "results").Where(r => Str(r, "id") != null).Select(r =>
        {
            var title = Str(r, "title") ?? "?";
            return new MetadataCandidate(Key, Str(r, "id")!, title, null, Names(r, "authors"), Str(r, "cover_url"), null, UrlFor(Str(r, "id")!), Score(q with { Year = null }, title, null));
        }).ToList();
    }

    private static bool Abridged(JsonElement r) => Str(r, "abridgement") == "abridged" || (r.TryGetProperty("abridged", out var a) && a.ValueKind == JsonValueKind.True);
    private static List<string> Readers(JsonElement r) => Arr(r, "narrators").Select(a => Str(a, "name")).OfType<string>().ToList();

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        var parts = id.Split('#');
        var doc = await GetJsonAsync($"{Services.AudioSilo}/api/v1/works/{EscapeDataString(parts[0])}", ct);
        if (doc == null) return null;
        var w = doc.RootElement;
        var recordings = Arr(w, "recordings").ToList();
        var best = parts.Length > 1 ? recordings.FirstOrDefault(r => Str(r, "id") == parts[1]) : default;
        if (best.ValueKind != JsonValueKind.Object) best = MetadataContext.Best(recordings, r => (Int(r, "runtime_min") ?? 0) * 60.0, Readers, Abridged, r => Str(r, "cover_url") != null) ?? default;
        var known = best.ValueKind == JsonValueKind.Object;
        var others = new Dictionary<string, string>();
        if (Str(w, "xref", "wikidata") is { } wd) others["wikidata"] = wd;
        if (Str(w, "xref", "openlibrary") is { } ol && ol.EndsWith('W')) others["openlibrary"] = ol;
        if (known && Arr(best, "isbn").Select(x => Isbn.Clean(x.GetString())).FirstOrDefault(x => x != null) is { } isbn) others["isbn"] = isbn;
        if (known && Arr(best, "asin").Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() : Str(x, "asin") ?? Str(x, "value")).FirstOrDefault(Isbn.IsAsin) is { } asin) others["audible"] = asin;
        var text = Plain(Str(w, "description")) ?? (Plain(Str(w, "community_description", "text")) is { } community ? $"{community}\n\nAudioSilo Meta (CC BY-SA)" : null);
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = UrlFor(id), Title = Str(w, "subtitle") is { Length: > 0 } sub ? $"{Str(w, "title")} : {sub}" : Str(w, "title"), Summary = text,
            Authors = Arr(w, "authors").Select(a => Str(a, "name")).OfType<string>().ToList(), Narrators = known ? Readers(best) : [],
            Genres = GenreNames.FromSlugs(Arr(w, "genres").Select(g => g.GetString()).OfType<string>()), Language = Str(w, "language"), Year = YearOf(Str(w, "first_published")),
            Publisher = known ? Str(best, "publisher") : null, OtherIds = others,
            InSeries = Arr(w, "series").Where(s => Str(s, "name") != null).Select(s => new SeriesPlace(Str(s, "name")!, Read.Number(Str(s, "position")), Str(s, "id"))).ToList(),
            Images = known && Str(best, "cover_url") is { } cover ? [new RemoteImage(cover, ImageKind.AudiobookCover) { Page = UrlFor(id) }] : [],
        };
    }

    public async Task<IReadOnlyList<EditionInfo>> GetEditionsAsync(string id, CancellationToken ct) =>
        await GetJsonAsync($"{Services.AudioSilo}/api/v1/works/{EscapeDataString(id.Split('#')[0])}", ct) is not { } doc ? [] : Arr(doc.RootElement, "recordings").Take(40).Select(r => new EditionInfo("audiobook")
        {
            ExternalId = Str(r, "id"), Title = Str(doc.RootElement, "title"), Isbn = Arr(r, "isbn").Select(x => Isbn.Clean(x.GetString())).FirstOrDefault(x => x != null), Asin = Arr(r, "asin").Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() : Str(x, "asin") ?? Str(x, "value")).FirstOrDefault(Isbn.IsAsin),
            Publisher = Str(r, "publisher"), Language = Str(r, "language"), Year = YearOf(Str(r, "release_date")), Duration = Int(r, "runtime_min") * 60.0, Abridged = Abridged(r), Narrators = Readers(r), Url = UrlFor(id),
        }).ToList();
}

// ============================================================================ MusicBrainz (audiobooks)

/// <summary>MusicBrainz and its Cover Art Archive: audiobooks and radio plays published on disc or online, by everybody.</summary>
public partial class MusicBrainzProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<MusicBrainzProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(1100)), IMetadataProvider
{
    public string Key => "musicbrainz";
    protected override (string Title, string Author)? Sample => ("The Hobbit", "J. R. R. Tolkien");
    protected override TimeSpan Keep => TimeSpan.FromDays(14);
    public string Name => "MusicBrainz";
    public string IdLabel => "MusicBrainz release id";
    public override string Description => "Livres audio et pièces radiophoniques, base communautaire et libre, avec les pochettes de Cover Art Archive. Sans clé.";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Audiobook };
    public string? UrlFor(string id) => $"https://musicbrainz.org/release/{id}";

    [GeneratedRegex(@"[+\-&|!(){}\[\]^""~*?:\\/]")] private static partial Regex Special();
    private static string Term(string s) => $"\"{Special().Replace(s.Trim(), @"\$0")}\"";
    private static string Credit(JsonElement r) => string.Concat(Arr(r, "artist-credit").Select(a => (Str(a, "name") ?? Str(a, "artist", "name")) + (Str(a, "joinphrase") ?? ""))).Trim();

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (q.Isbn != null) return [];
        var query = $"secondarytype:audiobook AND release:{Term(q.Title)}" + (q.Author != null ? $" AND artist:{Term(q.Author)}" : "");
        var doc = await GetJsonAsync($"{Services.MusicBrainz}/ws/2/release/?fmt=json&limit=8&query={EscapeDataString(query)}", ct);
        return doc == null ? [] : Arr(doc.RootElement, "releases").Where(r => Str(r, "id") != null).Select(r =>
        {
            var title = Str(r, "title") ?? "?"; var id = Str(r, "id")!; var year = YearOf(Str(r, "date"));
            return new MetadataCandidate(Key, id, title, year, Credit(r) is { Length: > 0 } c ? c : null, $"{Services.CoverArt}/release/{id}/front-500", null, UrlFor(id), Score(q, title, year));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        if (!Guid.TryParse(id, out _)) return null;
        var doc = await GetJsonAsync($"{Services.MusicBrainz}/ws/2/release/{id}?fmt=json&inc=artist-credits+labels+release-groups+genres+artist-rels", ct);
        if (doc == null) return null;
        var r = doc.RootElement;
        var readers = Arr(r, "relations").Where(x => Str(x, "type") == "vocal" && Arr(x, "attributes").Any(a => a.GetString() == "spoken vocals")).Select(x => Str(x, "artist", "name")).OfType<string>().Distinct().ToList();
        // "Terry Pratchett read by Stephen Briggs": the credit names both.
        var parts = ReadBy().Split(Credit(r), 2);
        if (readers.Count == 0 && parts.Length == 2) readers = parts[1].Split([',', '&'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var front = r.TryGetProperty("cover-art-archive", out var art) && art.TryGetProperty("front", out var f) && f.ValueKind == JsonValueKind.True;
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = UrlFor(id), Title = Str(r, "title"), Authors = parts[0].Split([',', '&', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(), Narrators = readers,
            Genres = Arr(r, "genres").Concat(Arr(r, "release-group", "genres")).Select(g => Str(g, "name")).OfType<string>().Where(g => g is not ("audiobook" or "spoken word" or "non-music")).Distinct().Take(4).ToList(),
            Publisher = Arr(r, "label-info").Select(l => Str(l, "label", "name")).FirstOrDefault(l => l != null), Language = Str(r, "text-representation", "language"), Year = YearOf(Str(r, "release-group", "first-release-date") ?? Str(r, "date")),
            Images = front ? [new RemoteImage($"{Services.CoverArt}/release/{id}/front-1200", ImageKind.AudiobookCover) { Page = UrlFor(id) }] : [],
        };
    }

    [GeneratedRegex(@"\s*[,;(]?\s*(?:read by|gelesen von|lu par|narrated by|sprecher:?)\s*", RegexOptions.IgnoreCase)] private static partial Regex ReadBy();
}

// ============================================================================ LibriVox (audiobooks of the public domain)

public class LibriVoxProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<LibriVoxProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(600)), IMetadataProvider
{
    public string Key => "librivox";
    protected override (string Title, string Author)? Sample => ("Dracula", "Bram Stoker");
    protected override TimeSpan Keep => TimeSpan.FromDays(14);
    public string Name => "LibriVox";
    public string IdLabel => "LibriVox id";
    public override string Description => "Livres audio du domaine public, lus par des bénévoles : résumés, lecteurs, genres et pochettes. Sans clé.";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Audiobook };
    private const string All = "format=json&extended=1&coverart=1";

    private static string Author(JsonElement b) => string.Join(", ", Arr(b, "authors").Select(a => $"{Str(a, "first_name")} {Str(a, "last_name")}".Trim()).Where(a => a.Length > 0));

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (q.Isbn != null) return [];
        // Their titles put the article at the end or leave it out: the beginning of the title without it finds both.
        var title = Regex.Replace(q.Title, @"^(the|an?|les?|la|l'|der|die|das|el|los|las|il|lo|i)\s+", "", RegexOptions.IgnoreCase).Trim();
        var doc = await GetJsonAsync($"{Services.LibriVox}/api/feed/audiobooks?{All}&limit=15&title={EscapeDataString("^" + title)}", ct);
        return doc == null ? [] : Arr(doc.RootElement, "books").Where(b => Str(b, "id") != null).Select(b =>
        {
            var name = Str(b, "title") ?? "?"; var plain = Regex.Replace(name, @"\s*\((?:version \d+|abridged|dramatic reading)\)", "", RegexOptions.IgnoreCase);
            return new MetadataCandidate(Key, Str(b, "id")!, name, null, Author(b) is { Length: > 0 } a ? a : null, Str(b, "coverart_thumbnail") is { Length: > 0 } thumb ? thumb : null, Plain(Str(b, "description")), Str(b, "url_librivox"),
                Math.Max(Score(q with { Year = null }, plain, null), Score(q with { Year = null, Title = title }, plain, null)));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        var doc = await GetJsonAsync($"{Services.LibriVox}/api/feed/audiobooks?{All}&id={EscapeDataString(id)}", ct);
        var b = doc == null ? default : Arr(doc.RootElement, "books").FirstOrDefault();
        if (b.ValueKind != JsonValueKind.Object) return null;
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = Str(b, "url_librivox"), Title = Str(b, "title"), Summary = Plain(Str(b, "description")), Authors = Author(b) is { Length: > 0 } a ? a.Split(", ") : [],
            Narrators = Arr(b, "sections").SelectMany(s => Arr(s, "readers")).Select(r => Str(r, "display_name")).OfType<string>().GroupBy(r => r).OrderByDescending(g => g.Count()).Take(6).Select(g => g.Key).ToList(),
            Genres = Arr(b, "genres").Select(g => Str(g, "name")).OfType<string>().Take(6).ToList(), Language = Str(b, "language"), Year = Int(b, "copyright_year") is > 0 and var y ? y : null, Publisher = "LibriVox",
            Images = Str(b, "coverart_jpg") is { Length: > 0 } cover ? [new RemoteImage(cover, ImageKind.AudiobookCover) { License = "Public domain (USA)", LicenseUrl = "https://wiki.librivox.org/index.php/Copyright_and_Public_Domain", Page = Str(b, "url_librivox") }] : [],
        };
    }
}

// ============================================================================ Podchaser (podcasts)

/// <summary>Podchaser: the community database of podcasts, their hosts, their guests and what listeners think of them.</summary>
public class PodchaserProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<PodchaserProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(500)), IMetadataProvider
{
    public string Key => "podchaser";
    public string Name => "Podchaser";
    public string IdLabel => "Podchaser id";
    public override string Description => "La base communautaire des podcasts : résumés, catégories, notes des auditeurs et images. Clé et secret gratuits.";
    public override string? SignupUrl => "https://www.podchaser.com/api";
    public override KeyNeed KeyNeed => KeyNeed.Required;
    public override IReadOnlyList<string> SettingKeys => ["podchaser.key", "podchaser.secret"];
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Setting("podchaser.key")) && !string.IsNullOrWhiteSpace(Setting("podchaser.secret"));
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind> { MediaKind.Podcast };

    private const string Fields = "id title description imageUrl webUrl rssUrl language startDate ratingAverage ratingCount applePodcastsId categories { title } author { name }";
    private string? _token; private string? _for; private DateTime _until;
    private int? _points; private DateTime _heard;

    /// <summary>What a free account may still ask this month. After a day without news it is asked again: the month may be a new one.</summary>
    public int? Points => _heard > DateTime.UtcNow.AddDays(-1) ? _points : null;
    protected override void Heard(HttpResponseMessage answer)
    {
        if (answer.Headers.TryGetValues("X-Podchaser-Points-Remaining", out var said) && int.TryParse(said.FirstOrDefault(), out var left)) (_points, _heard) = (left, DateTime.UtcNow);
    }

    /// <summary>Which key is written in the settings, without showing it.</summary>
    public int Written => HashCode.Combine(Setting("podchaser.key")?.Trim(), Setting("podchaser.secret")?.Trim());
    public async Task<bool> OpensAsync(CancellationToken ct) => await SignInAsync(ct) != null;

    /// <summary>What the listeners of a show think of it and of its episodes, out of ten.</summary>
    public sealed record Votes(string Id, double? Average, List<(string? Guid, string Title, double Average)> Episodes);

    /// <summary>
    /// By its number at Apple, which a feed and this place both know. The episodes that people rated come first, a hundred at a time: about four points
    /// each, of the 25,000 that a free account has every month. Some are left for the other questions.
    /// </summary>
    public async Task<Votes?> VotesAsync(string id, bool apple, CancellationToken ct)
    {
        Votes? all = null; var seen = new HashSet<string>();
        for (var page = 0; page < 10; page++)
        {
            if (await SignInAsync(ct) is not { } headers) { MetadataContext.Miss(); return all; }
            var some = page > 0 || Points is null or > 3000;
            var doc = await GetJsonAsync($"{Services.Podchaser}/graphql", ct, Body("query($id: String!, $type: PodcastIdentifierType!" + (some ? ", $page: Int!" : "") + ") { podcast(identifier: { id: $id, type: $type }) { id ratingAverage ratingCount"
                + (some ? " episodes(first: 100, page: $page, sort: { sortBy: RATING, direction: DESCENDING }) { data { guid title ratingAverage ratingCount } }" : "") + " } }",
                some ? new { id, type = apple ? "APPLE_PODCASTS" : "PODCHASER", page } : new { id, type = apple ? "APPLE_PODCASTS" : "PODCHASER" }), headers);
            if (doc == null || !doc.RootElement.TryGetProperty("data", out var d) || d.ValueKind != JsonValueKind.Object || !d.TryGetProperty("podcast", out var p) || p.ValueKind != JsonValueKind.Object) return all;
            all ??= new(Str(p, "id") ?? id, Int(p, "ratingCount") >= 5 && Json.Number(Str(p, "ratingAverage")) is { } stars ? Math.Round(stars * 2, 1) : null, []);
            var there = Arr(p, "episodes", "data").ToList();
            // One or two people are not an opinion.
            foreach (var e in there.Where(e => Int(e, "ratingCount") >= 3))
                if (Json.Number(Str(e, "ratingAverage")) is { } value && seen.Add(Str(e, "guid") ?? Str(e, "title") ?? "")) all.Episodes.Add((Str(e, "guid"), Str(e, "title") ?? "", Math.Round(value * 2, 1)));
            if (there.Count < 100 || !there.Any(e => Int(e, "ratingCount") > 0) || Points is < 3000) break;
        }
        return all;
    }

    private static StringContent Body(string query, object variables) => new(JsonSerializer.Serialize(new { query, variables }), System.Text.Encoding.UTF8, "application/json");

    private async Task<Dictionary<string, string>?> SignInAsync(CancellationToken ct)
    {
        string key = Setting("podchaser.key")!.Trim(), secret = Setting("podchaser.secret")!.Trim();
        if (_token == null || _for != key + secret || DateTime.UtcNow > _until)
        {
            var doc = await GetJsonAsync($"{Services.Podchaser}/graphql", ct, Body("mutation($i: AccessTokenRequest!) { requestAccessToken(input: $i) { access_token expires_in } }", new { i = new { grant_type = "CLIENT_CREDENTIALS", client_id = key, client_secret = secret } }));
            if (doc == null || Str(doc.RootElement, "data", "requestAccessToken", "access_token") is not { } token) return null;
            (_token, _for, _until) = (token, key + secret, DateTime.UtcNow.AddSeconds(Math.Min(Int(doc.RootElement, "data", "requestAccessToken", "expires_in") ?? 86400, 20 * 86400) - 300));
        }
        return new() { ["Authorization"] = "Bearer " + _token };
    }

    public override async Task<ProviderCheck> CheckAsync(CancellationToken ct)
    {
        if (!IsConfigured) return new ProviderCheck(false, "missing");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        _token = null;
        return await SignInAsync(ct) != null ? new ProviderCheck(true, "ok", 200, watch.ElapsedMilliseconds) : new ProviderCheck(false, "rejected", null, watch.ElapsedMilliseconds);
    }

    public async Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery q, CancellationToken ct)
    {
        if (await SignInAsync(ct) is not { } headers) return [];
        var doc = await GetJsonAsync($"{Services.Podchaser}/graphql", ct, Body("query($q: String!) { podcasts(searchTerm: $q, first: 8) { data { id title description imageUrl webUrl startDate author { name } } } }", new { q = q.Title }), headers);
        return doc == null ? [] : Arr(doc.RootElement, "data", "podcasts", "data").Where(p => Str(p, "id") != null).Select(p =>
        {
            var title = Str(p, "title") ?? "?"; var year = YearOf(Str(p, "startDate"));
            return new MetadataCandidate(Key, Str(p, "id")!, title, year, Str(p, "author", "name"), Str(p, "imageUrl"), Plain(Str(p, "description")), Str(p, "webUrl"), Score(q, title, year));
        }).ToList();
    }

    public async Task<MetadataResult?> GetAsync(string id, CancellationToken ct)
    {
        if (await SignInAsync(ct) is not { } headers) return null;
        var doc = await GetJsonAsync($"{Services.Podchaser}/graphql", ct, Body("query($id: String!) { podcast(identifier: { id: $id, type: PODCHASER }) { " + Fields + " } }", new { id }), headers);
        if (doc == null || !doc.RootElement.TryGetProperty("data", out var d) || d.ValueKind != JsonValueKind.Object || !d.TryGetProperty("podcast", out var p) || p.ValueKind != JsonValueKind.Object) return null;
        return new MetadataResult
        {
            Provider = Key, ExternalId = id, Url = Str(p, "webUrl"), Title = Str(p, "title"), Summary = Plain(Str(p, "description")), Authors = Str(p, "author", "name") is { } a ? [a] : [],
            Genres = Arr(p, "categories").Select(c => Str(c, "title")).OfType<string>().Take(6).ToList(), Language = Str(p, "language"), Year = YearOf(Str(p, "startDate")),
            // Out of five, when enough people gave their opinion.
            Rating = Json.Number(Str(p, "ratingAverage")) is { } stars && Int(p, "ratingCount") >= 3 ? Math.Round(stars * 2, 1) : null,
            Images = Str(p, "imageUrl") is { } image ? [new RemoteImage(image)] : [], OtherIds = Str(p, "rssUrl") is { Length: > 0 } feed ? new Dictionary<string, string> { ["rss"] = feed } : [],
        };
    }
}

// ============================================================================ Banners: the films and series made from the books

/// <summary>
/// The Movie Database: wide pictures of the films and series made from a book. It gives pictures only: the texts would be those of the film.
/// This product uses the TMDB API but is not endorsed or certified by TMDB.
/// </summary>
public class TmdbProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<TmdbProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(100)), IMetadataProvider, IMetadataImageProvider, IPictureSource
{
    public string Key => "tmdb";
    public string Name => "TMDB";
    public string IdLabel => "TMDB id (movie/… tv/…)";
    public override string Description => "Bannières : les images des films et séries tirés de vos livres. Ce produit utilise l'API de TMDB mais n'est ni approuvé ni certifié par TMDB.";
    public override string? SignupUrl => "https://www.themoviedb.org/settings/api";
    public override KeyNeed KeyNeed => KeyNeed.Required;
    public override IReadOnlyList<string> SettingKeys => ["tmdb.apiKey"];
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Setting("tmdb.apiKey"));
    /// <summary>Not a source of texts: it is not offered in the order of the sources.</summary>
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind>();
    public string? UrlFor(string id) => $"https://www.themoviedb.org/{id}";

    // Both kinds of key work: the short one goes in the address, the long one in a header.
    private string Key_ => Setting("tmdb.apiKey")!.Trim();
    private bool Long => Key_.StartsWith("eyJ");
    private Dictionary<string, string>? Headers => Long ? new() { ["Authorization"] = "Bearer " + Key_ } : null;
    private string Url(string path, string query = "") => $"{Services.Tmdb}/3/{path}?{query}{(Long ? "" : $"&api_key={EscapeDataString(Key_)}")}";

    protected override HttpRequestMessage? CheckRequest() => Get(Url("configuration"), Headers);
    public Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, CancellationToken ct) => Task.FromResult<IReadOnlyList<MetadataCandidate>>([]);
    public Task<MetadataResult?> GetAsync(string externalId, CancellationToken ct) => Task.FromResult<MetadataResult?>(null);

    public IReadOnlyList<ImageKind> PicturesFor(LibraryKind library) => library == LibraryKind.Podcast ? [] : [ImageKind.Backdrop, ImageKind.Banner, ImageKind.Poster];

    /// <summary>Films and series by their name, the closest and best known first. The one that was found by the number of the book comes before them.</summary>
    public async Task<List<(string Id, string? Name)>> FindAsync(PictureQuery q, CancellationToken ct)
    {
        if (!IsConfigured) return [];
        var list = new List<(string Id, string? Name)>();
        if (q.Ids.GetValueOrDefault("tmdb") is { } known) list.Add((known, null));
        if (await GetJsonAsync(Url("search/multi", $"include_adult=false&query={EscapeDataString(q.Words)}"), ct, null, Headers) is { } doc)
            list.AddRange(Arr(doc.RootElement, "results").Where(r => Str(r, "media_type") is "movie" or "tv" && (Str(r, "backdrop_path") ?? Str(r, "poster_path")) != null && !(r.TryGetProperty("adult", out var a) && a.ValueKind == JsonValueKind.True))
                .Select(r => (R: r, Name: Str(r, "title") ?? Str(r, "name"), Score: new[] { Str(r, "title"), Str(r, "name"), Str(r, "original_title"), Str(r, "original_name") }.OfType<string>().Select(t => TitleScore(q.Words, t)).DefaultIfEmpty(0).Max()))
                .Where(x => x.Score >= .6 || Alike(q.Words, x.Name)).OrderByDescending(x => Math.Round(x.Score, 1)).ThenByDescending(x => Json.Number(Str(x.R, "vote_count")) ?? 0).Select(x => ($"{Str(x.R, "media_type")}/{Str(x.R, "id")}", x.Name)));
        return list.DistinctBy(x => x.Id).Take(4).ToList();
    }

    public async Task<IReadOnlyList<RemoteImage>> FindPicturesAsync(PictureQuery q, CancellationToken ct)
    {
        var list = new List<RemoteImage>();
        foreach (var (id, name) in await FindAsync(q, ct)) list.AddRange((await GetImagesAsync(id, ct)).Select(i => i with { Label = i.Label ?? name }));
        return list;
    }

    /// <summary>The best known of these films that has a picture: "movie/438631" and its number of votes.</summary>
    public async Task<string?> BestAsync(IEnumerable<string> imdb, CancellationToken ct)
    {
        (string Id, double Votes)? best = null;
        foreach (var id in imdb.Take(12))
        {
            var doc = await GetJsonAsync(Url($"find/{id}", "external_source=imdb_id"), ct, null, Headers);
            if (doc == null) continue;
            foreach (var (list, kind) in new[] { ("movie_results", "movie"), ("tv_results", "tv") })
                foreach (var r in Arr(doc.RootElement, list))
                {
                    if (Str(r, "backdrop_path") == null || Str(r, "id") is not { } number || (r.TryGetProperty("adult", out var adult) && adult.ValueKind == JsonValueKind.True)) continue;
                    var votes = Json.Number(Str(r, "vote_count")) ?? 0;
                    if (best == null || votes > best.Value.Votes) best = ($"{kind}/{number}", votes);
                }
        }
        return best?.Id;
    }

    public async Task<IReadOnlyList<RemoteImage>> GetImagesAsync(string externalId, CancellationToken ct)
    {
        if (!IsConfigured || !Regex.IsMatch(externalId, @"^(movie|tv)/\d+$")) return [];
        // Without words on them first: the title of the film is not the title of the book.
        var doc = await GetJsonAsync(Url($"{externalId}/images", $"include_image_language=null,en{(MetadataContext.Chosen.Value is { } l and not "en" ? $",{l}" : "")}"), ct, null, Headers);
        if (doc == null) return [];
        IEnumerable<JsonElement> Best(string list, int width) => Arr(doc.RootElement, list).Where(b => Str(b, "file_path") != null && Int(b, "width") >= width)
            .OrderBy(b => Str(b, "iso_639_1") == null ? 0 : 1).ThenByDescending(b => Json.Number(Str(b, "vote_average")) ?? 0);
        return Best("backdrops", 1280).Take(24)
            .Select(b => new RemoteImage($"{Services.TmdbImages}/t/p/{(Int(b, "width") > 1920 ? "w1920_and_h1080_bestv2" : "original")}{Str(b, "file_path")}", ImageKind.Backdrop, Int(b, "width"), Int(b, "height"), Str(b, "iso_639_1")) { Page = UrlFor(externalId) })
            .Concat(Best("posters", 500).Take(12).Select(b => new RemoteImage($"{Services.TmdbImages}/t/p/w780{Str(b, "file_path")}", ImageKind.Poster, Int(b, "width"), Int(b, "height"), Str(b, "iso_639_1")) { Page = UrlFor(externalId) })).ToList();
    }
}

/// <summary>TVmaze: wide pictures of the series made from a book, without a key (CC BY-SA).</summary>
public class TvMazeProvider(IHttpClientFactory http, IPluginSettings settings, ILogger<TvMazeProvider> log)
    : ProviderBase(http, settings, log, TimeSpan.FromMilliseconds(550)), IMetadataProvider, IMetadataImageProvider, IPictureSource
{
    public string Key => "tvmaze";
    public string Name => "TVmaze";
    public string IdLabel => "TVmaze id";
    public override string Description => "Bannières : les images des séries tirées de vos livres. Sans clé.";
    public IReadOnlySet<MediaKind> Supports { get; } = new HashSet<MediaKind>();
    public string? UrlFor(string id) => $"https://www.tvmaze.com/shows/{id}";
    protected override HttpRequestMessage? CheckRequest() => Get($"{Services.TvMaze}/shows/1");
    public Task<IReadOnlyList<MetadataCandidate>> SearchAsync(MetadataQuery query, CancellationToken ct) => Task.FromResult<IReadOnlyList<MetadataCandidate>>([]);
    public Task<MetadataResult?> GetAsync(string externalId, CancellationToken ct) => Task.FromResult<MetadataResult?>(null);

    public async Task<string?> BestAsync(IEnumerable<string> imdb, CancellationToken ct)
    {
        (string Id, int Weight)? best = null;
        foreach (var id in imdb.Take(12))
            if (await GetJsonAsync($"{Services.TvMaze}/lookup/shows?imdb={id}", ct) is { } doc && Str(doc.RootElement, "id") is { } show && Int(doc.RootElement, "weight") is var weight && (best == null || (weight ?? 0) > best.Value.Weight))
                best = (show, weight ?? 0);
        return best?.Id;
    }

    public IReadOnlyList<ImageKind> PicturesFor(LibraryKind library) => library == LibraryKind.Podcast ? [] : [ImageKind.Backdrop, ImageKind.Banner, ImageKind.Poster];

    /// <summary>The number of a series at TheTVDB.</summary>
    public async Task<string?> TvdbAsync(string id, CancellationToken ct) => Regex.IsMatch(id, @"^\d+$") && await GetJsonAsync($"{Services.TvMaze}/shows/{id}", ct) is { } one ? Str(one.RootElement, "externals", "thetvdb") : null;

    /// <summary>Series by their name, the closest first, with their number at TheTVDB.</summary>
    public async Task<List<(string Id, string? Name, string? Tvdb)>> FindAsync(PictureQuery q, CancellationToken ct)
    {
        var list = new List<(string Id, string? Name, string? Tvdb)>();
        if (q.Ids.GetValueOrDefault("tvmaze") is { } known && Regex.IsMatch(known, @"^\d+$") && await GetJsonAsync($"{Services.TvMaze}/shows/{known}", ct) is { } one) list.Add((known, Str(one.RootElement, "name"), Str(one.RootElement, "externals", "thetvdb")));
        if (await GetJsonAsync($"{Services.TvMaze}/search/shows?q={EscapeDataString(q.Words)}", ct) is { } doc)
            list.AddRange(Arr(doc.RootElement).Where(r => Str(r, "show", "id") != null && Alike(q.Words, Str(r, "show", "name"))).Select(r => (Str(r, "show", "id")!, Str(r, "show", "name"), Str(r, "show", "externals", "thetvdb"))));
        return list.DistinctBy(x => x.Id).Take(3).ToList();
    }

    public async Task<IReadOnlyList<RemoteImage>> FindPicturesAsync(PictureQuery q, CancellationToken ct)
    {
        var list = new List<RemoteImage>();
        foreach (var (id, name, _) in await FindAsync(q, ct)) list.AddRange((await GetImagesAsync(id, ct)).Select(i => i with { Label = name }));
        return list;
    }

    public async Task<IReadOnlyList<RemoteImage>> GetImagesAsync(string externalId, CancellationToken ct)
    {
        if (!Regex.IsMatch(externalId, @"^\d+$")) return [];
        var doc = await GetJsonAsync($"{Services.TvMaze}/shows/{externalId}/images", ct);
        return doc == null ? [] : Arr(doc.RootElement).Where(i => Str(i, "type") is "background" or "banner" or "poster" && Str(i, "resolutions", "original", "url") != null)
            .OrderBy(i => i.TryGetProperty("main", out var m) && m.ValueKind == JsonValueKind.True ? 0 : 1).ThenByDescending(i => Int(i, "resolutions", "original", "width") ?? 0)
            .GroupBy(i => Str(i, "type")).SelectMany(g => g.Take(24))
            .Select(i => new RemoteImage(Str(i, "resolutions", "original", "url")!, Str(i, "type") switch { "banner" => ImageKind.Banner, "poster" => ImageKind.Poster, _ => ImageKind.Backdrop }, Int(i, "resolutions", "original", "width"), Int(i, "resolutions", "original", "height")) { Page = UrlFor(externalId) }).ToList();
    }
}
