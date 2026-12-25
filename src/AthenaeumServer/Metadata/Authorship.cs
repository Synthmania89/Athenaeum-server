using System.Collections.Concurrent;
using System.Threading.Channels;
using Athenaeum.Plugins;
using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Metadata;

/// <summary>A name that the answers about a title give, and how many of those that name somebody (<paramref name="Of"/>) give it.</summary>
public record AuthorVote(string Name, int Count, int Of, List<string> Sources, string Title);

/// <summary>
/// Who wrote it, when the chosen entry does not say: sources have entries without an author, next to others about the same book that have one.
/// And the work that goes on after an administrator chose: the choice is written down at once, the other sources complete it afterwards, whether
/// or not the page is still open.
/// </summary>
public partial class MetadataService
{
    // ------------------------------------------------------------------ who wrote it

    /// <summary>The last answers to "Identify", for a quarter of an hour.</summary>
    private readonly ConcurrentDictionary<string, (DateTime At, List<MetadataCandidate> List)> _asked = new();

    private List<MetadataCandidate> Remember(string what, List<MetadataCandidate> list)
    {
        foreach (var old in _asked.Where(x => x.Value.At < DateTime.UtcNow.AddMinutes(-15)).Select(x => x.Key).ToList()) _asked.TryRemove(old, out _);
        _asked[what] = (DateTime.UtcNow, list);
        return list;
    }
    private List<MetadataCandidate> Remembered(string what) => _asked.TryGetValue(what, out var x) ? x.List : [];

    /// <summary>What the answers with one of these titles say of the author, the most frequent names first.</summary>
    internal static List<AuthorVote> Votes(IEnumerable<string?> titles, IEnumerable<MetadataCandidate> all)
    {
        var wanted = titles.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => Bare(t!)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var about = all.Select(c => (C: c, Names: Names.Split(c.Author, false).Take(4).ToList()))
            .Where(x => x.Names.Count > 0 && wanted.Any(t => ProviderBase.TitleScore(t, Bare(x.C.Title)) >= .85)).DistinctBy(x => (x.C.Provider, x.C.ExternalId)).ToList();
        return about.SelectMany(x => x.Names.Select(n => (Name: n, x.C))).GroupBy(x => Names.KeyOf(x.Name))
            .Select(g => new AuthorVote(g.GroupBy(x => x.Name).OrderByDescending(n => n.Count()).First().Key, g.Count(), about.Count, g.Select(x => x.C.Provider).Distinct().ToList(), g.First().C.Title))
            .OrderByDescending(v => v.Count).ThenByDescending(v => v.Sources.Count).Take(12).ToList();
    }

    /// <summary>The names that more than half of them give, or nobody: two books may have the same title.</summary>
    internal static string? Agreed(List<AuthorVote> votes, int least) => Join(votes.Where(v => v.Count >= least && v.Count * 2 > v.Of).Take(3).Select(v => v.Name));

    /// <summary>The sources of the library, asked for the title alone. For a comic, those of books too: many albums are only there.</summary>
    private async Task<List<MetadataCandidate>> AskTitleAsync(Library lib, MetadataQuery q, CancellationToken ct)
    {
        q = q with { Title = Bare(q.Title), Author = null, Isbn = null, Ids = null, Year = null };
        var own = ProvidersFor(lib);
        var all = await IdentifyAsync(own, q, ct);
        if (lib.Kind is LibraryKind.Comic or LibraryKind.Manga)
            all.AddRange(await IdentifyAsync(providers.Where(p => p.Key is "openlibrary" or "inventaire" or "googlebooks" && p.IsConfigured && Allowed(p) && !own.Contains(p)).ToList(), q with { Kind = MediaKind.Book }, ct));
        return all;
    }

    /// <summary>The authors somebody could choose from, for a book that has none.</summary>
    public async Task<List<AuthorVote>> SuggestAuthorsAsync(bool ofItem, int id, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var i = ofItem ? await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(s => s!.Library).FirstOrDefaultAsync(x => x.Id == id, ct) : null;
        var s = ofItem ? i?.Series : await db.Series.AsNoTracking().Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s?.Library == null || s.Library.Kind == LibraryKind.Podcast) return [];
        UseLanguageOf(s.Library);
        var q = i != null && PerItem(s.Library.Kind) ? ItemQuery(i, s, s.Library) : SeriesQuery(s, s.Library);
        var titles = new[] { q.Title, s.Name, s.OriginalName };
        var votes = Votes(titles, Remembered($"{(ofItem ? "item" : "series")}:{id}"));
        return votes.Count > 0 ? votes : Votes(titles, await AskTitleAsync(s.Library, q, ct));
    }

    private async Task NameAuthorAsync(Item i, Library lib, int least, CancellationToken ct)
    {
        if (!Empty(i.Authors) || !Empty(i.Artists) || Locks(i.LockedFields).Contains("authors")) return;
        var q = ItemQuery(i, i.Series!, lib);
        i.Authors = Agreed(Votes([q.Title], await AskTitleAsync(lib, q, ct)), least);
    }

    private async Task NameAuthorAsync(Series s, Library lib, int least, CancellationToken ct)
    {
        if (!Empty(s.Authors) || !Empty(s.Artists) || lib.Kind == LibraryKind.Podcast || Locks(s.LockedFields).Contains("authors")) return;
        var q = SeriesQuery(s, lib);
        s.Authors = Agreed(Votes([q.Title, s.OriginalName], await AskTitleAsync(lib, q, ct)), least);
    }

    /// <summary>The names a source gave for the entry before this one go with it. Those of the file, and those somebody typed, stay.</summary>
    private static (string? Authors, string? Artists, string? Narrators) WithoutOldNames(string? authors, string? artists, string? narrators, string sources, string locks)
    {
        var from = ParseIds(sources); var locked = Locks(locks);
        string? Kept(string field, string? value) => from.ContainsKey(field) && !locked.Contains(field) ? null : value;
        return (Kept("authors", authors), Kept("artists", artists), Kept("narrators", narrators));
    }

    /// <summary>
    /// Names somebody typed or chose, on a book (<paramref name="i"/>) or on a series, and locked there. A series of one book and that book say the
    /// same; a series of several gathers what its books say.
    /// </summary>
    internal static async Task WriteAsync(AppDb db, Series s, Item? i, string field, string? names, CancellationToken ct)
    {
        string Lock(string locks) => Locks(locks).Contains(field) ? locks : locks.Length == 0 ? field : $"{locks},{field}";
        void OnSeries(string? v, bool locked)
        {
            switch (field) { case "authors": s.Authors = v; break; case "artists": s.Artists = v; break; case "narrators": s.Narrators = v; break; default: return; }
            if (locked) s.LockedFields = Lock(s.LockedFields);
        }
        void OnItem(Item x)
        {
            switch (field) { case "authors": x.Authors = names; break; case "artists": x.Artists = names; break; case "narrators": x.Narrators = names; break; default: x.Guests = names; break; }
            x.LockedFields = Lock(x.LockedFields);
        }
        var perItem = PerItem(s.Library!.Kind);
        if (i == null)
        {
            OnSeries(names, true);
            if (perItem && await db.Items.Where(x => x.SeriesId == s.Id).Take(2).ToListAsync(ct) is [var only]) OnItem(only);
            return;
        }
        OnItem(i);
        if (field == "guests") return;
        var books = await db.Items.Where(x => x.SeriesId == s.Id).OrderBy(x => x.SortKey).ToListAsync(ct);
        // The only book of its series: one page or the other, it is the same book.
        if (books.Count == 1) { OnSeries(names, true); return; }
        // A volume of a comic: the series says who made the others.
        if (!perItem || Locks(s.LockedFields).Contains(field)) return;
        var all = books.SelectMany(b => Names.Split(field switch { "authors" => b.Authors, "artists" => b.Artists, _ => b.Narrators }, true)).GroupBy(Names.KeyOf).OrderByDescending(g => g.Count()).Take(6).Select(g => g.First());
        OnSeries(Join(all), false);
    }

    // ------------------------------------------------------------------ afterwards

    private readonly Channel<(int Series, Func<CancellationToken, Task> Work)> _later = Channel.CreateUnbounded<(int, Func<CancellationToken, Task>)>();
    private readonly ConcurrentDictionary<int, int> _busy = new();
    /// <summary>The sources are still being asked about this series or one of its books: the page looks again in a moment.</summary>
    public bool Busy(int seriesId) => _busy.ContainsKey(seriesId);
    /// <summary>Something new was written on a series or one of its books.</summary>
    public event Action<int>? Changed;

    private void Later(int seriesId, Func<CancellationToken, Task> work)
    {
        _busy.AddOrUpdate(seriesId, 1, (_, n) => n + 1);
        // What goes on after a request is still what somebody asked for.
        var now = ByHand.Now;
        _later.Writer.TryWrite((seriesId, async ct => { ByHand.Now = now; await work(ct); }));
    }

    private async Task WorkLaterAsync(CancellationToken ct)
    {
        await foreach (var (series, work) in _later.Reader.ReadAllAsync(ct))
        {
            try { await work(ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) { log.LogWarning(ex, "Completing series {Series} failed", series); }
            finally
            {
                if (_busy.AddOrUpdate(series, 0, (_, n) => n - 1) <= 0) _busy.TryRemove(new KeyValuePair<int, int>(series, 0));
                Changed?.Invoke(series);
            }
        }
    }

    /// <summary>After an update from before 2.3: books that were identified without an author, and podcasts whose episodes all said the same.</summary>
    private async Task CatchUpOnceAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(int.TryParse(Environment.GetEnvironmentVariable("ATHENAEUM_CATCHUP_DELAY"), out var s) ? s : 60), ct);
            await using var db = await dbf.CreateDbContextAsync(ct);
            if (await db.Settings.FindAsync([Upgrades.MetadataTodo], ct) is not { } todo) return;
            foreach (var id in await db.Series.Where(x => x.Library!.Kind == LibraryKind.Podcast && (x.ProviderIds.Contains("\"rss\"") || x.ProviderIds.Contains("\"itunes\"") || x.ProviderIds.Contains("\"podcastindex\""))).Select(x => x.Id).ToListAsync(ct)) CompleteEpisodes(id);
            // Found somewhere, and nobody is named: one after the other, without hurry.
            foreach (var id in await db.Items.Where(i => !i.Custom && i.Authors == null && i.Sources != "{}" && (i.Series!.Library!.Kind == LibraryKind.Book || i.Series.Library.Kind == LibraryKind.Audiobook)).Select(i => i.Id).ToListAsync(ct))
            {
                await Background.Courtesy.GiveWayAsync(ct);
                db.ChangeTracker.Clear();
                if (await db.Items.Include(x => x.Series).ThenInclude(x => x!.Library).FirstOrDefaultAsync(x => x.Id == id, ct) is not { Series.Library: not null } i) continue;
                UseLanguageOf(i.Series.Library);
                await NameAuthorAsync(i, i.Series.Library, 2, ct);
                if (Empty(i.Authors)) continue;
                await FollowItem(db, i, true, ct);
                await SaveAroundAsync(db, ct);
                Changed?.Invoke(i.SeriesId);
            }
            foreach (var id in await db.Series.Where(x => !x.Custom && x.Authors == null && x.Artists == null && x.Sources != "{}" && (x.Library!.Kind == LibraryKind.Comic || x.Library.Kind == LibraryKind.Manga)).Select(x => x.Id).ToListAsync(ct))
            {
                await Background.Courtesy.GiveWayAsync(ct);
                db.ChangeTracker.Clear();
                if (await db.Series.Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct) is not { Library: not null } x2) continue;
                UseLanguageOf(x2.Library);
                await NameAuthorAsync(x2, x2.Library, 2, ct);
                if (Empty(x2.Authors)) continue;
                await SaveAroundAsync(db, ct);
                Changed?.Invoke(id);
            }
            await db.Settings.Where(x => x.Key == Upgrades.MetadataTodo).ExecuteDeleteAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) { log.LogWarning(ex, "Going over what 2.2 left incomplete failed; it starts again with the server"); }
    }

    /// <summary>A refresh that goes on when the browser, or a proxy in between, stops waiting. Null: still at it after <paramref name="wait"/>.</summary>
    public async Task<bool?> RefreshAsync(bool ofItem, int id, RefreshMode mode, bool images, TimeSpan wait, CancellationToken ct)
    {
        int? series = id;
        if (ofItem) { await using var db = await dbf.CreateDbContextAsync(ct); series = await db.Items.Where(i => i.Id == id).Select(i => (int?)i.SeriesId).FirstOrDefaultAsync(ct); }
        if (series == null) return false;
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Later(series.Value, async t =>
        {
            try { done.TrySetResult(ofItem ? await RefreshItemAsync(id, mode, images, t) : await RefreshSeriesAsync(id, mode, images, t)); }
            catch (Exception ex) { done.TrySetException(ex); throw; }
        });
        return await Task.WhenAny(done.Task, Task.Delay(wait, ct)) == done.Task ? await done.Task : null;
    }

    private async Task CompleteItemAsync(int id, string provider, MetadataResult first, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var i = await db.Items.Include(x => x.Series).ThenInclude(s => s!.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (i?.Series?.Library == null) return;
        UseLanguageOf(i.Series.Library);
        UseRecordingOf(i);
        // The author first: without one, the other sources cannot tell this book from another of the same title.
        await NameAuthorAsync(i, i.Series.Library, 1, ct);
        if (settings.GetBool("metadata.aggregate") && providers.FirstOrDefault(p => p.Key == provider) is { } primary) await AggregateItem(db, i, primary, first, ct);
        await FollowItem(db, i, fill: false, ct);
        i.LockedFields = Kept(i.LockedFields, i.Series.Library, "title", i.Summary);
        await SaveAroundAsync(db, ct);
    }

    private async Task CompleteSeriesAsync(int id, string provider, MetadataResult first, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var s = await db.Series.Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s?.Library == null) return;
        UseLanguageOf(s.Library);
        if (settings.GetBool("metadata.aggregate") && providers.FirstOrDefault(p => p.Key == provider) is { } primary) await AggregateSeries(db, s, primary, first, ct);
        await NameAuthorAsync(s, s.Library, 1, ct);
        s.LockedFields = Kept(s.LockedFields, s.Library, "name", s.Summary);
        Settle(s);
        await SaveAroundAsync(db, ct);
    }

    /// <summary>Saves what was found, except where somebody has written something in the meantime.</summary>
    private static async Task SaveAroundAsync(AppDb db, CancellationToken ct)
    {
        static bool Concerns(string property, string field) => property.Equals(field, StringComparison.OrdinalIgnoreCase)
            || (field, property) is ("saga", "SagaNumber") or ("number", "NumberKind") || (field == "cover" && property.StartsWith("Cover")) || (field == "name" && property == "SortName");
        db.ChangeTracker.DetectChanges();
        foreach (var e in db.ChangeTracker.Entries().Where(e => e.State == EntityState.Modified && e.Entity is Series or Item).ToList())
        {
            if (await e.GetDatabaseValuesAsync(ct) is not { } now) { e.State = EntityState.Detached; continue; }
            foreach (var field in Locks(now.GetValue<string>("LockedFields") ?? ""))
                foreach (var p in e.Properties.Where(p => Concerns(p.Metadata.Name, field)).ToList()) { p.CurrentValue = now[p.Metadata.Name]; p.IsModified = false; }
        }
        await db.SaveChangesAsync(ct);
    }
}
