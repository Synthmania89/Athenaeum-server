using System.Collections.Concurrent;
using System.Text.Json;
using AthenaeumServer.Background;
using AthenaeumServer.Data;
using AthenaeumServer.Metadata;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Podcasts;

public record Transfer(int EpisodeId, long Done, long Total);

/// <summary>Reads the feeds every few hours, downloads what they announce, and ties the files to the library once they are scanned.</summary>
public class PodcastService(IDbContextFactory<AppDb> dbf, FeedReader reader, ScanQueue scans, SettingsService settings, MetadataService metadata, ILogger<PodcastService> log) : BackgroundService
{
    private readonly SemaphoreSlim _wake = new(0);
    private readonly ConcurrentDictionary<int, byte> _checking = new();
    private readonly ConcurrentDictionary<int, CancellationTokenSource> _stops = new();
    private volatile Transfer? _now;

    /// <summary>The episode that is coming in, if any.</summary>
    public Transfer? Now => _now;
    public bool Checking(int feedId) => _checking.ContainsKey(feedId);
    public void Wake() { if (_wake.CurrentCount == 0) _wake.Release(); }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(25), ct); } catch (OperationCanceledException) { return; }
        while (!ct.IsCancellationRequested)
        {
            var busy = false; var soon = false;
            try
            {
                await CheckDueAsync(ct);
                busy = await DownloadNextAsync(ct);
                if (!busy) soon = await TieAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) { log.LogWarning(ex, "Podcast pass failed"); }
            try { if (!busy) await _wake.WaitAsync(TimeSpan.FromSeconds(soon ? 4 : 60), ct); } catch (OperationCanceledException) { return; }
        }
    }

    // ================================================================== feeds

    private async Task CheckDueAsync(CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var before = DateTime.UtcNow - TimeSpan.FromHours(Math.Max(1, settings.GetInt("podcasts.hours")));
        foreach (var id in await db.PodcastFeeds.Where(f => f.CheckedAt == null || f.CheckedAt < before).Select(f => f.Id).ToListAsync(ct)) await CheckAsync(id, false, ct);
    }

    /// <summary>Reads a feed and adds what is new in it. <paramref name="first"/> episodes are asked for when it has just been subscribed to.</summary>
    public async Task CheckAsync(int feedId, bool whole, CancellationToken ct, int first = 0)
    {
        if (!_checking.TryAdd(feedId, 0)) return;
        try
        {
            await using var db = await dbf.CreateDbContextAsync(ct);
            var feed = await db.PodcastFeeds.FirstOrDefaultAsync(f => f.Id == feedId, ct);
            if (feed == null) return;
            try
            {
                var answer = await reader.ReadAsync(feed.Url, whole ? null : feed.ETag, whole ? null : feed.Modified, ct);
                feed.ETag = answer.ETag; feed.Modified = answer.Modified; feed.Error = null;
                if (answer.Feed is { } data) await MergeAsync(db, feed, data, first, ct);
            }
            catch (FeedException ex) { feed.Error = ex.Message; log.LogInformation("Feed {Url}: {Message}", feed.Url, ex.Message); }
            feed.CheckedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        finally { _checking.TryRemove(feedId, out _); }
        Wake();
    }

    private static async Task MergeAsync(AppDb db, PodcastFeed feed, FeedData data, int first, CancellationToken ct)
    {
        feed.Title = data.Title; feed.Author = data.Author; feed.Summary = data.Summary; feed.Image = data.Image;
        var known = await db.PodcastEpisodes.Where(e => e.FeedId == feed.Id).ToDictionaryAsync(e => e.Guid, ct);
        var fresh = new List<PodcastEpisode>();
        foreach (var i in data.Items)
        {
            if (!known.TryGetValue(i.Guid, out var e))
            {
                db.PodcastEpisodes.Add(e = new PodcastEpisode { FeedId = feed.Id, Guid = i.Guid });
                fresh.Add(e);
            }
            e.Title = i.Title; e.Summary = i.Summary; e.PublishedAt = i.PublishedAt ?? e.PublishedAt; e.AudioUrl = i.AudioUrl; e.Duration = i.Duration; e.Number = i.Number;
            if (e.State != EpisodeState.Downloaded && i.Size > 0) e.Size = i.Size;
        }
        if (fresh.Count == 0) return;
        await MatchFolderAsync(db, feed, fresh, ct);
        var asked = fresh.Where(e => e.State == EpisodeState.Listed).OrderByDescending(e => e.PublishedAt ?? DateTime.MinValue).ToList();
        var wanted = feed.Mode switch
        {
            FeedMode.Everything => asked,
            FeedMode.New => asked.Where((e, n) => n < first || e.PublishedAt > feed.Since || e.PublishedAt == null && first == 0 && known.Count > 0).ToList(),
            _ => asked.Take(first).ToList(),
        };
        // A feed that is moved or rewritten can bring back its whole past as new: with a limit on what is kept, no more than that is asked for.
        if (feed.Keep > 0) wanted = wanted.Take(feed.Keep).ToList();
        foreach (var e in wanted) e.State = EpisodeState.Waiting;
    }

    /// <summary>Episodes that were already in the folder before the subscription are not downloaded again.</summary>
    private static async Task MatchFolderAsync(AppDb db, PodcastFeed feed, List<PodcastEpisode> fresh, CancellationToken ct)
    {
        var there = await db.Items.Where(i => i.Series!.FolderPath == feed.Folder && i.LibraryId == feed.LibraryId).Select(i => new { i.Id, i.SeriesId, i.Path, i.Title, i.FileName, i.PublishedAt, i.ProviderIds }).ToListAsync(ct);
        if (there.Count == 0) return;
        feed.SeriesId ??= there[0].SeriesId;
        var taken = await db.PodcastEpisodes.Where(e => e.FeedId == feed.Id && e.ItemId != null).Select(e => e.ItemId!.Value).ToListAsync(ct);
        foreach (var i in there.Where(i => !taken.Contains(i.Id)))
        {
            var guid = MetadataService.ParseIds(i.ProviderIds).GetValueOrDefault("guid");
            var names = new[] { i.Title, NameParser.SplitDate(Path.GetFileNameWithoutExtension(i.FileName)).Name }.OfType<string>().Select(NameParser.Normalize).ToHashSet();
            var e = fresh.FirstOrDefault(x => x.Guid == guid)
                // Some shows use a title twice: then the one that came out nearest to the date of the file.
                ?? fresh.Where(x => x.ItemId == null && names.Contains(NameParser.Normalize(x.Title))).OrderBy(x => Math.Abs(((x.PublishedAt ?? default) - (i.PublishedAt ?? default)).TotalHours)).FirstOrDefault();
            if (e == null) continue;
            e.State = EpisodeState.Downloaded; e.Path = i.Path; e.ItemId = i.Id; e.Mine = false;
        }
    }

    // ================================================================== downloads

    private async Task<bool> DownloadNextAsync(CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var e = await db.PodcastEpisodes.Where(x => x.State == EpisodeState.Waiting).OrderBy(x => x.Tries).ThenByDescending(x => x.PublishedAt).FirstOrDefaultAsync(ct);
        if (e == null) return false;
        var feed = await db.PodcastFeeds.FirstAsync(f => f.Id == e.FeedId, ct);
        var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _stops[e.Id] = stop;
        _now = new(e.Id, 0, e.Size);
        try
        {
            var day = (e.PublishedAt ?? DateTime.UtcNow).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var name = $"{day} {FeedReader.FileName(e.Title)}";
            // Two episodes of the same day with the same title: the second one gets a number.
            var path = Path.Combine(feed.Folder, name);
            for (var n = 2; await db.PodcastEpisodes.AnyAsync(x => x.Id != e.Id && x.FeedId == feed.Id && x.Path != null && x.Path.StartsWith(path + "."), ct); n++) path = Path.Combine(feed.Folder, $"{name} ({n})");
            var last = 0L;
            var progress = new Meter(p => { if (p.Done - last > 65536 || p.Done == p.Total) { last = p.Done; _now = new(e.Id, p.Done, p.Total > 0 ? p.Total : e.Size); } });
            var done = await reader.DownloadAsync(e.AudioUrl, feed.Url, path, progress, stop.Token);
            e.Path = done; e.Size = new FileInfo(done).Length; e.State = EpisodeState.Downloaded; e.Mine = true; e.Error = null; e.ItemId = null; e.DownloadedAt = DateTime.UtcNow;
            log.LogInformation("Podcast episode {Title} ({Feed}) downloaded", e.Title, feed.Title);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { e.State = EpisodeState.Listed; e.Error = null; }
        catch (FeedException ex)
        {
            log.LogInformation("Podcast episode {Title} ({Feed}): {Message}", e.Title, feed.Title, ex.Message);
            e.Error = ex.Message;
            // Three goes, each after the others that wait.
            if (++e.Tries >= 3) e.State = EpisodeState.Failed;
        }
        finally { _now = null; _stops.TryRemove(e.Id, out _); stop.Dispose(); }
        await db.SaveChangesAsync(CancellationToken.None);
        if (e.State == EpisodeState.Downloaded && feed.Keep > 0) await TrimAsync(db, feed, ct);
        // The library is read again once everything is there, or every ten episodes.
        var left = await db.PodcastEpisodes.CountAsync(x => x.State == EpisodeState.Waiting && x.FeedId == feed.Id, ct);
        if (left == 0 || left % 10 == 0) scans.Enqueue(feed.LibraryId, false);
        if (e.State == EpisodeState.Waiting) await Task.Delay(TimeSpan.FromSeconds(5), ct);
        return true;
    }

    private sealed class Meter(Action<(long Done, long Total)> run) : IProgress<(long Done, long Total)> { public void Report((long Done, long Total) value) => run(value); }

    /// <summary>The number to keep has just been changed.</summary>
    public async Task TrimAsync(int feedId, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.PodcastFeeds.FirstOrDefaultAsync(f => f.Id == feedId && f.Keep > 0, ct) is not { } feed) return;
        await TrimAsync(db, feed, ct);
        scans.Enqueue(feed.LibraryId, false);
    }

    /// <summary>Beyond the number to keep, the oldest downloads go, except the ones somebody is in the middle of.</summary>
    private async Task TrimAsync(AppDb db, PodcastFeed feed, CancellationToken ct)
    {
        var mine = await db.PodcastEpisodes.Where(e => e.FeedId == feed.Id && e.State == EpisodeState.Downloaded && e.Mine).OrderByDescending(e => e.PublishedAt).Skip(feed.Keep).ToListAsync(ct);
        foreach (var e in mine)
        {
            if (e.ItemId != null && await db.Progress.AnyAsync(p => p.ItemId == e.ItemId && !p.Finished && p.Percent > 0, ct)) continue;
            Delete(e);
        }
        await db.SaveChangesAsync(ct);
    }

    private void Delete(PodcastEpisode e)
    {
        try { if (e.Path != null && File.Exists(e.Path)) File.Delete(e.Path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.LogWarning(ex, "Cannot delete {Path}", e.Path); return; }
        e.State = EpisodeState.Removed; e.Path = null; e.ItemId = null; e.Mine = false;
    }

    public async Task AskAsync(int feedId, int[] ids, string action, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var feed = await db.PodcastFeeds.FirstAsync(f => f.Id == feedId, ct);
        foreach (var e in await db.PodcastEpisodes.Where(e => e.FeedId == feedId && ids.Contains(e.Id)).ToListAsync(ct))
            switch (action)
            {
                case "download" when e.State is EpisodeState.Listed or EpisodeState.Failed or EpisodeState.Removed: e.State = EpisodeState.Waiting; e.Tries = 0; e.Error = null; break;
                case "cancel" when e.State == EpisodeState.Waiting: if (_stops.TryGetValue(e.Id, out var s)) s.Cancel(); else e.State = EpisodeState.Listed; break;
                case "delete" when e.State == EpisodeState.Downloaded && e.Mine: Delete(e); scans.Enqueue(feed.LibraryId, false); break;
            }
        await db.SaveChangesAsync(ct);
        Wake();
    }

    // ================================================================== the library

    /// <summary>Once a file is in the library: its title, notes and date come from the feed, and the show gets its picture and description.</summary>
    private async Task<bool> TieAsync(CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        // A show that was removed from the library and came back has another number.
        foreach (var f in await db.PodcastFeeds.Where(f => f.SeriesId != null && !db.Series.Any(s => s.Id == f.SeriesId)).ToListAsync(ct)) f.SeriesId = null;
        var loose = await db.PodcastEpisodes.Where(e => e.State == EpisodeState.Downloaded && e.Path != null && (e.ItemId == null || !db.Items.Any(i => i.Id == e.ItemId))).OrderBy(e => e.Id).Take(500).ToListAsync(ct);
        if (loose.Count == 0) { await db.SaveChangesAsync(ct); return false; }
        foreach (var e in loose)
        {
            var item = await db.Items.Include(i => i.Series).FirstOrDefaultAsync(i => i.Path == e.Path, ct);
            if (item == null)
            {
                // Deleted by hand in the folder, and the library has been read since.
                if (!File.Exists(e.Path)) { e.State = EpisodeState.Removed; e.Path = null; e.ItemId = null; }
                continue;
            }
            var locked = item.LockedFields.Split(',');
            if (!locked.Contains("title")) item.Title = e.Title;
            if (e.Summary != null && !locked.Contains("summary")) item.Summary = e.Summary;
            item.PublishedAt = e.PublishedAt ?? item.PublishedAt;
            var ids = MetadataService.ParseIds(item.ProviderIds); ids["guid"] = e.Guid; item.ProviderIds = JsonSerializer.Serialize(ids);
            item.MetadataFetchedAt = DateTime.UtcNow;
            e.ItemId = item.Id;
            var feed = await db.PodcastFeeds.FirstAsync(f => f.Id == e.FeedId, ct);
            if (feed.SeriesId == item.SeriesId) continue;
            feed.SeriesId = item.SeriesId;
            await db.SaveChangesAsync(ct);
            // Whatever the online search may have found by the name alone, this is the show.
            if (MetadataService.ParseIds(item.Series!.ProviderIds).GetValueOrDefault("rss") != feed.Url) await metadata.ApplySeriesAsync(item.SeriesId, "rss", feed.Url, ct);
            // "Night Owls: the show" cannot be the name of a folder on Windows: the show gets its own spelling back.
            if (NameParser.Normalize(item.Series.Name) == NameParser.Normalize(feed.Title))
                await db.Series.Where(s => s.Id == item.SeriesId && !s.Custom && !s.LockedFields.Contains("name")).ExecuteUpdateAsync(u => u.SetProperty(s => s.Name, feed.Title), ct);
        }
        // Newest first, as in the scanner: the dates may have changed.
        foreach (var series in loose.Where(e => e.ItemId != null).Select(e => db.Items.Local.FirstOrDefault(i => i.Id == e.ItemId)?.SeriesId).OfType<int>().Distinct())
        {
            var n = 0;
            foreach (var i in await db.Items.Where(i => i.SeriesId == series).OrderByDescending(i => i.PublishedAt).ToListAsync(ct)) i.SortKey = n++;
        }
        await db.SaveChangesAsync(ct);
        // Their pictures and their guests are in the same feed.
        foreach (var series in loose.Where(e => e.ItemId != null).Select(e => db.Items.Local.FirstOrDefault(i => i.Id == e.ItemId)?.SeriesId).OfType<int>().Distinct()) metadata.CompleteEpisodes(series);
        // The library may be reading the new files right now.
        return loose.Any(e => e.ItemId == null && e.Path != null && e.DownloadedAt > DateTime.UtcNow.AddMinutes(-10));
    }
}
