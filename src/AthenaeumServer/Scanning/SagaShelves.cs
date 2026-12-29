using System.Collections.Concurrent;
using AthenaeumServer.Data;
using AthenaeumServer.Metadata;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Scanning;

/// <summary>What was arranged. Pages: the sagas that have a page since just now. Touched: the series that lost or gained a book.</summary>
public sealed record SagasArranged(List<int> Pages, HashSet<int> Touched);

/// <summary>
/// A folder is a series. But the books of a saga are often each in a folder of their own, or loose on the shelf of their author: then the saga has a
/// page itself, and they stand together on it. On paper and read aloud are two libraries, and each has its own page.
/// </summary>
public partial class LibraryScanner
{
    public const string SagaPrefix = "saga:";
    private static readonly SemaphoreSlim Arranging = new(1, 1);
    /// <summary>Series that are not there any more, and where their books went: somebody may be looking at one.</summary>
    public static readonly ConcurrentDictionary<int, int> Went = new();

    private sealed record Shelved(int Id, int SeriesId, string Path, ItemFormat Format, string? Saga, string Key, double? Number, string? Authors, string? Language, DateTime AddedAt, bool ByHand);
    private sealed record Shelf(int Id, string GroupKey, string Name, string FolderPath, bool Custom, string LockedFields, string ProviderIds)
    {
        public bool OfSaga => GroupKey.StartsWith(SagaPrefix, StringComparison.Ordinal);
        public string SagaKey => GroupKey[SagaPrefix.Length..];
    }

    public static bool HasSagaPages(Library lib) => lib is { SagaPages: true, Grouping: GroupingMode.Folder, Kind: LibraryKind.Book or LibraryKind.Audiobook };

    /// <summary>After a saga was written somewhere: by an administrator (<paramref name="called"/>, as they wrote it), or by a source.</summary>
    public async Task<SagasArranged> ArrangeSagasAsync(int libraryId, CancellationToken ct, string? called = null)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.Libraries.AsNoTracking().FirstOrDefaultAsync(l => l.Id == libraryId, ct) is not { Kind: LibraryKind.Book or LibraryKind.Audiobook } lib) return new([], []);
        // The server puts the books on their shelves; nobody is writing on them.
        var now = ByHand.Now; ByHand.Now = null;
        try
        {
            var done = await ShelveSagasAsync(db, lib, called, ct);
            if (done.Touched.Count > 0)
            {
                db.ChangeTracker.Clear();
                await GroupsAsync(db, lib, await LastPlanAsync(db, lib, ct), ct);
                await RefreshSeriesAsync(db, lib, ct, done.Touched);
            }
            return done;
        }
        finally { ByHand.Now = now; }
    }

    private async Task<SagasArranged> ShelveSagasAsync(AppDb db, Library lib, string? called, CancellationToken ct)
    {
        if (lib.Kind is not (LibraryKind.Book or LibraryKind.Audiobook)) return new([], []);
        await Arranging.WaitAsync(ct);
        try
        {
            var done = new SagasArranged([], []);
            var books = (await db.Items.AsNoTracking().Where(i => i.LibraryId == lib.Id).Select(i => new { i.Id, i.SeriesId, i.Path, i.Format, i.Saga, i.SagaNumber, i.Number, Authors = i.Authors ?? i.Series!.Authors, i.Language, i.AddedAt, i.LockedFields }).ToListAsync(ct))
                .Select(i => new Shelved(i.Id, i.SeriesId, i.Path, i.Format, i.Saga?.Trim(), KeyOf(i.Saga), i.SagaNumber ?? i.Number, i.Authors, Languages.Two(i.Language), i.AddedAt, ByHand.Locks(i.LockedFields).Contains("saga"))).ToList();
            var shelves = (await db.Series.AsNoTracking().Where(s => s.LibraryId == lib.Id).Select(s => new Shelf(s.Id, s.GroupKey, s.Name, s.FolderPath, s.Custom, s.LockedFields, s.ProviderIds)).ToListAsync(ct)).ToDictionary(s => s.Id);
            var on = HasSagaPages(lib);

            // 0. Somebody gave another name to a page that is there, whoever made it, the server or them: it stays the same page.
            if (called != null && KeyOf(called) is { Length: > 0 } wanted && shelves.Values.All(s => s.OfSaga ? s.SagaKey != wanted : !s.GroupKey.StartsWith("dir:", StringComparison.Ordinal) || KeyOf(Titles.Shelf(s.Name)) != wanted || books.Count(b => b.SeriesId == s.Id) < 2))
            {
                var whole = books.GroupBy(b => b.SeriesId).Where(g => shelves.TryGetValue(g.Key, out var s) && g.All(b => b.Key == wanted) && (s.OfSaga || (g.Count() > 1 && s.GroupKey.StartsWith("dir:", StringComparison.Ordinal) && KeyOf(Titles.Shelf(s.Name)) != wanted)))
                    .OrderByDescending(g => shelves[g.Key].OfSaga).ThenByDescending(g => g.Count()).FirstOrDefault();
                if (whole != null)
                {
                    var s = shelves[whole.Key]; var name = called.Trim(); var group = s.OfSaga ? SagaPrefix + wanted : s.GroupKey; var locked = string.Join(',', ByHand.Locks(s.LockedFields).Append("name").Distinct());
                    await db.Series.Where(x => x.Id == s.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.GroupKey, group).SetProperty(x => x.Name, name).SetProperty(x => x.SortName, NameParser.SortName(name)).SetProperty(x => x.LockedFields, locked), ct);
                    shelves[s.Id] = s with { GroupKey = group, Name = name, LockedFields = locked };
                    done.Touched.Add(s.Id);
                }
            }

            // 1. Those that are not of that saga any more go back to where their file is.
            var home = new List<Shelved>();
            foreach (var g in books.GroupBy(b => b.SeriesId).ToList())
            {
                if (!shelves.TryGetValue(g.Key, out var s)) continue;
                if (s.OfSaga) home.AddRange(g.Where(b => !on || b.Key != s.SagaKey));
                else if (s.GroupKey.StartsWith("dir:", StringComparison.Ordinal))
                {
                    var guests = g.Where(b => !Under(b.Path, s.FolderPath)).ToList();
                    if (guests.Count == 0) continue;
                    var own = g.Except(guests).ToList();
                    home.AddRange(own.Count == 0 ? guests : guests.Where(b => !on || !IsOf(s, own, b.Key)));
                }
            }
            foreach (var b in home)
            {
                if (await HomeOfAsync(db, lib, b, ct) is not { } c) continue;
                var there = await ShelfOfAsync(db, lib, c, ct);
                if (there == b.SeriesId) continue;
                await MoveAsync(db, b, there, done, ct);
                books[books.IndexOf(b)] = b with { SeriesId = there };
            }
            if (home.Count > 0) shelves = (await db.Series.AsNoTracking().Where(s => s.LibraryId == lib.Id).Select(s => new Shelf(s.Id, s.GroupKey, s.Name, s.FolderPath, s.Custom, s.LockedFields, s.ProviderIds)).ToListAsync(ct)).ToDictionary(s => s.Id);
            if (!on) return done;

            // 2. Those that could go: a book that is alone in its folder; on the shelf of an author, the ones that somebody put in a saga.
            var groups = books.GroupBy(b => b.SeriesId).Where(g => shelves.ContainsKey(g.Key)).ToDictionary(g => g.Key, g => g.ToList());
            var could = new List<Shelved>();
            foreach (var (id, those) in groups)
            {
                if (shelves[id].OfSaga) continue;
                if (those.Count == 1) could.AddRange(those.Where(b => b.Key.Length > 0));
                else if (OfAuthor(shelves[id].Name, those)) could.AddRange(those.Where(b => b.Key.Length > 0 && b.ByHand));
                // Somebody took them out of the series of their folder, and put them in another.
                else could.AddRange(those.Where(b => b.Key.Length > 0 && b.ByHand && b.Key != KeyOf(Titles.Shelf(shelves[id].Name)) && !those.All(x => x.Key == b.Key && !shelves.Values.Any(p => p.Id != id && ((p.OfSaga && p.SagaKey == b.Key) || (!p.OfSaga && groups.TryGetValue(p.Id, out var o) && o.Count > 1 && KeyOf(Titles.Shelf(p.Name)) == b.Key))))));
            }
            foreach (var g in could.GroupBy(b => b.Key))
            {
                ct.ThrowIfCancellationRequested();
                // Its page; or a folder that is that saga already, with several of its books.
                var page = shelves.Values.FirstOrDefault(s => s.OfSaga && s.SagaKey == g.Key);
                page ??= shelves.Values.Where(s => !s.OfSaga && s.GroupKey.StartsWith("dir:", StringComparison.Ordinal) && groups.TryGetValue(s.Id, out var b) && b.Count > 1 && !OfAuthor(s.Name, b) && (KeyOf(Titles.Shelf(s.Name)) == g.Key || (g.Any(x => x.ByHand) && IsOf(s, b, g.Key))))
                    .OrderByDescending(s => KeyOf(Titles.Shelf(s.Name)) == g.Key).ThenByDescending(s => groups[s.Id].Count(b => g.Any(x => x.Language != null && x.Language == b.Language))).ThenByDescending(s => groups[s.Id].Count).FirstOrDefault();
                var there = page != null && groups.TryGetValue(page.Id, out var now) ? now : [];
                var coming = Together(g.ToList(), there, lib);
                if (page == null && coming.Count < 2) continue;
                if (page == null || page.OfSaga)
                {
                    var all = there.Concat(coming).ToList();
                    var name = NameOf(all, g.Key, called, page);
                    if (page == null) page = await OpenPageAsync(db, lib, g.Key, name, coming, shelves, done, ct);
                    else if (page.Name != name && called != null && KeyOf(called) == g.Key)
                    {
                        await db.Series.Where(s => s.Id == page.Id).ExecuteUpdateAsync(u => u.SetProperty(s => s.Name, name).SetProperty(s => s.SortName, NameParser.SortName(name)), ct);
                        done.Touched.Add(page.Id);
                    }
                    // One saga, one name, on all of its books.
                    var other = all.Where(b => b.Saga != name && (called != null || !b.ByHand)).Select(b => b.Id).ToList();
                    if (other.Count > 0) { await db.Items.Where(i => other.Contains(i.Id)).ExecuteUpdateAsync(u => u.SetProperty(i => i.Saga, name), ct); done.Touched.Add(page.Id); }
                    if (coming.Count > 0 && Common(all.Select(FolderOf), lib) is var folder && folder != page.FolderPath) await db.Series.Where(s => s.Id == page.Id).ExecuteUpdateAsync(u => u.SetProperty(s => s.FolderPath, folder), ct);
                }
                foreach (var b in coming) if (b.SeriesId != page.Id) await MoveAsync(db, b, page.Id, done, ct);
            }
            // A page that only had to be renamed: nothing came or went.
            if (called != null && KeyOf(called) is { Length: > 0 } key && shelves.Values.FirstOrDefault(s => s.OfSaga && s.SagaKey == key) is { } same && same.Name != called.Trim() && groups.ContainsKey(same.Id) && !could.Any(b => b.Key == key))
            {
                var name = called.Trim();
                await db.Series.Where(s => s.Id == same.Id).ExecuteUpdateAsync(u => u.SetProperty(s => s.Name, name).SetProperty(s => s.SortName, NameParser.SortName(name)), ct);
                await db.Items.Where(i => i.SeriesId == same.Id).ExecuteUpdateAsync(u => u.SetProperty(i => i.Saga, name), ct);
                done.Touched.Add(same.Id);
            }
            if (done.Touched.Count > 0) { Beside.Ring([.. done.Touched]); log.LogInformation("{Library}: {Count} new pages of sagas", lib.Name, done.Pages.Count); }
            return done;
        }
        finally { Arranging.Release(); }
    }

    /// <summary>The page of a series of books gets another name: its books are of that saga from now on, and what the server makes by itself follows.</summary>
    public async Task RenameSagaAsync(int series, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.Series.AsNoTracking().Include(s => s.Library).FirstOrDefaultAsync(s => s.Id == series, ct) is not { ItemCount: > 1, Library: { Kind: LibraryKind.Book or LibraryKind.Audiobook } lib } s) return;
        var name = Titles.Shelf(s.Name); var key = KeyOf(name);
        if (key.Length == 0) return;
        await Arranging.WaitAsync(ct);
        try
        {
            await using var once = await db.Database.BeginTransactionAsync(ct);
            var sagas = (await db.Items.AsNoTracking().Where(i => i.SeriesId == series).Select(i => i.Saga).ToListAsync(ct)).Select(KeyOf).Where(k => k.Length > 0).Distinct().Count();
            // Several trilogies in one folder keep their names.
            if (sagas <= 1) await db.Items.Where(i => i.SeriesId == series && i.Saga != null && i.Saga != "").ExecuteUpdateAsync(u => u.SetProperty(i => i.Saga, name), ct);
            if (s.GroupKey.StartsWith(SagaPrefix, StringComparison.Ordinal) && !await db.Series.AnyAsync(x => x.LibraryId == lib.Id && x.GroupKey == SagaPrefix + key && x.Id != series, ct))
                await db.Series.Where(x => x.Id == series).ExecuteUpdateAsync(u => u.SetProperty(x => x.GroupKey, SagaPrefix + key), ct);
            await once.CommitAsync(ct);
        }
        finally { Arranging.Release(); }
    }

    /// <summary>
    /// The books of one page are of one saga: that of the page. What a source calls "Realm of the Elderlings" is in the folder "The Farseer Trilogy", and
    /// the folder comes first. A folder with several trilogies in it keeps them all.
    /// </summary>
    private static void OneName(Series s, List<Item> books, LibraryKind kind)
    {
        if (kind is not (LibraryKind.Book or LibraryKind.Audiobook) || books.Count < 2 || !s.GroupKey.StartsWith("dir:", StringComparison.Ordinal)) return;
        var name = Titles.Shelf(s.Name); var key = KeyOf(name); var said = books.Where(i => !string.IsNullOrWhiteSpace(i.Saga)).ToList();
        if (key.Length == 0 || said.Count == 0 || said.Select(i => KeyOf(i.Saga)).Distinct().Count() > 1 || KeyOf(said[0].Saga) == key || said.Any(i => i.Custom || ByHand.Locks(i.LockedFields).Contains("saga"))) return;
        // Volumes 4, 5 and 6 of the whole are the first three of this one.
        var places = said.Select(i => i.SagaNumber).OfType<double>().Distinct().Order().ToList();
        var follow = places.Count == said.Count && places[^1] - places[0] == places.Count - 1;
        foreach (var i in said) (i.Saga, i.SagaNumber) = (name, i.Number ?? (follow ? i.SagaNumber - places[0] + 1 : i.SagaNumber));
    }

    private static string KeyOf(string? saga) => string.IsNullOrWhiteSpace(saga) ? "" : MetadataService.SagaKey(saga) is { Length: > 0 } key ? key : NameParser.Normalize(saga);

    /// <summary>"Frank Herbert": the shelf of an author, and not a saga.</summary>
    private static bool OfAuthor(string name, IEnumerable<Shelved> books)
    {
        var bare = Titles.Shelf(name); var words = NameParser.Normalize(bare).Split(' ').Length;
        return books.SelectMany(b => Names.Split(b.Authors, false)).Distinct().Any(a => MetadataService.SamePerson(bare, a) == true && words <= NameParser.Normalize(a).Split(' ').Length);
    }

    /// <summary>A folder is a saga by its name, or because all of its books are.</summary>
    private static bool IsOf(Shelf s, List<Shelved> own, string key) => KeyOf(Titles.Shelf(s.Name)) == key || own.All(b => b.Key == key);

    /// <summary>
    /// What a source says is not enough to put two books side by side: "Foundation" is the name of more than one series. They have an author in common, or
    /// their folders are next to each other, and they are in the same language. What somebody wrote is enough.
    /// </summary>
    private static List<Shelved> Together(List<Shelved> could, List<Shelved> there, Library lib)
    {
        static bool Near(Shelved a, Shelved b, Library lib) =>
            Names.Split(a.Authors, false).Select(Names.KeyOf).Intersect(Names.Split(b.Authors, false).Select(Names.KeyOf)).Any()
            || (Path.GetDirectoryName(FolderOf(a)) is { } x && Path.GetDirectoryName(FolderOf(b)) is { } y && PathEquals(x, y) && !lib.PathList.Any(r => PathEquals(r, x)));
        var sure = could.Where(b => b.ByHand).ToList();
        var around = there.Concat(sure).ToList();
        if (around.Count == 0)
        {
            // It begins with the author, and the language, that most of them have.
            var most = could.GroupBy(b => (Names.Split(b.Authors, false).Select(Names.KeyOf).FirstOrDefault() ?? "", b.Language)).OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Item1, StringComparer.Ordinal).First().First();
            sure = [most]; around = [most];
        }
        var language = around.Select(b => b.Language).Where(l => l != null).GroupBy(l => l).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key;
        var left = could.Except(sure).Where(b => b.Language == null || language == null || b.Language == language).ToList();
        for (var more = true; more;)
        {
            var next = left.Where(b => around.Any(x => Near(b, x, lib))).ToList();
            more = next.Count > 0; sure.AddRange(next); around.AddRange(next); left = left.Except(next).ToList();
        }
        return sure;
    }

    private static string NameOf(List<Shelved> books, string key, string? called, Shelf? page)
    {
        if (called != null && KeyOf(called) == key) return called.Trim();
        if (page != null) return page.Name;
        var said = books.Where(b => b.ByHand && b.Saga != null).ToList();
        return (said.Count > 0 ? said : books).Where(b => b.Saga != null).GroupBy(b => b.Saga!).OrderByDescending(n => n.Count()).ThenByDescending(n => n.Key.Length).ThenBy(n => n.Key, StringComparer.Ordinal).First().Key;
    }

    private static string FolderOf(Shelved b) => b.Format == ItemFormat.ImageFolder || (b.Format == ItemFormat.Audio && !Media.AudioProbe.AudioExtensions.Contains(Path.GetExtension(b.Path))) ? b.Path : Path.GetDirectoryName(b.Path)!;

    private static bool Under(string path, string folder) => PathEquals(path, folder) || path.StartsWith(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>The folder that holds them all; the top of the library when there is none.</summary>
    private static string Common(IEnumerable<string> folders, Library lib)
    {
        string? all = null;
        foreach (var f in folders) { all ??= f; while (all != null && !Under(f, all)) all = Path.GetDirectoryName(all); }
        var root = lib.PathList.FirstOrDefault(r => folders.Any(f => Under(f, r))) ?? lib.PathList.First();
        return all != null && lib.PathList.Any(r => Under(all, r)) ? all : root;
    }

    /// <summary>Where its folder puts it.</summary>
    private async Task<Candidate?> HomeOfAsync(AppDb db, Library lib, Shelved b, CancellationToken ct) =>
        File.Exists(b.Path) || Directory.Exists(b.Path) ? (await LastPlanAsync(db, lib, ct)).At.GetValueOrDefault(b.Path) : null;

    /// <summary>The series of a folder, as a scan would make it.</summary>
    private async Task<int> ShelfOfAsync(AppDb db, Library lib, Candidate c, CancellationToken ct)
    {
        if (await db.Series.Where(s => s.LibraryId == lib.Id && s.GroupKey == c.GroupKey).Select(s => (int?)s.Id).FirstOrDefaultAsync(ct) is { } id) return id;
        var credits = new List<(string Key, string Kind, BesidePicture Picture)>();
        var made = NewSeries(lib, c.GroupKey, c.SeriesName, c.SeriesFolder, lib.UseLocalMetadata ? Beside.ForSeries(c.GroupKey, c, lib.Kind) : null, credits);
        db.Series.Add(made);
        await CreditAsync(db, credits, ct);
        await db.SaveChangesAsync(ct);
        return made.Id;
    }

    private async Task<Shelf> OpenPageAsync(AppDb db, Library lib, string key, string name, List<Shelved> books, Dictionary<int, Shelf> shelves, SagasArranged done, CancellationToken ct)
    {
        var folder = Common(books.Select(FolderOf), lib);
        // One of them may have been identified as the saga itself, for want of a page: its text, its pictures and its address are those of the page.
        foreach (var b in books.OrderBy(b => b.Number ?? double.MaxValue))
        {
            if (shelves.GetValueOrDefault(b.SeriesId) is not { Custom: true } s || KeyOf(Titles.Shelf(s.Name)) != key || books.Count(x => x.SeriesId == b.SeriesId) != 1) continue;
            var mine = MetadataService.ParseIds(s.ProviderIds);
            var book = MetadataService.ParseIds(await db.Items.Where(i => i.Id == b.Id).Select(i => i.ProviderIds).FirstAsync(ct));
            if (mine.Count == 0 || mine.Any(x => book.GetValueOrDefault(x.Key) == x.Value)) continue;
            var locked = string.Join(',', ByHand.Locks(s.LockedFields).Append("name").Distinct());
            await db.Series.Where(x => x.Id == s.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.GroupKey, SagaPrefix + key).SetProperty(x => x.FolderPath, folder).SetProperty(x => x.Name, name).SetProperty(x => x.SortName, NameParser.SortName(name)).SetProperty(x => x.LockedFields, locked), ct);
            done.Touched.Add(s.Id); done.Pages.Add(s.Id);
            return s with { GroupKey = SagaPrefix + key, FolderPath = folder, Name = name };
        }
        // What was written in the folders the last time there was one.
        (BesideInfo Info, string Folder)? kept = null;
        if (lib.UseLocalMetadata)
        {
            var place = Beside.OfSeries(SagaPrefix + key, folder, books[0].Format, books[0].Path);
            if (Beside.Read(place.Info) is { Kind: "series" } i && i.Library.Equals(lib.Kind.ToString(), StringComparison.OrdinalIgnoreCase)) kept = (i, place.Folder);
        }
        var credits = new List<(string Key, string Kind, BesidePicture Picture)>();
        var page = NewSeries(lib, SagaPrefix + key, name, folder, kept, credits);
        if (kept == null) page.LockedFields = "name";
        page.AddedAt = books.Min(b => b.AddedAt);
        db.Series.Add(page);
        await CreditAsync(db, credits, ct);
        await db.SaveChangesAsync(ct);
        done.Pages.Add(page.Id);
        return new(page.Id, page.GroupKey, page.Name, page.FolderPath, page.Custom, page.LockedFields, page.ProviderIds);
    }

    private static async Task MoveAsync(AppDb db, Shelved b, int to, SagasArranged done, CancellationToken ct)
    {
        await db.Items.Where(i => i.Id == b.Id).ExecuteUpdateAsync(u => u.SetProperty(i => i.SeriesId, to), ct);
        done.Touched.Add(b.SeriesId); done.Touched.Add(to);
        Went[b.SeriesId] = to; Went.TryRemove(to, out _);
    }
}
