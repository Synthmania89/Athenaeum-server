using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text.Json;
using AthenaeumServer.Data;
using AthenaeumServer.Metadata;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Scanning;

/// <summary>What another way to read the folders would change. Nothing is done.</summary>
public sealed record ArrangeTrial(FolderPlan Plan, int Books, int Moves, List<TrialLine> Made, List<TrialLine> Changed, List<TrialLine> Gone);
/// <summary>A series that comes, changes or goes. Books: how many it has then; Was: how many it had.</summary>
public sealed record TrialLine(string Name, string? Within, int Books, int Was, bool Alone, FolderRole? Role = null, FolderRole? WasRole = null);

/// <summary>
/// Puts the books of a library where its folders say (<see cref="Folders"/>), without reading any file again: series are made, joined or parted, and the
/// folders that hold several of them get their page. A book keeps its number, its metadata, and where everybody is in it.
/// </summary>
public partial class LibraryScanner
{
    private readonly ConcurrentDictionary<int, FolderPlan> _plans = new();
    /// <summary>What was on the disk a moment ago, for the page where an administrator tries one way after the other.</summary>
    private readonly ConcurrentDictionary<int, (DateTime At, string Audio, List<Found> Found)> _seen = new();

    /// <summary>The folders of a library changed, or the way to read them.</summary>
    public void ForgetPlan(int libraryId) { _plans.TryRemove(libraryId, out _); _seen.TryRemove(libraryId, out _); }

    private async Task<FolderPlan> PlanAsync(AppDb db, Library lib, List<Found>? found, CancellationToken ct, Layout? layout = null)
    {
        if (lib.Kind == LibraryKind.Podcast)
        {
            var shows = lib.PathList.Where(Directory.Exists).SelectMany(root => DiscoverPodcasts(root, Rules.Of(lib).Takes(root))).ToList();
            return new(shows, [], []);
        }
        found ??= Discover(lib);
        var known = new Dictionary<string, Known>(StringComparer.OrdinalIgnoreCase);
        foreach (var i in await db.Items.AsNoTracking().Where(i => i.LibraryId == lib.Id).Select(i => new { i.Path, Authors = i.Authors ?? i.Series!.Authors, Artists = i.Artists ?? i.Series!.Artists, i.Series!.Studios, i.Saga }).ToListAsync(ct))
            known[i.Path] = new(i.Authors, i.Artists, i.Studios, i.Saga);
        var somebody = (await db.People.AsNoTracking().Where(p => db.Credits.Any(c => c.PersonId == p.Id && c.Role == CreditRole.Author)).Select(p => p.Key).ToListAsync(ct)).ToHashSet();
        return Folders.Plan(found, lib.Kind, layout ?? Layout.Of(lib), known, somebody);
    }

    /// <summary>The plan of the last scan; made again after a start of the server.</summary>
    private async Task<FolderPlan> LastPlanAsync(AppDb db, Library lib, CancellationToken ct) => _plans.TryGetValue(lib.Id, out var p) ? p : _plans[lib.Id] = await PlanAsync(db, lib, null, ct);

    // ------------------------------------------------------------------ doing it

    /// <summary>The library is arranged again after its layout changed. Null: a disk is missing, or there is no such library.</summary>
    /// <param name="why">Kept with what was there before, to go back.</param>
    public async Task<int?> ArrangeAsync(int libraryId, string? why, string? before, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.Libraries.AsNoTracking().FirstOrDefaultAsync(l => l.Id == libraryId, ct) is not { } lib || lib.PathList.All(r => !Directory.Exists(r))) return null;
        var now = ByHand.Now; ByHand.Now = null;
        try
        {
            var plan = _plans[lib.Id] = await PlanAsync(db, lib, null, ct);
            return await SettleAsync(db, lib, plan, why, before, ct);
        }
        finally { ByHand.Now = now; }
    }

    /// <summary>Everything after the files were read: books on the shelves of their folders, sagas on their page, groups, and what each page gathers.</summary>
    private async Task<int> SettleAsync(AppDb db, Library lib, FolderPlan plan, string? why, string? before, CancellationToken ct)
    {
        var moved = 0;
        await Arranging.WaitAsync(ct);
        try
        {
            // All of it or nothing: a server that stops in the middle finds the library as it was.
            await using var once = await db.Database.BeginTransactionAsync(ct);
            moved = await RegroupAsync(db, lib, plan, why, before, ct);
            await once.CommitAsync(ct);
        }
        finally { Arranging.Release(); }
        db.ChangeTracker.Clear();
        await ShelveSagasAsync(db, lib, null, ct);
        await GroupsAsync(db, lib, plan, ct);
        await RefreshSeriesAsync(db, lib, ct);
        await Families.RefreshAsync(db, ct);
        Settled?.Invoke();
        return moved;
    }
    /// <summary>The books of a library are on their shelves, and its collections are up to date.</summary>
    public event Action? Settled;

    private sealed record Placed(int Id, int SeriesId, string Path, string GroupKey, string FolderPath, string? Saga, bool ByHand);

    private static async Task<List<Placed>> PlacesAsync(AppDb db, int lib, CancellationToken ct) =>
        (await db.Items.AsNoTracking().Where(i => i.LibraryId == lib).Select(i => new { i.Id, i.SeriesId, i.Path, i.Series!.GroupKey, i.Series.FolderPath, i.Saga, i.LockedFields }).ToListAsync(ct))
        .Select(i => new Placed(i.Id, i.SeriesId, i.Path, i.GroupKey, i.FolderPath, i.Saga, ByHand.Locks(i.LockedFields).Contains("saga"))).ToList();

    /// <summary>The books that are not where their folder says, and where they go. A saga that somebody made, or that is written in the files, keeps its books.</summary>
    private static List<(Placed Book, Candidate To)> Strays(List<Placed> books, FolderPlan plan, Library lib)
    {
        var many = plan.Books.GroupBy(c => c.GroupKey).ToDictionary(g => g.Key, g => g.Count());
        var list = new List<(Placed, Candidate)>();
        foreach (var b in books)
        {
            if (!plan.At.TryGetValue(b.Path, out var c) || c.GroupKey == b.GroupKey || b.GroupKey.StartsWith("meta:", StringComparison.Ordinal)) continue;
            // Its folder is a series of several books: that comes before what a source said of it, and after what somebody said.
            var ofFolder = c.GroupKey.StartsWith("dir:", StringComparison.Ordinal) && many[c.GroupKey] > 1;
            if (b.GroupKey.StartsWith(SagaPrefix, StringComparison.Ordinal) && (b.ByHand || !ofFolder) && HasSagaPages(lib)) continue;
            // A guest: it is there because the folder is its saga.
            if (b.GroupKey.StartsWith("dir:", StringComparison.Ordinal) && !Under(b.Path, b.FolderPath) && (b.ByHand || !ofFolder) && HasSagaPages(lib) && !string.IsNullOrWhiteSpace(b.Saga)) continue;
            list.Add((b, c));
        }
        return list;
    }

    private async Task<int> RegroupAsync(AppDb db, Library lib, FolderPlan plan, string? why, string? before, CancellationToken ct)
    {
        if (lib.Kind == LibraryKind.Podcast) return 0;
        var books = await PlacesAsync(db, lib.Id, ct);
        var strays = Strays(books, plan, lib);
        if (strays.Count == 0) return 0;
        if (why != null) await RememberAsync(db, lib, strays, why, before, ct);

        var ids = await db.Series.Where(s => s.LibraryId == lib.Id).Select(s => new { s.Id, s.GroupKey }).ToDictionaryAsync(s => s.GroupKey, s => s.Id, ct);
        var there = books.GroupBy(b => b.SeriesId).ToDictionary(g => g.Key, g => g.Count());
        var coming = plan.Books.GroupBy(c => c.GroupKey).ToDictionary(g => g.Key, g => g.Count());
        var credits = new List<(string Key, string Kind, BesidePicture Picture)>();
        var moves = new List<(int[] Items, int To)>(); var made = new List<(Series Series, int[] Items)>();
        foreach (var g in strays.GroupBy(x => x.To.GroupKey))
        {
            ct.ThrowIfCancellationRequested();
            var c = g.First().To; var items = g.Select(x => x.Book.Id).ToArray(); var from = g.Select(x => x.Book.SeriesId).Distinct().ToList();
            if (ids.TryGetValue(g.Key, out var id)) { moves.Add((items, id)); continue; }
            // The same books, all of them, under another name: it is the same page.
            if (from.Count == 1 && there[from[0]] == items.Length && coming[g.Key] == items.Length && !g.First().Book.GroupKey.StartsWith(SagaPrefix, StringComparison.Ordinal))
            {
                await db.Series.Where(s => s.Id == from[0]).ExecuteUpdateAsync(u => u.SetProperty(s => s.GroupKey, g.Key).SetProperty(s => s.FolderPath, c.SeriesFolder), ct);
                // The name of the folder, as long as nobody and no source has given a better one.
                await db.Series.Where(s => s.Id == from[0] && !s.Custom && s.MetadataFetchedAt == null && !s.LockedFields.Contains("name")).ExecuteUpdateAsync(u => u.SetProperty(s => s.Name, c.SeriesName).SetProperty(s => s.SortName, NameParser.SortName(c.SeriesName)), ct);
                ids[g.Key] = from[0];
                continue;
            }
            var s = NewSeries(lib, g.Key, c.SeriesName, c.SeriesFolder, lib.UseLocalMetadata ? Beside.ForSeries(g.Key, c, lib.Kind) : null, credits);
            db.Series.Add(s);
            made.Add((s, items));
        }
        await CreditAsync(db, credits, ct);
        await db.SaveChangesAsync(ct);
        foreach (var (items, to) in moves.Concat(made.Select(m => (m.Items, m.Series.Id))))
            foreach (var some in items.Chunk(500))
            {
                await db.Items.Where(i => some.Contains(i.Id)).ExecuteUpdateAsync(u => u.SetProperty(i => i.SeriesId, to), ct);
                foreach (var b in books.Where(b => some.Contains(b.Id))) { Went[b.SeriesId] = to; Went.TryRemove(to, out _); }
            }
        // A page that was made just now is as old as its books.
        foreach (var (s, items) in made)
            foreach (var some in items.Chunk(500))
                if (await db.Items.Where(i => some.Contains(i.Id)).MinAsync(i => (DateTime?)i.AddedAt, ct) is { } first && first < s.AddedAt) { s.AddedAt = first; }
        await db.SaveChangesAsync(ct);
        log.LogInformation("{Library}: {Count} books follow their folders to another page, {Made} of them new", lib.Name, strays.Count, made.Count);
        return strays.Count;
    }

    // ------------------------------------------------------------------ the folders that hold several series

    /// <summary>Collections, authors and studios, as the folders say. A folder that was renamed keeps its page, its text and its pictures.</summary>
    private async Task GroupsAsync(AppDb db, Library lib, FolderPlan plan, CancellationToken ct)
    {
        if (lib.Kind == LibraryKind.Podcast) return;
        await using var once = await db.Database.BeginTransactionAsync(ct);
        await SweepAsync(db, lib, ct);
        var rows = await db.Groups.Where(g => g.LibraryId == lib.Id).ToListAsync(ct);
        var holders = plan.Holders.OrderBy(h => h.Rel.Count(c => c == '/')).ThenBy(h => h.Rel, StringComparer.Ordinal).ToList();
        var above = holders.ToDictionary(h => h.Rel, h => h.Holder?.Rel);
        // Where each series is: the folder that all of its books have in common, for a saga whose books are here and there.
        var series = (await db.Items.AsNoTracking().Where(i => i.LibraryId == lib.Id).Select(i => new { i.SeriesId, i.Path, i.Series!.GroupId }).ToListAsync(ct)).GroupBy(i => i.SeriesId)
            .Select(g => (Id: g.Key, Was: g.First().GroupId, Within: g.Select(i => plan.At.GetValueOrDefault(i.Path)).OfType<Candidate>().Select(c => c.Within).ToList())).Where(s => s.Within.Count > 0)
            .Select(s => (s.Id, s.Was, Now: s.Within.Distinct().Aggregate((a, b) => Shared(a, b, above)))).ToList();

        var known = rows.ToDictionary(g => g.Key, StringComparer.Ordinal);
        var left = rows.Where(g => !above.ContainsKey(g.Key)).ToList();
        foreach (var h in holders)
        {
            if (!known.TryGetValue(h.Rel, out var g))
            {
                // Most of what it holds was in a folder that is not there any more: that one has another name now.
                var was = series.Where(s => s.Now == h.Rel && s.Was != null).GroupBy(s => s.Was!.Value).OrderByDescending(x => x.Count()).FirstOrDefault();
                g = was != null && left.FirstOrDefault(x => x.Id == was.Key) is { } old && was.Count() * 2 >= series.Count(s => s.Was == old.Id) ? old : null;
                if (g != null) { left.Remove(g); known.Remove(g.Key); }
                else
                {
                    db.Groups.Add(g = new Group { LibraryId = lib.Id, FolderPath = h.Path });
                    if (lib.UseLocalMetadata) Beside.Fill(g, images);
                }
                g.Key = h.Rel; known[h.Rel] = g;
            }
            g.FolderPath = h.Path; g.Role = h.Role;
            if (!ByHand.Locks(g.LockedFields).Contains("name")) g.Name = h.Name;
            g.SortName = NameParser.SortName(g.Name);
            g.PersonKey = Layout.Person(h.Role) ? Names.KeyOf(h.Name) : null;
            if (db.Entry(g).State is EntityState.Modified) g.UpdatedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        foreach (var h in holders) known[h.Rel].ParentId = above[h.Rel] is { } up ? known[up].Id : null;
        await db.SaveChangesAsync(ct);
        foreach (var g in series.Select(s => (s.Id, s.Was, Now: s.Now == null ? (int?)null : known[s.Now].Id)).Where(s => s.Was != s.Now).GroupBy(s => s.Now))
            foreach (var some in g.Select(s => s.Id).Chunk(500))
                await db.Series.Where(s => some.Contains(s.Id)).ExecuteUpdateAsync(u => u.SetProperty(s => s.GroupId, g.Key), ct);
        // Those of a disk that is not there keep what they hold.
        await db.Groups.Where(g => g.LibraryId == lib.Id && !db.Series.Any(s => s.GroupId == g.Id) && !db.Groups.Any(x => x.ParentId == g.Id && db.Series.Any(s => s.GroupId == x.Id || db.Groups.Any(y => y.ParentId == x.Id && y.Id == s.GroupId)))).ExecuteDeleteAsync(ct);
        await db.Groups.Where(g => g.LibraryId == lib.Id && g.ParentId != null && !db.Groups.Any(x => x.Id == g.ParentId)).ExecuteUpdateAsync(u => u.SetProperty(g => g.ParentId, (int?)null), ct);
        await SaidByFoldersAsync(db, lib, plan, ct);
        await once.CommitAsync(ct);
        db.ChangeTracker.Clear();
    }

    private static string? Shared(string? a, string? b, Dictionary<string, string?> above)
    {
        if (a == null || b == null) return null;
        var up = new HashSet<string>();
        for (var x = a; x != null; x = above.GetValueOrDefault(x)) up.Add(x);
        for (var x = b; x != null; x = above.GetValueOrDefault(x)) if (up.Contains(x)) return x;
        return null;
    }

    /// <summary>A book that names nobody, in the folder of an author, is by that author; and what is in the folder of a studio was made there.</summary>
    private static async Task SaidByFoldersAsync(AppDb db, Library lib, FolderPlan plan, CancellationToken ct)
    {
        var who = plan.Holders.Where(h => Layout.Person(h.Role)).ToDictionary(h => h.Rel);
        if (who.Count == 0) return;
        FolderNode? Of(string path) { for (var h = plan.At.GetValueOrDefault(path)?.Within is { } w ? plan.Holders.FirstOrDefault(x => x.Rel == w) : null; h != null; h = h.Holder) if (who.ContainsKey(h.Rel)) return h; return null; }
        static string Said(string sources, string field) { var s = MetadataService.ParseIds(sources); s[field] = "folder"; return JsonSerializer.Serialize(s); }
        foreach (var some in (await db.Items.AsNoTracking().Where(i => i.LibraryId == lib.Id && ((i.Authors == null && i.Artists == null) || i.Series!.Studios == null)).Select(i => new { i.Id, i.Path }).ToListAsync(ct)).Where(i => Of(i.Path) != null).Chunk(400))
        {
            var ids = some.Select(i => i.Id).ToList();
            foreach (var i in await db.Items.Include(i => i.Series).Where(i => ids.Contains(i.Id)).ToListAsync(ct))
            {
                var h = Of(i.Path)!; var locks = ByHand.Locks(i.LockedFields); var s = i.Series!;
                // For comics and manga, the page of the series says who made it.
                var drawn = lib.Kind is LibraryKind.Comic or LibraryKind.Manga && s.Authors != null;
                if (h.Role == FolderRole.Author && i.Authors == null && i.Artists == null && !drawn && !locks.Contains("authors")) (i.Authors, i.Sources) = (h.Name, Said(i.Sources, "authors"));
                else if (h.Role == FolderRole.Artist && i.Artists == null && i.Authors == null && !drawn && s.Artists == null && !locks.Contains("artists")) (i.Artists, i.Sources) = (h.Name, Said(i.Sources, "artists"));
                else if (h.Role == FolderRole.Studio && s.Studios == null && !ByHand.Locks(s.LockedFields).Contains("studios")) (s.Studios, s.Sources) = (h.Name, Said(s.Sources, "studios"));
            }
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
    }

    // ------------------------------------------------------------------ to look before, and to go back after

    /// <summary>What a layout would make of a library.</summary>
    public async Task<ArrangeTrial?> TryAsync(int libraryId, Layout layout, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.Libraries.AsNoTracking().FirstOrDefaultAsync(l => l.Id == libraryId, ct) is not { } lib || lib.PathList.All(r => !Directory.Exists(r))) return null;
        // Whether a folder of recordings is one book is said by the layout too. The disk is read once for all the choices somebody tries.
        lib.Layout = layout.Text(lib.Kind);
        if (!_seen.TryGetValue(libraryId, out var seen) || seen.Audio != layout.Audio || seen.At < DateTime.UtcNow.AddSeconds(-90))
            _seen[libraryId] = seen = (DateTime.UtcNow, layout.Audio, await Task.Run(() => Discover(lib).ToList(), ct));
        var plan = await PlanAsync(db, lib, seen.Found, ct, layout);
        var books = await PlacesAsync(db, lib.Id, ct);
        var strays = Strays(books, plan, lib).ToDictionary(x => x.Book.Id, x => x.To);
        var names = await db.Series.AsNoTracking().Where(s => s.LibraryId == lib.Id).Select(s => new { s.GroupKey, s.Name, s.ItemCount, s.Alone }).ToDictionaryAsync(s => s.GroupKey, ct);
        var now = books.GroupBy(b => strays.TryGetValue(b.Id, out var to) ? to.GroupKey : b.GroupKey).ToDictionary(g => g.Key, g => g.Count());
        foreach (var c in plan.Books.Where(c => books.All(b => b.Path != c.Path))) now[c.GroupKey] = now.GetValueOrDefault(c.GroupKey) + 1;
        var was = books.GroupBy(b => b.GroupKey).ToDictionary(g => g.Key, g => g.Count());
        var called = plan.Books.GroupBy(c => c.GroupKey).ToDictionary(g => g.Key, g => (g.First().SeriesName, g.First().Within));
        TrialLine Line(string key) => new(names.GetValueOrDefault(key)?.Name ?? called.GetValueOrDefault(key).SeriesName ?? key, called.GetValueOrDefault(key).Within, now.GetValueOrDefault(key), was.GetValueOrDefault(key), now.GetValueOrDefault(key) == 1 && !key.StartsWith("dir:", StringComparison.Ordinal));
        static List<TrialLine> Sorted(IEnumerable<TrialLine> l) => [.. l.OrderBy(x => x.Alone).ThenBy(x => NameParser.SortName(x.Name), NaturalComparer.Instance)];
        // The pages of authors, studios and collections come, go, or become something else too.
        var groups = lib.Kind == LibraryKind.Podcast ? [] : await db.Groups.AsNoTracking().Where(g => g.LibraryId == lib.Id).ToDictionaryAsync(g => g.Key, ct);
        var holders = plan.Holders.ToDictionary(h => h.Rel);
        TrialLine Holder(FolderNode h) { var n = h.All().Count(); return new(groups.GetValueOrDefault(h.Rel)?.Name ?? h.Name, h.Holder?.Name, n, n, false, h.Role, groups.GetValueOrDefault(h.Rel)?.Role); }
        return new(plan, plan.Books.Count, strays.Count,
            Sorted(now.Keys.Where(k => !was.ContainsKey(k)).Select(Line).Concat(holders.Values.Where(h => !groups.ContainsKey(h.Rel)).Select(Holder))),
            Sorted(now.Where(k => was.TryGetValue(k.Key, out var n) && n != k.Value).Select(k => Line(k.Key)).Concat(holders.Values.Where(h => groups.TryGetValue(h.Rel, out var g) && g.Role != h.Role).Select(Holder))),
            Sorted(was.Keys.Where(k => !now.ContainsKey(k)).Select(Line).Concat(groups.Values.Where(g => !holders.ContainsKey(g.Key)).Select(g => new TrialLine(g.Name, null, 0, 0, false, null, g.Role)))));
    }

    /// <param name="Sagas">What the books said of their saga, when somebody joined two pages. Null: the folders moved them, and nothing was written on them.</param>
    private sealed record Kept(List<Series> Series, Dictionary<int, int> Books, List<Group> Groups, Dictionary<int, SagaOf>? Sagas = null);
    private sealed record SagaOf(string? Name, double? Number, bool ByHand);
    private static readonly JsonSerializerOptions Plain = new() { ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles };

    private static Task RememberAsync(AppDb db, Library lib, List<(Placed Book, Candidate To)> strays, string why, string? before, CancellationToken ct) =>
        RememberAsync(db, lib, strays.ToDictionary(x => x.Book.Id, x => x.Book.SeriesId), null, why, before, ct);

    /// <summary>Two pages are about to be joined: they can be parted again, with what was written on each.</summary>
    public static async Task RememberPagesAsync(AppDb db, Library lib, int one, int other, CancellationToken ct)
    {
        var books = await db.Items.AsNoTracking().Where(i => i.SeriesId == one || i.SeriesId == other).Select(i => new { i.Id, i.SeriesId, i.Saga, i.SagaNumber, i.LockedFields }).ToListAsync(ct);
        await RememberAsync(db, lib, books.ToDictionary(b => b.Id, b => b.SeriesId), books.ToDictionary(b => b.Id, b => new SagaOf(b.Saga, b.SagaNumber, ByHand.Locks(b.LockedFields).Contains("saga"))), "merge", lib.Layout, ct);
    }

    private static async Task RememberAsync(AppDb db, Library lib, Dictionary<int, int> books, Dictionary<int, SagaOf>? sagas, string why, string? before, CancellationToken ct)
    {
        var ids = books.Values.ToHashSet();
        var kept = new Kept((await db.Series.AsNoTracking().Where(s => s.LibraryId == lib.Id).ToListAsync(ct)).Where(s => ids.Contains(s.Id)).ToList(), books, await db.Groups.AsNoTracking().Where(g => g.LibraryId == lib.Id).ToListAsync(ct), sagas);
        using var bytes = new MemoryStream();
        await using (var zip = new BrotliStream(bytes, CompressionLevel.Fastest, true)) await JsonSerializer.SerializeAsync(zip, kept, Plain, ct);
        db.Arrangements.Add(new Arrangement { LibraryId = lib.Id, Layout = before, Why = why, Data = bytes.ToArray() });
        await db.SaveChangesAsync(ct);
        var old = await db.Arrangements.Where(a => a.LibraryId == lib.Id).OrderByDescending(a => a.Id).Skip(5).Select(a => a.Id).ToListAsync(ct);
        if (old.Count > 0) await db.Arrangements.Where(a => old.Contains(a.Id)).ExecuteDeleteAsync(ct);
    }

    /// <summary>Back to how the library was arranged: the same pages with what was written on them, and each book where it was. What came since is where its folder says.</summary>
    public async Task<bool> GoBackAsync(int libraryId, int arrangement, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.Arrangements.AsNoTracking().FirstOrDefaultAsync(a => a.Id == arrangement && a.LibraryId == libraryId, ct) is not { } a) return false;
        Kept? kept;
        await using (var zip = new BrotliStream(new MemoryStream(a.Data), CompressionMode.Decompress)) kept = await JsonSerializer.DeserializeAsync<Kept>(zip, Plain, ct);
        if (kept == null) return false;
        var now = ByHand.Now; ByHand.Now = null; db.Settling = true;
        try
        {
            await Arranging.WaitAsync(ct);
            try
            {
                await using var once = await db.Database.BeginTransactionAsync(ct);
                await db.Libraries.Where(l => l.Id == libraryId).ExecuteUpdateAsync(u => u.SetProperty(l => l.Layout, a.Layout), ct);
                var there = (await db.Series.AsNoTracking().Where(s => s.LibraryId == libraryId).Select(s => new { s.Id, s.GroupKey }).ToListAsync(ct)).ToDictionary(s => s.Id, s => s.GroupKey);
                foreach (var s in kept.Series)
                {
                    // Under another key until everybody is home: another page may have taken its own.
                    var key = s.GroupKey; (s.Items, s.Library, s.GroupKey, s.GroupId) = ([], null, $"back:{s.Id}", null);
                    if (there.ContainsKey(s.Id)) db.Series.Update(s); else db.Series.Add(s);
                    await db.SaveChangesAsync(ct);
                    foreach (var some in kept.Books.Where(b => b.Value == s.Id).Select(b => b.Key).Chunk(500))
                        await db.Items.Where(i => some.Contains(i.Id) && i.LibraryId == libraryId).ExecuteUpdateAsync(u => u.SetProperty(i => i.SeriesId, s.Id), ct);
                    if (await db.Series.Where(x => x.LibraryId == libraryId && x.GroupKey == key).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct) is { } other && other != s.Id)
                    {
                        await db.Items.Where(i => i.SeriesId == other).ExecuteUpdateAsync(u => u.SetProperty(i => i.SeriesId, s.Id), ct);
                        await db.Series.Where(x => x.Id == other).ExecuteDeleteAsync(ct);
                    }
                    s.GroupKey = key;
                    await db.SaveChangesAsync(ct);
                    Went.TryRemove(s.Id, out _);
                }
                foreach (var i in kept.Sagas is { } sagas ? await db.Items.Where(i => i.LibraryId == libraryId && sagas.Keys.Contains(i.Id)).ToListAsync(ct) : [])
                {
                    var was = kept.Sagas![i.Id];
                    (i.Saga, i.SagaNumber) = (was.Name, was.Number);
                    i.LockedFields = string.Join(',', ByHand.Locks(i.LockedFields).Where(l => l != "saga").Concat(was.ByHand ? ["saga"] : []));
                }
                await db.SaveChangesAsync(ct);
                await db.Arrangements.Where(x => x.LibraryId == libraryId && x.Id >= arrangement).ExecuteDeleteAsync(ct);
                await once.CommitAsync(ct);
            }
            finally { Arranging.Release(); }
        }
        finally { db.Settling = false; }
        db.ChangeTracker.Clear();
        ForgetPlan(libraryId);
        await ArrangeAsync(libraryId, null, null, ct);
        ByHand.Now = now;
        Settled?.Invoke();
        return true;
    }
}
