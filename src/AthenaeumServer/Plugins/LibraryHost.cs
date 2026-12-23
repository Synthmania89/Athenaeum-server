using System.Text.Json;
using Athenaeum.Plugins;
using AthenaeumServer.Auth;
using AthenaeumServer.Background;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Plugins;

/// <summary>What plugins may see and do with the libraries (<see cref="ILibraryHost"/>).</summary>
public class LibraryHost(IDbContextFactory<AppDb> dbf, UserService users, ScanQueue queue, ScanStatus status) : ILibraryHost
{
    public IReadOnlyList<HostLibrary> Libraries() => users.Libraries()
        .Select(l => new HostLibrary(l.Id, l.Name, (MediaKind)(int)l.Kind, l.PathList.ToList(), l.Adult, l.LastScanAt)).ToList();

    public IReadOnlySet<int> AllowedLibraries(int userId) => users.AllowedLibraryIds(userId);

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
        string? asin = null;
        try { asin = JsonSerializer.Deserialize<Dictionary<string, string>>(i.ProviderIds)?.GetValueOrDefault("audible"); } catch (JsonException) { }
        var s = i.Series!;
        return new HostBook(i.Id, s.Id, i.LibraryId, (MediaKind)(int)s.Library!.Kind, i.Title ?? s.Name, s.Name, i.Number, i.Authors ?? s.Authors, i.Narrators ?? s.Narrators,
            i.Publisher ?? s.Publisher, i.Language ?? s.Language, i.Isbn, asin, i.Year ?? s.Year, i.Summary, i.Path) { Adult = s.Adult == true || s.Library.Adult };
    }
}
