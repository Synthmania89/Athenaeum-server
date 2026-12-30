using System.Collections.Concurrent;
using Athenaeum.Plugins;

namespace Athenaeum.Journal;

/// <summary>A moment, with the day it was on the clock of whoever read.</summary>
public readonly record struct Moment(HostSession S, DateTime Local, DateOnly Day, bool Listens);
public readonly record struct Done(HostReading R, DateTime Local, DateOnly Day);

/// <summary>All that one person has read, put in order once and asked many things. Thrown away when they read on.</summary>
public sealed class Life
{
    public required bool On { get; init; }
    public required TimeZoneInfo Zone { get; init; }
    public required IReadOnlyList<HostReading> Readings { get; init; }
    public required IReadOnlyList<Moment> Moments { get; init; }
    /// <summary>What was finished, and when, the first one first. Without a date, it is not here.</summary>
    public required IReadOnlyList<Done> Finished { get; init; }
    public required IReadOnlyList<HostMark> Marks { get; init; }
    public required IReadOnlyDictionary<int, HostReadBook> Books { get; init; }
    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Zone));
    public DateTime Local(DateTime t) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(t, DateTimeKind.Utc), Zone);

    private Dictionary<DateOnly, int>? _days;
    /// <summary>Seconds read and listened to, for each day that has some.</summary>
    public Dictionary<DateOnly, int> Days => _days ??= Moments.GroupBy(m => m.Day).ToDictionary(g => g.Key, g => g.Sum(m => m.S.Seconds));

    public static IEnumerable<string> Split(string? s) => string.IsNullOrWhiteSpace(s) ? [] : s.Split([',', ';', '/', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(x => x.Length is > 1 and < 80).Distinct(StringComparer.OrdinalIgnoreCase);
}

public class Told(IJournalHost journal)
{
    private readonly ConcurrentDictionary<(int User, string Zone), (Life Life, DateTime At)> _kept = new();
    public void Forget(int user) { foreach (var k in _kept.Keys.Where(k => k.User == user)) _kept.TryRemove(k, out _); }

    public static TimeZoneInfo ZoneOf(string? name) { try { return string.IsNullOrEmpty(name) || name.Length > 60 ? TimeZoneInfo.Local : TimeZoneInfo.FindSystemTimeZoneById(name); } catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException) { return TimeZoneInfo.Local; } }

    public async Task<Life> OfAsync(int user, string? zone, CancellationToken ct)
    {
        var tz = ZoneOf(zone); var key = (user, tz.Id);
        if (_kept.TryGetValue(key, out var had) && DateTime.UtcNow - had.At < TimeSpan.FromMinutes(10)) return had.Life;
        var readings = await journal.ReadingsAsync(user, ct); var sessions = await journal.SessionsAsync(user, null, ct); var marks = await journal.MarksAsync(user, null, ct);
        var books = (await journal.BooksAsync([.. readings.Select(r => r.ItemId).Concat(sessions.Select(s => s.ItemId)).Distinct()], user, ct)).ToDictionary(b => b.Id);
        var kinds = readings.GroupBy(r => r.ItemId).ToDictionary(g => g.Key, g => g.First().Kind);
        DateTime Local(DateTime t) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(t, DateTimeKind.Utc), tz);
        var life = new Life
        {
            On = await journal.OnAsync(user, ct), Zone = tz, Readings = readings, Marks = marks, Books = books,
            Moments = [.. sessions.Select(s => { var l = Local(s.StartedAt); return new Moment(s, l, DateOnly.FromDateTime(l), kinds.GetValueOrDefault(s.ItemId, MediaKind.Book) is MediaKind.Audiobook or MediaKind.Podcast); })],
            Finished = [.. readings.Where(r => r is { State: "finished", EndedAt: not null }).Select(r => { var l = Local(r.EndedAt!.Value); return new Done(r, l, DateOnly.FromDateTime(l)); }).OrderBy(d => d.Local)],
        };
        if (_kept.Count > 300) _kept.Clear();
        _kept[key] = (life, DateTime.UtcNow);
        return life;
    }
}

/// <summary>Days one after the other. With a day of rest, one that is missing is forgiven when the six before it were all there.</summary>
public static class Streaks
{
    public record Run(int Days, DateOnly From, DateOnly To);

    /// <summary>All of them, the oldest first. The days of rest do not count in the number.</summary>
    public static List<Run> All(Dictionary<DateOnly, int> days, Goals g)
    {
        var good = days.Where(d => d.Value >= g.Minutes * 60).Select(d => d.Key).Order().ToList(); var runs = new List<Run>();
        if (good.Count == 0) return runs;
        var (from, last, count, solid) = (good[0], good[0], 1, 1);
        foreach (var d in good.Skip(1))
        {
            var gap = d.DayNumber - last.DayNumber;
            if (gap == 1) { count++; solid++; }
            else if (gap == 2 && g.Rest && solid >= 6) { count++; solid = 1; }
            else { runs.Add(new(count, from, last)); from = d; count = 1; solid = 1; }
            last = d;
        }
        runs.Add(new(count, from, last));
        return runs;
    }

    /// <summary>The one that goes on, and whether today is in it already.</summary>
    public static (int Now, bool Today, int Best, DateOnly? BestFrom, DateOnly? BestTo, bool Resting) Of(Life life, Goals g)
    {
        var runs = All(life.Days, g); if (runs.Count == 0) return (0, false, 0, null, null, false);
        var best = runs.MaxBy(r => r.Days)!; var last = runs[^1]; var gap = life.Today.DayNumber - last.To.DayNumber;
        // Yesterday was missed, and may be a day of rest: it goes on if today is read.
        var resting = gap == 2 && g.Rest && Solid(life.Days, last.To, g) >= 6;
        return (gap <= 1 || resting ? last.Days : 0, gap == 0, best.Days, best.From, best.To, resting);
    }
    private static int Solid(Dictionary<DateOnly, int> days, DateOnly at, Goals g) { var n = 0; while (days.GetValueOrDefault(at) >= g.Minutes * 60) { n++; at = at.AddDays(-1); } return n; }
}
