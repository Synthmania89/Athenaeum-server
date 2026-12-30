using System.Collections.Concurrent;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Metadata;
using AthenaeumServer.Podcasts;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Background;

/// <summary>
/// The work nobody waits for, on one table: what it does now, what is left, what went wrong. Each kind can be stopped for a while, and what failed asked for again.
/// The workers only say three words here: <see cref="TurnAsync"/> before each piece of work, <see cref="Did"/> after, <see cref="Fail"/> when it went wrong.
/// </summary>
public static class Desk
{
    public const string Scan = "scan", Metadata = "metadata", People = "people", Ratings = "ratings", Pictures = "pictures", Beside = "beside", Podcasts = "podcasts";
    public static readonly string[] All = [Scan, Metadata, People, Ratings, Pictures, Podcasts, Beside];

    public sealed record Failure(DateTime At, string What, string Why, int? Id);
    public sealed class Job { public volatile bool Paused; public DateTime? LastAt; public int Done; public readonly ConcurrentQueue<Failure> Failures = new(); internal TaskCompletionSource Go = new(TaskCreationOptions.RunContinuationsAsynchronously); }
    private static readonly ConcurrentDictionary<string, Job> Jobs = new(All.Select(k => KeyValuePair.Create(k, new Job())));
    public static Job Of(string kind) => Jobs.GetOrAdd(kind, _ => new Job());

    /// <summary>Waits here as long as this kind of work is stopped.</summary>
    public static async Task TurnAsync(string kind, CancellationToken ct) { while (Of(kind) is { Paused: true } job) await job.Go.Task.WaitAsync(ct); }
    public static void Did(string kind) { var j = Of(kind); Interlocked.Increment(ref j.Done); j.LastAt = DateTime.UtcNow; }
    public static void Fail(string kind, string what, string why, int? id = null)
    {
        var j = Of(kind); if (j.Failures.LastOrDefault() is { } l && l.What == what && l.Why == why) return;
        j.Failures.Enqueue(new(DateTime.UtcNow, what, why.Length > 300 ? why[..300] : why, id)); while (j.Failures.Count > 40) j.Failures.TryDequeue(out _);
    }
    public static void Pause(string kind, bool stop)
    {
        var j = Of(kind); if (stop == j.Paused) return;
        if (stop) { j.Go = new(TaskCreationOptions.RunContinuationsAsynchronously); j.Paused = true; } else { j.Paused = false; j.Go.TrySetResult(); }
    }
    public static void Load(string said) { foreach (var k in All) Pause(k, said.Split(',').Contains(k)); }

    public static void MapTasks(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin/tasks").RequireAuthorization("admin");
        admin.MapGet("/", async (AppDb db, ScanStatus scan, ScanQueue queue, MetadataService meta, CatalogService catalog, RatingService ratings, BannerService banners, CancellationToken ct) =>
        {
            var names = await db.Libraries.AsNoTracking().ToDictionaryAsync(l => l.Id, l => l.Name, ct); var m = meta.Work();
            object Card(string kind, string? now, int? done = null, int? total = null, int? left = null, IEnumerable<string>? queued = null)
            {
                var j = Of(kind);
                return new { kind, state = j.Paused ? "paused" : now != null ? "running" : left > 0 || queued?.Any() == true ? "waiting" : "idle", now, done, total, left, queued = queued ?? [], j.LastAt, times = j.Done, failures = j.Failures.Reverse().Take(12) };
            }
            return new[]
            {
                Card(Scan, scan.LibraryName is { } l ? l + (scan.CurrentPath is { } p ? " · " + Path.GetFileName(p) : "") : null, scan.LibraryId != null ? scan.Done : null, scan.LibraryId != null ? scan.Total : null, null, queue.Pending().Where(i => i != scan.LibraryId).Select(i => names.GetValueOrDefault(i, "?"))),
                Card(Metadata, m.Now, m.Done, m.Total, null, m.Queued.Select(i => names.GetValueOrDefault(i, "?"))),
                Card(People, catalog.Current, null, null, await db.People.CountAsync(x => x.CheckedAt == null, ct)),
                Card(Ratings, ratings.Current, null, null, await db.Items.CountAsync(i => i.Rating == null && i.RatingCheckedAt == null && i.MetadataFetchedAt != null && (i.Series!.Library!.Kind == LibraryKind.Book || i.Series.Library.Kind == LibraryKind.Audiobook), ct)),
                Card(Pictures, banners.Current),
                Card(Podcasts, await db.PodcastEpisodes.Where(e => e.State == EpisodeState.Waiting).OrderBy(e => e.Id).Select(e => e.Title).FirstOrDefaultAsync(ct) is { } t && !Of(Podcasts).Paused ? t : null, null, null, await db.PodcastEpisodes.CountAsync(e => e.State == EpisodeState.Waiting, ct)),
                Card(Beside, null, null, null, Scanning.Beside.Changed.Count),
            };
        });
        // What waits for somebody, in a few numbers for the dashboard: nothing is looked for, only counted.
        admin.MapGet("/waiting", async (AppDb db, CancellationToken ct) => new
        {
            quay = await db.Arrivals.CountAsync(a => a.State == "waiting", ct), paused = All.Count(k => Of(k).Paused), failed = All.Sum(k => Of(k).Failures.Count),
        });
        admin.MapPost("/{kind}/pause", (string kind, SettingsService settings) => Set(kind, true, settings));
        admin.MapPost("/{kind}/go", (string kind, SettingsService settings) => Set(kind, false, settings));
        // What failed, once more: all of it, or the whole kind when nothing did.
        admin.MapPost("/{kind}/again", async (string kind, AppDb db, ScanQueue queue, MetadataService meta, CatalogService catalog, BannerService banners, PodcastService podcasts, CancellationToken ct) =>
        {
            if (!All.Contains(kind)) return Results.NotFound();
            var job = Of(kind); var ids = job.Failures.Select(f => f.Id).OfType<int>().Distinct().ToList(); job.Failures.Clear();
            switch (kind)
            {
                case Scan: queue.EnqueueAll(ids.Count > 0 ? ids : await db.Libraries.OrderBy(l => l.SortOrder).Select(l => l.Id).ToListAsync(ct), false); break;
                case Metadata: foreach (var id in ids.Count > 0 ? ids : await db.Libraries.Where(l => l.FetchMetadata).OrderBy(l => l.SortOrder).Select(l => l.Id).ToListAsync(ct)) meta.Enqueue(id); break;
                case People: catalog.Nudge(); break;
                case Ratings: await db.Items.Where(i => i.Rating == null && i.RatingCheckedAt != null && !i.LockedFields.Contains("rating")).ExecuteUpdateAsync(s => s.SetProperty(i => i.RatingCheckedAt, (DateTime?)null), ct); break;
                case Pictures: banners.Nudge(); break;
                case Podcasts: await db.PodcastEpisodes.Where(e => e.State == EpisodeState.Failed).ExecuteUpdateAsync(s => s.SetProperty(e => e.State, EpisodeState.Waiting).SetProperty(e => e.Error, (string?)null), ct); podcasts.Wake(); break;
                case Beside: Scanning.Beside.RingAll(); break;
            }
            return Results.Accepted();
        });
    }

    private static IResult Set(string kind, bool stop, SettingsService settings)
    {
        if (!All.Contains(kind)) return Results.NotFound();
        Pause(kind, stop); settings.Save(new Dictionary<string, string> { ["tasks.paused"] = string.Join(',', All.Where(k => Of(k).Paused)) }); return Results.NoContent();
    }
}
