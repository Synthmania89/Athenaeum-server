using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using Athenaeum.Plugins;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Metadata;

/// <summary>The two refresh modes: fill what is missing, or replace everything that is not locked.</summary>
public enum RefreshMode { Missing, ReplaceAll }

/// <summary>The "Identify" form: a name and year to search, and/or ids already known.</summary>
public record IdentifyInput(string? Name = null, int? Year = null, string? Author = null, Dictionary<string, string>? Ids = null, string? Provider = null, bool Saga = false, string? Language = null);

public record RemoteImageDto(string Provider, string ProviderName, string Url, ImageKind Kind, string? Label, string? Language)
{
    public int? Width { get; init; }
    public int? Height { get; init; }
    public string? Author { get; init; }
    public string? License { get; init; }
    public string? LicenseUrl { get; init; }
    public string? Page { get; init; }
    /// <summary>Its licence lets anybody show it.</summary>
    public bool Free { get; init; }
    /// <summary>A small one, for the list.</summary>
    public string? Thumb { get; init; }
    /// <summary>Send it back with the choice: the entry is asked for the picture in full size.</summary>
    public string? ExternalId { get; init; }
}

/// <summary>The same book at several sources, as one answer: the best entry, and where else it was found.</summary>
public record FoundDto(string Provider, string ExternalId, string Title, int? Year, string? Author, string? CoverUrl, string? Description, string? Url, double Score, List<FoundAt> Also);
public record FoundAt(string Provider, string ExternalId, string? Url);

/// <summary>
/// Online metadata.
/// Comics, manga and podcasts are matched per series; books and audiobooks per book (each has its
/// own ISBN or ASIN), and a one-book series takes its book's data.
/// Known ids are always used before any search, so a refresh never drifts to another entry.
/// </summary>
public partial class MetadataService(IDbContextFactory<AppDb> dbf, IEnumerable<IMetadataProvider> builtIn, CustomProviderRegistry custom, RssPodcastProvider rss,
    SettingsService settings, IPluginSettings pluginSettings, ImageService images, IHttpClientFactory http, Scanning.LibraryScanner scanner, ILogger<MetadataService> log) : BackgroundService
{
    private readonly Channel<(int LibraryId, RefreshMode Mode, bool Images)> _queue = Channel.CreateUnbounded<(int, RefreshMode, bool)>();
    private readonly ConcurrentDictionary<int, byte> _pending = new();
    private readonly Lock _lock = new();
    private MetadataJobStatus _status = new();
    private readonly List<MetadataJobStatus> _history = [];

    /// <summary>Built-in and plugin providers, plus the custom sources declared in the admin page.</summary>
    private IEnumerable<IMetadataProvider> providers => builtIn.Concat(custom.Current);
    public IReadOnlyList<IMetadataProvider> All => providers.ToList();
    public static MediaKind KindOf(LibraryKind k) => (MediaKind)(int)k;
    public static string OrderKey(LibraryKind k) => $"metadata.order.{k.ToString().ToLowerInvariant()}";
    public static bool PerItem(LibraryKind k) => k is LibraryKind.Book or LibraryKind.Audiobook;
    /// <summary>A server used by a business only asks the sources whose conditions say that it may.</summary>
    private bool Business => settings.Get("metadata.usage") == "business";
    /// <summary>Only pictures anybody may show.</summary>
    private bool FreeOnly => settings.Get("metadata.pictures") == "free";
    public bool Allowed(IMetadataProvider p) => !Business || p is CustomAbsProvider || ProviderTerms.Of(p)?.Business == BusinessUse.Yes;
    /// <summary>May this picture be taken, with the choices of the administrator?</summary>
    public bool Allowed(RemoteImage i) => !FreeOnly || ProviderTerms.IsFree(i.License);
    internal double MinScore => Math.Clamp(settings.GetInt("metadata.autoMatchScore"), 50, 100) / 100.0;
    private string Lang => pluginSettings.Get(BuiltInMetadataPlugin.PluginId, "language") ?? "fr";

    /// <summary>Enabled providers for a library, in its own order or else the order of its kind. Providers missing a key are skipped.</summary>
    public List<IMetadataProvider> ProvidersFor(Library lib) => Ordered(lib.Kind, lib.MetadataProviders ?? settings.Get(OrderKey(lib.Kind)));

    public List<IMetadataProvider> ProvidersFor(LibraryKind kind) => Ordered(kind, settings.Get(OrderKey(kind)));

    private List<IMetadataProvider> Ordered(LibraryKind kind, string order)
    {
        var mk = KindOf(kind);
        var byKey = providers.Where(p => p.Supports.Contains(mk)).GroupBy(p => p.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        return order.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(k => byKey.GetValueOrDefault(k)).Where(p => p is { IsConfigured: true } && Allowed(p)).Select(p => p!).ToList();
    }

    /// <summary>Metadata language for a library: its own choice, else the provider plugin's default.</summary>
    private static void UseLanguageOf(Library lib) => MetadataContext.Language.Value = MetadataContext.Chosen.Value ?? lib.MetadataLanguage;
    private string LanguageOf(Library? lib) => MetadataContext.Chosen.Value ?? lib?.MetadataLanguage ?? Lang;
    /// <summary>From here on, in this language: the choice of an administrator for one search or one entry.</summary>
    private static void Speak(string? language) => MetadataContext.Chosen.Value = Languages.Chosen(language);

    /// <summary>The same, for what is done afterwards.</summary>
    private static Func<CancellationToken, Task> Speaking(Func<CancellationToken, Task> work)
    {
        var chosen = MetadataContext.Chosen.Value;
        return async ct => { MetadataContext.Chosen.Value = chosen; await work(ct); };
    }

    /// <summary>What was chosen in another language than that of the library is locked, title and text: the next refresh would translate it back.</summary>
    private string Kept(string locks, Library lib, string title, string? summary)
    {
        if (MetadataContext.Chosen.Value is not { } chosen || chosen == Languages.Two(lib.MetadataLanguage ?? Lang)) return locks;
        var all = Locks(locks); all.Add(title);
        if (!Empty(summary) && !TextLanguage.IsNot(summary, chosen)) all.Add("summary");
        return string.Join(',', all);
    }

    // ================================================================== identify (manual)

    public async Task<List<FoundDto>> FindSeriesAsync(int id, IdentifyInput input, CancellationToken ct) => Together(await IdentifySeriesAsync(id, input, ct));
    public async Task<List<FoundDto>> FindItemAsync(int id, IdentifyInput input, CancellationToken ct) => Together(await IdentifyItemAsync(id, input, ct));

    /// <summary>
    /// Answers about the same book become one: the same title without its subtitle, and an author in common. The best answer speaks for the
    /// others, with a cover and a text from another one when it has none.
    /// </summary>
    internal static List<FoundDto> Together(List<MetadataCandidate> all, bool sagas = false)
    {
        // "Foundation series" is "Foundation"; and two answers to the very name that was asked for are one, each in its own language.
        string Key(string t) => sagas ? SagaKey(Bare(t)) : NameParser.Normalize(Bare(t));
        var groups = new List<List<MetadataCandidate>>();
        foreach (var c in all)
        {
            var title = Key(c.Title);
            // One entry per source in a group: two at the same source are two different books, or two editions the administrator can choose from.
            var home = title.Length == 0 ? null : groups.FirstOrDefault(g => g.All(x => x.Provider != c.Provider) && (Key(g[0].Title) == title || (sagas && c.Score >= .98 && g[0].Score >= .98)) && SamePerson(g[0].Author, c.Author) switch
            {
                true => true, false => false, _ => g[0].Year == null || c.Year == null || Math.Abs(g[0].Year!.Value - c.Year.Value) <= 1,
            });
            if (home != null) home.Add(c); else groups.Add([c]);
        }
        return groups.Select(g =>
        {
            var b = g[0];
            return new FoundDto(b.Provider, b.ExternalId, b.Title, b.Year ?? g.Select(x => x.Year).FirstOrDefault(y => y != null), b.Author ?? g.Select(x => x.Author).FirstOrDefault(a => a != null), g.Select(x => x.CoverUrl).FirstOrDefault(u => u != null),
                g.Select(x => x.Description).FirstOrDefault(d => !string.IsNullOrWhiteSpace(d)), b.Url, b.Score, g.Skip(1).Select(x => new FoundAt(x.Provider, x.ExternalId, x.Url)).ToList());
        }).ToList();
    }

    /// <summary>What the sources of the books say has this number, or null. The one that says the most of it.</summary>
    public async Task<MetadataCandidate?> ByIsbnAsync(string isbn, CancellationToken ct)
    {
        var found = await IdentifyAsync(ProvidersFor(LibraryKind.Book), new MetadataQuery(MediaKind.Book, "", Isbn: isbn, Ids: new Dictionary<string, string> { ["isbn"] = isbn }), ct);
        return found.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c.Title) && !string.IsNullOrWhiteSpace(c.Author)) ?? found.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c.Title));
    }

    public async Task<List<MetadataCandidate>> IdentifySeriesAsync(int id, IdentifyInput input, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var s = await db.Series.AsNoTracking().Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s?.Library == null) return [];
        Speak(input.Language);
        UseLanguageOf(s.Library);
        var q = SeriesQuery(s, s.Library, input.Name) with { Year = input.Year ?? s.Year, Author = input.Author ?? FirstAuthor(s.Authors), Ids = input.Ids };
        return Remember($"series:{id}", await IdentifyAsync(Pick(s.Library, input.Provider), q, ct));
    }

    public async Task<List<MetadataCandidate>> IdentifyItemAsync(int id, IdentifyInput input, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var i = await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(s => s!.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (i?.Series?.Library == null) return [];
        Speak(input.Language);
        UseLanguageOf(i.Series.Library);
        if (i.Series.Library.Kind == LibraryKind.Podcast) return await IdentifyEpisodeAsync(i, input, ct);
        var q = ItemQuery(i, i.Series, i.Series.Library) with { Ids = input.Ids ?? new Dictionary<string, string>() };
        if (!string.IsNullOrWhiteSpace(input.Name)) q = q with { Title = input.Name.Trim() };
        if (input.Year != null) q = q with { Year = input.Year };
        if (input.Author != null) q = q with { Author = input.Author };
        if (input.Ids?.GetValueOrDefault("isbn") is { Length: > 0 } isbn) q = q with { Isbn = Isbn.Clean(isbn) ?? isbn };
        UseRecordingOf(i);
        return Remember($"item:{id}", await IdentifyAsync(Pick(i.Series.Library, input.Provider), q, ct));
    }

    private List<IMetadataProvider> Pick(Library lib, string? providerKey) => providerKey == null
        ? ProvidersFor(lib)
        : providers.Where(p => p.Key.Equals(providerKey, StringComparison.OrdinalIgnoreCase) && p.IsConfigured && Allowed(p)).ToList();

    /// <summary>Which recording this is, for the sources that know several of the same book.</summary>
    private static void UseRecordingOf(Item? i) => (MetadataContext.Recording.Value, MetadataContext.Isbn.Value, MetadataContext.Written.Value) = ((i?.Duration ?? 0, i?.Narrators), Isbn.Clean(i?.Isbn), Languages.Two(i?.Language));

    /// <summary>Ids first (direct lookups, score 100 %), then a name search on every provider in parallel.</summary>
    private async Task<List<MetadataCandidate>> IdentifyAsync(List<IMetadataProvider> list, MetadataQuery q, CancellationToken ct)
    {
        var found = new List<MetadataCandidate>();
        foreach (var (key, value) in q.Ids ?? new Dictionary<string, string>())
        {
            if (string.IsNullOrWhiteSpace(value) || key == "isbn") continue;
            var p = list.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (p == null) continue;
            var r = await SafeGet(p, value.Trim(), ct);
            if (r != null) found.Add(ToCandidate(p, r));
        }
        var searches = list.Select(async p =>
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(15));
            try
            {
                var found = await SafeSearch(p, q, cts.Token);
                // The number of the file may be a wrong one, and that is why somebody is here: the name is searched for too, unless they typed the number.
                return q.Isbn == null || q.Ids?.ContainsKey("isbn") == true ? found : found.Concat(await SafeSearch(p, q with { Isbn = null }, cts.Token)).ToList();
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { log.LogInformation("{Provider} too slow, skipped in Identify", p.Key); return []; }
        });
        found.AddRange((await Task.WhenAll(searches)).SelectMany(r => r));
        // Sources have several entries for one book, some of them nearly empty: between two that fit as well, the one that says who wrote it.
        // In a language somebody chose, what is written in another one comes a little further down.
        var chosen = MetadataContext.Chosen.Value;
        return found.GroupBy(c => (c.Provider, c.ExternalId)).Select(g => g.First()).OrderByDescending(c => c.Score - (chosen != null && TextLanguage.IsNot(c.Description, chosen) ? .06 : 0))
            .ThenByDescending(c => (string.IsNullOrWhiteSpace(c.Author) ? 0 : 4) + (c.CoverUrl == null ? 0 : 2) + (string.IsNullOrWhiteSpace(c.Description) ? 0 : 1)).ToList();
    }

    private static MetadataCandidate ToCandidate(IMetadataProvider p, MetadataResult r) => new(p.Key, r.ExternalId, r.Title ?? r.ExternalId, r.Year,
        r.Authors.FirstOrDefault(), r.Images.FirstOrDefault(IsCover)?.Url, r.Summary, r.Url ?? p.UrlFor(r.ExternalId), 1);

    private static bool IsCover(RemoteImage i) => i.Kind is ImageKind.Cover or ImageKind.AudiobookCover;

    /// <summary>The covers of an answer that may be taken, the right kind first: a square one for a recording, that of the paper for a book.</summary>
    private IEnumerable<RemoteImage> Covers(MetadataResult r, LibraryKind kind) =>
        r.Images.Where(IsCover).Where(Allowed).Where(i => !(Paper(kind) && i.Kind == ImageKind.AudiobookCover)).OrderBy(i => (i.Kind == ImageKind.AudiobookCover) == (kind == LibraryKind.Audiobook) ? 0 : 1);

    /// <summary>The first of these that can be read: a source sometimes names a picture it does not have.</summary>
    private async Task<(ThumbResult Thumb, RemoteImage Image)?> TakeCoverAsync(AppDb db, MetadataResult r, LibraryKind kind, CancellationToken ct)
    {
        foreach (var i in Covers(r, kind).Take(3))
            if (await DownloadAsync(i.Url, $"{r.Provider}:{r.ExternalId}:cover", null, ct) is { } t) { await CreditAsync(db, t.Key, r.Provider, i, ct); return (t, i); }
        return null;
    }

    /// <summary>The cover in use was taken from this very answer, before credits were written down: now it has one.</summary>
    private static async Task RecogniseAsync(AppDb db, string? key, MetadataResult r, CancellationToken ct)
    {
        if (key == null || await db.Artworks.AnyAsync(a => a.Key == key, ct)) return;
        if (r.Images.Where(IsCover).FirstOrDefault(i => ImageService.KeyFor($"{r.Provider}:{r.ExternalId}:cover|{i.Url}") == key) is { } same) await CreditAsync(db, key, r.Provider, same, ct);
    }

    /// <summary>Writes down where a picture comes from. Nothing is saved here.</summary>
    public static async Task CreditAsync(AppDb db, string key, string provider, RemoteImage i, CancellationToken ct, bool generated = false)
    {
        // Wikidata names the picture, Commons has it.
        if (i.Page?.StartsWith("https://commons.wikimedia.org/") == true) provider = "commons";
        var row = db.Artworks.Local.FirstOrDefault(a => a.Key == key) ?? await db.Artworks.FindAsync([key], ct);
        if (row == null) db.Artworks.Add(row = new Artwork { Key = key });
        (row.Kind, row.Provider, row.Url, row.Page, row.Author, row.License, row.LicenseUrl, row.Generated) = (i.Kind, provider, i.Url, i.Page, i.Author, i.License, i.LicenseUrl, generated);
    }

    // ================================================================== apply / refresh (manual)

    /// <summary>A show is tied to the feed that it is subscribed to. When it was that show already, what its page says stays, and only what is missing is added.</summary>
    public async Task FollowFeedAsync(int id, string feed, string? title, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.Series.Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct) is not { Library: not null } s) return;
        static string Bare(string? url) => System.Text.RegularExpressions.Regex.Replace(url ?? "", "^https?://(www\\.)?", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).TrimEnd('/');
        var known = ParseIds(s.ProviderIds).GetValueOrDefault("rss");
        if (known == feed) { CompleteEpisodes(id); return; }
        var same = known == null ? s.Custom || s.MetadataFetchedAt != null || title != null && new[] { s.Name, s.OriginalName }.Any(n => NameParser.Normalize(n ?? "") is { Length: > 0 } a && a == NameParser.Normalize(title)) : string.Equals(Bare(known), Bare(feed), StringComparison.OrdinalIgnoreCase);
        if (!same || providers.FirstOrDefault(x => x.Key == "rss") is not { } p) { await ApplySeriesAsync(id, "rss", feed, ct); return; }
        if (await SafeGet(p, feed, ct) is not { } r) return;
        UseLanguageOf(s.Library);
        var ids = ParseIds(s.ProviderIds); ids["rss"] = feed; s.ProviderIds = JsonSerializer.Serialize(ids);
        await ApplyToSeries(db, s, r, fill: true, replaceImages: false, ct);
        await SaveSeries(db, s, ct);
        CompleteEpisodes(id);
    }

    /// <summary>The admin picked an entry in "Identify": everything not locked is replaced, images included.</summary>
    /// <param name="fields">Only these are replaced; null: all of them. What another entry left there goes, and what somebody wrote stays unless <paramref name="hand"/>.</param>
    public async Task<bool> ApplySeriesAsync(int id, string providerKey, string externalId, CancellationToken ct, IEnumerable<FoundAt>? also = null, string? language = null, IReadOnlyCollection<string>? fields = null, bool hand = false)
    {
        Speak(language);
        var p = providers.FirstOrDefault(x => x.Key.Equals(providerKey, StringComparison.OrdinalIgnoreCase));
        var r = p == null ? null : await SafeGet(p, externalId, ct);
        if (r == null) return false;
        await using var db = await dbf.CreateDbContextAsync(ct);
        var s = await db.Series.Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s?.Library == null) return false;
        UseLanguageOf(s.Library);
        // A new identification replaces the old ids of that provider family, and what came with them.
        var was = (Series)db.Entry(s).CurrentValues.ToObject();
        Unlock(s, fields, hand);
        Forget(s, fields);
        s.ProviderIds = Also(also);
        s.Sources = "{}";
        // The rating was that of another one.
        if (!Locks(s.LockedFields).Contains("rating")) (s.Rating, s.RatingCheckedAt) = (null, null);
        await ApplyToSeries(db, s, r, fill: false, replaceImages: true, ct, byHand: true);
        if (!Takes(s.Library.Kind, r.Provider) && !Locks(s.LockedFields).Contains("cover")) await ChosenCoverAsync(db, s, null, ct);
        if (Empty(s.Authors) && s.Library.Kind != LibraryKind.Podcast) s.Authors = Agreed(Votes([r.Title, s.Name, s.OriginalName], Remembered($"series:{id}")), 1);
        if (fields != null) foreach (var f in Fields.OfSeries.Where(f => f != "ids" && !fields.Contains(f))) { Fields.Copy(was, s, f); s.Sources = Origin(s.Sources, was.Sources, f); }
        s.LockedFields = Kept(s.LockedFields, s.Library, "name", s.Summary);
        await SaveSeries(db, s, ct);
        Later(s.Id, Speaking(t => CompleteSeriesAsync(id, p!.Key, r, t)));
        if (s.Library.Kind == LibraryKind.Podcast) CompleteEpisodes(s.Id, RefreshMode.ReplaceAll);
        return true;
    }

    /// <summary>What a source said of a book that was another one goes. What the file says, and what somebody wrote, stays.</summary>
    private static void Forget(Item i)
    {
        var from = ParseIds(i.Sources); var locked = Locks(i.LockedFields);
        foreach (var f in Fields.OfItem.Where(f => f is not ("title" or "cover" or "ids" or "saga" or "rating") && from.ContainsKey(f) && !locked.Contains(f))) Fields.Clear(i, f);
    }

    /// <summary>What somebody wrote is replaced too, in the fields that they chose.</summary>
    private static void Unlock(Series s, IReadOnlyCollection<string>? fields, bool hand) { if (hand) foreach (var f in fields ?? Fields.OfSeries) s.LockedFields = Fields.Lock(s.LockedFields, f, false); }
    private static void Unlock(Item i, IReadOnlyCollection<string>? fields, bool hand) { if (hand) foreach (var f in fields ?? Fields.OfItem) i.LockedFields = Fields.Lock(i.LockedFields, f, false); }

    private static string Origin(string sources, string was, string field)
    {
        var now = ParseIds(sources); var old = ParseIds(was);
        if (old.TryGetValue(field, out var from)) now[field] = from; else now.Remove(field);
        return now.Count == 0 ? "{}" : JsonSerializer.Serialize(now);
    }

    /// <summary>An entry at a source, next to what the page says now: to choose before anything is written.</summary>
    public async Task<object?> CompareAsync(bool ofItem, int id, string providerKey, string externalId, bool saga, string? language, CancellationToken ct)
    {
        Speak(language);
        await using var db = await dbf.CreateDbContextAsync(ct);
        var i = ofItem ? await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(x => x!.Library).FirstOrDefaultAsync(x => x.Id == id, ct) : null;
        var s = ofItem ? i?.Series : await db.Series.AsNoTracking().Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s?.Library == null) return null;
        UseLanguageOf(s.Library);
        // The page of a book that is alone in its series is that of the book.
        if (i == null && !saga && PerItem(s.Library.Kind) && await db.Items.AsNoTracking().Where(x => x.SeriesId == id).Take(2).ToListAsync(ct) is [var only]) { i = only; i.Series = s; }
        var p = providers.FirstOrDefault(x => x.Key.Equals(providerKey, StringComparison.OrdinalIgnoreCase));
        var r = saga ? (await GetSagaAsync(providerKey, externalId, ct))?.Entry : p == null ? null : await SafeGet(p, externalId, ct);
        if (r == null) return null;
        var locked = Locks(i?.LockedFields ?? s.LockedFields); var from = ParseIds(i?.Sources ?? s.Sources); var place = PlaceOf(r, s);
        object Line(string field, string? now, string? next) => new { field, now = Empty(now) ? null : now, next = Empty(next) ? null : next, locked = locked.Contains(field), from = from.GetValueOrDefault(field) };
        static string? Number(int? n) => n?.ToString(System.Globalization.CultureInfo.InvariantCulture);
        static string? Rate(double? n) => n?.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        var lines = new List<object> { i != null ? Line("title", i.Title ?? s.Name, r.Title) : Line("name", s.Name, saga || settings.GetBool("metadata.updateTitle") ? r.Title : s.Name) };
        if (i != null) lines.Add(Line("saga", i.Saga == null ? null : $"{i.Saga}{(i.SagaNumber is { } n ? $" {Titles.Digits(n)}" : "")}", place == null ? null : $"{place.Name}{(place.Number is { } m ? $" {Titles.Digits(m)}" : "")}"));
        lines.Add(Line("authors", i != null ? i.Authors ?? s.Authors : s.Authors, Join(r.Authors))); lines.Add(Line("artists", i != null ? i.Artists ?? s.Artists : s.Artists, Join(r.Artists)));
        if (s.Library.Kind == LibraryKind.Audiobook) lines.Add(Line("narrators", i != null ? i.Narrators ?? s.Narrators : s.Narrators, Join(r.Narrators)));
        lines.AddRange([Line("summary", i != null ? i.Summary : s.Summary, r.Summary), Line("genres", i?.Genres ?? s.Genres, Join(GenreNames.Clean(r.Genres).Take(8))), Line("tags", i != null ? i.Tags : s.Tags, Join(r.Tags.Take(12))), Line("publisher", i?.Publisher ?? s.Publisher, r.Publisher),
            Line("year", Number(i?.Year ?? s.Year), Number(r.Year)), Line("language", i?.Language ?? s.Language, r.Language), Line("ageRating", i?.AgeRating ?? s.AgeRating, r.AgeRating), Line("rating", Rate(i?.Rating ?? s.Rating), Rate(r.Rating))]);
        if (i != null) lines.Add(Line("isbn", i.Isbn, r.OtherIds.GetValueOrDefault("isbn"))); else lines.Add(Line("status", s.Status, r.Status));
        var cover = r.Images.FirstOrDefault(x => IsCover(x) && Allowed(x));
        return new { provider = p?.Key ?? providerKey, name = p?.Name ?? providerKey, externalId, r.Url, lines, cover = new { now = i?.CoverKey ?? s.CoverKey, next = cover?.Url, locked = locked.Contains("cover") } };
    }

    /// <summary>The ids the administrator accepted along with the entry: the other sources are asked for exactly those.</summary>
    private static string Also(IEnumerable<FoundAt>? also, Dictionary<string, string>? kept = null)
    {
        var ids = kept ?? [];
        foreach (var a in also ?? []) ids.TryAdd(a.Provider, a.ExternalId);
        return JsonSerializer.Serialize(ids);
    }

    public async Task<bool> ApplyItemAsync(int id, string providerKey, string externalId, CancellationToken ct, IEnumerable<FoundAt>? also = null, string? language = null, IReadOnlyCollection<string>? fields = null, bool hand = false)
    {
        Speak(language);
        await using var db = await dbf.CreateDbContextAsync(ct);
        var i = await db.Items.Include(x => x.Series).ThenInclude(s => s!.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (i?.Series?.Library == null) return false;
        UseLanguageOf(i.Series.Library);
        if (i.Series.Library.Kind == LibraryKind.Podcast) return await ChooseEpisodeAsync(db, i, providerKey, externalId, ct);
        UseRecordingOf(i);
        var p = providers.FirstOrDefault(x => x.Key.Equals(providerKey, StringComparison.OrdinalIgnoreCase));
        var r = p == null ? null : await SafeGet(p, externalId, ct);
        if (r == null) return false;
        var was = (Item)db.Entry(i).CurrentValues.ToObject();
        Unlock(i, fields, hand);
        Forget(i);
        i.ProviderIds = Also(also, ParseIds(i.ProviderIds).Where(kv => kv.Key == "isbn").ToDictionary());
        i.Sources = "{}";
        if (!Locks(i.LockedFields).Contains("rating")) (i.Rating, i.RatingCheckedAt) = (null, null);
        (i.Saga, i.SagaNumber) = Locks(i.LockedFields).Contains("saga") ? (i.Saga, i.SagaNumber) : (null, null);
        await ApplyToItem(db, i, r, fill: false, replaceImages: true, ct, byHand: true);
        if (!Takes(i.Series.Library.Kind, r.Provider) && !Locks(i.LockedFields).Contains("cover")) await ChosenCoverAsync(db, i.Series, i, ct);
        if (Empty(i.Authors)) i.Authors = Agreed(Votes([r.Title, i.Title, i.Series.Name], Remembered($"item:{id}")), 1);
        if (fields != null) foreach (var f in Fields.OfItem.Where(f => f != "ids" && !fields.Contains(f))) { Fields.Copy(was, i, f); i.Sources = Origin(i.Sources, was.Sources, f); }
        await FollowItem(db, i, fill: false, ct);
        i.LockedFields = Kept(i.LockedFields, i.Series.Library, "title", i.Summary);
        await db.SaveChangesAsync(ct);
        var home = i.LibraryId;
        Later(i.SeriesId, Speaking(async t => { await CompleteItemAsync(id, p!.Key, r, t); await ShelveAsync(home, null, t); }));
        return true;
    }

    /// <summary>"Refresh metadata" on one series (and its books for book libraries).</summary>
    public async Task<bool> RefreshSeriesAsync(int id, RefreshMode mode, bool replaceImages, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var s = await db.Series.Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s?.Library == null) return false;
        UseLanguageOf(s.Library);
        MetadataContext.Fresh.Value = mode == RefreshMode.ReplaceAll;
        if (PerItem(s.Library.Kind))
        {
            // Those that were changed by hand keep what they say: they are asked for one by one, on their own page.
            foreach (var i in await db.Items.Where(x => x.SeriesId == id).OrderBy(x => x.SortKey).ToListAsync(ct))
            {
                i.Series = s;
                await MatchItem(db, i, s.Library, mode, replaceImages, ct);
                // One by one: forty books take minutes, and the page shows those that are done.
                await SaveAroundAsync(db, ct);
                Changed?.Invoke(id);
            }
            if (await db.Items.CountAsync(x => x.SeriesId == id, ct) > 1) { await MatchSagaAsync(db, s, s.Library, mode == RefreshMode.ReplaceAll, replaceImages, ct); await SaveAroundAsync(db, ct); }
            await ShelveAsync(s.LibraryId, null, ct);
            return true;
        }
        return await MatchSeries(db, s, s.Library, mode, replaceImages, ct);
    }

    public async Task<bool> RefreshItemAsync(int id, RefreshMode mode, bool replaceImages, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var i = await db.Items.Include(x => x.Series).ThenInclude(s => s!.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (i?.Series?.Library == null) return false;
        UseLanguageOf(i.Series.Library);
        MetadataContext.Fresh.Value = mode == RefreshMode.ReplaceAll;
        if (i.Series.Library.Kind == LibraryKind.Podcast) return await RefreshEpisodes(db, i.Series, mode, replaceImages, ct, id) > 0;
        var ok = await MatchItem(db, i, i.Series.Library, mode, replaceImages, ct);
        await SaveAroundAsync(db, ct);
        if (PerItem(i.Series.Library.Kind)) await ShelveAsync(i.LibraryId, null, ct);
        return ok;
    }

    /// <summary>"External ids" form. Empty values remove an id. The next refresh uses them directly.</summary>
    public async Task<bool> SetSeriesIdsAsync(int id, Dictionary<string, string?> ids, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var s = await db.Series.FindAsync([id], ct);
        if (s == null) return false;
        s.ProviderIds = MergeIds(s.ProviderIds, ids);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> SetItemIdsAsync(int id, Dictionary<string, string?> ids, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var i = await db.Items.FindAsync([id], ct);
        if (i == null) return false;
        i.ProviderIds = MergeIds(i.ProviderIds, ids);
        if (ids.TryGetValue("isbn", out var isbn)) i.Isbn = string.IsNullOrWhiteSpace(isbn) ? null : Isbn.Clean(isbn) ?? isbn.Trim();
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Forgets online data; the next scan rebuilds the fields from the files.</summary>
    /// <summary>
    /// "Start again": what was written by hand, what was found and what was chosen are forgotten, the files are read as if they had just come, and the
    /// sources are asked again when the library asks them. Of a series, its books come along when somebody wants them to, and always when there is only one.
    /// </summary>
    public async Task<bool> ResetAsync(bool ofItem, int id, bool books, CancellationToken ct)
    {
        List<int> items; int series; bool look, page, only;
        await using (var db = await dbf.CreateDbContextAsync(ct))
        {
            var i = ofItem ? await db.Items.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) : null;
            var s = await db.Series.AsNoTracking().Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == (ofItem ? i == null ? 0 : i.SeriesId : id), ct);
            if (s?.Library == null) return false;
            var all = await db.Items.Where(x => x.SeriesId == s.Id).Select(x => x.Id).ToListAsync(ct);
            (series, look, page) = (s.Id, s.Library.FetchMetadata, !ofItem || all.Count == 1);
            items = ofItem ? [id] : books || all.Count == 1 ? all : [];
            only = page && items.Count == 0 && PerItem(s.Library.Kind);
            foreach (var some in items.Chunk(500)) await ForgetItemsAsync(db, some, ct);
            if (page) await ForgetSeriesAsync(db, series, await FolderName(db, s, ct),
                // The address of a feed is not something that was found: it is where the show comes from.
                ParseIds(s.ProviderIds).TryGetValue("rss", out var feed) ? JsonSerializer.Serialize(new Dictionary<string, string> { ["rss"] = feed }) : "{}", ct);
        }
        await scanner.ReadAgainAsync(series, items, ct);
        Beside.Ring([series]);
        if (look) Later(series, Speaking(async t => { if (only) await RefreshSagaAsync(series, t); else if (page) await RefreshSeriesAsync(series, RefreshMode.Missing, false, t); else await RefreshItemAsync(id, RefreshMode.Missing, false, t); }));
        return true;
    }

    /// <summary>The sources are asked again about a series and its books, in the background: after some of it was forgotten.</summary>
    public void LookAgain(int series) => Later(series, Speaking(t => RefreshSeriesAsync(series, RefreshMode.Missing, false, t)));

    /// <summary>The page of a series of books, and not its books.</summary>
    private async Task RefreshSagaAsync(int id, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.Series.Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct) is not { Library: not null } s) return;
        UseLanguageOf(s.Library);
        await MatchSagaAsync(db, s, s.Library, false, false, ct);
        await SaveAroundAsync(db, ct);
    }

    private static async Task ForgetSeriesAsync(AppDb db, int id, string name, string ids, CancellationToken ct) => await db.Series.Where(s => s.Id == id).ExecuteUpdateAsync(u => u
        .SetProperty(s => s.Custom, false).SetProperty(s => s.LockedFields, "").SetProperty(s => s.Name, name).SetProperty(s => s.SortName, NameParser.SortName(name)).SetProperty(s => s.OriginalName, (string?)null)
        .SetProperty(s => s.ProviderIds, ids).SetProperty(s => s.MetadataFetchedAt, (DateTime?)null).SetProperty(s => s.MetadataCheckedAt, (DateTime?)null)
        .SetProperty(s => s.BackdropKey, (string?)null).SetProperty(s => s.BackdropBlurhash, (string?)null).SetProperty(s => s.BackdropSource, (string?)null)
        .SetProperty(s => s.BackdropCheckedAt, (DateTime?)null).SetProperty(s => s.Rating, (double?)null).SetProperty(s => s.RatingCheckedAt, (DateTime?)null)
        .SetProperty(s => s.Origin, (string?)null).SetProperty(s => s.LongStrip, (bool?)null).SetProperty(s => s.ReadingMode, (string?)null)
        .SetProperty(s => s.Authors, (string?)null).SetProperty(s => s.Artists, (string?)null).SetProperty(s => s.Narrators, (string?)null).SetProperty(s => s.Genres, (string?)null).SetProperty(s => s.Tags, (string?)null)
        .SetProperty(s => s.Publisher, (string?)null).SetProperty(s => s.Language, (string?)null).SetProperty(s => s.Year, (int?)null).SetProperty(s => s.Status, (string?)null).SetProperty(s => s.AgeRating, (string?)null)
        .SetProperty(s => s.BannerKey, (string?)null).SetProperty(s => s.PosterKey, (string?)null).SetProperty(s => s.Sources, "{}").SetProperty(s => s.Indexed, false)
        .SetProperty(s => s.CoverLocked, false).SetProperty(s => s.Summary, (string?)null), ct);

    /// <summary>What the file says comes back when it is read. The number of a file (its ISBN, its ASIN) is in the file.</summary>
    private static async Task ForgetItemsAsync(AppDb db, int[] ids, CancellationToken ct) => await db.Items.Where(i => ids.Contains(i.Id)).ExecuteUpdateAsync(u => u
        .SetProperty(i => i.Custom, false).SetProperty(i => i.LockedFields, "").SetProperty(i => i.ProviderIds, "{}").SetProperty(i => i.MetadataFetchedAt, (DateTime?)null).SetProperty(i => i.MetadataCheckedAt, (DateTime?)null)
        .SetProperty(i => i.Summary, (string?)null).SetProperty(i => i.Genres, (string?)null).SetProperty(i => i.Tags, (string?)null).SetProperty(i => i.AgeRating, (string?)null).SetProperty(i => i.Rating, (double?)null).SetProperty(i => i.RatingCheckedAt, (DateTime?)null)
        .SetProperty(i => i.Authors, (string?)null).SetProperty(i => i.Artists, (string?)null).SetProperty(i => i.Narrators, (string?)null).SetProperty(i => i.Guests, (string?)null).SetProperty(i => i.Publisher, (string?)null)
        .SetProperty(i => i.Saga, (string?)null).SetProperty(i => i.SagaNumber, (double?)null).SetProperty(i => i.WorkId, (int?)null).SetProperty(i => i.Sources, "{}").SetProperty(i => i.CoverLocked, false).SetProperty(i => i.Indexed, false)
        .SetProperty(i => i.Signature, ""), ct);

    /// <summary>The name it had when it came: that of its folder, or of its only file.</summary>
    internal static async Task<string> FolderName(AppDb db, Series s, CancellationToken ct)
    {
        if (s.GroupKey.StartsWith("dir:") && NameParser.CleanSeriesName(s.GroupKey[(Math.Max(s.GroupKey.LastIndexOf('/'), 3) + 1)..]) is { Length: > 0 } folder) return folder;
        if (await db.Items.AsNoTracking().Where(i => i.SeriesId == s.Id).Select(i => i.FileName).FirstOrDefaultAsync(ct) is not { } file) return s.Name;
        var stem = Path.GetExtension(file).Length is > 1 and <= 5 ? Path.GetFileNameWithoutExtension(file) : file;
        if (s.GroupKey.StartsWith("name:") && NameParser.ParseRootName(stem, s.Library!.Kind)?.Series is { } root) return root;
        return s.GroupKey.StartsWith("file:") && NameParser.CleanSeriesName(stem) is { Length: > 0 } name ? name : s.Name;
    }

    // ================================================================== images

    /// <summary>Every image the known providers have for this series.</summary>
    public async Task<List<RemoteImageDto>> RemoteImagesForSeriesAsync(int id, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var s = await db.Series.AsNoTracking().Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s?.Library == null) return [];
        var ids = ParseIds(s.ProviderIds);
        // A folder with one book: what is known of the book.
        var only = PerItem(s.Library.Kind) && s.ItemCount == 1 ? await db.Items.AsNoTracking().FirstOrDefaultAsync(i => i.SeriesId == id, ct) : null;
        if (only != null) { UseRecordingOf(only); foreach (var (k, v) in ParseIds(only.ProviderIds)) ids.TryAdd(k, v); }
        var gifts = await GiftsAsync(ids, only?.Isbn, only?.Title ?? s.Name, FirstAuthor(only?.Authors ?? s.Authors), ct);
        if (ids.Count == 0)
        {
            // Not identified yet: offer the covers of the best search hits.
            var hits = await IdentifyAsync(ProvidersFor(s.Library), SeriesQuery(s, s.Library), ct);
            return [.. gifts, .. hits.Where(h => h.CoverUrl != null).Take(20).Select(h => new RemoteImageDto(h.Provider, NameOf(h.Provider), h.CoverUrl!, ImageKind.Cover, h.Title, null))];
        }
        return OnPaper(s.Library.Kind, [.. gifts, .. PerItem(s.Library.Kind) && only == null ? await SagaImagesAsync(ids, ct) : [], .. await ImagesFor(ids, ct)]);
    }

    /// <summary>What the people who use Athenaeum made for this book.</summary>
    private async Task<List<RemoteImageDto>> GiftsAsync(Dictionary<string, string> ids, string? isbn, string title, string? author, CancellationToken ct)
    {
        var p = providers.OfType<CommunityArtProvider>().FirstOrDefault();
        try { return p == null ? [] : (await p.FindAsync(ids, Isbn.Clean(isbn), title, author, ct)).Select(i => Dto(p, i)).ToList(); }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogDebug(ex, "Community pictures failed"); return []; }
    }

    private static RemoteImageDto Dto(IMetadataProvider p, RemoteImage x) => new(p.Key, p.Name, x.Url, x.Kind, x.Label, x.Language)
    {
        Width = x.Width, Height = x.Height, Author = x.Author, License = x.License, LicenseUrl = x.LicenseUrl, Page = x.Page, Free = ProviderTerms.IsFree(x.License),
    };

    public async Task<List<RemoteImageDto>> RemoteImagesForItemAsync(int id, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var i = await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(s => s!.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (i?.Series?.Library == null) return [];
        UseRecordingOf(i);
        var ids = ParseIds(i.ProviderIds);
        var list = await GiftsAsync(ids, i.Isbn, i.Title ?? i.Series.Name, FirstAuthor(i.Authors ?? i.Series.Authors), ct);
        list.AddRange(await ImagesFor(ids, ct));
        // Comics and manga: the volume covers of the series (MangaDex) are the natural choices for a volume.
        if (!PerItem(i.Series.Library.Kind)) list.AddRange(await ImagesFor(ParseIds(i.Series.ProviderIds), ct));
        if (list.Count == 0)
        {
            var hits = await IdentifyAsync(ProvidersFor(i.Series.Library), ItemQuery(i, i.Series, i.Series.Library), ct);
            list.AddRange(hits.Where(h => h.CoverUrl != null).Take(20).Select(h => new RemoteImageDto(h.Provider, NameOf(h.Provider), h.CoverUrl!, ImageKind.Cover, h.Title, null)));
        }
        return OnPaper(i.Series.Library.Kind, list.GroupBy(x => x.Url).Select(g => g.First()));
    }

    private static List<RemoteImageDto> OnPaper(LibraryKind kind, IEnumerable<RemoteImageDto> all) => all.Where(x => !(Paper(kind) && x.Kind == ImageKind.AudiobookCover)).ToList();

    private async Task<List<RemoteImageDto>> ImagesFor(Dictionary<string, string> ids, CancellationToken ct)
    {
        var list = new List<RemoteImageDto>();
        // Commons has no numbers of its own: a book is there under its number at Wikidata.
        if (ids.TryGetValue("wikidata", out var q)) ids = new Dictionary<string, string>(ids) { ["commons"] = q };
        foreach (var (key, value) in ids)
        {
            var p = providers.FirstOrDefault(x => x.Key == key && x.IsConfigured);
            if (p == null || !Allowed(p)) continue;
            IReadOnlyList<RemoteImage> imgs = [];
            try
            {
                if (p is IMetadataImageProvider ip) imgs = await ip.GetImagesAsync(value, ct);
                var r = await SafeGet(p, value, ct);
                if (r != null) imgs = r.Images.Concat(imgs).ToList();
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogDebug(ex, "{Provider} images failed", key); }
            list.AddRange(imgs.Where(Allowed).Select(x => Dto(p, x)));
        }
        // Main images first, then volume covers in the preferred language, then the rest.
        return list.GroupBy(x => x.Url).Select(g => g.First())
            .OrderBy(x => x.Label == null ? 0 : x.Language == Lang ? 1 : x.Language is "ja" or "ko" or "zh" ? 3 : 2)
            .ToList();
    }

    /// <summary>A picture chosen by an administrator: from a source, or an address pasted by hand, with what is known of its author.</summary>
    public async Task<bool> SetSeriesImageAsync(int id, RemoteImageInput input, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var s = await db.Series.Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s == null || await TakeAsync(input, s.Library!.Kind, $"series:{id}:{input.Kind}", Sizes(input.Kind), ct) is not { } taken) return false;
        await CreditAsync(db, taken.Thumb.Key, input.Provider ?? "link", taken.Image with { Kind = input.Kind }, ct);
        Put(s, input.Kind, taken.Thumb);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public static int[]? Sizes(ImageKind kind) => kind switch { ImageKind.Backdrop or ImageKind.Banner => ImageService.BackdropWidths, ImageKind.Poster => ImageService.PosterWidths, _ => null };

    /// <summary>Puts a picture in its place on a series, as the choice of an administrator.</summary>
    public static void Put(Series s, ImageKind kind, ThumbResult t)
    {
        switch (kind)
        {
            case ImageKind.Backdrop: (s.BackdropKey, s.BackdropBlurhash, s.BackdropSource) = (t.Key, t.Blurhash, "chosen"); break;
            case ImageKind.Banner: s.BannerKey = t.Key; break;
            case ImageKind.Poster: s.PosterKey = t.Key; break;
            default: (s.CoverKey, s.CoverBlurhash, s.CoverAspect, s.CoverLocked) = (t.Key, t.Blurhash, t.Aspect, true); break;
        }
    }

    public async Task<bool> SetItemImageAsync(int id, RemoteImageInput input, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var i = await db.Items.Include(x => x.Series).ThenInclude(x => x!.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (i == null || await TakeAsync(input with { Kind = ImageKind.Cover }, i.Series!.Library!.Kind, $"item:{id}:cover", null, ct) is not { } taken) return false;
        var t = taken.Thumb;
        await CreditAsync(db, t.Key, input.Provider ?? "link", taken.Image with { Kind = ImageKind.Cover }, ct);
        i.CoverKey = t.Key; i.CoverBlurhash = t.Blurhash; i.CoverAspect = t.Aspect; i.CoverLocked = true;
        if (await db.Series.FindAsync([i.SeriesId], ct) is { } s) await BookPictures.LeadAsync(db, s, i, ct);
        await db.SaveChangesAsync(ct);
        return true;
    }

    // ================================================================== library passes (background)

    public void Enqueue(int libraryId, RefreshMode mode = RefreshMode.Missing, bool replaceImages = false)
    {
        if (!_pending.TryAdd(libraryId, 0)) return;
        _queue.Writer.TryWrite((libraryId, mode, replaceImages));
    }

    /// <summary>What it does now, and the libraries that wait.</summary>
    public (string? Now, int? Done, int? Total, int[] Queued) Work() { lock (_lock) return _status.Running ? ($"{_status.LibraryName} · {_status.Current}", _status.Done, _status.Total, [.. _pending.Keys]) : (null, null, null, [.. _pending.Keys]); }
    public object Status()
    {
        lock (_lock) return new { current = _status.Running ? _status : null, pending = _pending.Keys.ToArray(), history = _history.ToList() };
    }

    protected override Task ExecuteAsync(CancellationToken ct) => Task.WhenAll(WalkLibrariesAsync(ct), WorkLaterAsync(ct), WorkLaterAsync(ct), WorkLaterAsync(ct), CatchUpOnceAsync(ct));

    private async Task WalkLibrariesAsync(CancellationToken ct)
    {
        await foreach (var (id, mode, imgs) in _queue.Reader.ReadAllAsync(ct))
        {
            await Background.Desk.TurnAsync(Background.Desk.Metadata, ct);
            _pending.TryRemove(id, out _);
            try { await RunLibraryAsync(id, mode, imgs, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogError(ex, "Metadata pass for library {Id} failed", id); }
        }
    }

    /// <summary>
    /// Missing: entries never matched (and not tried in the last N days). ReplaceAll: every entry,
    /// through its known ids when it has them.
    /// </summary>
    private async Task RunLibraryAsync(int libraryId, RefreshMode mode, bool replaceImages, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var lib = await db.Libraries.FindAsync([libraryId], ct);
        if (lib == null || ProvidersFor(lib).Count == 0) return;
        UseLanguageOf(lib);
        MetadataContext.Fresh.Value = mode == RefreshMode.ReplaceAll;
        var retry = DateTime.UtcNow.AddDays(-Math.Max(1, settings.GetInt("metadata.retryDays")));
        var all = mode == RefreshMode.ReplaceAll;

        // An entry that was found without a summary or a genre is looked at again after a week: a source may have been out of reach that day.
        var week = DateTime.UtcNow.AddDays(-7);
        if (PerItem(lib.Kind)) await CatchUpAsync(db, libraryId, ct);
        List<int> ids = PerItem(lib.Kind)
            ? await db.Items.Where(i => i.LibraryId == libraryId && (all || (i.MetadataFetchedAt == null && (i.MetadataCheckedAt == null || i.MetadataCheckedAt < retry))
                    || (i.MetadataFetchedAt != null && (i.MetadataCheckedAt == null || (i.MetadataCheckedAt < week && (i.Summary == null || i.Genres == null))))))
                .OrderBy(i => i.SeriesId).ThenBy(i => i.SortKey).Select(i => i.Id).ToListAsync(ct)
            : await db.Series.Where(s => s.LibraryId == libraryId && (all || (s.MetadataFetchedAt == null && (s.MetadataCheckedAt == null || s.MetadataCheckedAt < retry))
                    || (s.MetadataFetchedAt != null && (s.MetadataCheckedAt == null || (s.MetadataCheckedAt < week && (s.Summary == null || s.Genres == null))))
                    // Episodes that came since, or that nobody has found.
                    || (lib.Kind == LibraryKind.Podcast && s.MetadataFetchedAt != null && db.Items.Any(i => i.SeriesId == s.Id && i.MetadataFetchedAt == null && (i.MetadataCheckedAt == null || i.MetadataCheckedAt < week)))
                    // Episodes that still wear the picture of their show: its site may have theirs by now.
                    || (lib.Kind == LibraryKind.Podcast && s.MetadataFetchedAt != null && s.MetadataCheckedAt < week && db.Items.Any(i => i.SeriesId == s.Id && (i.CoverKey == null || i.CoverBlurhash == s.CoverBlurhash)))))
                .OrderBy(s => s.SortName).Select(s => s.Id).ToListAsync(ct);
        // Series of several books have a page of their own.
        var sagas = !PerItem(lib.Kind) ? [] : await db.Series.Where(s => s.LibraryId == libraryId && s.ItemCount > 1 && (all || s.MetadataCheckedAt == null || (s.ProviderIds == "{}" && s.MetadataCheckedAt < retry))).OrderBy(s => s.SortName).Select(s => s.Id).ToListAsync(ct);
        if (ids.Count == 0 && sagas.Count == 0) return;

        var status = new MetadataJobStatus { Running = true, LibraryId = lib.Id, LibraryName = lib.Name, Mode = mode, Total = ids.Count, StartedAt = DateTime.UtcNow };
        lock (_lock) _status = status;
        log.LogInformation("Metadata pass ({Mode}) for {Library}: {Count} {Unit}", mode, lib.Name, ids.Count, PerItem(lib.Kind) ? "books" : "series");

        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested(); await Background.Desk.TurnAsync(Background.Desk.Metadata, ct);
            try
            {
                bool matched; string name;
                if (PerItem(lib.Kind))
                {
                    var i = await db.Items.Include(x => x.Series).FirstOrDefaultAsync(x => x.Id == id, ct);
                    if (i?.Series == null) { status.Done++; continue; }
                    i.Series.Library = lib;
                    name = i.Title ?? i.FileName;
                    status.Current = name;
                    matched = await MatchItem(db, i, lib, mode, replaceImages, ct);
                    await db.SaveChangesAsync(ct);
                }
                else
                {
                    var s = await db.Series.FirstOrDefaultAsync(x => x.Id == id, ct);
                    if (s == null) { status.Done++; continue; }
                    s.Library = lib;
                    name = s.Name;
                    status.Current = name;
                    matched = await MatchSeries(db, s, lib, mode, replaceImages, ct);
                }
                if (matched) status.Matched++;
                else status.Unmatched.Add(new UnmatchedEntry(id, name, PerItem(lib.Kind) ? "item" : "series"));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                status.Errors++; Background.Desk.Fail(Background.Desk.Metadata, status.Current ?? $"#{id}", ex.Message, lib.Id);
                log.LogWarning(ex, "Metadata lookup failed for #{Id}", id);
            }
            status.Done++; Background.Desk.Did(Background.Desk.Metadata);
        }

        // Now that their sagas are known, some have a page together.
        if (PerItem(lib.Kind)) { db.ChangeTracker.Clear(); sagas = [.. sagas.Concat((await scanner.ArrangeSagasAsync(lib.Id, ct)).Pages).Distinct()]; }
        // After their books, which say who wrote them.
        foreach (var id in sagas)
        {
            ct.ThrowIfCancellationRequested();
            db.ChangeTracker.Clear();
            if (await db.Series.Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct) is not { Library: not null } s) continue;
            status.Current = s.Name;
            try { if (await MatchSagaAsync(db, s, s.Library, all, replaceImages, ct)) Changed?.Invoke(id); await SaveAroundAsync(db, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { status.Errors++; log.LogWarning(ex, "Series of books #{Id}", id); }
        }

        status.Running = false;
        status.Current = null;
        status.FinishedAt = DateTime.UtcNow;
        lock (_lock)
        {
            _history.Insert(0, status);
            if (_history.Count > 10) _history.RemoveAt(10);
        }
        log.LogInformation("Metadata pass for {Library} done: {Matched}/{Total} matched", lib.Name, status.Matched, status.Total);
    }

    /// <summary>Series of books that lack what their own books know, from before the two were kept together.</summary>
    private async Task CatchUpAsync(AppDb db, int libraryId, CancellationToken ct)
    {
        var late = await db.Series.Where(s => s.LibraryId == libraryId && db.Items.Any(i => i.SeriesId == s.Id && i.MetadataFetchedAt != null
                && ((s.Summary == null && i.Summary != null) || (s.Genres == null && i.Genres != null) || (s.Authors == null && i.Authors != null) || (s.Rating == null && i.Rating != null))))
            .Select(s => s.Id).ToListAsync(ct);
        foreach (var id in late)
        {
            var i = await db.Items.Include(x => x.Series).FirstAsync(x => x.SeriesId == id, ct);
            await FollowItem(db, i, true, ct);
        }
        await db.SaveChangesAsync(ct);
    }

    // ================================================================== matching

    private static bool Complete(Item i, Library lib) => i.Summary != null && i.Genres != null && (i.Authors ?? i.Artists) != null && i.Rating != null && (lib.Kind != LibraryKind.Audiobook || i.Narrators != null);
    private static bool Complete(Series s) => s.Summary != null && s.Genres != null && (s.Authors ?? s.Artists) != null && s.Rating != null;
    /// <summary>When something is missing and a source was refusing to answer, the entry comes back with the next pass and not in a week.</summary>
    private static DateTime Checked(bool complete, IEnumerable<IMetadataProvider> asked) =>
        complete || !asked.Any(p => p is ProviderBase { Paused: true }) ? DateTime.UtcNow : DateTime.UtcNow.AddDays(-400);

    private async Task<bool> MatchSeries(AppDb db, Series s, Library lib, RefreshMode mode, bool replaceImages, CancellationToken ct)
    {
        var order = ProvidersFor(lib);
        var stays = ByHand.Stays(s);
        var (hit, same) = await ByNumberAsync(order, ParseIds(s.ProviderIds), s.MetadataFetchedAt != null, stays, ct);
        if (same)
        {
            s.MetadataCheckedAt = Checked(false, order);
            await db.SaveChangesAsync(ct);
            if (lib.Kind == LibraryKind.Podcast) await RefreshEpisodes(db, s, mode, replaceImages, ct);
            return true;
        }
        if (hit == null)
            foreach (var title in SeriesTitles(s, lib))
            {
                hit = await FindBySearch(order, SeriesQuery(s, lib, title), ct);
                if (hit != null) break;
            }
        s.MetadataCheckedAt = Checked(false, order);
        if (hit is not { } h) { await db.SaveChangesAsync(ct); return false; }

        var fill = stays || (mode == RefreshMode.Missing && s.MetadataFetchedAt != null);
        var cover = WantsCover(s, fill, replaceImages);
        await ApplyToSeries(db, s, h.Result, fill, replaceImages, ct);
        if (settings.GetBool("metadata.aggregate")) await AggregateSeries(db, s, h.Provider, h.Result, ct);
        if (cover) await ChosenCoverAsync(db, s, null, ct);
        await NameAuthorAsync(s, lib, 2, ct);
        s.MetadataCheckedAt = Checked(Complete(s), order);
        await SaveSeries(db, s, ct);
        if (lib.Kind == LibraryKind.Podcast) await RefreshEpisodes(db, s, mode, replaceImages, ct);
        return true;
    }

    private async Task<bool> MatchItem(AppDb db, Item i, Library lib, RefreshMode mode, bool replaceImages, CancellationToken ct)
    {
        var order = ProvidersFor(lib);
        var ids = ParseIds(i.ProviderIds);
        UseRecordingOf(i);
        var stays = ByHand.Stays(i);
        var (hit, same) = await ByNumberAsync(order, ids, i.MetadataFetchedAt != null, stays, ct);
        if (same) { i.MetadataCheckedAt = Checked(false, order); return true; }
        var q = ItemQuery(i, i.Series!, lib);
        if (hit == null && q.Isbn != null) hit = await FindBySearch(order, q, ct);           // ISBN search is exact
        if (hit == null)
            foreach (var one in Tries(q with { Isbn = null }))
                if ((hit = await FindBySearch(order, one, ct)) != null) break;
        i.MetadataCheckedAt = Checked(false, order);
        if (hit is not { } h) return false;

        // Files with their own metadata (metadata.json, OPF, ComicInfo) keep it on the first match when the library prefers local metadata.
        var fill = stays || (mode == RefreshMode.Missing && (i.MetadataFetchedAt != null || (lib.UseLocalMetadata && i.Summary != null)));
        var cover = !Locks(i.LockedFields).Contains("cover") && (replaceImages || i.CoverKey == null);
        await ApplyToItem(db, i, h.Result, fill, replaceImages, ct);
        await NameAuthorAsync(i, lib, 2, ct);
        if (settings.GetBool("metadata.aggregate")) await AggregateItem(db, i, h.Provider, h.Result, ct);
        if (cover) await ChosenCoverAsync(db, i.Series!, i, ct);
        i.MetadataCheckedAt = Checked(Complete(i, lib), order);
        await FollowItem(db, i, fill, ct);
        return true;
    }

    /// <summary>
    /// The title as it is, then without what a file name adds: "Dune (Retail) [v5]", "Dune: a novel". A folder is often named after more than the
    /// book: "Andy Weir - Project Hail Mary", "Mistborn 01 - The Final Empire".
    /// </summary>
    internal static IEnumerable<MetadataQuery> Tries(MetadataQuery q)
    {
        var list = new List<MetadataQuery>();
        void Add(string title, string? author) { title = title.Trim(); if (title.Length > 1 && !list.Any(x => x.Title.Equals(title, StringComparison.OrdinalIgnoreCase) && x.Author == author)) list.Add(q with { Title = title, Author = author }); }
        var parts = System.Text.RegularExpressions.Regex.Split(System.Text.RegularExpressions.Regex.Replace(q.Title, @"\s*[\(\[\{][^\)\]\}]*[\)\]\}]", ""), @"\s+[-–—]\s+").Select(p => p.Trim())
            .Where(p => p.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(p, @"^(book|tome|vol(ume)?\.?|part|livre|band|#)?\s*\d+([.,]\d+)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).ToList();
        if (parts.Count > 1 && q.Author != null)
        {
            // The author is known: what is left is the book, or its series and the book.
            var who = NameParser.Normalize(q.Author).Split(' ').ToHashSet();
            var rest = parts.Where(p => !NameParser.Normalize(p).Split(' ').All(who.Contains)).ToList();
            if (rest.Count > 0 && rest.Count < parts.Count) { Add(string.Join(" - ", rest), q.Author); Add(rest[^1], q.Author); }
        }
        Add(q.Title, q.Author); Add(Bare(q.Title), q.Author);
        if (parts.Count > 1 && q.Author != null) Add(parts[^1], q.Author);
        // Nobody says who wrote it: the name does, on one side or on the other.
        if (parts.Count is 2 or 3 && q.Author == null) { Add(parts[^1], parts[0]); Add(parts[0], parts[^1]); }
        return list.Take(5);
    }

    internal static string Bare(string title)
    {
        var t = System.Text.RegularExpressions.Regex.Replace(title, @"\s*[\(\[][^\)\]]*[\)\]]", "").Trim();
        t = Form().Replace(t, "");
        var cut = t.IndexOf(':');
        if (cut > 2) t = t[..cut].Trim();
        return t.Length > 1 ? t : title.Trim();
    }

    /// <summary>
    /// What the source thinks of the title, corrected by the author. The same title by somebody else is another book; the same author with a
    /// longer title ("Dune: Deluxe Edition") is the same one. Between two equal entries, the one with a description wins.
    /// </summary>
    private static double Weigh(MetadataQuery q, MetadataCandidate c)
    {
        var score = c.Score;
        // A book about the book.
        if (About().IsMatch(c.Title) && !About().IsMatch(q.Title)) score -= 0.3;
        if (q.Kind is MediaKind.Book or MediaKind.Audiobook && q.Isbn == null && SamePerson(q.Author, c.Author) is { } same)
        {
            if (!same) score -= 0.25;
            else score = Math.Max(score, 0.96 * ProviderBase.TitleScore(Bare(q.Title), Bare(c.Title)));
        }
        return score + (string.IsNullOrWhiteSpace(c.Description) ? 0 : 0.004) + (c.CoverUrl == null ? 0 : 0.002);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\b(study guide|summary of|sparknotes|cliffsnotes|analysis of|analyse de|fiche de lecture|résumé de|companion to|workbook|conversation starters)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex About();

    /// <summary>What is said of the file and not of the book.</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"\s*[-–:,]?\s*\b(unabridged|abridged|audiobook|audio book|livre audio|(?:version |texte |en )?intégrale?|hörbuch|ungekürzt|gekürzt|audiolibro|retail)\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex Form();

    /// <summary>Null when it cannot be told: no author on one side, or two alphabets.</summary>
    internal static bool? SamePerson(string? a, string? b)
    {
        static HashSet<string> Words(string? s) => NameParser.Normalize(s).Split(' ').Where(w => w.Length > 2 && w.All(c => c is >= 'a' and <= 'z')).ToHashSet();
        var x = Words(a); var y = Words(b);
        return x.Count == 0 || y.Count == 0 ? null : x.Overlaps(y);
    }

    /// <summary>
    /// The entry that is already known. Same: nothing came, and it stays what it is. A source that has its number did not answer, or the pass goes over a whole
    /// library: nothing is looked for by its name then, or a book that was found long ago would become another one because of a bad evening somewhere.
    /// </summary>
    private async Task<((IMetadataProvider Provider, MetadataResult Result)? Hit, bool Same)> ByNumberAsync(List<IMetadataProvider> order, Dictionary<string, string> ids, bool found, bool stays, CancellationToken ct)
    {
        var (before, missed) = (MetadataContext.Missed.Value, new System.Runtime.CompilerServices.StrongBox<bool>());
        MetadataContext.Missed.Value = missed;
        try
        {
            if (await FindByIds(order, ids, ct) is { } hit) return (hit, false);
            var known = order.Any(p => ids.ContainsKey(p.Key));
            return (null, found && (stays || (known && (missed.Value || ByHand.Now == null))));
        }
        finally { MetadataContext.Missed.Value = before; }
    }

    private async Task<(IMetadataProvider Provider, MetadataResult Result)?> FindByIds(List<IMetadataProvider> order, Dictionary<string, string> ids, CancellationToken ct)
    {
        foreach (var p in order)
        {
            if (!ids.TryGetValue(p.Key, out var id) && !(p.Key is "audnexus" or "libex" && ids.TryGetValue("audible", out id))) continue;
            if (await SafeGet(p, id, ct) is { } r) return (p, r);
        }
        return null;
    }

    private async Task<(IMetadataProvider Provider, MetadataResult Result)?> FindBySearch(List<IMetadataProvider> order, MetadataQuery q, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(q.Title) && q.Isbn == null) return null;
        foreach (var p in order)
        {
            var best = (await SafeSearch(p, q, ct)).OrderByDescending(c => Weigh(q, c)).FirstOrDefault();
            if (best == null || Weigh(q, best) < MinScore) continue;
            if (await SafeGet(p, best.ExternalId, ct) is { } r) return (p, r);
        }
        return null;
    }

    /// <summary>Next providers fill what is still empty. An id the first provider already knows (MangaDex knows the AniList id) skips the search.</summary>
    private async Task AggregateSeries(AppDb db, Series s, IMetadataProvider primary, MetadataResult first, CancellationToken ct)
    {
        var ids = ParseIds(s.ProviderIds);
        foreach (var p in ProvidersFor(s.Library!).Where(p => p.Key != primary.Key))
        {
            var r = await Secondary(p, first, ids, SeriesQuery(s, s.Library!), ct);
            if (r != null) await ApplyToSeries(db, s, r, fill: true, replaceImages: false, ct);
        }
    }

    private async Task AggregateItem(AppDb db, Item i, IMetadataProvider primary, MetadataResult first, CancellationToken ct)
    {
        var lib = i.Series!.Library!;
        // Whatever the first one said of the reader is now known: it helps the next ones to choose the same recording.
        UseRecordingOf(i);
        foreach (var p in ProvidersFor(lib).Where(p => p.Key != primary.Key))
        {
            // One source after the other, until nothing is missing.
            // A source that was chosen for one thing is asked even when nothing is missing.
            if (Complete(i, lib) && !Better(i, lib) && !Chosen(lib.Kind).ContainsValue(p.Key)) continue;
            var r = await Secondary(p, first, ParseIds(i.ProviderIds), null, ct);
            if (r == null)
            {
                // It does not know the ids: searched by ISBN, or by title and author, and then the author has to be the right one.
                var q = ItemQuery(i, i.Series, lib);
                foreach (var ask in new[] { q.Isbn != null ? q : null, q.Author != null ? q with { Isbn = null, Title = Bare(q.Title) } : null }.OfType<MetadataQuery>())
                {
                    var best = (await SafeSearch(p, ask, ct)).Where(c => ask.Isbn != null || SamePerson(ask.Author, c.Author) == true).OrderByDescending(c => Weigh(ask, c)).FirstOrDefault();
                    if (best != null && Weigh(ask, best) >= MinScore && (r = await SafeGet(p, best.ExternalId, ct)) != null) break;
                }
            }
            if (r != null) await ApplyToItem(db, i, r, fill: true, replaceImages: false, ct);
        }
    }

    /// <summary>Nothing is missing, but another source may have better: the summary is in another language, or a recording has the cover of the paper book.</summary>
    private bool Better(Item i, Library lib) => Foreign(i.Summary, i.Sources, i.LockedFields, lib);

    private bool Foreign(string? summary, string sources, string locks, Library? lib) =>
        summary != null && ParseIds(sources).ContainsKey("summary") && !Locks(locks).Contains("summary") && TextLanguage.IsNot(summary, LanguageOf(lib));

    private async Task<MetadataResult?> Secondary(IMetadataProvider p, MetadataResult first, Dictionary<string, string> ids, MetadataQuery? search, CancellationToken ct)
    {
        try
        {
            if (first.OtherIds.TryGetValue(p.Key, out var known) || ids.TryGetValue(p.Key, out known)) return await SafeGet(p, known, ct);
            if (search == null) return null;
            var best = (await SafeSearch(p, search, ct)).OrderByDescending(c => c.Score).FirstOrDefault();
            return best != null && best.Score >= MinScore ? await SafeGet(p, best.ExternalId, ct) : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogDebug(ex, "{Provider} aggregate failed", p.Key); return null; }
    }

    // ================================================================== queries

    private static string? FirstAuthor(string? authors) =>
        authors?.Split([',', '&', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();

    public MetadataQuery SeriesQuery(Series s, Library lib, string? title = null) =>
        new(KindOf(lib.Kind), (title ?? s.Name).Trim(), FirstAuthor(s.Authors), s.Year, null, LanguageOf(lib), null, ParseIds(s.ProviderIds));

    public MetadataQuery ItemQuery(Item i, Series s, Library lib)
    {
        var ids = ParseIds(i.ProviderIds);
        // A number that is not an ISBN is not searched for: file names are full of them.
        var isbn = Isbn.Clean(i.Isbn) ?? Isbn.Clean(ids.GetValueOrDefault("isbn"));
        var title = i.Title is { Length: > 0 } t ? t : s.ItemCount <= 1 ? s.Name : $"{s.Name} {i.Number}";
        return new(KindOf(lib.Kind), title.Trim(), FirstAuthor(i.Authors) ?? FirstAuthor(s.Authors), i.Year, isbn, LanguageOf(lib), i.Number, ids) { Duration = i.Duration > 0 ? i.Duration : null };
    }

    /// <summary>Names to try in order: as is, without "(Remastered)"-style notes, the original title, then with the umbrella folder.</summary>
    private static IEnumerable<string> SeriesTitles(Series s, Library lib)
    {
        var list = new List<string> { s.Name };
        var bare = System.Text.RegularExpressions.Regex.Replace(s.Name, @"\s*\([^)]*\)", "").Trim();
        if (bare.Length > 1) list.Add(bare);
        if (!string.IsNullOrWhiteSpace(s.OriginalName)) list.Add(s.OriginalName);
        var parent = Path.GetDirectoryName(s.FolderPath);
        if (parent != null && !lib.PathList.Any(r => SamePath(r, parent)) && !lib.PathList.Any(r => SamePath(r, s.FolderPath)))
        {
            var umbrella = System.Text.RegularExpressions.Regex.Replace(Path.GetFileName(parent), @"\s*\([^)]*\)", "").Trim();
            if (umbrella.Length > 1 && !NameParser.Normalize(s.Name).Contains(NameParser.Normalize(umbrella))) list.Add($"{umbrella} {bare}");
        }
        return list.Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    // ================================================================== applying

    private static HashSet<string> Locks(string fields) =>
        fields.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static string? Join(IEnumerable<string> values) =>
        // Lists are stored comma separated, so a comma inside one name ("Mystery, Thriller & Suspense") becomes " / ".
        string.Join(", ", values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Replace(",", " /").Trim()).Distinct(StringComparer.OrdinalIgnoreCase)) is { Length: > 0 } j ? j : null;

    /// <summary>For each kind of library, the source that has the last word on one field: {"book":{"summary":"hardcover"}}. What an administrator typed stays above it.</summary>
    private (string Raw, Dictionary<string, Dictionary<string, string>> Map) _chosen = ("", []);
    private Dictionary<string, string> Chosen(LibraryKind? kind)
    {
        var raw = settings.Get("metadata.fields");
        if (_chosen.Raw != raw) { Dictionary<string, Dictionary<string, string>>? map = null; try { map = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(raw); } catch (JsonException) { } _chosen = (raw, map ?? []); }
        return kind is { } k && _chosen.Map.TryGetValue(k.ToString().ToLowerInvariant(), out var of) ? of : [];
    }

    private static bool Empty(object? v) => v == null || v is string { Length: 0 };

    /// <summary>Remembers which source a field was taken from.</summary>
    private sealed class Origins(string json, string provider)
    {
        private readonly Dictionary<string, string> _of = ParseIds(json);
        public void From(string field) => _of[field] = provider;
        public string? Of(string field) => _of.GetValueOrDefault(field);
        public override string ToString() => JsonSerializer.Serialize(_of);
    }

    private async Task ApplyToSeries(AppDb db, Series s, MetadataResult r, bool fill, bool replaceImages, CancellationToken ct, bool byHand = false)
    {
        var locked = Locks(s.LockedFields);
        var origins = new Origins(s.Sources, r.Provider);
        var asked = Chosen(s.Library?.Kind);
        bool Can(string f, object? cur) { if (locked.Contains(f) || (!Empty(cur) && (fill ? asked.GetValueOrDefault(f) != r.Provider : asked.GetValueOrDefault(f) is { } q && q != r.Provider && origins.Of(f) == q))) return false; origins.From(f); return true; }

        if (!fill && settings.GetBool("metadata.updateTitle") && !locked.Contains("name") && !string.IsNullOrWhiteSpace(r.Title)
            && !string.Equals(s.Name, r.Title, StringComparison.OrdinalIgnoreCase))
        {
            s.OriginalName ??= s.Name;
            s.Name = r.Title.Trim();
        }
        if (r.OriginalTitle != null && Can("originalName", s.OriginalName)) s.OriginalName = r.OriginalTitle;
        // A summary that is not in the language of the library gives way to one that is.
        if (r.Summary != null && fill && Foreign(s.Summary, s.Sources, s.LockedFields, s.Library) && !TextLanguage.IsNot(r.Summary, LanguageOf(s.Library))) { s.Summary = r.Summary; origins.From("summary"); }
        else if (r.Summary != null && Can("summary", s.Summary)) s.Summary = r.Summary;
        if (r.Authors.Count > 0 && (Can("authors", s.Authors) || Mixed("authors", s.Authors, r, locked))) { s.Authors = Join(r.Authors); origins.From("authors"); }
        else if (r.Authors.Count == 0 && r.Artists.Count > 0 && !fill && !locked.Contains("authors") && Names.Split(s.Authors, false).All(n => r.Artists.Any(a => Names.KeyOf(a) == Names.KeyOf(n)))) s.Authors = null;
        if (r.Artists.Count > 0 && Can("artists", s.Artists)) s.Artists = Join(r.Artists);
        if (r.Narrators.Count > 0 && Can("narrators", s.Narrators)) s.Narrators = Join(r.Narrators);
        if (r.Genres.Count > 0 && Can("genres", s.Genres)) s.Genres = Join(GenreNames.Clean(r.Genres).Take(8));
        if (r.Tags.Count > 0 && Can("tags", s.Tags)) s.Tags = Join(r.Tags.Take(12));
        if (r.Publisher != null && Can("publisher", s.Publisher)) s.Publisher = r.Publisher;
        if (r.Year != null && Can("year", s.Year)) s.Year = r.Year;
        if (r.Status != null && Can("status", s.Status)) s.Status = r.Status;
        if (r.AgeRating != null && Can("ageRating", s.AgeRating)) s.AgeRating = r.AgeRating;
        if (r.Rating != null && !locked.Contains("rating") && (s.Rating == null || (fill ? asked.GetValueOrDefault("rating") == r.Provider : asked.GetValueOrDefault("rating") is not { } best || best == r.Provider || origins.Of("rating") != best))) { s.Rating = Math.Round(r.Rating.Value, 1); origins.From("rating"); }
        if (r.Language != null && s.Language == null && !locked.Contains("language")) s.Language = r.Language;

        var kind = s.Library?.Kind ?? LibraryKind.Comic;
        if (WantsCover(s, fill, replaceImages) && CoverFrom(kind, r.Provider, byHand) && await TakeCoverAsync(db, r, kind, ct) is { } c)
        {
            (s.CoverKey, s.CoverBlurhash, s.CoverAspect, s.CoverLocked) = (c.Thumb.Key, c.Thumb.Blurhash, c.Thumb.Aspect, true);
        }
        else await RecogniseAsync(db, s.CoverKey, r, ct);
        if (Takes(kind, r.Provider) && Wide(r) is { } backdrop && (NoBanner(s) || (replaceImages && s.BackdropSource != "chosen"))) await TakeBannerAsync(db, s, backdrop, r.Provider, ct);
        // The first source that knows the country has the last word, unless everything is replaced.
        if (r.Origin is { Length: 2 } from && (string.IsNullOrEmpty(s.Origin) || !fill)) s.Origin = from.ToLowerInvariant();
        if (r.LongStrip == true || (r.LongStrip != null && (s.LongStrip == null || !fill))) s.LongStrip = r.LongStrip;
        // Known at last, or better known: worth another look for a banner.
        if (NoBanner(s) && s.MetadataFetchedAt == null) s.BackdropCheckedAt = null;

        s.ProviderIds = AddIds(s.ProviderIds, r);
        s.Sources = origins.ToString();
        s.MetadataFetchedAt = DateTime.UtcNow;
    }

    private bool WantsCover(Series s, bool fill, bool replaceImages) =>
        !Locks(s.LockedFields).Contains("cover") && (replaceImages || s.CoverKey == null || (!fill && !s.CoverLocked && settings.GetBool("metadata.replaceCovers")));

    /// <summary>When the administrator chose the sources of pictures, those are asked in their own order, once everything else is known; an entry chosen by hand still gives its own cover.</summary>
    private bool CoverFrom(LibraryKind kind, string provider, bool byHand) => PictureOrder(kind).Count == 0 || (byHand && Takes(kind, provider));

    /// <summary>Until 2.2 those who drew were written with the authors: an answer that knows who did what puts them in their place.</summary>
    private static bool Mixed(string field, string? current, MetadataResult r, HashSet<string> locked)
    {
        if (locked.Contains(field) || r.Authors.Count == 0 || r.Artists.Count == 0) return false;
        var here = Names.Split(current, false).Select(Names.KeyOf).ToHashSet();
        return here.Count > r.Authors.Count && here.SetEquals(r.Authors.Concat(r.Artists).Select(Names.KeyOf));
    }

    /// <summary>The wide picture of an answer that may be taken.</summary>
    private RemoteImage? Wide(MetadataResult r) => r.Images.FirstOrDefault(x => x.Kind is ImageKind.Backdrop or ImageKind.Banner && Allowed(x));

    private async Task ApplyToItem(AppDb db, Item i, MetadataResult r, bool fill, bool replaceImages, CancellationToken ct, bool byHand = false)
    {
        var locked = Locks(i.LockedFields);
        var kind = i.Series?.Library?.Kind ?? LibraryKind.Book;
        var origins = new Origins(i.Sources, r.Provider);
        var asked = Chosen(kind);
        bool Can(string f, object? cur) { if (locked.Contains(f) || (!Empty(cur) && (fill ? asked.GetValueOrDefault(f) != r.Provider : asked.GetValueOrDefault(f) is { } q && q != r.Provider && origins.Of(f) == q))) return false; origins.From(f); return true; }

        if (r.Title != null && Can("title", i.Title)) i.Title = r.Title;
        if (r.Summary != null && fill && Foreign(i.Summary, i.Sources, i.LockedFields, i.Series?.Library) && !TextLanguage.IsNot(r.Summary, LanguageOf(i.Series?.Library))) { i.Summary = r.Summary; origins.From("summary"); }
        else if (r.Summary != null && Can("summary", i.Summary)) i.Summary = r.Summary;
        // Shops name the translator, the narrator and the preface along with the author: when the file already knows the author, a longer list is not better.
        var names = r.Authors;
        if (names.Count > 0 && !(SamePerson(i.Authors, string.Join(' ', names)) == true && names.Count > i.Authors!.Split(',').Length) && (Can("authors", i.Authors) || Mixed("authors", i.Authors, r, locked))) { i.Authors = Join(names); origins.From("authors"); }
        if (r.Artists.Count > 0 && Can("artists", i.Artists)) i.Artists = Join(r.Artists);
        if (r.Narrators.Count > 0 && Can("narrators", i.Narrators)) i.Narrators = Join(r.Narrators);
        if (r.Genres.Count > 0 && Can("genres", i.Genres)) i.Genres = Join(GenreNames.Clean(r.Genres).Take(6));
        if (r.Tags.Count > 0 && Can("tags", i.Tags)) i.Tags = Join(r.Tags.Take(12));
        if (r.Rating != null && !locked.Contains("rating") && (i.Rating == null || (fill ? asked.GetValueOrDefault("rating") == r.Provider : asked.GetValueOrDefault("rating") is not { } best || best == r.Provider || origins.Of("rating") != best))) { i.Rating = Math.Round(r.Rating.Value, 1); origins.From("rating"); }
        if (r.AgeRating != null && Can("ageRating", i.AgeRating)) i.AgeRating = r.AgeRating;
        if (r.Publisher != null && Can("publisher", i.Publisher)) i.Publisher = r.Publisher;
        if (r.Language != null && Can("language", i.Language)) i.Language = r.Language;
        // Book providers give the edition date (Audible: the audiobook's release); a year from the files is the better one.
        if (r.Year != null && !locked.Contains("year") && i.Year == null) i.Year = r.Year;
        if (r.OtherIds.GetValueOrDefault("isbn") is { } isbn && Can("isbn", i.Isbn)) i.Isbn = Isbn.Clean(isbn) ?? isbn;
        if (PlaceOf(r, i.Series) is { } place && Can("saga", i.Saga)) (i.Saga, i.SagaNumber) = (await SpellingAsync(db, place.Name.Trim(), i, ct), place.Number);
        // The first one knew the name of the series but not the number of the book.
        else if (i.Saga != null && i.SagaNumber == null && !locked.Contains("saga") && r.InSeries.FirstOrDefault(x => x.Number != null && SameSaga(x.Name, i.Saga)) is { } same) i.SagaNumber = same.Number;

        // A recording that has the cover of the paper book, for want of its own, takes its own when a source has it.
        var paper = kind == LibraryKind.Audiobook && fill && i.CoverKey != null && !locked.Contains("cover") && r.Images.Any(x => x.Kind == ImageKind.AudiobookCover)
            && (db.Artworks.Local.FirstOrDefault(a => a.Key == i.CoverKey) ?? await db.Artworks.FindAsync([i.CoverKey], ct)) is { Kind: ImageKind.Cover, Provider: not ("upload" or "link") };
        if (!locked.Contains("cover") && (replaceImages || i.CoverKey == null || paper) && CoverFrom(kind, r.Provider, byHand) && await TakeCoverAsync(db, r, kind, ct) is { } c && !(paper && c.Image.Kind != ImageKind.AudiobookCover))
        {
            (i.CoverKey, i.CoverBlurhash, i.CoverAspect, i.CoverLocked) = (c.Thumb.Key, c.Thumb.Blurhash, c.Thumb.Aspect, true);
        }
        else await RecogniseAsync(db, i.CoverKey, r, ct);
        if (i.Series is { } s)
        {
            if (Takes(kind, r.Provider) && Wide(r) is { } backdrop && NoBanner(s)) await TakeBannerAsync(db, s, backdrop, r.Provider, ct);
            if (NoBanner(s) && i.MetadataFetchedAt == null) s.BackdropCheckedAt = null;
        }
        i.Sources = origins.ToString();
        if (PerItem(kind)) Titles.Tidy(i);
        i.ProviderIds = AddIds(i.ProviderIds, r);
        i.MetadataFetchedAt = DateTime.UtcNow;
    }

    /// <summary>"Farseer", "Farseer Trilogy" and "The Farseer Trilogy": every source has its own way to write it. The one that is here already wins, or that of the folder.</summary>
    private static async Task<string> SpellingAsync(AppDb db, string name, Item i, CancellationToken ct)
    {
        if (SagaKey(name) is not { Length: > 1 } key) return name;
        var said = await db.Items.AsNoTracking().Where(x => x.Saga != null && x.Id != i.Id && x.Series!.Library!.Kind != LibraryKind.Comic && x.Series.Library.Kind != LibraryKind.Manga)
            .GroupBy(x => new { x.Saga, x.Authors }).Select(g => new { Name = g.Key.Saga!, g.Key.Authors, Books = g.Count(), Hand = g.Any(x => x.Custom) }).ToListAsync(ct);
        if (said.Where(x => SagaKey(x.Name) == key && SamePerson(x.Authors, i.Authors) != false).OrderByDescending(x => x.Hand).ThenByDescending(x => x.Books).ThenByDescending(x => x.Name.Length).FirstOrDefault() is { } here) return here.Name;
        return i.Series is { ItemCount: > 1 } folder && Titles.Shelf(folder.Name) is var shelf && SagaKey(shelf) == key ? shelf : name;
    }

    /// <summary>
    /// The series of books it is put in. A source may name two, a trilogy and the world it takes place in: in a folder that is called after the world, the
    /// trilogy says more. The first one otherwise, which is the main one.
    /// </summary>
    private static SeriesPlace? PlaceOf(MetadataResult r, Series? folder)
    {
        var places = r.InSeries.Where(x => x.Name.Trim().Length > 1).ToList();
        if (places.Count < 2 || folder == null || !SameSaga(places[0].Name, folder.Name) || Trilogy().IsMatch(places[0].Name)) return places.FirstOrDefault();
        return places.Skip(1).FirstOrDefault(x => x.Number != null && Trilogy().IsMatch(x.Name)) ?? places[0];
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\b(trilog\w*|duolog\w*|dilog\w*|tetralog\w*|quadrilog\w*|pentalog\w*|quartet|quintet|cycle|chronicles?|chroniques?|saga|трилогия|цикл)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    internal static partial System.Text.RegularExpressions.Regex Trilogy();

    /// <summary>"The Dune Chronicles" and "Dune" are one series of books.</summary>
    public static bool SameSaga(string a, string b) => SagaKey(a) is { Length: > 0 } x && x == SagaKey(b);
    public static string SagaKey(string? name) => string.Join(' ', NameParser.Normalize(name).Split(' ').Where(w => w is not ("the" or "series" or "serie" or "saga" or "cycle" or "chronicles" or "trilogy" or "trilogie" or "novels" or "le" or "la" or "les" or "de" or "du" or "des" or "of" or "a")));

    /// <summary>No banner, or only the window of glass the server drew while waiting for a real one.</summary>
    public static bool NoBanner(Series s) => s.BackdropKey == null || s.BackdropSource?.StartsWith("glass") == true;

    /// <summary>Downloads a wide picture and makes it the banner of a series. Nothing is saved here.</summary>
    public async Task<bool> TakeBannerAsync(AppDb db, Series s, RemoteImage image, string source, CancellationToken ct)
    {
        if (!Allowed(image) || await DownloadAsync(image.Url, $"{source}:{s.Id}:backdrop", ImageService.BackdropWidths, ct) is not { } b) return false;
        await CreditAsync(db, b.Key, source, image, ct);
        (s.BackdropKey, s.BackdropBlurhash, s.BackdropSource) = (b.Key, b.Blurhash, source);
        return true;
    }

    /// <summary>
    /// What the page of a series of books shows comes from its books. With one book, everything is that book's. With several: the summary and
    /// the publisher of the first one, everybody who wrote or reads them, their genres, and the average of their ratings.
    /// </summary>
    private async Task FollowItem(AppDb db, Item i, bool fill, CancellationToken ct)
    {
        var s = i.Series!;
        var books = await db.Items.Where(x => x.SeriesId == s.Id).OrderBy(x => x.IsSpecial).ThenBy(x => x.SortKey).ToListAsync(ct);
        var count = books.Count;
        var locked = Locks(s.LockedFields);
        bool Can(string f, object? cur) => !locked.Contains(f) && (Empty(cur) || (count == 1 && !fill));
        string? First(Func<Item, string?> of) => books.Select(of).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        string? All(Func<Item, string?> of, int max) => string.Join(", ", books.SelectMany(b => (of(b) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .GroupBy(v => v, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).Take(max).Select(g => g.Key)) is { Length: > 0 } joined ? joined : null;

        if (Can("summary", s.Summary) && First(b => b.Summary) is { } summary) s.Summary = summary;
        if (Can("genres", s.Genres) && All(b => b.Genres, 8) is { } genres) s.Genres = genres;
        if (Can("tags", s.Tags) && All(b => b.Tags, 12) is { } tags) s.Tags = tags;
        if (Can("authors", s.Authors) && (All(b => b.Authors, 6) is { } authors || count == 1)) s.Authors = All(b => b.Authors, 6);
        if (Can("artists", s.Artists) && (All(b => b.Artists, 6) is not null || count == 1)) s.Artists = All(b => b.Artists, 6);
        if (Can("narrators", s.Narrators) && All(b => b.Narrators, 6) is { } narrators) s.Narrators = narrators;
        if (Can("publisher", s.Publisher) && First(b => b.Publisher) is { } publisher) s.Publisher = publisher;
        if (Can("language", s.Language) && First(b => b.Language) is { } language) s.Language = language;
        if (Can("ageRating", s.AgeRating) && First(b => b.AgeRating) is { } age) s.AgeRating = age;
        if (Can("year", s.Year) && books.Min(b => b.Year) is { } year) s.Year = year;
        // The average moves with each book, unless the series itself was identified and has its own.
        if (!locked.Contains("rating") && (s.Rating == null || !ParseIds(s.Sources).ContainsKey("rating")) && books.Where(b => b.Rating != null).Select(b => b.Rating!.Value).DefaultIfEmpty(-1).Average() is >= 0 and var rating)
            s.Rating = Math.Round(rating, 1);
        if (count == 1) s.MetadataFetchedAt = DateTime.UtcNow;
        var lead = await db.Items.Where(x => x.SeriesId == s.Id && !x.IsSpecial).OrderBy(x => x.SortKey).Select(x => x.Id).FirstOrDefaultAsync(ct);
        if (!s.CoverLocked && (lead == i.Id || count == 1) && i.CoverKey != null)
        {
            s.CoverKey = i.CoverKey; s.CoverBlurhash = i.CoverBlurhash; s.CoverAspect = i.CoverAspect;
        }
        if (count == 1 && s.Library != null) s.SortName = Titles.Sort(s, i, s.Library.Kind, Titles.Order(settings.Get(Titles.Setting)));
        s.UpdatedAt = DateTime.UtcNow;
    }

    private async Task SaveSeries(AppDb db, Series s, CancellationToken ct)
    {
        Settle(s);
        await SaveAroundAsync(db, ct);
    }

    private static void Settle(Series s)
    {
        // Keep what the scanner put in the search text (item titles, umbrella folder) and add the new names and people.
        var words = NameParser.Normalize($"{s.Name} {s.OriginalName} {s.Authors} {s.Artists} {s.Narrators} {s.SearchText}").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        s.SortName = NameParser.SortName(s.Name);
        s.SearchText = string.Join(' ', words.Distinct());
        s.UpdatedAt = DateTime.UtcNow;
    }

    // ================================================================== ids and links

    public static Dictionary<string, string> ParseIds(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? []; }
        catch (JsonException) { return []; }
    }

    internal static string AddIds(string json, MetadataResult r)
    {
        var ids = ParseIds(json);
        // A number that is there stays, unless somebody asked for this very one.
        if (ByHand.Now != null || !ids.TryGetValue(r.Provider, out var has) || string.IsNullOrWhiteSpace(has)) ids[r.Provider] = r.ExternalId;
        foreach (var (k, v) in r.OtherIds) ids.TryAdd(k, v);
        return JsonSerializer.Serialize(ids);
    }

    private static string MergeIds(string json, Dictionary<string, string?> changes)
    {
        var ids = ParseIds(json);
        foreach (var (k, v) in changes)
        {
            var key = k.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(v)) ids.Remove(key); else ids[key] = v.Trim();
        }
        return JsonSerializer.Serialize(ids);
    }

    private string NameOf(string key) => providers.FirstOrDefault(p => p.Key == key)?.Name ?? key;

    /// <summary>Links to provider pages, shown on series and book pages.</summary>
    public List<ExternalLink> LinksFor(string providerIds, bool saga = false)
    {
        var links = new List<ExternalLink>();
        foreach (var (k, v) in ParseIds(providerIds))
        {
            var p = providers.FirstOrDefault(x => x.Key == k);
            var known = OtherSites.GetValueOrDefault(k);
            var url = (saga ? (p as IBookSeriesProvider)?.SeriesUrlFor(v) : null) ?? p?.UrlFor(v) ?? known.Url?.Replace("{id}", v);
            if (k == "wikipedia" && v.Split(':', 2) is [{ Length: 2 or 3 } lang, var page]) url = $"https://{lang}.wikipedia.org/wiki/{Uri.EscapeDataString(page)}";
            if (url != null) links.Add(new ExternalLink(k, p?.Name ?? known.Name ?? k, v, url));
        }
        return links;
    }

    /// <summary>Databases that are not asked for anything, but where the book has a page: their ids come from the sources that know them.</summary>
    public static readonly Dictionary<string, (string Name, string? Url)> OtherSites = new()
    {
        ["isbn"] = ("ISBN", "https://openlibrary.org/isbn/{id}"),
        ["episode"] = ("Page de l'épisode", "{id}"),
        ["mal"] = ("MyAnimeList", "https://myanimelist.net/manga/{id}"),
        ["mangaupdates"] = ("MangaUpdates", "https://www.mangaupdates.com/series/{id}"),
        ["goodreads"] = ("Goodreads", "https://www.goodreads.com/work/editions/{id}"),
        ["librarything"] = ("LibraryThing", "https://www.librarything.com/work/{id}"),
        ["babelio"] = ("Babelio", "https://www.babelio.com/livres/-/{id}"),
        ["isfdb"] = ("ISFDB", "https://www.isfdb.org/cgi-bin/title.cgi?{id}"),
        ["bnf"] = ("BnF", "https://catalogue.bnf.fr/ark:/12148/cb{id}"),
        ["wikipedia"] = ("Wikipedia", null),
        ["imdb"] = ("IMDb", "https://www.imdb.com/title/{id}/"),
        ["asin"] = ("Audible", null),
    };

    // ================================================================== safety and downloads

    private async Task<MetadataResult?> SafeGet(IMetadataProvider p, string id, CancellationToken ct)
    {
        try { return await p.GetAsync(id, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "{Provider} lookup of {Id} failed", p.Key, id.OneLine()); MetadataContext.Miss(); return null; }
    }

    private async Task<IReadOnlyList<MetadataCandidate>> SafeSearch(IMetadataProvider p, MetadataQuery q, CancellationToken ct)
    {
        try { return await p.SearchAsync(q, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "{Provider} search failed", p.Key); return []; }
    }

    /// <summary>Downloads a remote image (15 MB max) and stores it as WebP thumbnails under a stable key.</summary>
    public async Task<ThumbResult?> DownloadAsync(string url, string identity, int[]? widths, CancellationToken ct)
    {
        // A source that names a picture without its address must not cost the book everything else.
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || address.Scheme is not ("http" or "https")) return null;
        var key = ImageService.KeyFor($"{identity}|{url}");
        try
        {
            using var client = http.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(30);
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            // Wikimedia and others want to know who asks, and where to write to.
            req.Headers.TryAddWithoutValidation("User-Agent", ProviderBase.UserAgent);
            using var res = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!res.IsSuccessStatusCode || res.Content.Headers.ContentLength > 15_000_000) return null;
            await using var stream = await res.Content.ReadAsStreamAsync(ct);
            using var ms = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(buffer, ct)) > 0)
            {
                ms.Write(buffer, 0, read);
                if (ms.Length > 15_000_000) return null;
            }
            return images.Generate(ms.ToArray(), key, force: true, widths);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            log.LogDebug(ex, "Image download failed: {Url}", url.OneLine());
            return null;
        }
    }
}

public record ExternalLink(string Provider, string Name, string Id, string Url);
public record UnmatchedEntry(int Id, string Name, string Type);

public class MetadataJobStatus
{
    public bool Running { get; set; }
    public int LibraryId { get; set; }
    public string LibraryName { get; set; } = "";
    public RefreshMode Mode { get; set; }
    public int Total { get; set; }
    public int Done { get; set; }
    public int Matched { get; set; }
    public int Errors { get; set; }
    public string? Current { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public List<UnmatchedEntry> Unmatched { get; } = [];
}
