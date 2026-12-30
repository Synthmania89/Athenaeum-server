using Athenaeum.Plugins;

namespace Athenaeum.Journal;

/// <summary>One badge as it stands for somebody: its level, when each was reached, and the way to the next.</summary>
/// <param name="Steps">What each level asks for. The last one is the end of it.</param>
public record Badge(string Key, string Group, int[] Steps, double Value, DateOnly?[] Won, bool Secret = false);

/// <summary>
/// What is worth a badge. They are worked out again from the journal each time, so that they are there from the first day for whoever has read before, and
/// so that nothing has to be counted twice. A badge once won stays, even when a book leaves the library: it is told by what was read.
/// </summary>
public static class Badges
{
    private delegate IEnumerable<(DateOnly Day, double More)> Count(Life l, Mine m);
    private static bool Heard(MediaKind k) => k is MediaKind.Audiobook or MediaKind.Podcast;
    private static double Pages(Life l, Moment m) => m.Listens ? 0 : l.Books.TryGetValue(m.S.ItemId, out var b) && b.Pages > 0 ? Math.Max(m.S.Pages, (m.S.To - m.S.From) * b.Pages) : m.S.Pages;

    /// <summary>The first time each of them is met: an author, a genre, a language.</summary>
    private static IEnumerable<(DateOnly, double)> New(IEnumerable<(DateOnly Day, string Name)> all) { var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (var (d, n) in all) if (seen.Add(n)) yield return (d, 1); }
    private static IEnumerable<(DateOnly, string)> Names(Life l, Func<HostReadBook, string?> what) => l.Finished.Where(d => l.Books.ContainsKey(d.R.ItemId)).SelectMany(d => Life.Split(what(l.Books[d.R.ItemId])).Select(n => (d.Day, n)));
    private static IEnumerable<(DateOnly, double)> Books(Life l, Func<Done, HostReadBook?, bool> of) => l.Finished.Where(d => of(d, l.Books.GetValueOrDefault(d.R.ItemId))).Select(d => (d.Day, 1.0));
    private static IEnumerable<(DateOnly, double)> Days(Life l, Func<Moment, bool> of) => l.Moments.Where(of).Select(m => m.Day).Distinct().Order().Select(d => (d, 1.0));
    private static double Hours(HostReadBook? b) => b == null ? 0 : b.Duration > 0 ? b.Duration / 3600 : b.Pages / 45.0;

    private static readonly (string Key, string Group, int[] Steps, Count Of)[] All =
    [
        ("books", "shelf", [1, 5, 10, 25, 50, 100, 250, 500], (l, _) => Books(l, (d, _) => d.R.Kind == MediaKind.Book)),
        ("drawn", "shelf", [1, 10, 50, 100, 250, 500, 1000], (l, _) => Books(l, (d, _) => d.R.Kind is MediaKind.Comic or MediaKind.Manga)),
        ("told", "shelf", [1, 5, 15, 40, 100], (l, _) => Books(l, (d, _) => d.R.Kind == MediaKind.Audiobook)),
        ("shows", "shelf", [5, 25, 100, 300], (l, _) => Books(l, (d, _) => d.R.Kind == MediaKind.Podcast)),
        ("big", "shelf", [1, 5, 20], (l, _) => Books(l, (d, b) => !(d.R.Kind == MediaKind.Podcast) && Hours(b) >= 13)),
        ("small", "shelf", [5, 25], (l, _) => Books(l, (d, b) => d.R.Kind is MediaKind.Book or MediaKind.Audiobook && Hours(b) is > 0 and < 3)),
        ("again", "shelf", [1, 5, 15], (l, _) => l.Finished.GroupBy(d => d.R.ItemId).SelectMany(g => g.Skip(1)).OrderBy(d => d.Local).Select(d => (d.Day, 1.0))),
        ("sagas", "shelf", [1, 5, 15, 40], Series),
        ("pages", "time", [500, 2500, 10000, 50000, 100000], (l, _) => l.Moments.Select(m => (m.Day, Pages(l, m)))),
        ("read", "time", [5, 25, 100, 300, 1000], (l, _) => l.Moments.Where(m => !m.Listens).Select(m => (m.Day, m.S.Seconds / 3600.0))),
        ("heard", "time", [5, 25, 100, 300, 1000], (l, _) => l.Moments.Where(m => m.Listens).Select(m => (m.Day, m.S.Seconds / 3600.0))),
        ("days", "time", [7, 30, 100, 365, 1000], (l, m) => l.Days.Where(d => d.Value >= m.Goals.Minutes * 60).OrderBy(d => d.Key).Select(d => (d.Key, 1.0))),
        ("night", "time", [5, 25, 100], (l, _) => Days(l, m => m.Local.Hour < 4 && m.S.Seconds >= 300)),
        ("dawn", "time", [5, 25, 100], (l, _) => Days(l, m => m.Local.Hour is >= 4 and < 8 && m.S.Seconds >= 300)),
        ("noon", "time", [10, 50, 200], (l, _) => Days(l, m => m.Local.Hour is 12 or 13 && m.S.Seconds >= 300)),
        ("authors", "far", [5, 20, 50, 100, 250], (l, _) => New(Names(l, b => b.Kind == MediaKind.Podcast ? null : b.Authors))),
        ("genres", "far", [3, 8, 15, 25], (l, _) => New(Names(l, b => b.Genres))),
        ("voices", "far", [3, 10, 30], (l, _) => New(Names(l, b => b.Narrators))),
        ("tongues", "far", [2, 3, 4], (l, _) => New(Names(l, b => b.Language?.Split('-', '_')[0].ToLowerInvariant()))),
        ("old", "far", [1, 5, 20, 50], (l, _) => Books(l, (d, b) => b?.Year is > 0 and < 1930)),
        ("fresh", "far", [1, 10, 30], (l, _) => Books(l, (d, b) => d.R.Kind != MediaKind.Podcast && b?.Year is { } y && d.Day.Year - y is 0 or 1)),
        ("ages", "far", [3, 6, 10], (l, _) => New(l.Finished.Where(d => l.Books.GetValueOrDefault(d.R.ItemId)?.Year is > 1000 and < 2200).Select(d => (d.Day, (l.Books[d.R.ItemId].Year!.Value / 10).ToString())))),
        ("devices", "far", [2, 3, 4], (l, _) => New(l.Moments.Where(m => m.S.Via != "hand").Select(m => (m.Day, m.S.Via)))),
        ("marks", "pen", [1, 25, 100, 500], (l, _) => l.Marks.Where(m => m.Text != null).Select(m => (DateOnly.FromDateTime(l.Local(m.At)), 1.0))),
        ("notes", "pen", [1, 10, 50, 200], (l, m) => l.Marks.Where(x => x.Note != null).Select(x => x.At).Concat(m.Notes.Select(n => n.At)).Order().Select(t => (DateOnly.FromDateTime(l.Local(t)), 1.0))),
        ("stars", "pen", [1, 10, 50, 200], (l, _) => l.Readings.Where(r => r.Rating != null).OrderBy(r => r.EndedAt ?? r.At).Select(r => (DateOnly.FromDateTime(l.Local(r.EndedAt ?? r.At)), 1.0))),
        ("back", "pen", [1, 5, 15], Back),
        ("gulp", "pen", [1, 5, 20], (l, _) => l.Finished.Where(d => d.R.Kind is MediaKind.Book or MediaKind.Audiobook && d.R.StartedAt is { } s && DateOnly.FromDateTime(l.Local(s)) == d.Day && Hours(l.Books.GetValueOrDefault(d.R.ItemId)) > 2).Select(d => (d.Day, 1.0))),
    ];

    /// <summary>Every book of a series of three or more was read: counted on the day of the last.</summary>
    private static IEnumerable<(DateOnly, double)> Series(Life l, Mine _) =>
        l.Finished.Where(d => l.Books.TryGetValue(d.R.ItemId, out var b) && b.InSeries >= 3 && b.Kind != MediaKind.Podcast).GroupBy(d => l.Books[d.R.ItemId].SeriesId)
            .Select(g => (Books: g.GroupBy(d => d.R.ItemId).Select(x => x.First().Day).Order().ToList(), Of: l.Books[g.First().R.ItemId].InSeries)).Where(x => x.Books.Count >= x.Of).Select(x => (x.Books[x.Of - 1], 1.0)).OrderBy(x => x.Item1);

    /// <summary>A book that was left alone for two months, and read to its end after all.</summary>
    private static IEnumerable<(DateOnly, double)> Back(Life l, Mine _)
    {
        var by = l.Moments.GroupBy(m => m.S.ReadingId).ToDictionary(g => g.Key, g => g.Select(m => m.Day).Distinct().Order().ToList());
        foreach (var d in l.Finished) if (by.TryGetValue(d.R.Id, out var days) && days.Zip(days.Skip(1)).Any(p => p.Second.DayNumber - p.First.DayNumber >= 60)) yield return (d.Day, 1);
    }

    /// <summary>Those that nobody is told about before they have them.</summary>
    private static readonly (string Key, Func<Life, IEnumerable<DateOnly>> Of)[] Secrets =
    [
        ("newyear", l => l.Moments.Where(m => m.Local is { Month: 1, Day: 1, Hour: < 3 }).Select(m => m.Day)),
        ("leap", l => l.Moments.Where(m => m.Local is { Month: 2, Day: 29 }).Select(m => m.Day)),
        ("ghosts", l => l.Moments.Where(m => m.Local is { Month: 10, Day: 31, Hour: >= 21 }).Select(m => m.Day)),
        ("gift", l => l.Finished.Where(d => d.Day is { Month: 12, Day: 24 or 25 }).Select(d => d.Day)),
        ("friday", l => l.Moments.Where(m => m.Local is { Day: 13, DayOfWeek: DayOfWeek.Friday } && m.S.Seconds > 300).Select(m => m.Day)),
        ("three", l => l.Finished.Where(d => d.R.Kind is MediaKind.Book or MediaKind.Audiobook).GroupBy(d => d.Day).Where(g => g.Count() >= 3).Select(g => g.Key)),
        ("answer", l => l.Finished.Where(d => d.R.Kind != MediaKind.Podcast).Skip(41).Take(1).Select(d => d.Day)),
        ("clock", l => l.Moments.GroupBy(m => m.Day).Where(g => g.Select(m => m.Local.Hour).Distinct().Count() >= 8).Select(g => g.Key)),
        ("both", l => l.Finished.Where(d => d.R.Kind == MediaKind.Audiobook).Where(d => l.Finished.Any(x => x.R.Kind == MediaKind.Book && x.Day <= d.Day && string.Equals(x.R.Title, d.R.Title, StringComparison.OrdinalIgnoreCase))).Select(d => d.Day)),
        ("patience", l => l.Finished.Where(d => d.R.StartedAt is { } s && (d.R.EndedAt!.Value - s).TotalDays >= 365).Select(d => d.Day)),
        ("marathon", l => l.Days.Where(d => d.Value >= 6 * 3600).Select(d => d.Key)),
        ("summer", l => l.Moments.Where(m => m.Local is { Month: 6, Day: 21 } && m.S.Seconds > 1800).Select(m => m.Day)),
    ];

    public static List<Badge> Of(Life life, Mine mine)
    {
        var list = new List<Badge>();
        foreach (var (key, group, steps, of) in All)
        {
            var won = new DateOnly?[steps.Length]; double sum = 0; var next = 0;
            foreach (var (day, more) in of(life, mine)) { sum += more; while (next < steps.Length && sum >= steps[next]) won[next++] = day; }
            list.Add(new(key, group, steps, Math.Floor(sum), won));
        }
        // The longest run of days, and the promises that were kept.
        var runs = Streaks.All(life.Days, mine.Goals); int[] run = [3, 7, 14, 30, 100, 365]; var best = runs.Count == 0 ? 0 : runs.Max(r => r.Days);
        list.Add(new("streak", "time", run, best, [.. run.Select(n => runs.Where(r => r.Days >= n).Select(r => (DateOnly?)r.From.AddDays(n - 1)).FirstOrDefault())]));
        var kept = mine.Challenges.Select(c => (Month: c.Key, Done: Challenges.Of(life, mine, c.Key).FirstOrDefault(x => x.Key == c.Value))).Where(x => x.Done is { } d && d.Value >= d.Goal).Select(x => (DateOnly?)DateOnly.ParseExact(x.Month + "-28", "yyyy-MM-dd")).Order().ToList();
        int[] months = [1, 6, 12, 24]; list.Add(new("promises", "pen", months, kept.Count, [.. months.Select(n => kept.Count >= n ? kept[n - 1] : null)]));
        foreach (var (key, of) in Secrets) { var day = of(life).Order().Cast<DateOnly?>().FirstOrDefault(); list.Add(new(key, "secret", [1], day == null ? 0 : 1, [day], true)); }
        return list;
    }
}

/// <summary>Something to do this month, to choose among three. They follow what the person usually does: neither out of reach nor done already.</summary>
public record Challenge(string Key, int Goal, double Value);
public static class Challenges
{
    private static readonly string[] Names = ["finish", "days", "author", "big", "heard", "genre", "again", "marks", "dawn", "saga", "old", "read", "drawn", "weekend"];

    public static List<Challenge> Of(Life life, Mine mine, string month)
    {
        if (!DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", out var from)) return [];
        var to = from.AddMonths(1); var seed = from.Year * 12 + from.Month; bool In(DateOnly d) => d >= from && d < to;
        // Three that are different, the same ones all month and on every device; the one that was chosen is always there.
        var three = Enumerable.Range(0, Names.Length).OrderBy(i => (seed * 7919 + i * 104729) % 9973).Select(i => Names[i]).Take(3).ToList();
        if (mine.Challenges.TryGetValue(month, out var chosen) && Names.Contains(chosen) && !three.Contains(chosen)) three[2] = chosen;
        // What a usual month looks like: the six before this one.
        var past = from.AddMonths(-6); var back = life.Finished.Where(d => d.Day >= past && d.Day < from).ToList(); var hours = life.Moments.Where(m => m.Day >= past && m.Day < from).ToList();
        var done = life.Finished.Where(d => In(d.Day)).ToList(); var moments = life.Moments.Where(m => In(m.Day)).ToList(); var before = life.Finished.Where(d => d.Day < from).ToList();
        HashSet<string> Known(Func<HostReadBook, string?> what) => before.Where(d => life.Books.ContainsKey(d.R.ItemId)).SelectMany(d => Life.Split(what(life.Books[d.R.ItemId]))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int Fresh(Func<HostReadBook, string?> what) { var known = Known(what); return done.Where(d => life.Books.ContainsKey(d.R.ItemId)).SelectMany(d => Life.Split(what(life.Books[d.R.ItemId]))).Where(n => !known.Contains(n)).Distinct(StringComparer.OrdinalIgnoreCase).Count(); }
        double Long(HostReadBook? b) => b == null ? 0 : b.Duration > 0 ? b.Duration / 3600 : b.Pages / 45.0;
        Challenge One(string key) => key switch
        {
            "finish" => new(key, Math.Clamp((int)Math.Ceiling(back.Count / 6.0 * 1.2), 2, 30), done.Count),
            "days" => new(key, Math.Clamp((int)Math.Ceiling(life.Days.Count(d => d.Key >= past && d.Key < from) / 6.0) + 3, 8, 25), life.Days.Count(d => In(d.Key))),
            "author" => new(key, 2, Fresh(b => b.Kind == MediaKind.Podcast ? null : b.Authors)),
            "genre" => new(key, 1, Fresh(b => b.Genres)),
            "big" => new(key, 1, done.Count(d => d.R.Kind != MediaKind.Podcast && Long(life.Books.GetValueOrDefault(d.R.ItemId)) >= 9)),
            "heard" => new(key, Math.Clamp((int)Math.Ceiling(hours.Where(m => m.Listens).Sum(m => m.S.Seconds) / 6.0 / 3600 * 1.2), 5, 60), Math.Round(moments.Where(m => m.Listens).Sum(m => m.S.Seconds) / 3600.0, 1)),
            "read" => new(key, Math.Clamp((int)Math.Ceiling(hours.Where(m => !m.Listens).Sum(m => m.S.Seconds) / 6.0 / 3600 * 1.2), 5, 60), Math.Round(moments.Where(m => !m.Listens).Sum(m => m.S.Seconds) / 3600.0, 1)),
            "again" => new(key, 1, done.Count(d => before.Any(b => b.R.ItemId == d.R.ItemId))),
            "marks" => new(key, 10, life.Marks.Count(m => In(DateOnly.FromDateTime(life.Local(m.At))))),
            "dawn" => new(key, 5, moments.Where(m => m.Local.Hour is >= 4 and < 9 && m.S.Seconds >= 300).Select(m => m.Day).Distinct().Count()),
            "saga" => new(key, 3, done.Where(d => life.Books.TryGetValue(d.R.ItemId, out var b) && b.InSeries > 1).GroupBy(d => life.Books[d.R.ItemId].SeriesId).Select(g => g.Count()).DefaultIfEmpty(0).Max()),
            "old" => new(key, 1, done.Count(d => life.Books.GetValueOrDefault(d.R.ItemId)?.Year is > 0 and < 1950)),
            "drawn" => new(key, 5, done.Count(d => d.R.Kind is MediaKind.Comic or MediaKind.Manga)),
            _ => new("weekend", 4, moments.Where(m => m.Local.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday).GroupBy(m => m.Day).Count(g => g.Sum(m => m.S.Seconds) >= 3600)),
        };
        return [.. three.Select(One)];
    }
}
