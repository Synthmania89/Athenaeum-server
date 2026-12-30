using Athenaeum.Plugins;

namespace Athenaeum.Journal;

/// <summary>What the journal says in numbers, over all of it or over a part.</summary>
public static class Numbers
{
    public record Ranked(string Name, int Seconds, int Books);

    private static List<Ranked> Rank(IEnumerable<Moment> moments, Life life, Func<HostReadBook, string?> what, int take)
    {
        var sums = new Dictionary<string, (string Name, int Seconds, HashSet<int> Books)>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in moments)
        {
            if (!life.Books.TryGetValue(m.S.ItemId, out var b)) continue;
            foreach (var name in Life.Split(what(b)))
            {
                if (!sums.TryGetValue(name, out var s)) s = (name, 0, []);
                s.Books.Add(m.S.ItemId); sums[name] = (s.Name, s.Seconds + m.S.Seconds, s.Books);
            }
        }
        return [.. sums.Values.OrderByDescending(s => s.Seconds).Take(take).Select(s => new Ranked(s.Name, s.Seconds, s.Books.Count))];
    }

    /// <summary>Seconds for a book that is being read to its end, at the pace of this person; null when it cannot be told.</summary>
    public static double? Left(Life life, HostReading r)
    {
        if (!life.Books.TryGetValue(r.ItemId, out var b)) return null;
        if (b.Duration > 0) return Math.Max(0, 1 - r.Percent) * b.Duration;
        var mine = life.Moments.Where(m => m.S.ItemId == r.ItemId && m.S.To > m.S.From && m.S.Seconds > 30).ToList();
        double seconds = mine.Sum(m => m.S.Seconds), part = mine.Sum(m => m.S.To - m.S.From);
        if (seconds >= 600 && part >= .02) return Math.Max(0, 1 - r.Percent) * Math.Clamp(seconds / part, 60, 3e6);
        return b.Pages > 0 && PagesAnHour(life, b.Kind) is { } pace ? Math.Max(0, 1 - r.Percent) * b.Pages / pace * 3600 : null;
    }

    /// <summary>Pages in an hour, for one kind of book: worked out from how far the moments went, as an e-reader does not count pages.</summary>
    public static double? PagesAnHour(Life life, MediaKind kind, IEnumerable<Moment>? of = null)
    {
        double pages = 0, seconds = 0;
        foreach (var m in of ?? life.Moments)
            if (!m.Listens && m.S.Seconds > 60 && m.S.To > m.S.From && life.Books.TryGetValue(m.S.ItemId, out var b) && b.Kind == kind && b.Pages > 0)
            {
                var p = (m.S.To - m.S.From) * b.Pages; var pace = p / m.S.Seconds * 3600;
                // Skimmed through, or left open on a table: neither says how fast somebody reads.
                if (pace is < 4 or > 1500) continue;
                pages += p; seconds += m.S.Seconds;
            }
        return seconds >= 1200 ? Math.Round(pages / seconds * 3600, 1) : null;
    }

    public static object Stats(Life life, DateOnly from, DateOnly to)
    {
        var moments = life.Moments.Where(m => m.Day >= from && m.Day <= to).ToList(); var done = life.Finished.Where(d => d.Day >= from && d.Day <= to).ToList();
        // By month over a long time, by day over a short one.
        var months = to.DayNumber - from.DayNumber > 62; var at = new List<DateOnly>();
        if (months) for (var d = new DateOnly(from.Year, from.Month, 1); d <= to; d = d.AddMonths(1)) at.Add(d); else for (var d = from; d <= to; d = d.AddDays(1)) at.Add(d);
        DateOnly Key(DateOnly d) => months ? new(d.Year, d.Month, 1) : d;
        var place = at.Select((d, i) => (d, i)).ToDictionary(x => x.d, x => x.i);
        int[] read = new int[at.Count], heard = new int[at.Count], ended = new int[at.Count];
        foreach (var m in moments) (m.Listens ? heard : read)[place[Key(m.Day)]] += m.S.Seconds;
        foreach (var d in done) ended[place[Key(d.Day)]]++;
        var hours = new int[24]; var week = new int[7];
        foreach (var m in moments) { hours[m.Local.Hour] += m.S.Seconds; week[((int)m.Local.DayOfWeek + 6) % 7] += m.S.Seconds; }
        var items = moments.GroupBy(m => m.S.ItemId).ToList();
        var rated = life.Readings.Where(r => r.Rating != null && r.At >= DateTime.MinValue && Within(r)).ToList();
        bool Within(HostReading r) { var d = DateOnly.FromDateTime(life.Local(r.EndedAt ?? r.At)); return d >= from && d <= to; }
        var dropped = life.Readings.Where(r => r.State == "dropped" && Within(r)).ToList();
        var stars = new int[10]; foreach (var r in rated) stars[Math.Clamp((int)Math.Round(r.Rating!.Value * 2) - 1, 0, 9)]++;
        var gone = new int[5]; foreach (var r in dropped) gone[Math.Clamp((int)(r.Percent * 5), 0, 4)]++;
        var lengths = new int[5]; foreach (var d in done) if (life.Books.TryGetValue(d.R.ItemId, out var b)) { var hoursLong = b.Duration > 0 ? b.Duration / 3600 : b.Pages / 45.0; lengths[hoursLong < 2 ? 0 : hoursLong < 5 ? 1 : hoursLong < 10 ? 2 : hoursLong < 20 ? 3 : 4]++; }
        var days = life.Days.Where(d => d.Key >= from && d.Key <= to).ToList();
        return new
        {
            from, to, months, at, read, heard, ended, hours, week, stars, gone, lengths,
            seconds = moments.Sum(m => (long)m.S.Seconds), finished = done.Count, books = items.Count, days = days.Count, pages = moments.Where(m => !m.Listens).Sum(m => life.Books.TryGetValue(m.S.ItemId, out var b) && b.Pages > 0 ? Math.Max(m.S.Pages, (m.S.To - m.S.From) * b.Pages) : m.S.Pages),
            longest = moments.Count == 0 ? null : moments.MaxBy(m => m.S.Seconds) is var l ? new { seconds = l.S.Seconds, day = l.Day, itemId = l.S.ItemId, title = Title(life, l.S.ItemId) } : null,
            average = days.Count == 0 ? 0 : (int)days.Average(d => d.Value),
            genres = Rank(moments, life, b => b.Genres, 12), authors = Rank(moments, life, b => b.Kind == MediaKind.Podcast ? null : b.Authors, 10), narrators = Rank(moments, life, b => b.Narrators, 8), languages = Rank(moments, life, b => b.Language, 8),
            series = Rank(moments, life, b => b.InSeries > 1 ? b.SeriesName.Replace(',', ' ').Replace('/', ' ') : null, 8),
            kinds = moments.Where(m => life.Books.ContainsKey(m.S.ItemId)).GroupBy(m => life.Books[m.S.ItemId].Kind).Select(g => new { kind = g.Key.ToString().ToLowerInvariant(), seconds = g.Sum(m => m.S.Seconds), books = g.Select(m => m.S.ItemId).Distinct().Count() }).OrderByDescending(x => x.seconds),
            devices = moments.GroupBy(m => m.S.Via).Select(g => new { name = g.Key, seconds = g.Sum(m => m.S.Seconds) }).OrderByDescending(x => x.seconds),
            decades = done.Where(d => life.Books.TryGetValue(d.R.ItemId, out var b) && b.Year is > 1000 and < 2200).GroupBy(d => life.Books[d.R.ItemId].Year!.Value / 10 * 10).Select(g => new { decade = g.Key, n = g.Count() }).OrderBy(x => x.decade),
            speed = new[] { MediaKind.Book, MediaKind.Comic, MediaKind.Manga }.Select(k => new { kind = k.ToString().ToLowerInvariant(), pages = PagesAnHour(life, k, moments) }).Where(x => x.pages != null),
            top = items.OrderByDescending(g => g.Sum(m => m.S.Seconds)).Take(8).Select(g => new { itemId = g.Key, title = Title(life, g.Key), cover = life.Books.GetValueOrDefault(g.Key)?.Cover, seconds = g.Sum(m => m.S.Seconds) }),
        };
    }

    public static string Title(Life life, int item) => life.Books.TryGetValue(item, out var b) ? b.Title : life.Readings.LastOrDefault(r => r.ItemId == item)?.Title ?? "";

    /// <summary>
    /// How somebody reads, on six lines between two ways of doing: neither is the good one. From 0 to 100; null while there is too little to say it.
    /// </summary>
    public static object? Portrait(Life life)
    {
        var total = life.Moments.Sum(m => (long)m.S.Seconds); if (total < 5 * 3600 || life.Finished.Count < 3) return null;
        double Part(Func<Moment, bool> of) => life.Moments.Where(of).Sum(m => (long)m.S.Seconds) * 100.0 / total;
        var known = life.Readings.Where(r => r.State is "finished" or "dropped").ToList();
        var genres = Rank(life.Moments, life, b => b.Genres, 40); var spread = genres.Count == 0 ? 0 : 1 - genres.Sum(g => Math.Pow(g.Seconds / (double)genres.Sum(x => x.Seconds), 2));
        var authors = life.Moments.Select(m => m.S.ItemId).Distinct().Select(life.Books.GetValueOrDefault).Where(b => b?.Authors != null).GroupBy(b => Life.Split(b!.Authors).FirstOrDefault() ?? "").ToList();
        var faithful = authors.Count == 0 ? 0 : authors.Where(g => g.Count() > 1).Sum(g => g.Count()) * 100.0 / authors.Sum(g => g.Count());
        var day = life.Moments.GroupBy(m => m.Day).Select(g => g.Select(m => m.S.ItemId).Distinct().Count()).DefaultIfEmpty(1).Average();
        var sitting = life.Moments.Where(m => m.S.Seconds > 120).Select(m => m.S.Seconds / 60.0).DefaultIfEmpty(0).Order().ToList(); var middle = sitting[sitting.Count / 2];
        static int R(double v) => (int)Math.Clamp(Math.Round(v), 0, 100);
        return new
        {
            lines = new[]
            {
                new { key = "night", value = R(Part(m => m.Local.Hour is >= 20 or < 5) * 1.15) },
                new { key = "ears", value = R(Part(m => m.Listens)) },
                new { key = "curious", value = R(spread * 110) },
                new { key = "faithful", value = R(faithful) },
                new { key = "end", value = known.Count == 0 ? 50 : R(known.Count(r => r.State == "finished") * 100.0 / known.Count) },
                new { key = "long", value = R(middle / 60 * 100) },
                new { key = "many", value = R((day - 1) * 80) },
            },
            hour = Enumerable.Range(0, 24).MaxBy(h => life.Moments.Where(m => m.Local.Hour == h).Sum(m => (long)m.S.Seconds)), sitting = Math.Round(middle),
            genre = genres.FirstOrDefault()?.Name, author = Rank(life.Moments, life, b => b.Kind == MediaKind.Podcast ? null : b.Authors, 1).FirstOrDefault()?.Name,
        };
    }

    /// <summary>A year from its first day to its last, or to today.</summary>
    public static object? Year(Life life, int year, Goals goals)
    {
        var from = new DateOnly(year, 1, 1); var to = new DateOnly(year, 12, 31); if (to > life.Today) to = life.Today;
        var moments = life.Moments.Where(m => m.Day >= from && m.Day <= to).ToList(); var done = life.Finished.Where(d => d.Day.Year == year).ToList();
        if (moments.Count == 0 && done.Count == 0) return null;
        object Book(HostReading r, DateOnly? day = null) => new { itemId = r.ItemId, title = Title(life, r.ItemId) is { Length: > 0 } t ? t : r.Title, maker = r.Maker, cover = life.Books.GetValueOrDefault(r.ItemId)?.Cover, kind = r.Kind.ToString().ToLowerInvariant(), rating = r.Rating, day, here = life.Books.ContainsKey(r.ItemId) };
        var days = life.Days.Where(d => d.Key.Year == year).ToDictionary(); var runs = Streaks.All(days, goals);
        var words = life.Marks.Where(m => life.Local(m.At).Year == year && m.Text is { Length: > 40 and < 320 }).ToList();
        var before = life.Moments.Where(m => m.Day.Year == year - 1).Sum(m => (long)m.S.Seconds);
        var most = moments.GroupBy(m => m.S.ItemId).OrderByDescending(g => g.Sum(m => m.S.Seconds)).FirstOrDefault(); var bestDay = days.Count == 0 ? (KeyValuePair<DateOnly, int>?)null : days.MaxBy(d => d.Value);
        var month = new int[12]; foreach (var m in moments) month[m.Day.Month - 1] += m.S.Seconds; var ended = new int[12]; foreach (var d in done) ended[d.Day.Month - 1]++;
        return new
        {
            year, whole = to.Month == 12 && to.Day == 31, seconds = moments.Sum(m => (long)m.S.Seconds), heard = moments.Where(m => m.Listens).Sum(m => (long)m.S.Seconds), before,
            finished = done.Count, finishedBefore = life.Finished.Count(d => d.Day.Year == year - 1), days = days.Count, month, ended,
            pages = (long)moments.Where(m => !m.Listens).Sum(m => life.Books.TryGetValue(m.S.ItemId, out var b) && b.Pages > 0 ? Math.Max(m.S.Pages, (m.S.To - m.S.From) * b.Pages) : m.S.Pages),
            first = done.Count > 0 ? Book(done[0].R, done[0].Day) : null, last = done.Count > 1 ? Book(done[^1].R, done[^1].Day) : null,
            loved = done.Where(d => d.R.Rating >= 4).OrderByDescending(d => d.R.Rating).ThenByDescending(d => d.Local).Take(5).Select(d => Book(d.R, d.Day)), all = done.Select(d => Book(d.R, d.Day)),
            most = most == null ? null : new { itemId = most.Key, title = Title(life, most.Key), cover = life.Books.GetValueOrDefault(most.Key)?.Cover, seconds = most.Sum(m => m.S.Seconds) },
            streak = runs.Count == 0 ? null : runs.MaxBy(r => r.Days), day = bestDay is { } b2 ? new { day = b2.Key, seconds = b2.Value } : null,
            hour = moments.Count == 0 ? 0 : moments.GroupBy(m => m.Local.Hour).MaxBy(g => g.Sum(m => m.S.Seconds))!.Key,
            genres = Rank(moments, life, b => b.Genres, 5), authors = Rank(moments, life, b => b.Kind == MediaKind.Podcast ? null : b.Authors, 5),
            words = words.Count == 0 ? null : words[(year * 31 + words.Count) % words.Count] is var w ? new { w.Text, w.Book, w.ItemId } : null, marks = life.Marks.Count(m => life.Local(m.At).Year == year),
        };
    }
}
