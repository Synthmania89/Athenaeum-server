using System.Text.Json;
using Athenaeum.Plugins;
using AthenaeumServer.Auth;
using AthenaeumServer.Background;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Plugins;

/// <summary>What plugins may see and do with the libraries (<see cref="ILibraryHost"/>).</summary>
public class LibraryHost(IDbContextFactory<AppDb> dbf, UserService users, ScanQueue queue, ScanStatus status, ImageService images) : ILibraryHost
{
    public IReadOnlyList<HostLibrary> Libraries() => users.Libraries()
        .Select(l => new HostLibrary(l.Id, l.Name, (MediaKind)(int)l.Kind, l.PathList.ToList(), l.Adult, l.LastScanAt)).ToList();

    public IReadOnlySet<int> AllowedLibraries(int userId) => users.AllowedLibraryIds(userId);
    public bool May(int userId, string right) { var s = users.State(userId); return !s.Disabled && ((s.LocalRole ?? s.Role) == "admin" || Enum.TryParse<Rights>(right, true, out var r) && s.Rights.HasFlag(r)); }

    public async Task<IReadOnlyList<HostPerson>> PeopleAsync(CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        return [.. (await db.Users.AsNoTracking().Where(u => !u.Disabled).OrderBy(u => u.Username).Select(u => new { u.Id, u.Username }).ToListAsync(ct)).Select(u => new HostPerson(u.Id, u.Username, users.State(u.Id) is var s && (s.LocalRole ?? s.Role) == "admin"))];
    }

    public void Scan(int libraryId) => queue.Enqueue(libraryId, false);

    public bool IsScanning(int libraryId) => status.LibraryId == libraryId || queue.Pending().Contains(libraryId);

    public async Task<HostBookPage> BooksAsync(int libraryId, int skip, int take, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var all = db.Items.AsNoTracking().Where(i => i.LibraryId == libraryId);
        var total = await all.CountAsync(ct);
        var items = await all.Include(i => i.Series).ThenInclude(s => s!.Library).OrderBy(i => i.Id).Skip(skip).Take(take).ToListAsync(ct);
        return new HostBookPage(items.Select(Book).ToList(), total);
    }

    public async Task<HostBook?> FindBookAsync(string title, string? author, MediaKind? kind, int? userId, CancellationToken ct)
    {
        var full = Words(title);
        // "Dune: The Graphic Novel", "Dune (Unabridged)": the part before is often all a file name keeps.
        var main = Words(title.Split(':', '(', '[')[0]);
        if (main.Length == 0) main = full;
        if (main.Length == 0) return null;
        var by = Words(author);

        await using var db = await dbf.CreateDbContextAsync(ct);
        var pool = db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library).AsQueryable();
        if (userId is { } uid) { var allowed = users.AllowedLibraryIds(uid); pool = pool.Where(i => allowed.Contains(i.LibraryId)).For(users.SeesAdult(uid)); }
        if (kind is { } k)
        {
            var kinds = k is MediaKind.Comic or MediaKind.Manga ? new[] { LibraryKind.Comic, LibraryKind.Manga } : [(LibraryKind)(int)k];
            pool = pool.Where(i => kinds.Contains(i.Series!.Library!.Kind));
        }
        foreach (var w in main.OrderByDescending(w => w.Length).Take(5)) pool = pool.Where(i => i.SearchText.Contains(w) || i.Series!.SearchText.Contains(w));
        var found = await pool.OrderBy(i => i.Id).Take(400).ToListAsync(ct);

        (Item Item, double Score) best = (null!, 0);
        foreach (var i in found)
        {
            var theirs = Words(i.Authors ?? i.Series!.Authors);
            if (by.Length > 0 && theirs.Length > 0 && !by.Intersect(theirs).Any()) continue;
            // The name of the series only counts when it holds this one book ("Dune" is not "Dune Messiah").
            var names = new[] { i.Title, i.Series!.ItemCount == 1 ? i.Series.Name : null }.Where(n => !string.IsNullOrWhiteSpace(n))
                .SelectMany(n => new[] { Words(n), Words(n!.Split(':', '(', '[')[0]) }).Where(n => n.Length > 0);
            var score = names.Select(n => Math.Max(Dice(full, n), Dice(main, n))).DefaultIfEmpty(0).Max();
            if (score > best.Score) best = (i, score);
        }
        return best.Score >= 0.86 ? Book(best.Item) : null;
    }

    public async Task<HostBookDetails?> BookAsync(int itemId, int? userId, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var i = await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(s => s!.Library).FirstOrDefaultAsync(x => x.Id == itemId, ct);
        if (i?.Series?.Library == null) return null;
        var s = i.Series;
        if (userId is { } uid && (!users.CanOpen(uid, i.LibraryId, s.Adult == true && !s.Library.Adult) || users.SeesAdult(uid) is { Limited: true } eyes && !await db.Items.Where(x => x.Id == itemId).For(eyes).AnyAsync(ct))) return null;
        return new HostBookDetails(Book(i))
        {
            Genres = (i.Genres ?? s.Genres ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            AgeRating = i.AgeRating ?? s.AgeRating, Rating = i.Rating ?? s.Rating, NumberLabel = i.NumberLabel, Pages = i.PageCount, Duration = i.Duration,
            BooksInSeries = s.ItemCount, PublishedAt = i.PublishedAt, Ids = Ids(i.ProviderIds), SeriesIds = Ids(s.ProviderIds),
            Chapters = i.Format != ItemFormat.Audio ? [] : [.. (await db.AudioChapters.AsNoTracking().Where(c => c.ItemId == i.Id).OrderBy(c => c.Index).ToListAsync(ct)).Select(c => new HostChapter(c.Title, c.Start, c.End))],
        };
    }

    public async Task<byte[]?> CoverAsync(int itemId, int width, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var keys = await db.Items.AsNoTracking().Where(i => i.Id == itemId).Select(i => new { i.CoverKey, Series = i.Series!.CoverKey }).FirstOrDefaultAsync(ct);
        foreach (var key in new[] { keys?.CoverKey, keys?.Series })
            if (key != null && images.Resolve(key, width) is { } file) return await File.ReadAllBytesAsync(file, ct);
        return null;
    }

    private static Dictionary<string, string> Ids(string json)
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? []; } catch (JsonException) { return []; }
    }

    private static double Dice(string[] x, string[] y) => x.Length == 0 || y.Length == 0 ? 0 : 2.0 * x.Intersect(y).Count() / (x.Length + y.Length);

    private static readonly HashSet<string> Articles = ["the", "a", "an", "le", "la", "les", "l", "un", "une", "des"];
    private static string[] Words(string? s)
    {
        var all = NameParser.Normalize(s ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray();
        var told = all.Where(w => !Articles.Contains(w)).ToArray();
        return told.Length > 0 ? told : all;
    }

    private static HostBook Book(Item i)
    {
        var asin = Ids(i.ProviderIds).GetValueOrDefault("audible");
        var s = i.Series!;
        return new HostBook(i.Id, s.Id, i.LibraryId, (MediaKind)(int)s.Library!.Kind, i.Title ?? s.Name, s.Name, i.Number, i.Authors ?? s.Authors ?? i.Artists ?? s.Artists, i.Narrators ?? s.Narrators,
            i.Publisher ?? s.Publisher, i.Language ?? s.Language, i.Isbn, asin, i.Year ?? s.Year, i.Summary, i.Path) { Adult = s.Adult == true || s.Library.Adult };
    }
}
