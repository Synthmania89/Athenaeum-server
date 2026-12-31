using System.Text.Json;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace AthenaeumServer.Metadata;

/// <summary>Which entries a correction is about: some books, some series with or without their books, a collection, or a whole library.</summary>
public sealed record Among(List<int>? Items = null, List<int>? Series = null, int? Group = null, int? Library = null, bool Books = true);
/// <summary>How far it goes. Hand: what somebody wrote and locked is not touched, unless it is asked for.</summary>
public sealed record Touched(int Series, int Books, int Kept, List<string> Names);

/// <summary>
/// Putting a wrong entry right: forgetting some of its fields, and taking somebody out of a series and of all of its books. Each is one step for the table:
/// all of it is done, or nothing is. Files, their places and where people are in their books are never touched.
/// </summary>
public class Corrections(IDbContextFactory<AppDb> dbf, LibraryScanner scanner, MetadataService meta, CatalogService catalog, IMemoryCache cache, ILogger<Corrections> log)
{
    /// <summary>The rows it is about. A series of one book and that book are one thing.</summary>
    private static async Task<(List<int> Series, List<int> Items)> FindAsync(AppDb db, Among a, CancellationToken ct)
    {
        var series = new HashSet<int>(a.Series ?? []); var items = new HashSet<int>(a.Items ?? []);
        if (a.Library is { } lib) series.UnionWith(await db.Series.Where(s => s.LibraryId == lib).Select(s => s.Id).ToListAsync(ct));
        if (a.Group is { } group)
        {
            var library = await db.Groups.Where(g => g.Id == group).Select(g => g.LibraryId).FirstOrDefaultAsync(ct);
            var groups = await db.Groups.AsNoTracking().Where(g => g.LibraryId == library).ToDictionaryAsync(g => g.Id, ct);
            var mine = groups.Keys.Where(id => Api.ShelvesEndpoints.Chain(id, groups).Any(g => g.Id == group)).ToList();
            series.UnionWith(await db.Series.Where(s => s.GroupId != null && mine.Contains(s.GroupId.Value)).Select(s => s.Id).ToListAsync(ct));
        }
        foreach (var some in series.ToList().Chunk(800))
            items.UnionWith(await db.Items.Where(i => some.Contains(i.SeriesId) && (a.Books || (i.Series!.ItemCount == 1 && i.Series.Library!.Kind != LibraryKind.Podcast))).Select(i => i.Id).ToListAsync(ct));
        foreach (var some in (a.Items ?? []).Chunk(800))
            series.UnionWith(await db.Items.Where(i => some.Contains(i.Id) && i.Series!.ItemCount == 1 && i.Series.Library!.Kind != LibraryKind.Podcast).Select(i => i.SeriesId).ToListAsync(ct));
        return ([.. series], [.. items]);
    }

    private static async Task EachAsync(AppDb db, List<int> series, List<int> items, Action<Series> onSeries, Action<Item> onItem, CancellationToken ct)
    {
        foreach (var some in series.Chunk(400)) { foreach (var s in await db.Series.Include(s => s.Library).Where(s => some.Contains(s.Id)).ToListAsync(ct)) onSeries(s); await db.SaveChangesAsync(ct); db.ChangeTracker.Clear(); }
        foreach (var some in items.Chunk(400)) { foreach (var i in await db.Items.Include(i => i.Series).ThenInclude(s => s!.Library).Where(i => some.Contains(i.Id)).ToListAsync(ct)) onItem(i); await db.SaveChangesAsync(ct); db.ChangeTracker.Clear(); }
    }

    /// <summary>Everything that shows these entries looks at them again: people, search, shelves, and what is written next to the books.</summary>
    private async Task AfterAsync(List<int> series, List<int> items, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        foreach (var some in items.Chunk(800)) series = [.. series.Union(await db.Items.Where(i => some.Contains(i.Id)).Select(i => i.SeriesId).ToListAsync(ct))];
        foreach (var id in items) cache.Remove($"item:{id}");
        // A few at once, a whole library in the background.
        foreach (var id in series.Take(60)) await catalog.IndexNowAsync(id, ct);
        foreach (var id in series.Skip(60)) catalog.Read(id);
        Beside.Ring([.. series]);
    }

    private static string Search(Item i) => NameParser.Normalize($"{i.Title} {i.Saga} {i.FileName} {i.Authors} {i.Artists} {i.Narrators}");
    private static string Unsaid(string sources, string field) { var s = MetadataService.ParseIds(sources); s.Remove(field); return s.Count == 0 ? "{}" : JsonSerializer.Serialize(s); }

    // ------------------------------------------------------------------ somebody who has nothing to do there

    /// <param name="what">"remove", "replace" (with <paramref name="by"/>), "add" (<paramref name="by"/>).</param>
    /// <param name="fields">"authors", "artists", "narrators", "studios": only where they are said to have done that.</param>
    /// <param name="sure">False: only counts.</param>
    public async Task<Touched> PeopleAsync(Among among, string what, string? name, string? by, IReadOnlyCollection<string> fields, bool sure, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var (series, items) = await FindAsync(db, among, ct);
        var key = Names.KeyOf(name ?? ""); by = string.IsNullOrWhiteSpace(by) ? null : by.Trim().Replace(',', ' ').Replace(';', ' ');
        if (what == "add" ? by == null : key.Length == 0 || (what == "replace" && by == null)) return new(0, 0, 0, []);
        string? Next(string? names) => what switch { "add" => Fields.With(names, by!), "replace" => Fields.Instead(names, key, by!), _ => Fields.Without(names, key) };
        // Added: on what was chosen, and not on every book of a series of comics, whose page says it for all of them.
        bool Wants(Item i, string f) => what != "add" || MetadataService.PerItem(i.Series!.Library!.Kind) || (among.Items ?? []).Contains(i.Id);

        int pages = 0, books = 0; var called = new List<string>(); var touchedSeries = new List<int>(); var touchedItems = new List<int>();
        db.Settling = true;
        await using var once = await db.Database.BeginTransactionAsync(ct);
        await EachAsync(db, series, items, s =>
        {
            var hit = false;
            foreach (var f in fields.Where(f => Fields.People.Contains(f)))
            {
                var now = Fields.Names(s, f); var next = Next(now);
                if (next == now) continue;
                hit = true;
                if (!sure) continue;
                Fields.Names(s, f, next); s.LockedFields = Fields.Lock(s.LockedFields, f); s.Sources = Unsaid(s.Sources, f); s.Custom = true;
            }
            if (!hit) return;
            pages++; touchedSeries.Add(s.Id); if (called.Count < 60) called.Add(s.Name);
        }, i =>
        {
            var hit = false;
            foreach (var f in fields.Where(f => f is "authors" or "artists" or "narrators" && Wants(i, f)))
            {
                var now = Fields.Names(i, f); var next = Next(now);
                if (next == now) continue;
                hit = true;
                if (!sure) continue;
                Fields.Names(i, f, next); i.LockedFields = Fields.Lock(i.LockedFields, f); i.Sources = Unsaid(i.Sources, f); i.Custom = true; i.SearchText = Search(i);
            }
            if (!hit) return;
            books++; touchedItems.Add(i.Id); if (called.Count < 60) called.Add(i.Title ?? i.FileName);
        }, ct);
        if (!sure) { await once.RollbackAsync(ct); return new(pages, books, 0, called); }
        // What the search knows of a series holds the names of its people.
        foreach (var some in touchedSeries.Chunk(400))
        {
            foreach (var s in await db.Series.Include(s => s.Items).Where(s => some.Contains(s.Id)).ToListAsync(ct))
                s.SearchText = NameParser.Normalize($"{s.Name} {s.OriginalName} {s.Authors} {s.Artists} {s.Narrators} {s.Studios} {string.Join(' ', s.Items.Select(i => $"{i.Title} {i.Saga}"))}");
            await db.SaveChangesAsync(ct); db.ChangeTracker.Clear();
        }
        await once.CommitAsync(ct);
        log.LogInformation("{What} \"{Name}\"{By} ({Fields}): {Series} series, {Books} books", what switch { "add" => "add", "replace" => "replace", _ => "remove" }, (name ?? "").OneLine(), by == null ? "" : $" by \"{by.OneLine()}\"", string.Join(',', fields).OneLine(), pages, books);
        await AfterAsync(touchedSeries, touchedItems, CancellationToken.None);
        return new(pages, books, 0, called);
    }

    // ------------------------------------------------------------------ fields that are wrong

    /// <param name="hand">What somebody wrote goes too.</param>
    /// <param name="look">The sources are asked again afterwards. Without it, only what the files say comes back.</param>
    public async Task<Touched> ForgetAsync(Among among, IReadOnlyCollection<string> fields, bool hand, bool look, bool sure, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var (series, items) = await FindAsync(db, among, ct);
        int pages = 0, books = 0, kept = 0; var called = new List<string>(); var touchedSeries = new List<int>(); var touchedItems = new List<int>();
        // "title" of a book is "name" of a series, and the saga of a book is not a field of its page.
        var ofSeries = fields.Select(f => f == "title" ? "name" : f).Where(f => Fields.OfSeries.Contains(f)).Distinct().ToList(); var ofItem = fields.Where(f => Fields.OfItem.Contains(f)).Distinct().ToList();
        db.Settling = true;
        var names = new Dictionary<int, string>();
        if (ofSeries.Contains("name")) foreach (var some in series.Chunk(400)) foreach (var s in await db.Series.AsNoTracking().Include(s => s.Library).Where(s => some.Contains(s.Id)).ToListAsync(ct)) names[s.Id] = await MetadataService.FolderName(db, s, ct);
        await using (var once = await db.Database.BeginTransactionAsync(ct))
        {
            await EachAsync(db, series, items, s =>
            {
                var locked = ByHand.Locks(s.LockedFields); var hit = false;
                foreach (var f in ofSeries)
                {
                    if (locked.Contains(f) && !hand) { if (Fields.Has(s, f)) kept++; continue; }
                    // The feed of a podcast is where it comes from.
                    if (f == "ids" && s.Library!.Kind == LibraryKind.Podcast) continue;
                    if (f == "name" ? (!names.TryGetValue(s.Id, out var was) || was == s.Name) && !locked.Contains(f) : !Fields.Has(s, f) && !locked.Contains(f)) continue;
                    hit = true;
                    if (!sure) continue;
                    Fields.Clear(s, f);
                    if (f == "name" && names.TryGetValue(s.Id, out var folder)) (s.Name, s.SortName) = (folder, NameParser.SortName(folder));
                    s.LockedFields = Fields.Lock(s.LockedFields, f, false); s.Sources = f == "ids" ? s.Sources : Unsaid(s.Sources, f); s.Indexed = false;
                    if (s.LockedFields.Length == 0 && hand) s.Custom = false;
                }
                if (hit) { pages++; touchedSeries.Add(s.Id); if (called.Count < 60) called.Add(s.Name); }
            }, i =>
            {
                var locked = ByHand.Locks(i.LockedFields); var hit = false;
                foreach (var f in ofItem)
                {
                    if (locked.Contains(f) && !hand) { if (Fields.Has(i, f)) kept++; continue; }
                    if (!Fields.Has(i, f) && !locked.Contains(f)) continue;
                    hit = true;
                    if (!sure) continue;
                    Fields.Clear(i, f);
                    i.LockedFields = Fields.Lock(i.LockedFields, f, false); i.Sources = f == "ids" ? i.Sources : Unsaid(i.Sources, f); i.Indexed = false; i.SearchText = Search(i);
                    if (i.LockedFields.Length == 0 && hand) i.Custom = false;
                }
                if (hit) { books++; touchedItems.Add(i.Id); if (called.Count < 60) called.Add(i.Title ?? i.FileName); }
            }, ct);
            if (!sure) { await once.RollbackAsync(ct); return new(pages, books, kept, called); }
            await once.CommitAsync(ct);
        }
        log.LogInformation("Forgotten ({Fields}): {Series} series, {Books} books; {Kept} written by hand stay", string.Join(',', fields).OneLine(), pages, books, kept);
        // What the files say comes back.
        var all = touchedSeries.ToHashSet();
        foreach (var some in touchedItems.Chunk(800)) all.UnionWith(await db.Items.Where(i => some.Contains(i.Id)).Select(i => i.SeriesId).ToListAsync(ct));
        await scanner.ReadAgainAsync(all, touchedItems, CancellationToken.None);
        await AfterAsync([.. all], touchedItems, CancellationToken.None);
        if (look) foreach (var id in all) meta.LookAgain(id);
        return new(pages, books, kept, called);
    }
}
