using System.Text.Json;
using System.Threading.Channels;
using Athenaeum.Plugins;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Metadata;

public record PersonSource(string Provider, string? Url);
/// <summary>Somebody found by name, with their numbers at each source.</summary>
public record FoundPerson(string Name, string? Description, int? Born, int? Died, List<string> Portraits, int? Books, string? KnownFor, List<PersonSource> Sources, Dictionary<string, string> Ids);

/// <summary>
/// The catalogue behind the shelves: people, works and editions. The names written on the books make the people; a title and an author, or an
/// id the sources share, make the works, so that a text, its recordings and its translations know each other. Then, slowly, it asks the
/// sources who these people are. It works in the background, and starts again with whatever has changed.
/// </summary>
public class CatalogService(IDbContextFactory<AppDb> dbf, SettingsService settings, MetadataService meta, IEnumerable<IMetadataProvider> providers, IPluginSettings pluginSettings,
    ILogger<CatalogService> log) : BackgroundService
{
    /// <summary>Ids of a whole work. The others belong to one edition: two of them can be the same book.</summary>
    private static readonly string[] WorkIds = ["wikidata", "openlibrary", "inventaire", "hardcover"];
    private readonly SemaphoreSlim _bell = new(0, 1);
    /// <summary>One at a time writes who made a book: the background, or the request of somebody who just changed it.</summary>
    private readonly SemaphoreSlim _pen = new(1, 1);
    /// <summary>Series that have just changed, and people somebody looks at: before all the others. A source may take its time over a person, and the series do not wait for it.</summary>
    private readonly Channel<int> _series = Channel.CreateUnbounded<int>(), _people = Channel.CreateUnbounded<int>();
    public string? Current { get; private set; }
    public void Nudge() { try { _bell.Release(); } catch (SemaphoreFullException) { } }

    protected override Task ExecuteAsync(CancellationToken ct)
    {
        meta.Changed += id => _series.Writer.TryWrite(id);
        return Task.WhenAll(WalkAsync(ct), HurryAsync(_series, IndexNowAsync, ct), HurryAsync(_people, MeetNowAsync, ct), HurryAsync(_people, MeetNowAsync, ct));
    }

    private async Task HurryAsync(Channel<int> queue, Func<int, CancellationToken, Task> work, CancellationToken ct)
    {
        await foreach (var id in queue.Reader.ReadAllAsync(ct))
            try { await work(id, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) { log.LogWarning(ex, "Catalogue, {Id}", id); }
    }

    private async Task MeetNowAsync(int id, CancellationToken ct)
    {
        if (!settings.GetBool("people.search")) return;
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.People.FindAsync([id], ct) is { CheckedAt: null } p) await LookAsync(db, p, ct, wait: false);
    }

    /// <summary>Who made what, from the shelves; and next to it, who these people are. A source that takes its time over somebody keeps no book waiting.</summary>
    private async Task WalkAsync(CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(Environment.GetEnvironmentVariable("ATHENAEUM_CATALOG_DELAY") is { } d && int.TryParse(d, out var s) ? s : 15), ct);
        try { await TurnAllAsync(ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "Names written the other way round"); }
        using var named = new SemaphoreSlim(0, 1);
        await Task.WhenAll(
            RoundAsync(_bell, IndexAsync, () => { try { named.Release(); } catch (SemaphoreFullException) { } }, ct),
            RoundAsync(named, MeetAsync, () => Current = null, ct));
    }

    /// <summary>The same work until nothing is left of it; then it waits to be called.</summary>
    private async Task RoundAsync(SemaphoreSlim bell, Func<CancellationToken, Task<bool>> work, Action done, CancellationToken ct)
    {
        var failed = 0;
        while (!ct.IsCancellationRequested)
        {
            var worked = false;
            await Background.Desk.TurnAsync(Background.Desk.People, ct);
            try { worked = await work(ct); failed = 0; if (worked) Background.Desk.Did(Background.Desk.People); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) { log.LogWarning(ex, "Catalogue pass failed"); Background.Desk.Fail(Background.Desk.People, Current ?? "", ex.Message); await Task.Delay(TimeSpan.FromSeconds(Math.Min(60, 3 << Math.Min(failed++, 5))), ct); }
            if (worked) continue;
            done();
            await bell.WaitAsync(TimeSpan.FromSeconds(45), ct);
        }
    }

    // ------------------------------------------------------------------ people and works, from the shelves

    /// <summary>What has changed since last time, a hundred at once. True when there was something.</summary>
    public async Task<bool> IndexAsync(CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var series = await db.Series.Where(s => !s.Indexed).OrderBy(s => s.Id).Take(100).Select(s => s.Id).ToListAsync(ct);
        foreach (var id in series) await IndexSeriesAsync(id, ct);
        var items = await db.Items.Where(i => !i.Indexed).OrderBy(i => i.Id).Take(100).Select(i => i.Id).ToListAsync(ct);
        foreach (var id in items) await IndexItemAsync(id, ct);
        if (series.Count + items.Count > 0) { await Background.Courtesy.GiveWayAsync(ct); return true; }

        // Nobody and nothing left behind by a book that is gone.
        await db.People.Where(p => p.LockedFields == "" && !db.Credits.Any(c => c.PersonId == p.Id)).ExecuteDeleteAsync(ct);
        await db.Works.Where(w => !db.Items.Any(i => i.WorkId == w.Id)).ExecuteDeleteAsync(ct);
        return false;
    }

    /// <summary>The people of one series and of its books, at once: somebody has just said who they are and looks at the page.</summary>
    public Task IndexNowAsync(int seriesId, CancellationToken ct) => IndexNowAsync(seriesId, ct, []);
    public async Task IndexNowAsync(int seriesId, CancellationToken ct, IEnumerable<(string Name, Dictionary<string, string> Ids)> who)
    {
        await IndexSeriesAsync(seriesId, ct);
        await using var db = await dbf.CreateDbContextAsync(ct);
        foreach (var id in await db.Items.Where(i => i.SeriesId == seriesId && !i.Indexed).OrderBy(i => i.Id).Take(500).Select(i => i.Id).ToListAsync(ct)) await IndexItemAsync(id, ct);
        foreach (var (name, ids) in who) await IsAsync(name, ids, ct);
        foreach (var id in await db.People.Where(p => p.CheckedAt == null && db.Credits.Any(c => c.PersonId == p.Id && c.SeriesId == seriesId && c.Role != CreditRole.Studio)).Take(12).Select(p => p.Id).ToListAsync(ct)) Meet(id);
    }
    /// <summary>Somebody is looking at a series whose names have not been read yet.</summary>
    public void Read(int series) => _series.Writer.TryWrite(series);
    public void Meet(int person) => _people.Writer.TryWrite(person);

    private async Task IndexSeriesAsync(int id, CancellationToken ct)
    {
        await _pen.WaitAsync(ct);
        try
        {
            await using var db = await dbf.CreateDbContextAsync(ct);
            if (await db.Series.Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct) is not { } s) return;
            s.Indexed = true;
            await db.Credits.Where(c => c.SeriesId == s.Id && c.ItemId == null).ExecuteDeleteAsync(ct);
            var byBook = MetadataService.PerItem(s.Library!.Kind);
            if (!byBook)
            {
                // Comics, manga, podcasts: their people are written on the series, and on a volume or an episode only what it has of its own.
                await CreditAsync(db, s.Id, null, [(s.Authors, CreditRole.Author), (s.Artists, CreditRole.Artist), (s.Narrators, CreditRole.Narrator), (s.Studios, CreditRole.Studio)], false, ct);
                if (s.Library.Kind != LibraryKind.Podcast) await db.Items.Where(i => i.SeriesId == s.Id && (i.Authors != null || i.Artists != null)).ExecuteUpdateAsync(u => u.SetProperty(i => i.Indexed, false), ct);
            }
            else
            {
                await db.Items.Where(i => i.SeriesId == s.Id && (i.Authors == null || i.Artists == null || i.Narrators == null)).ExecuteUpdateAsync(u => u.SetProperty(i => i.Indexed, false), ct);
                // Written on the series by hand: they have a page too, even when no book names them.
                var byHand = s.LockedFields.Split(',');
                await CreditAsync(db, s.Id, null, [(byHand.Contains("authors") ? s.Authors : null, CreditRole.Author), (byHand.Contains("artists") ? s.Artists : null, CreditRole.Artist), (byHand.Contains("narrators") ? s.Narrators : null, CreditRole.Narrator), (s.Studios, CreditRole.Studio)], true, ct,
                    except: (await db.Credits.Where(c => c.SeriesId == s.Id).Join(db.People, c => c.PersonId, p => p.Id, (c, p) => new { p.Key, c.Role }).ToListAsync(ct)).Select(x => (x.Key, x.Role)).ToHashSet());
            }
            await db.SaveChangesAsync(ct);
        }
        finally { _pen.Release(); }
    }

    private async Task IndexItemAsync(int id, CancellationToken ct)
    {
        await _pen.WaitAsync(ct);
        try
        {
            await using var db = await dbf.CreateDbContextAsync(ct);
            if (await db.Items.Include(x => x.Series).ThenInclude(s => s!.Library).FirstOrDefaultAsync(x => x.Id == id, ct) is not { } i) return;
            i.Indexed = true;
            var s = i.Series!;
            await db.Credits.Where(c => c.ItemId == i.Id).ExecuteDeleteAsync(ct);
            if (MetadataService.PerItem(s.Library!.Kind))
            {
                // What the book does not say, its series may; unless somebody wrote that there is nobody.
                var said = i.LockedFields.Split(',');
                string? Of(string field, string? mine, string? theirs) => mine ?? (said.Contains(field) ? null : theirs);
                await CreditAsync(db, i.SeriesId, i.Id, [(Of("authors", i.Authors, s.Authors), CreditRole.Author), (Of("artists", i.Artists, s.Artists), CreditRole.Artist), (Of("narrators", i.Narrators, s.Narrators), CreditRole.Narrator)], true, ct);
                i.WorkId = await WorkOfAsync(db, i, ct);
            }
            else
            {
                // The same people as the series: once is enough.
                string? Own(string? mine, string? theirs) => mine != null && !Names.Split(mine, false).Select(Names.KeyOf).ToHashSet().SetEquals(Names.Split(theirs, false).Select(Names.KeyOf)) ? mine : null;
                await CreditAsync(db, i.SeriesId, i.Id, [(Own(i.Authors, s.Authors), CreditRole.Author), (Own(i.Artists, s.Artists), CreditRole.Artist), (i.Guests, CreditRole.Guest)], false, ct);
            }
            await db.SaveChangesAsync(ct);
        }
        finally { _pen.Release(); }
    }

    private static async Task CreditAsync(AppDb db, int seriesId, int? itemId, (string? Names, CreditRole Role)[] people, bool reversed, CancellationToken ct, HashSet<(string, CreditRole)>? except = null)
    {
        foreach (var (names, role) in people)
        {
            var n = 0; var said = new HashSet<int>();
            foreach (var name in Names.Split(names, reversed))
            {
                var key = Names.KeyOf(name);
                if (except?.Contains((key, role)) == true) continue;
                var person = db.People.Local.FirstOrDefault(p => p.Key == key) ?? await db.People.FirstOrDefaultAsync(p => p.Key == key, ct);
                // "Hobb Robin", in the file of one book, is the Robin Hobb who wrote the others.
                if (person is null or { PortraitKey: null, ProviderIds: "{}", LockedFields: "" } && Names.Turned(name) is { Count: > 0 } turned
                    && await db.People.FirstOrDefaultAsync(p => turned.Contains(p.Key) && (p.PortraitKey != null || p.ProviderIds != "{}") && db.Credits.Any(c => c.PersonId == p.Id && c.SeriesId == seriesId), ct) is { } same) person = same;
                if (person == null)
                {
                    person = new Person { Key = key, Name = name, SortName = Names.SortOf(name) };
                    db.People.Add(person);
                    await db.SaveChangesAsync(ct);
                }
                if (said.Add(person.Id)) db.Credits.Add(new Credit { PersonId = person.Id, SeriesId = seriesId, ItemId = itemId, Role = role, Order = n++ });
            }
        }
    }

    /// <summary>
    /// Somebody the sources know takes over what stands under the same name written the other way round, in the series where both are. Elsewhere it may
    /// be somebody else: Henry James is not James Henry.
    /// </summary>
    private async Task TurnAsync(AppDb db, Person p, CancellationToken ct)
    {
        var turned = Names.Turned(p.Name);
        if (turned.Count == 0) return;
        await _pen.WaitAsync(ct);
        try
        {
            foreach (var other in await db.People.Where(o => turned.Contains(o.Key) && o.Id != p.Id && o.PortraitKey == null && o.ProviderIds == "{}" && o.LockedFields == "").Select(o => o.Id).ToListAsync(ct))
            {
                await db.Credits.Where(c => c.PersonId == other && db.Credits.Any(x => x.PersonId == p.Id && x.SeriesId == c.SeriesId && x.ItemId == c.ItemId && x.Role == c.Role)).ExecuteDeleteAsync(ct);
                await db.Credits.Where(c => c.PersonId == other && db.Credits.Any(x => x.PersonId == p.Id && x.SeriesId == c.SeriesId)).ExecuteUpdateAsync(u => u.SetProperty(c => c.PersonId, p.Id), ct);
            }
        }
        finally { _pen.Release(); }
    }

    /// <summary>The same for everybody, once when the server starts: names read by an earlier version.</summary>
    private async Task TurnAllAsync(CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var strangers = await db.People.AsNoTracking().Where(p => p.PortraitKey == null && p.ProviderIds == "{}" && p.LockedFields == "").Select(p => p.Name).ToListAsync(ct);
        foreach (var keys in strangers.SelectMany(Names.Turned).Distinct().Chunk(400))
            foreach (var p in await db.People.AsNoTracking().Where(p => keys.Contains(p.Key) && (p.PortraitKey != null || p.ProviderIds != "{}")).ToListAsync(ct)) await TurnAsync(db, p, ct);
    }

    /// <summary>The work this book is a form of: one that has an id in common, or the same title by the same author.</summary>
    private static async Task<int?> WorkOfAsync(AppDb db, Item i, CancellationToken ct)
    {
        var title = MetadataService.Bare(i.Title is { Length: > 0 } t ? t : i.Series!.ItemCount <= 1 ? i.Series.Name : $"{i.Series.Name} {i.Number}");
        var name = NameParser.Normalize(title);
        if (name.Length == 0) return null;
        var author = Names.Split(i.Authors ?? i.Series!.Authors, true).FirstOrDefault();
        // Without an author, "Selected poems" is only itself.
        var key = author != null ? $"{name}|{Names.SortOf(author).Split(' ')[0]}" : $"{name}|?{i.Id}";
        var ids = MetadataService.ParseIds(i.ProviderIds).Where(x => WorkIds.Contains(x.Key) && !x.Value.Contains("isbn:")).ToDictionary();

        var same = await db.Works.Where(w => w.Key == key).ToListAsync(ct);
        foreach (var (k, v) in ids)
        {
            var mark = $"\"{k}\":\"{v}\"";
            same.AddRange((await db.Works.Where(w => w.ProviderIds.Contains(mark)).ToListAsync(ct)).Where(w => same.All(x => x.Id != w.Id)));
        }
        var work = same.OrderBy(w => w.Id).FirstOrDefault();
        if (work == null)
        {
            work = new Work { Key = key, Title = title, Author = author };
            db.Works.Add(work);
        }
        // Two that turn out to be one.
        foreach (var other in same.Where(w => w.Id != work.Id))
        {
            await db.Items.Where(x => x.WorkId == other.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.WorkId, work.Id), ct);
            foreach (var (k, v) in MetadataService.ParseIds(other.ProviderIds)) ids.TryAdd(k, v);
            db.Works.Remove(other);
        }
        var known = MetadataService.ParseIds(work.ProviderIds);
        foreach (var (k, v) in ids) if (known.TryAdd(k, v)) work.EditionsAt = null;
        work.ProviderIds = JsonSerializer.Serialize(known);
        await db.SaveChangesAsync(ct);
        return work.Id;
    }

    // ------------------------------------------------------------------ who these people are

    /// <summary>One person nobody has asked about yet, the ones with the most books first; the ones who were not found, again after three months.</summary>
    private async Task<bool> MeetAsync(CancellationToken ct)
    {
        if (!settings.GetBool("people.search")) return false;
        await using var db = await dbf.CreateDbContextAsync(ct);
        var old = DateTime.UtcNow.AddDays(-90);
        // The sources know people, and a studio is not one: it would get the face of somebody who has its name.
        var p = await db.People.Where(x => (x.CheckedAt == null || (x.CheckedAt < old && (x.PortraitKey == null || x.Summary == null))) && (db.Credits.Any(c => c.PersonId == x.Id && c.Role != CreditRole.Studio) || !db.Credits.Any(c => c.PersonId == x.Id)))
            // The guests of podcasts are many, and most are looked at by nobody: after the others.
            .OrderBy(x => x.CheckedAt != null).ThenBy(x => !db.Credits.Any(c => c.PersonId == x.Id && c.Role != CreditRole.Guest)).ThenBy(x => x.CheckedAt).ThenByDescending(x => db.Credits.Count(c => c.PersonId == x.Id)).FirstOrDefaultAsync(ct);
        if (p == null) return false;
        Current = p.Name;
        await LookAsync(db, p, ct);
        await Background.Courtesy.GiveWayAsync(ct);
        return true;
    }

    private IEnumerable<(IMetadataProvider Provider, IPersonProvider People)> Knowing => providers.Where(p => p.IsConfigured && meta.Allowed(p)).OfType<IPersonProvider>()
        // Open Library ties a person to a title, and often knows their number at Wikidata: it goes first.
        .Select(p => (Provider: (IMetadataProvider)p, People: p)).OrderBy(x => x.Provider.Key switch { "openlibrary" => 0, "wikidata" => 1, _ => 2 });

    public async Task<bool> RefreshAsync(int id, bool forget, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.People.FindAsync([id], ct) is not { } p) return false;
        if (forget) p.ProviderIds = "{}";
        MetadataContext.Fresh.Value = true;
        await LookAsync(db, p, ct, again: true, wait: false);
        return p.Summary != null || p.PortraitKey != null;
    }

    private async Task LookAsync(AppDb db, Person p, CancellationToken ct, bool again = false, bool wait = true)
    {
        if (!_looking.TryAdd(p.Id, 0)) return;
        try { await LookNowAsync(db, p, ct, again); }
        finally { _looking.TryRemove(p.Id, out _); }
        if (_refused && wait) await Task.Delay(TimeSpan.FromSeconds(30), ct);
    }

    /// <summary>People who are being looked for: two requests for one person would ask everything twice.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, byte> _looking = new();
    private volatile bool _refused;

    private async Task LookNowAsync(AppDb db, Person p, CancellationToken ct, bool again)
    {
        var asked = db.Entry(p).Property(x => x.ProviderIds).OriginalValue;
        var credits = await db.Credits.AsNoTracking().Where(c => c.PersonId == p.Id).OrderBy(c => c.Role).ThenBy(c => c.Order).Take(200).ToListAsync(ct);
        var itemIds = credits.Where(c => c.ItemId != null && c.Role != CreditRole.Guest).Select(c => c.ItemId!.Value).Take(12).ToList();
        var seriesIds = credits.Where(c => c.ItemId == null).Select(c => c.SeriesId).Take(12).ToList();
        var shows = await db.Series.AsNoTracking().Where(s => seriesIds.Contains(s.Id)).Select(s => new { s.Name, s.Library!.Kind }).ToListAsync(ct);
        var main = credits.GroupBy(c => c.Role).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        // Somebody who wrote one book and was invited ten times is known by the book.
        if (main == CreditRole.Guest && credits.Any(c => c.Role != CreditRole.Guest)) main = credits.First(c => c.Role != CreditRole.Guest).Role;
        var role = main == CreditRole.Author && itemIds.Count == 0 && shows.Count > 0 && shows.All(s => s.Kind == LibraryKind.Podcast) ? "host" : main.ToString().ToLowerInvariant();
        var titles = (await db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).Select(i => i.Title ?? i.Series!.Name).ToListAsync(ct))
            .Concat(shows.Select(s => s.Name)).Select(MetadataService.Bare).Distinct(StringComparer.OrdinalIgnoreCase).Take(4).ToList();
        // What the notes say of a guest tells which of the people of that name it is.
        var about = role is "guest" ? string.Join(' ', await db.Items.AsNoTracking().Where(i => i.Summary != null && db.Credits.Any(c => c.PersonId == p.Id && c.ItemId == i.Id)).Select(i => i.Summary!.Substring(0, Math.Min(500, i.Summary.Length))).Take(3).ToListAsync(ct))
            : role is "host" ? string.Join(' ', await db.Series.AsNoTracking().Where(s => seriesIds.Contains(s.Id) && s.Summary != null).Select(s => s.Summary!).Take(2).ToListAsync(ct)) + " podcast host" : null;
        MetadataContext.Language.Value = null;
        var language = pluginSettings.Get(BuiltInMetadataPlugin.PluginId, "language") ?? "fr";
        var ids = MetadataService.ParseIds(p.ProviderIds);
        var found = new List<PersonInfo>();
        var waiting = false;
        foreach (var (provider, people) in Knowing)
        {
            try
            {
                if (await people.FindPersonAsync(new PersonQuery(p.Name, role, titles, language, ids) { About = about }, ct) is not { } info) { waiting |= provider is ProviderBase { Paused: true }; continue; }
                found.Add(info);
                ids[info.Provider] = info.ExternalId;
                foreach (var (k, v) in info.OtherIds) ids.TryAdd(k, v);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogDebug(ex, "{Provider} on {Person}", provider.Key, p.Name); }
        }
        // While the sources were answering, somebody said who it is, or sent a portrait: that stays.
        var now = await db.People.AsNoTracking().Where(x => x.Id == p.Id).Select(x => new { x.ProviderIds, x.LockedFields }).FirstOrDefaultAsync(ct);
        if (now == null || now.ProviderIds != asked) { db.Entry(p).State = EntityState.Detached; if (now != null) Meet(p.Id); return; }
        var locked = now.LockedFields.Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (found.Count > 0)
        {
            p.ProviderIds = JsonSerializer.Serialize(ids);
            p.Born = found.Select(f => f.Born).FirstOrDefault(y => y != null) ?? p.Born;
            p.Died = found.Select(f => f.Died).FirstOrDefault(y => y != null) ?? p.Died;
            // In the language of the server first; and an article before a note.
            if (!locked.Contains("summary") && (p.Summary == null || again) && found.Where(f => f.Summary is { Length: > 1 }).OrderBy(f => TextLanguage.IsNot(f.Summary, language) ? 1 : 0).ThenBy(f => f.Summary!.Length < 120 ? 1 : 0).ThenBy(f => f.Provider == "wikidata" ? 0 : 1).FirstOrDefault() is { } text)
                (p.Summary, p.SummaryCredit, p.SummaryUrl) = (text.Summary, text.SummaryCredit, text.SummaryUrl);
            if (!locked.Contains("portrait") && (p.PortraitKey == null || again))
                // The ones with a free licence and the name of their photographer first.
                foreach (var f in found.Where(f => f.Portrait != null && meta.Allowed(f.Portrait)).OrderBy(f => ProviderTerms.IsFree(f.Portrait!.License) ? 0 : 1))
                    if (await meta.DownloadAsync(f.Portrait!.Url, $"person:{f.Provider}:{f.ExternalId}", null, ct) is { } t)
                    {
                        (p.PortraitKey, p.PortraitBlurhash) = (t.Key, t.Blurhash);
                        await MetadataService.CreditAsync(db, t.Key, f.Provider, f.Portrait, ct);
                        break;
                    }
        }
        // A source that was refusing to answer: this one comes back tomorrow, and the others wait a little.
        p.CheckedAt = waiting && found.Count == 0 ? DateTime.UtcNow.AddDays(-89) : DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        if (found.Count > 0) await TurnAsync(db, p, ct);
        _refused = waiting;
    }

    /// <summary>People of that name at the sources: the same one at several sources is one answer.</summary>
    public async Task<List<FoundPerson>> SearchAsync(string name, CancellationToken ct)
    {
        MetadataContext.Language.Value = null;
        var asked = providers.Where(p => p.IsConfigured && meta.Allowed(p) && p is not ProviderBase { Paused: true }).OfType<IPersonSearch>().Select(async p =>
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(12));
            try { return await p.SearchPeopleAsync(name, limit.Token); }
            catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogDebug(ex, "People at {Provider}", ((IMetadataProvider)p).Key); return []; }
        }).ToList();
        // Somebody is typing: after four seconds, those who answered are enough.
        var enough = Task.Delay(TimeSpan.FromSeconds(4), ct);
        await Task.WhenAny(Task.WhenAll(asked), enough);
        while (asked.Any(t => !t.IsCompleted) && !asked.Any(t => t.IsCompletedSuccessfully && t.Result.Count > 0)) await Task.WhenAny(asked.Where(t => !t.IsCompleted));
        return Together(name, asked.Where(t => t.IsCompletedSuccessfully).SelectMany(t => t.Result));
    }

    internal static List<FoundPerson> Together(string name, IEnumerable<PersonCandidate> all)
    {
        static Dictionary<string, string> IdsOf(PersonCandidate c) { var d = new Dictionary<string, string>(c.OtherIds) { [c.Provider] = c.ExternalId }; return d; }
        var groups = new List<List<PersonCandidate>>();
        // Wikidata knows the numbers of the others: it goes first and gathers them.
        foreach (var c in all.OrderBy(c => c.Provider switch { "wikidata" => 0, "openlibrary" => 1, _ => 2 }))
        {
            var ids = IdsOf(c); var key = Names.KeyOf(c.Name);
            var home = groups.FirstOrDefault(g => g.Any(x => IdsOf(x).Any(i => ids.TryGetValue(i.Key, out var v) && v == i.Value)))
                // The same name and the same year, or no year at one of the two; but two entries of one source are two people.
                ?? groups.FirstOrDefault(g => g.All(x => x.Provider != c.Provider && Names.KeyOf(x.Name) == key && (x.Born == null || c.Born == null || x.Born == c.Born)) && !g.SelectMany(IdsOf).Any(i => ids.TryGetValue(i.Key, out var v) && v != i.Value));
            if (home != null) home.Add(c); else groups.Add([c]);
        }
        var wanted = Names.KeyOf(name);
        return groups.Select(g =>
        {
            var ids = new Dictionary<string, string>();
            foreach (var (k, v) in g.SelectMany(IdsOf)) ids.TryAdd(k, v);
            T? First<T>(Func<PersonCandidate, T?> of) => g.Select(of).FirstOrDefault(v => v is string t ? t.Length > 0 : v != null);
            // The picture of Open Library is an address that may lead nowhere: last.
            return new FoundPerson(g[0].Name, First(c => c.Description), First(c => c.Born), First(c => c.Died), g.Where(c => c.Portrait != null).OrderBy(c => c.Provider == "openlibrary" ? 1 : 0).Select(c => c.Portrait!).ToList(),
                First(c => c.Books), First(c => c.KnownFor), g.Select(c => new PersonSource(c.Provider, c.Url)).DistinctBy(x => x.Provider).ToList(), ids);
        }).OrderByDescending(p => (Names.KeyOf(p.Name) == wanted ? 4 : 0) + (p.Portraits.Count > 0 && p.Sources.Any(x => x.Provider != "openlibrary") ? 1 : 0) + Math.Min(2, p.Sources.Count - 1) + Math.Min(1, (p.Books ?? 0) / 20.0)).Take(18).ToList();
    }

    /// <summary>Who this person is, as somebody chose in the list: what was known of another one of the same name goes away.</summary>
    public async Task<bool> IsAsync(string name, Dictionary<string, string> ids, CancellationToken ct, int? id = null)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var key = Names.KeyOf(name);
        var p = id != null ? await db.People.FindAsync([id.Value], ct) : await db.People.FirstOrDefaultAsync(x => x.Key == key, ct);
        if (p == null) return false;
        var known = MetadataService.ParseIds(p.ProviderIds);
        // Already this one.
        if (known.Count > 0 && ids.All(x => known.GetValueOrDefault(x.Key) == x.Value) && p.CheckedAt != null && (p.Summary != null || p.PortraitKey != null)) return true;
        var locked = p.LockedFields.Split(',');
        p.ProviderIds = JsonSerializer.Serialize(ids);
        if (!locked.Contains("summary")) (p.Summary, p.SummaryCredit, p.SummaryUrl) = (null, null, null);
        if (!locked.Contains("portrait")) (p.PortraitKey, p.PortraitBlurhash) = (null, null);
        (p.Born, p.Died, p.CheckedAt) = (null, null, null);
        await db.SaveChangesAsync(ct);
        Meet(p.Id);
        return true;
    }

    // ------------------------------------------------------------------ editions

    /// <summary>The editions and recordings the sources know of this book. Asked when somebody opens the list, then kept for two months.</summary>
    public async Task<List<Edition>> EditionsAsync(int itemId, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var item = await db.Items.AsNoTracking().Include(i => i.Series).FirstOrDefaultAsync(i => i.Id == itemId, ct);
        if (item?.WorkId is not { } id || await db.Works.FindAsync([id], ct) is not { } work) return [];
        if (work.EditionsAt < DateTime.UtcNow.AddDays(-60) || work.EditionsAt == null)
        {
            // The ids of the work, and those of the forms of it that are here.
            var ids = MetadataService.ParseIds(work.ProviderIds);
            foreach (var json in await db.Items.AsNoTracking().Where(i => i.WorkId == id).Select(i => i.ProviderIds).ToListAsync(ct))
                foreach (var (k, v) in MetadataService.ParseIds(json)) ids.TryAdd(k, v);
            var all = new List<Edition>();
            foreach (var p in providers.Where(p => p is IEditionProvider && p.IsConfigured && meta.Allowed(p) && ids.ContainsKey(p.Key)))
                try
                {
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    limit.CancelAfter(TimeSpan.FromSeconds(20));
                    all.AddRange((await ((IEditionProvider)p).GetEditionsAsync(ids[p.Key], limit.Token)).Select(e => new Edition
                    {
                        WorkId = id, Provider = p.Key, Format = e.Format, ExternalId = e.ExternalId, Title = e.Title, Isbn = e.Isbn, Asin = e.Asin, Publisher = e.Publisher, Language = LanguageName(e.Language), Year = e.Year, Pages = e.Pages,
                        Duration = e.Duration, Abridged = e.Abridged, Narrators = e.Narrators.Count > 0 ? string.Join(", ", e.Narrators) : null, Url = e.Url,
                    }));
                }
                catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogDebug(ex, "Editions from {Provider}", p.Key); }
            if (all.Count > 0)
            {
                await db.Editions.Where(e => e.WorkId == id).ExecuteDeleteAsync(ct);
                db.Editions.AddRange(Distinct(all));
            }
            // Nothing at all is more often a line that was cut than a book without editions: asked again in an hour, and the old ones stay.
            work.EditionsAt = all.Count > 0 ? DateTime.UtcNow : DateTime.UtcNow.AddDays(-60).AddHours(1);
            await db.SaveChangesAsync(ct);
        }
        return await db.Editions.AsNoTracking().Where(e => e.WorkId == id).OrderBy(e => e.Format == "audiobook" ? 0 : 1).ThenByDescending(e => e.Year).ToListAsync(ct);
    }

    /// <summary>The same edition at two sources: the same number, or a recording by the same people, of the same length. What one does not say, the other does.</summary>
    internal static List<Edition> Distinct(List<Edition> all)
    {
        var kept = new List<Edition>();
        foreach (var e in all.OrderByDescending(e => (e.Isbn != null ? 2 : 0) + (e.Asin != null ? 2 : 0) + (e.Publisher != null ? 1 : 0) + (e.Year != null ? 1 : 0)))
        {
            var twin = kept.FirstOrDefault(k => k.Format == e.Format && ((e.Isbn != null && k.Isbn == e.Isbn) || (e.Asin != null && k.Asin == e.Asin)
                || (e.Format == "audiobook" && e.Duration > 0 && k.Duration > 0 && Math.Abs(e.Duration.Value - k.Duration.Value) < Math.Max(120, k.Duration.Value * .01) && MetadataService.SamePerson(e.Narrators, k.Narrators) == true)
                || (e.Format != "audiobook" && e.Isbn == null && k.Isbn == null && e.Year != null && e.Year == k.Year && string.Equals(e.Publisher, k.Publisher, StringComparison.OrdinalIgnoreCase) && e.Language == k.Language)));
            if (twin == null) { kept.Add(e); continue; }
            twin.Isbn ??= e.Isbn; twin.Asin ??= e.Asin; twin.Publisher ??= e.Publisher; twin.Language ??= e.Language; twin.Year ??= e.Year; twin.Pages ??= e.Pages; twin.Duration ??= e.Duration; twin.Narrators ??= e.Narrators;
        }
        // Without a number, a publisher or a year, it says nothing.
        return kept.Where(e => e.Isbn != null || e.Asin != null || e.Publisher != null || e.Year != null).Take(120).ToList();
    }

    /// <summary>"eng", "English" and "en" are "en".</summary>
    internal static string? LanguageName(string? l) => Languages.Two(l);
}
