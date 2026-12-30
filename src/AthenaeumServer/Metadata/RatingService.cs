using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Athenaeum.Plugins;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Metadata;

/// <summary>What the readers of a source think of one edition: out of ten, and how many of them gave their opinion.</summary>
public record RatedTitle(string Title, string? Author, double Value, int Votes)
{
    /// <summary>What it is called in its translations.</summary>
    public IReadOnlyList<string> OtherTitles { get; init; } = [];
}

/// <summary>A source that says how many people rated a book: the opinion of a thousand counts more than that of four.</summary>
public interface IRatingSource
{
    Task<IReadOnlyList<RatedTitle>> RatingsAsync(MetadataQuery q, CancellationToken ct);
}

/// <summary>
/// A rating for everything that has none. The source that knows a book best often has no opinion of it: MangaDex keeps its own apart, ComicVine, Apple's
/// directory of podcasts and AudioSilo have none at all. So the others are asked, in the background, and first for the page somebody is looking at.
/// </summary>
public partial class RatingService(IDbContextFactory<AppDb> dbf, SettingsService settings, MetadataService meta, IEnumerable<IMetadataProvider> providers, ILogger<RatingService> log) : BackgroundService
{
    private readonly Channel<int> _first = Channel.CreateUnbounded<int>();
    private readonly ConcurrentDictionary<int, byte> _soon = new();
    /// <summary>A source said "not so fast": nothing is asked until then, but for the page that somebody opens.</summary>
    private DateTime _rest;
    public string? Current { get; private set; }
    public bool On => settings.GetBool("ratings.search");

    /// <summary>Is the rating of this series, or of one of its books, being looked for?</summary>
    public bool Busy(int series) => _soon.ContainsKey(series);
    /// <summary>Somebody looks at this page: before the others.</summary>
    public void Soon(int series) { if (On && _soon.TryAdd(series, 0)) _first.Writer.TryWrite(series); }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(int.TryParse(Environment.GetEnvironmentVariable("ATHENAEUM_RATINGS_DELAY"), out var s) ? s : 50), ct);
        while (!ct.IsCancellationRequested)
        {
            var worked = false; await Background.Desk.TurnAsync(Background.Desk.Ratings, ct);
            try
            {
                await NewKeyAsync(ct);
                while (_first.Reader.TryRead(out var id))
                    try { await SeriesAsync(id, 15, ct); worked = true; }
                    finally { _soon.TryRemove(id, out _); }
                if (On && DateTime.UtcNow >= _rest && await NextAsync(ct) is { } next) { await SeriesAsync(next, 5, ct); worked = true; await Background.Courtesy.GiveWayAsync(ct); }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) { log.LogWarning(ex, "Ratings"); Background.Desk.Fail(Background.Desk.Ratings, Current ?? "", ex.Message); await Task.Delay(TimeSpan.FromMinutes(1), ct); }
            Current = null;
            if (worked) { Background.Desk.Did(Background.Desk.Ratings); continue; }
            using var rest = CancellationTokenSource.CreateLinkedTokenSource(ct);
            rest.CancelAfter(TimeSpan.FromMinutes(1));
            try { await _first.Reader.WaitToReadAsync(rest.Token); } catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        }
    }

    private static DateTime Again => DateTime.UtcNow.AddDays(-30);
    private static DateTime Later => DateTime.UtcNow.AddDays(-30).AddHours(2);
    // After the metadata pass, which knows their numbers and often finds the rating as well; or once somebody has identified them.
    private static IQueryable<Item> Unrated(AppDb db) => db.Items.Where(i => i.Rating == null && (i.RatingCheckedAt == null || i.RatingCheckedAt < Again) && !i.LockedFields.Contains("rating")
        && (i.Series!.Library!.Kind == LibraryKind.Book || i.Series.Library.Kind == LibraryKind.Audiobook) && (i.MetadataFetchedAt != null || (i.Series.Library.FetchMetadata && i.MetadataCheckedAt != null)));
    // With the key of Podchaser, every podcast is asked for, once a month: its rating there is worth more than the reviews at Apple, and its episodes have theirs.
    private static IQueryable<Series> UnratedSeries(AppDb db, bool pod) => db.Series.Where(s => (s.RatingCheckedAt == null || s.RatingCheckedAt < Again)
        && ((s.Rating == null && !s.LockedFields.Contains("rating")) || (pod && s.Library!.Kind == LibraryKind.Podcast))
        && s.Library!.Kind != LibraryKind.Book && s.Library.Kind != LibraryKind.Audiobook && (s.MetadataFetchedAt != null || (s.Library.FetchMetadata && s.MetadataCheckedAt != null)));

    /// <summary>Whoever gave its key wants it, whether it is in the order of the sources or not.</summary>
    private PodchaserProvider? Pod => providers.OfType<PodchaserProvider>().FirstOrDefault(p => p.IsConfigured && meta.Allowed(p) && settings.GetBool("ratings.podchaser") && (p.Points is null or > 100));

    private (int Key, DateTime At) _refused;

    /// <summary>The key of Podchaser has just been given: the podcasts that were rated by the reviews at Apple are looked at once more. A key that is refused is tried again when it changes, or an hour later.</summary>
    private async Task NewKeyAsync(CancellationToken ct)
    {
        var pod = providers.OfType<PodchaserProvider>().FirstOrDefault(p => p.IsConfigured && meta.Allowed(p));
        if (pod != null == settings.GetBool("ratings.podchaser")) return;
        if (pod != null)
        {
            if (_refused.Key == pod.Written && _refused.At > DateTime.UtcNow.AddHours(-1)) return;
            if (!await pod.OpensAsync(ct)) { _refused = (pod.Written, DateTime.UtcNow); return; }
            await using var db = await dbf.CreateDbContextAsync(ct);
            await db.Series.Where(s => s.Library!.Kind == LibraryKind.Podcast).ExecuteUpdateAsync(u => u.SetProperty(s => s.RatingCheckedAt, (DateTime?)null), ct);
        }
        settings.Save(new Dictionary<string, string> { ["ratings.podchaser"] = pod != null ? "true" : "false" });
    }

    public async Task<(int Waiting, int Without)> CountAsync(AppDb db, CancellationToken ct) =>
        (await Unrated(db).CountAsync(ct) + await UnratedSeries(db, Pod != null).CountAsync(ct),
         await db.Items.CountAsync(i => i.Rating == null && (i.Series!.Library!.Kind == LibraryKind.Book || i.Series.Library.Kind == LibraryKind.Audiobook), ct)
            + await db.Series.CountAsync(s => s.Rating == null && s.Library!.Kind != LibraryKind.Book && s.Library.Kind != LibraryKind.Audiobook, ct));

    /// <summary>Everything that has none is asked again.</summary>
    public async Task RestartAsync(CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        await db.Items.Where(i => i.Rating == null).ExecuteUpdateAsync(u => u.SetProperty(i => i.RatingCheckedAt, (DateTime?)null), ct);
        await db.Series.Where(s => s.Rating == null).ExecuteUpdateAsync(u => u.SetProperty(s => s.RatingCheckedAt, (DateTime?)null), ct);
        _first.Writer.TryWrite(0);
    }

    /// <summary>The newest first: it is what people look at.</summary>
    private async Task<int?> NextAsync(CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var item = await Unrated(db).OrderBy(i => i.RatingCheckedAt != null).ThenByDescending(i => i.AddedAt).Select(i => new { i.SeriesId, i.AddedAt, i.RatingCheckedAt }).FirstOrDefaultAsync(ct);
        var series = await UnratedSeries(db, Pod != null).OrderBy(s => s.RatingCheckedAt != null).ThenByDescending(s => s.AddedAt).Select(s => new { s.Id, s.AddedAt, s.RatingCheckedAt }).FirstOrDefaultAsync(ct);
        if (item == null || series == null) return item?.SeriesId ?? series?.Id;
        if (item.RatingCheckedAt == null != (series.RatingCheckedAt == null)) return item.RatingCheckedAt == null ? item.SeriesId : series.Id;
        return item.AddedAt >= series.AddedAt ? item.SeriesId : series.Id;
    }

    private async Task SeriesAsync(int id, int max, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.Series.AsNoTracking().Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct) is not { Library: { } lib } s) return;
        MetadataContext.Language.Value = lib.MetadataLanguage;
        if (!MetadataService.PerItem(lib.Kind))
        {
            if (!await UnratedSeries(db, Pod != null).AnyAsync(x => x.Id == id, ct)) return;
            Current = s.Name;
            if (s.Language is { Length: >= 2 } read) MetadataContext.Language.Value = read[..2].ToLowerInvariant();
            var (found, waiting) = await TryAsync(() => lib.Kind == LibraryKind.Podcast ? OfShowAsync(s, lib, ct) : OfDrawnAsync(s, lib, ct), s.Name);
            await db.Series.Where(x => x.Id == id).ExecuteUpdateAsync(u => u.SetProperty(x => x.RatingCheckedAt, waiting ? Later : DateTime.UtcNow), ct);
            if (found is not { } r) return;
            // Read again: the sources took their time, and somebody may have identified it since.
            var now = await db.Series.FirstOrDefaultAsync(x => x.Id == id && (x.Rating == null || r.Source == "podchaser") && !x.LockedFields.Contains("rating"), ct);
            if (now == null) return;
            (now.Rating, now.Sources) = (Math.Round(r.Value, 1), From(now.Sources, r.Source));
            await db.SaveChangesAsync(ct);
            return;
        }
        foreach (var i in await Unrated(db).AsNoTracking().Where(i => i.SeriesId == id).OrderBy(i => i.RatingCheckedAt != null).ThenBy(i => i.SortKey).Take(max).ToListAsync(ct))
        {
            Current = i.Title ?? s.Name;
            // A book in French is rated by those who read French, whatever the language of the library.
            MetadataContext.Language.Value = i.Language is { Length: >= 2 } own ? own[..2].ToLowerInvariant() : lib.MetadataLanguage;
            var (found, waiting) = await TryAsync(() => OfBookAsync(i, s, lib, ct), Current);
            await db.Items.Where(x => x.Id == i.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.RatingCheckedAt, waiting ? Later : DateTime.UtcNow), ct);
            if (waiting) break;
            if (found is not { } r || await db.Items.FirstOrDefaultAsync(x => x.Id == i.Id && x.Rating == null, ct) is not { } now) continue;
            (now.Rating, now.Sources) = (Math.Round(r.Value, 1), From(now.Sources, r.Source));
            await db.SaveChangesAsync(ct);
        }
        await AverageAsync(db, id, ct);
    }

    /// <summary>The rating of a series of books is the average of theirs, unless it has one of its own.</summary>
    internal static async Task AverageAsync(AppDb db, int id, CancellationToken ct)
    {
        var s = await db.Series.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s == null || s.LockedFields.Split(',').Contains("rating") || (s.Rating != null && MetadataService.ParseIds(s.Sources).ContainsKey("rating"))) return;
        var all = await db.Items.Where(i => i.SeriesId == id && i.Rating != null).Select(i => i.Rating!.Value).ToListAsync(ct);
        if (all.Count == 0) return;
        s.Rating = Math.Round(all.Average(), 1);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Written by hand: no source is behind it any more.</summary>
    internal static string Unsaid(string sources) { var of = MetadataService.ParseIds(sources); return of.Remove("rating") ? JsonSerializer.Serialize(of) : sources; }
    private static string From(string sources, string key) { var of = MetadataService.ParseIds(sources); of["rating"] = key; return JsonSerializer.Serialize(of); }

    /// <summary>Waiting: a source could not answer for now, and it might have known. It is asked again two hours later.</summary>
    private async Task<((double Value, string Source)? Found, bool Waiting)> TryAsync(Func<Task<(double, string)?>> look, string name)
    {
        var missed = MetadataContext.Missed.Value = new(false);
        try { var r = await look(); if (r == null && missed.Value) _rest = DateTime.UtcNow.AddMinutes(5); return (r, r == null && missed.Value); }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogDebug(ex, "Rating of {Name}", name); return (null, false); }
    }

    // ------------------------------------------------------------------ who is asked

    /// <summary>Only sources that an administrator uses somewhere: the open ones to begin with, and Audible for who chose it.</summary>
    private IMetadataProvider? Source(string key, Library lib)
    {
        var used = Enum.GetValues<LibraryKind>().Select(k => settings.Get(MetadataService.OrderKey(k))).Append(lib.MetadataProviders ?? "").SelectMany(o => o.Split(',', StringSplitOptions.TrimEntries)).Contains(key, StringComparer.OrdinalIgnoreCase);
        return used ? providers.FirstOrDefault(p => p.Key == key && p.IsConfigured && meta.Allowed(p)) : null;
    }

    private static readonly string[] Manga = ["anilist", "mangadex", "mal", "kitsu", "mangaupdates", "mangabaka", "bangumi"];

    private async Task<(double, string)?> OfBookAsync(Item i, Series s, Library lib, CancellationToken ct)
    {
        var q = meta.ItemQuery(i, s, lib); var ids = MetadataService.ParseIds(i.ProviderIds); var audio = lib.Kind == LibraryKind.Audiobook;
        // Those who listened to this very recording; then those who read the book.
        foreach (var key in audio ? new[] { "audible", "audnexus", "hardcover" } : ["hardcover"])
            if (Source(key, lib) is { } p && (ids.TryGetValue(key, out var id) || (key == "audnexus" && ids.TryGetValue("audible", out id))) && (await p.GetAsync(id, ct))?.Rating is { } own) return (own, key);
        if (q.Author == null) return null;
        var saga = new[] { i.Saga, s.Name }.OfType<string>().ToList();
        if (await ReadersAsync(q with { Kind = MediaKind.Book }, lib, t => t.OtherTitles.Prepend(t.Title).Any(n => SameBook(n, q.Title, saga)) && MetadataService.SamePerson(t.Author, q.Author) == true, ct) is { } r) return r;
        foreach (var key in audio ? new[] { "audible", "hardcover", "googlebooks", "fantlab" } : ["hardcover", "googlebooks", "fantlab", "audible"])
        {
            if (Source(key, lib) is not { } p) continue;
            var kind = key == "audible" ? MediaKind.Audiobook : MediaKind.Book;
            var best = (await p.SearchAsync(q with { Kind = kind, Isbn = null, Title = MetadataService.Bare(q.Title) }, ct)).FirstOrDefault(c => SameBook(c.Title, q.Title, saga) && MetadataService.SamePerson(c.Author, q.Author) == true);
            if (best != null && (await p.GetAsync(best.ExternalId, ct))?.Rating is { } other) return (other, key);
        }
        return null;
    }

    private async Task<(double, string)?> OfDrawnAsync(Series s, Library lib, CancellationToken ct)
    {
        var ids = MetadataService.ParseIds(s.ProviderIds); var names = new[] { s.Name, s.OriginalName }.OfType<string>().Distinct().ToList();
        // A manhwa in a library of comics is known where manga are.
        if (lib.Kind == LibraryKind.Manga || s.Origin is "jp" or "kr" or "cn")
        {
            foreach (var key in Manga)
                if (ids.TryGetValue(key, out var id) && Source(key, lib) is { } p && (await p.GetAsync(id, ct))?.Rating is { } known) return (known, key);
            foreach (var key in Manga.Where(k => !ids.ContainsKey(k)))
                if (Source(key, lib) is { } p)
                    foreach (var name in names)
                        if ((await p.SearchAsync(meta.SeriesQuery(s, lib, name) with { Kind = MediaKind.Manga }, ct)).OrderByDescending(c => c.Score).FirstOrDefault() is { } best && best.Score >= meta.MinScore && (await p.GetAsync(best.ExternalId, ct))?.Rating is { } found) return (found, key);
        }
        // The opinion of a series is that of its volumes.
        var q = meta.SeriesQuery(s, lib, MetadataService.Bare(s.Name)) with { Kind = MediaKind.Comic };
        var people = new[] { s.Authors, s.Artists }.OfType<string>().ToList();
        if (await ReadersAsync(q, lib, t => names.Any(n => IsVolumeOf(t.Title, MetadataService.Bare(n))) && (people.Count == 0 || people.Any(a => MetadataService.SamePerson(t.Author, a) == true)), ct, alone: people.Count == 0) is { } r) return r;
        if (people.Count > 0 && Source("hardcover", lib) is { } h && (await h.SearchAsync(q with { Kind = MediaKind.Book }, ct)).FirstOrDefault(c => names.Any(n => IsVolumeOf(c.Title, MetadataService.Bare(n))) && people.Any(a => MetadataService.SamePerson(c.Author, a) == true)) is { } hit
            && (await h.GetAsync(hit.ExternalId, ct))?.Rating is { } last) return (last, "hardcover");
        return null;
    }

    private async Task<(double, string)?> OfShowAsync(Series s, Library lib, CancellationToken ct)
    {
        var ids = MetadataService.ParseIds(s.ProviderIds); var q = meta.SeriesQuery(s, lib);
        async Task<string?> At(IMetadataProvider p) => ids.TryGetValue(p.Key, out var id) ? id
            : (await p.SearchAsync(q, ct)).OrderByDescending(c => c.Score).FirstOrDefault() is { } best && best.Score >= meta.MinScore ? best.ExternalId : null;
        if (Pod is { } pod)
        {
            // Its number at Apple says exactly which show it is; a name alone may be that of another.
            var number = ids.GetValueOrDefault("itunes")?.Split('@')[0];
            var votes = number is { Length: > 0 } ? await pod.VotesAsync(number, true, ct) : await At(pod) is { } there ? await pod.VotesAsync(there, false, ct) : null;
            if (votes != null) await OfEpisodesAsync(s.Id, votes, ct);
            if (votes?.Average is { } r) return (r, "podchaser");
        }
        if (s.Rating != null) return null;
        // Apple keeps its average to itself, and gives what the last five hundred listeners wrote.
        if (Source("itunes", lib) is ITunesProvider apple && await At(apple) is { } show && await apple.ReviewsAsync(show, ct) is { } written) return (written.Value, "itunes");
        return null;
    }

    private async Task OfEpisodesAsync(int series, PodchaserProvider.Votes votes, CancellationToken ct)
    {
        if (votes.Episodes.Count == 0) return;
        var byGuid = votes.Episodes.Where(e => e.Guid != null).GroupBy(e => e.Guid!).ToDictionary(g => g.Key, g => g.First().Average);
        var byTitle = votes.Episodes.GroupBy(e => NameParser.Normalize(e.Title)).Where(g => g.Key.Length > 3 && g.Count() == 1).ToDictionary(g => g.Key, g => g.First().Average);
        await using var db = await dbf.CreateDbContextAsync(ct);
        foreach (var i in await db.Items.Where(i => i.SeriesId == series && !i.LockedFields.Contains("rating")).ToListAsync(ct))
        {
            if (!(MetadataService.ParseIds(i.ProviderIds).GetValueOrDefault("guid") is { } guid && byGuid.TryGetValue(guid, out var value)) && !(i.Title != null && byTitle.TryGetValue(NameParser.Normalize(i.Title), out value))) continue;
            (i.Rating, i.Sources, i.RatingCheckedAt) = (value, From(i.Sources, "podchaser"), DateTime.UtcNow);
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// What the readers say of these titles. Each source: its editions together, each with the weight of its votes. Between two sources, the one that heard
    /// more people. "Alone": nobody knows the author here, so the titles that were found must all be by the same one.
    /// </summary>
    private async Task<(double, string)?> ReadersAsync(MetadataQuery q, Library lib, Func<RatedTitle, bool> same, CancellationToken ct, bool alone = false)
    {
        (double Value, string Source, int Votes)? best = null;
        foreach (var key in new[] { "openlibrary", "itunes" })
        {
            if (Source(key, lib) is not IRatingSource source) continue;
            var list = (await source.RatingsAsync(q, ct)).Where(t => t.Votes > 0 && t.Value > 0 && same(t)).ToList();
            if (alone && list.Count > 0) { var first = list.MaxBy(t => t.Votes)!; if (list.Any(t => MetadataService.SamePerson(t.Author, first.Author) != true)) continue; }
            var votes = list.Sum(t => t.Votes);
            if (votes >= 5 && votes > (best?.Votes ?? 0)) best = (list.Sum(t => t.Value * t.Votes) / votes, key, votes);
            if (votes >= 100) break;
        }
        return best is { } b ? (b.Value, b.Source) : null;
    }

    // ------------------------------------------------------------------ the same book

    /// <summary>
    /// "Dune" and "Dune: Deluxe Edition"; "Mistborn: The Final Empire", "Millénium 1 - Les Hommes qui n'aimaient pas les femmes" or "L'Assassin royal (Tome 2) - L'Assassin
    /// du roi", and the same without the name of the series. Not two books of one series. Whoever asks has checked the author.
    /// </summary>
    internal static bool SameBook(string a, string b, IEnumerable<string> series)
    {
        var known = series.Select(MetadataService.SagaKey).Where(k => k.Length > 0).ToHashSet();
        bool Series(string key) => known.Contains(MetadataService.SagaKey(Ending().Replace(key, "")));
        var (x, y) = (Key(a), Key(b));
        if (x.Length == 0 || y.Length == 0) return false;
        if (x == y) return true;
        foreach (var (title, whole) in new[] { (a, y), (b, x) })
            foreach (var (before, after) in Cuts(title))
            {
                // Its own name comes last. A single word there may be anything, unless what stands before is the series.
                if (after == whole && (after.Contains(' ') || Series(before))) return true;
                // A subtitle; but what follows the name of the series is another book.
                if (before == whole && !Series(whole)) return true;
            }
        return false;

        static string Clean(string t) => Regex.Replace(t, @"\s*[\(\[][^\)\]]*[\)\]]", "").Trim();
        static string Key(string t) => NameParser.Normalize(Extra().Replace(Clean(t), ""));
        static IEnumerable<(string Before, string After)> Cuts(string t)
        {
            var c = Clean(t);
            foreach (Match m in Regex.Matches(c, @"\s*:\s+|\s+[-–—]\s+")) if (m.Index > 1) yield return (Key(c[..m.Index]), Key(c[(m.Index + m.Length)..]));
        }
    }

    [GeneratedRegex(@"\s+(?:(?:vol|volume|tome|t|book|livre|band|tomo)\s+)?\d+$")] private static partial Regex Ending();
    [GeneratedRegex(@"\s*[,:\-–]?\s*\b(a novel|roman|unabridged|the graphic novel|(?:deluxe|illustrated|anniversary|special|collector'?s|\d+\w* anniversary) edition|édition \w+)\s*$", RegexOptions.IgnoreCase)] private static partial Regex Extra();
    [GeneratedRegex(@"^[\s,:;\-–(\[]*(?:$|(?:vol(?:ume)?|v|tome|t|book|livre|band|tomo|issue|n°|том|compendium|omnibus|deluxe|complete|collection|master edition|book)\b|#|\d)", RegexOptions.IgnoreCase)] private static partial Regex VolumeWord();

    // " - Astérix et les Goths - n°3"
    [GeneratedRegex(@"^\s*[:\-–,].*(?:\b(?:vol(?:ume)?|tome|t|book|livre|band|tomo|issue|том)\b\.?|n°|#)\s*\d+\s*$", RegexOptions.IgnoreCase)] private static partial Regex Numbered();

    /// <summary>"Invincible, Vol. 3: Perfect Strangers" is a volume of Invincible; "Invincible Iron Man" is not.</summary>
    internal static bool IsVolumeOf(string title, string series) =>
        title.Trim() is var t && series.Trim() is { Length: > 0 } s && (t.StartsWith(s, StringComparison.OrdinalIgnoreCase) ? VolumeWord().IsMatch(t[s.Length..]) || Numbered().IsMatch(t[s.Length..]) : NameParser.Normalize(t) == NameParser.Normalize(s));
}
