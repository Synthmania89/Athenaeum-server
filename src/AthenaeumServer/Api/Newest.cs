using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Api;

/// <summary>
/// What came out last, and what came in last. "Updated" is neither: a series whose cover was changed is updated too. The day of a release is known for the
/// episodes of podcasts, and the year for nearly everything else.
/// </summary>
public static class Newest
{
    /// <summary>One series, and the newest thing in it. Day: when it came in; Released: when it came out. Whole: all of the series arrived together.</summary>
    public record Entry(Series Series, Item Item, DateTime? Released, DateTime Added, bool Whole);

    /// <summary>A year alone is taken for its middle, or for today when it is not over: before what has a date in autumn, after what has one in spring.</summary>
    public static DateTime? Date(DateTime? published, int? year, DateTime now) =>
        published ?? (year is > 1000 and < 9999 ? new[] { new DateTime(year.Value, 7, 1, 0, 0, 0, DateTimeKind.Utc), now }.Min() : null);

    /// <summary>The series of one library whose newest book or episode came out last, from this year to the oldest.</summary>
    public static async Task<List<Entry>> ReleasedAsync(AppDb db, int library, IQueryable<Series> among, int count, CancellationToken ct)
    {
        var now = DateTime.UtcNow; var ids = among.Where(s => s.LibraryId == library).Select(s => s.Id);
        var items = db.Items.AsNoTracking().Where(i => i.LibraryId == library && ids.Contains(i.SeriesId));
        var dated = await items.Where(i => i.PublishedAt != null).GroupBy(i => i.SeriesId).Select(g => new { g.Key, At = g.Max(i => i.PublishedAt) }).OrderByDescending(x => x.At).Take(count + 20).ToListAsync(ct);
        var years = await items.Where(i => i.PublishedAt == null && i.Year != null).GroupBy(i => i.SeriesId).Select(g => new { g.Key, Year = g.Max(i => i.Year), Added = g.Max(i => i.AddedAt) })
            .OrderByDescending(x => x.Year).ThenByDescending(x => x.Added).Take(count + 20).ToListAsync(ct);
        // Volumes that say nothing: the year of the series, which is that of its first one.
        var bare = await among.Where(s => s.LibraryId == library && s.Year != null && !s.Items.Any(i => i.PublishedAt != null || i.Year != null)).OrderByDescending(s => s.Year).ThenByDescending(s => s.AddedAt).Take(count + 20).Select(s => new { s.Id, s.Year }).ToListAsync(ct);
        var best = dated.Select(x => (Id: x.Key, At: x.At)).Concat(years.Select(x => (Id: x.Key, At: Date(null, x.Year, now)))).Concat(bare.Select(x => (x.Id, At: Date(null, x.Year, now))))
            .Where(x => x.At != null).GroupBy(x => x.Id).Select(g => (Id: g.Key, At: g.Max(x => x.At)!.Value)).OrderByDescending(x => x.At).Take(count).ToList();
        return await FillAsync(db, best.Select(x => (x.Id, (DateTime?)null)).ToList(), now, ct);
    }

    /// <summary>The series of one library that something was added to last. What came in on one day is in the order of its release: a library is often filled at once.</summary>
    public static async Task<List<Entry>> AddedAsync(AppDb db, int library, IQueryable<Series> among, int count, CancellationToken ct)
    {
        var ids = among.Where(s => s.LibraryId == library).Select(s => s.Id);
        var last = await db.Items.AsNoTracking().Where(i => i.LibraryId == library && ids.Contains(i.SeriesId)).GroupBy(i => i.SeriesId).Select(g => new { g.Key, At = g.Max(i => i.AddedAt), Year = g.Max(i => i.Year), Out = g.Max(i => i.PublishedAt) })
            .OrderByDescending(x => x.At.Date).ThenByDescending(x => x.Out).ThenByDescending(x => x.Year).ThenByDescending(x => x.At).Take(count).ToListAsync(ct);
        return await FillAsync(db, last.Select(x => (x.Key, (DateTime?)x.At)).ToList(), DateTime.UtcNow, ct);
    }

    private static async Task<List<Entry>> FillAsync(AppDb db, List<(int Id, DateTime? Since)> list, DateTime now, CancellationToken ct)
    {
        var ids = list.Select(x => x.Id).ToList();
        var series = await db.Series.AsNoTracking().Include(s => s.Library).Where(s => ids.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
        var entries = new List<Entry>();
        foreach (var (id, since) in list)
        {
            if (!series.TryGetValue(id, out var s)) continue;
            // Of what came in with the last one, the newest.
            var from = since?.AddDays(-1);
            var item = await db.Items.AsNoTracking().Where(i => i.SeriesId == id && (from == null || i.AddedAt >= from)).OrderByDescending(i => i.PublishedAt).ThenByDescending(i => i.Year).ThenBy(i => i.IsSpecial).ThenByDescending(i => i.SortKey).FirstOrDefaultAsync(ct);
            if (item == null) continue;
            entries.Add(new(s, item, Date(item.PublishedAt, item.Year ?? s.Year, now), item.AddedAt, since != null && s.Library!.Kind != LibraryKind.Podcast && s.AddedAt >= since.Value.AddDays(-1)));
        }
        return entries;
    }

    /// <summary>Of the releases: each library in turn, while it has something of the last twelve months; then the newest of what is left, wherever it is. So
    /// a show with an episode a day does not take every place, and a library of classics is not there when others have something of this year.</summary>
    public static List<Entry> Releases(List<List<Entry>> shelves, int count)
    {
        var since = DateTime.UtcNow.AddYears(-1);
        return InTurn(shelves.Select(l => l.Where(e => e.Released >= since))).Take(count).Concat(shelves.SelectMany(l => l).Where(e => !(e.Released >= since)).OrderByDescending(e => e.Released)).Take(count).OrderByDescending(e => e.Released).ToList();
    }

    /// <summary>Of the additions: the last day first. What came in on one day, which may be a whole library: the releases of the last twelve months, each library in turn, then the others.</summary>
    public static List<Entry> Additions(List<List<Entry>> shelves, int count)
    {
        var since = DateTime.UtcNow.AddYears(-1); var taken = new List<Entry>();
        foreach (var day in shelves.SelectMany((l, n) => l.Select(e => (Shelf: n, E: e))).GroupBy(x => x.E.Added.Date).OrderByDescending(g => g.Key))
        {
            var some = InTurn(day.Where(x => x.E.Released >= since).GroupBy(x => x.Shelf).Select(g => g.Select(x => x.E).OrderByDescending(e => e.Released)))
                .Concat(day.Where(x => !(x.E.Released >= since)).Select(x => x.E).OrderByDescending(e => e.Released)).Take(count - taken.Count);
            taken.AddRange(some.OrderByDescending(e => e.Released));
            if (taken.Count >= count) break;
        }
        return taken;
    }

    private static IEnumerable<Entry> InTurn(IEnumerable<IEnumerable<Entry>> shelves)
    {
        var all = shelves.Select(l => new Queue<Entry>(l)).ToList();
        while (all.Any(q => q.Count > 0)) foreach (var q in all) if (q.TryDequeue(out var e)) yield return e;
    }
}
