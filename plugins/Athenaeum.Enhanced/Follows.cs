using System.Collections.Concurrent;
using Athenaeum.Plugins;

namespace Athenaeum.Enhanced;

/// <summary>A series or a show that somebody follows. Since: what came in later is news. Books: a few of its books, to find it again when they move to another page.</summary>
public record Follow(int Series, DateTime Since, List<int>? Books = null);
/// <summary>Seen: when the person last opened the bell.</summary>
public record FollowList(DateTime Seen, List<Follow> List) { public FollowList() : this(DateTime.MinValue, []) { } }
public record FollowInput(bool On);

/// <summary>
/// The bell: the new volumes and episodes of what a person follows. Worked out when it is asked for, from the libraries as that person sees them, so a
/// series that was closed to them since says nothing any more.
/// </summary>
public class Follows(IShelfHost shelf, EnhancedStore store)
{
    private const int Most = 500, Days = 60, Lines = 40;
    private readonly ConcurrentDictionary<int, (DateTime At, FollowList Of)> _looked = new();

    public async Task<bool> SetAsync(int user, int series, bool on, CancellationToken ct)
    {
        if (!on) { await store.ChangeFollows(user, f => f with { List = [.. f.List.Where(x => x.Series != series)] }); return true; }
        if ((await shelf.SeriesAsync([series], user, 4, ct)).FirstOrDefault() is not { } s) return false;
        var saved = await store.ChangeFollows(user, f => f.List.Any(x => x.Series == series) || f.List.Count >= Most ? f : f with { List = [.. f.List, new Follow(series, DateTime.UtcNow, [.. s.Items.Take(4).Select(i => i.Id)])] });
        return saved.List.Any(x => x.Series == series);
    }

    public Task SeenAsync(int user) => store.ChangeFollows(user, f => f with { Seen = DateTime.UtcNow });

    public async Task<object> TellAsync(int user, CancellationToken ct)
    {
        var mine = await store.Follows(user);
        if (mine.List.Count == 0) return new { unread = 0, news = Array.Empty<object>(), follows = Array.Empty<object>() };
        var found = (await shelf.SeriesAsync([.. mine.List.Select(f => f.Series)], user, 60, ct)).ToDictionary(s => s.Id);
        if (mine.List.Any(f => !found.ContainsKey(f.Series)) && await MendAsync(user, mine, found, ct) is { } mended)
        {
            mine = mended;
            found = (await shelf.SeriesAsync([.. mine.List.Select(f => f.Series)], user, 60, ct)).ToDictionary(s => s.Id);
        }
        var old = DateTime.UtcNow.AddDays(-Days);
        var news = mine.List.Where(f => found.ContainsKey(f.Series)).SelectMany(f =>
        {
            var s = found[f.Series];
            // What came in on the same day is one line: ten volumes put there together are not ten alerts.
            return s.Items.Where(i => i.AddedAt > f.Since && i.AddedAt > old).GroupBy(i => i.AddedAt.Date).Select(g =>
            {
                var items = g.OrderByDescending(i => i.AddedAt).ToList(); var at = items[0].AddedAt;
                return new
                {
                    at, count = items.Count, isNew = at > mine.Seen && items.Any(i => i.OpenedAt == null && !i.Finished), kind = s.Kind.ToString().ToLowerInvariant(),
                    series = new { s.Id, s.Name, cover = items[0].Cover ?? s.Cover }, items = items.Take(3).Select(i => new { i.Id, i.Title, opened = i.OpenedAt != null }),
                };
            });
        }).OrderByDescending(n => n.at).Take(Lines).ToList();
        return new
        {
            unread = news.Count(n => n.isNew), news,
            follows = mine.List.Where(f => found.ContainsKey(f.Series)).Select(f => found[f.Series]).OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).Select(s => new { s.Id, s.Name, s.Cover, kind = s.Kind.ToString().ToLowerInvariant() }),
        };
    }

    /// <summary>Books move to the page of their saga and back: the series is where its books are today. Null: nothing moved.</summary>
    private async Task<FollowList?> MendAsync(int user, FollowList mine, Dictionary<int, ShelfSeries> found, CancellationToken ct)
    {
        if (_looked.TryGetValue(user, out var last) && DateTime.UtcNow - last.At < TimeSpan.FromMinutes(5)) return null;
        _looked[user] = (DateTime.UtcNow, mine);
        var lost = mine.List.Where(f => !found.ContainsKey(f.Series) && f.Books is { Count: > 0 }).ToList();
        if (lost.Count == 0) return null;
        var places = await shelf.PlacesAsync([.. lost.SelectMany(f => f.Books!).Distinct()], ct);
        var moved = lost.Select(f => (f.Series, To: f.Books!.Where(places.ContainsKey).Select(b => places[b]).FirstOrDefault())).Where(x => x.To > 0 && x.To != x.Series).ToDictionary(x => x.Series, x => x.To);
        return moved.Count == 0 ? null : await store.ChangeFollows(user, f => f with { List = [.. f.List.Select(x => moved.TryGetValue(x.Series, out var to) ? x with { Series = to } : x).DistinctBy(x => x.Series)] });
    }
}

/// <summary>Tells the people who follow a series that something came in it, for what sends news on outside of the site (INoticeHost).</summary>
public class FollowNews(INoticeHost news, IShelfHost shelf, EnhancedStore store) : Microsoft.Extensions.Hosting.IHostedService
{
    public Task StartAsync(CancellationToken ct) { news.Arrived += On; return Task.CompletedTask; }
    public Task StopAsync(CancellationToken ct) { news.Arrived -= On; return Task.CompletedTask; }
    private void On(IReadOnlyList<int> series) => _ = Task.Run(async () =>
    {
        try
        {
            var set = series.ToHashSet(); var since = DateTime.UtcNow.AddHours(-6);
            foreach (var (user, list) in await store.AllFollows())
            {
                var mine = list.List.Where(f => set.Contains(f.Series)).ToDictionary(f => f.Series); if (mine.Count == 0) continue;
                // As that person sees them: a library that was closed to them says nothing.
                foreach (var s in await shelf.SeriesAsync([.. mine.Keys], user, 60, CancellationToken.None))
                    if (s.Items.Where(i => i.AddedAt > since && i.AddedAt > mine[s.Id].Since).ToList() is { Count: > 0 } came && store.Told(user, s.Id, came.Max(i => i.AddedAt)))
                        news.Say(new HostNotice("new", s.Name) { UserId = user, Count = came.Count, Detail = came.Count == 1 ? came[0].Title : null, Path = came.Count == 1 ? $"/item/{came[0].Id}" : $"/series/{s.Id}", Cover = came[0].Cover ?? s.Cover });
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException) { }
    });
}
