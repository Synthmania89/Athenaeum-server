using System.Collections.Concurrent;
using System.Text.Json;
using AthenaeumServer.Background;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using AthenaeumServer.Metadata;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Podcasts;

public record Transfer(int EpisodeId, long Done, long Total);

/// <summary>Reads the feeds every few hours, downloads what they announce, and ties the files to the library once they are scanned.</summary>
public class PodcastService(IDbContextFactory<AppDb> dbf, FeedReader reader, ScanQueue scans, SettingsService settings, MetadataService metadata, ImageService images, ILogger<PodcastService> log) : BackgroundService
{
    /// <summary>Surer than this, a file is an episode of the feed.</summary>
    private const double Sure = .72;
    private readonly SemaphoreSlim _wake = new(0), _draw = new(0), _loads = new(4);
    private readonly ConcurrentQueue<int> _shows = new();
    private readonly ConcurrentDictionary<string, DateTime> _missing = new();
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
        _ = Task.Run(() => DrawLoopAsync(ct), ct);
        while (!ct.IsCancellationRequested)
        {
            var busy = false; var soon = false; await Background.Desk.TurnAsync(Background.Desk.Podcasts, ct);
            try
            {
                await CheckDueAsync(ct);
                while (_shows.TryDequeue(out var show)) await NameShowAsync(show, ct);
                busy = await DownloadNextAsync(ct);
                if (!busy) soon = await TieAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) { log.LogWarning(ex, "Podcast pass failed"); Background.Desk.Fail(Background.Desk.Podcasts, "", ex.Message); }
            try { if (!busy) await _wake.WaitAsync(TimeSpan.FromSeconds(soon ? 4 : 60), ct); } catch (OperationCanceledException) { return; }
        }
    }

    // ================================================================== feeds

    private async Task CheckDueAsync(CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        // One that could not be read is tried again without waiting for its hour.
        var (before, soon) = (DateTime.UtcNow - TimeSpan.FromHours(Math.Max(1, settings.GetInt("podcasts.hours"))), DateTime.UtcNow.AddMinutes(-20));
        foreach (var id in await db.PodcastFeeds.Where(f => f.CheckedAt == null || f.CheckedAt < before || (f.Error != null && f.CheckedAt < soon)).Select(f => f.Id).ToListAsync(ct)) await CheckAsync(id, false, ct);
    }

    /// <summary>Reads a feed and adds what is new in it. <paramref name="first"/> episodes are asked for when it has just been subscribed to, and then it was <paramref name="ready"/>.</summary>
    public async Task CheckAsync(int feedId, bool whole, CancellationToken ct, int first = 0, FeedData? ready = null)
    {
        if (!_checking.TryAdd(feedId, 0))
        {
            // It is being read at this very moment: whoever asked wants to see what it says.
            while (whole && _checking.ContainsKey(feedId)) await Task.Delay(150, ct);
            return;
        }
        try
        {
            await using var db = await dbf.CreateDbContextAsync(ct);
            var feed = await db.PodcastFeeds.FirstOrDefaultAsync(f => f.Id == feedId, ct);
            if (feed == null) return;
            try
            {
                var answer = ready != null ? new FeedAnswer(ready, null, null) : await reader.ReadAsync(feed.Url, whole ? null : feed.ETag, whole ? null : feed.Modified, ct);
                feed.ETag = answer.ETag; feed.Modified = answer.Modified; feed.Error = null;
                if (answer.Feed is { } data) await MergeAsync(db, feed, data, first, ct);
            }
            catch (FeedException ex) { feed.Error = ex.Message; log.LogInformation("Feed {Url}: {Message}", feed.Url, ex.Message); }
            feed.CheckedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        finally { _checking.TryRemove(feedId, out _); }
        Wake();
        if (_draw.CurrentCount == 0) _draw.Release();
    }

    // ================================================================== pictures

    /// <summary>Beside the downloads: the site of a show can take its time.</summary>
    private async Task DrawLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                // A feed that has not been read again since an update may have them itself.
                List<int> feeds;
                await using (var db = await dbf.CreateDbContextAsync(ct)) feeds = await db.PodcastFeeds.Where(f => f.CheckedAt > new DateTime(2021, 1, 1) && db.PodcastEpisodes.Any(e => e.FeedId == f.Id && e.Image == null)).OrderByDescending(f => f.CreatedAt).Select(f => f.Id).ToListAsync(ct);
                foreach (var id in feeds)
                    try { await metadata.DrawFeedAsync(id, ct); }
                    catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "Pictures of feed {Feed}", id); }
                await _draw.WaitAsync(TimeSpan.FromHours(6), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) { log.LogWarning(ex, "Podcast pictures"); try { await Task.Delay(TimeSpan.FromMinutes(5), ct); } catch (OperationCanceledException) { return; } }
        }
    }

    /// <summary>
    /// The file of the picture of an episode or of a show, at the size of a list: feeds give three thousand pixels, for thirty lines on a page. Loaded once.
    /// </summary>
    public async Task<string?> PictureAsync(string url, string feedUrl, int width, CancellationToken ct)
    {
        for (var at = url; at != null; at = YouTubeProvider.Smaller(at))
        {
            var key = ImageService.KeyFor("feed|" + at);
            if (images.Resolve(key, width) is { } known) return known;
            if (_missing.TryGetValue(key, out var when) && when > DateTime.UtcNow.AddHours(-1)) continue;
            await _loads.WaitAsync(ct);
            try
            {
                if (images.Resolve(key, width) is { } since) return since;
                if (await reader.FetchAsync(MetadataService.Smaller(at), feedUrl, 20_000_000, ct, "image/*") is { } got && images.Generate(got.Data, key, sizes: [200, 400]) != null) return images.Resolve(key, width);
                if (_missing.Count > 5000) _missing.Clear();
                _missing[key] = DateTime.UtcNow;
            }
            finally { _loads.Release(); }
        }
        return null;
    }

    private async Task MergeAsync(AppDb db, PodcastFeed feed, FeedData data, int first, CancellationToken ct)
    {
        feed.Title = data.Title; feed.Author = data.Author; feed.Summary = data.Summary; feed.Image = data.Image; feed.Site = data.Site;
        var known = await db.PodcastEpisodes.Where(e => e.FeedId == feed.Id).ToDictionaryAsync(e => e.Guid, ct);
        var fresh = new List<PodcastEpisode>(); var said = new HashSet<string>();
        foreach (var i in data.Items)
        {
            said.Add(i.Guid);
            if (!known.TryGetValue(i.Guid, out var e))
            {
                db.PodcastEpisodes.Add(e = new PodcastEpisode { FeedId = feed.Id, Guid = i.Guid });
                fresh.Add(e);
            }
            e.Title = i.Title; e.Summary = i.Summary; e.PublishedAt = i.PublishedAt ?? e.PublishedAt; e.AudioUrl = i.AudioUrl; e.Duration = i.Duration; e.Number = i.Number; e.Page = i.Page ?? e.Page;
            if (i.Image != null) (e.Image, e.ImageFrom) = (i.Image, null);
            if (e.State != EpisodeState.Downloaded && i.Size > 0) e.Size = i.Size;
        }
        // Another address, or a feed that was written again: the same episodes under other numbers. What was downloaded, or refused, stays so.
        if (known.Count > 0 && data.Items.Count(i => known.ContainsKey(i.Guid)) < data.Items.Count * .3)
        {
            var old = known.Values.Where(e => !said.Contains(e.Guid)).ToList();
            var pairs = EpisodeText.Pair(old.Select(e => Side(e, feed.Title)).ToList(), fresh.Select(e => Side(e, feed.Title)).ToList(), Sure, ct);
            if (feed.CheckedAt == null || pairs.Count > Math.Min(old.Count, fresh.Count) * .3)
            {
                foreach (var (o, n) in pairs)
                {
                    var (was, now) = (old[o], fresh[n]);
                    (now.State, now.Path, now.ItemId, now.Mine, now.DownloadedAt) = (was.State, was.Path, was.ItemId, was.Mine, was.DownloadedAt);
                    if (now.Image == null) (now.Image, now.ImageFrom) = (was.Image, was.ImageFrom);
                    db.PodcastEpisodes.Remove(was);
                }
                // The rest of the other feed is not in this one.
                foreach (var e in old.Where(e => e.State != EpisodeState.Downloaded && db.Entry(e).State != EntityState.Deleted)) db.PodcastEpisodes.Remove(e);
                log.LogInformation("Feed {Feed}: {Count} episodes under new numbers, {Known} of them known", feed.Title, fresh.Count, pairs.Count);
            }
        }
        await MatchAsync(db, feed, ct);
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

    private static EpisodeText.Side Side(PodcastEpisode e, string show) => new([EpisodeText.Read(e.Title, show)], e.PublishedAt, e.Duration ?? 0, e.Guid);

    /// <summary>
    /// The files that are in the folder of the show without having come from here are episodes too: they are recognized by their title, their number, their
    /// day and their length, and are not downloaded again. The episodes that are looked at are those this copy of the database follows.
    /// </summary>
    private static async Task<int> MatchAsync(AppDb db, PodcastFeed feed, CancellationToken ct)
    {
        var there = await db.Items.Where(i => i.LibraryId == feed.LibraryId && (i.SeriesId == feed.SeriesId || i.Series!.FolderPath == feed.Folder)).Select(i => new { i.Id, i.SeriesId, i.Path, i.Title, i.FileName, i.PublishedAt, i.Duration, i.ProviderIds }).ToListAsync(ct);
        if (there.Count == 0) return 0;
        if (feed.SeriesId == null || there.All(i => i.SeriesId != feed.SeriesId)) feed.SeriesId = there[0].SeriesId;
        if (db.PodcastEpisodes.Local.Count(e => e.FeedId == feed.Id) == 0) await db.PodcastEpisodes.Where(e => e.FeedId == feed.Id).LoadAsync(ct);
        var all = db.PodcastEpisodes.Local.Where(e => e.FeedId == feed.Id && db.Entry(e).State != EntityState.Deleted).ToList();
        var ids = there.Select(i => i.Id).ToHashSet();
        var taken = all.Where(e => e.ItemId != null && ids.Contains(e.ItemId.Value)).Select(e => e.ItemId!.Value).ToHashSet(); var paths = all.Where(e => e.Path != null).Select(e => e.Path!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var loose = there.Where(i => !taken.Contains(i.Id) && !paths.Contains(i.Path)).ToList();
        var open = all.Where(e => e.State != EpisodeState.Downloaded).ToList();
        if (loose.Count == 0 || open.Count == 0) return 0;
        var files = loose.Select(i =>
        {
            var (day, name) = NameParser.SplitDate(Path.GetFileNameWithoutExtension(i.FileName));
            return new EpisodeText.Side(new[] { i.Title, name }.OfType<string>().Where(n => NameParser.Normalize(n) != NameParser.Normalize(feed.Title)).Distinct().Select(n => EpisodeText.Read(n, feed.Title)).ToArray(), day ?? i.PublishedAt, i.Duration, MetadataService.ParseIds(i.ProviderIds).GetValueOrDefault("guid"));
        }).ToList();
        var pairs = EpisodeText.Pair(files, open.Select(e => Side(e, feed.Title)).ToList(), Sure, ct);
        foreach (var (f, n) in pairs) (open[n].State, open[n].Path, open[n].ItemId, open[n].Mine, open[n].Error) = (EpisodeState.Downloaded, loose[f].Path, loose[f].Id, false, null);
        return pairs.Count;
    }

    /// <summary>
    /// A show that is already in the library continues with this subscription: new episodes go in its folder, and those that were downloaded elsewhere
    /// join them. An episode that is in both places keeps the file of the library; the other copy stays where it is, and is counted.
    /// </summary>
    public async Task<(string? Error, int Moved, int Doubles, string? Left)> AttachAsync(int feedId, int seriesId, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var feed = await db.PodcastFeeds.FirstOrDefaultAsync(f => f.Id == feedId, ct);
        var s = await db.Series.AsNoTracking().FirstOrDefaultAsync(x => x.Id == seriesId && x.Library!.Kind == LibraryKind.Podcast, ct);
        if (feed == null || s == null) return ("Podcast introuvable.", 0, 0, null);
        if (await db.PodcastFeeds.AnyAsync(f => f.Id != feedId && f.SeriesId == seriesId, ct)) return ("Ce podcast suit déjà un autre abonnement.", 0, 0, null);
        if (!await PodcastEndpoints.CanWriteAsync(s.FolderPath, ct)) return ("Le serveur n'a pas le droit d'écrire dans ce dossier.", 0, 0, null);
        var (from, before) = (feed.Folder, feed.LibraryId);
        await db.PodcastEpisodes.Where(e => e.FeedId == feed.Id).LoadAsync(ct);
        var came = db.PodcastEpisodes.Local.Where(e => e.State == EpisodeState.Downloaded && e.Mine && e.Path != null).ToList();
        var was = came.ToDictionary(e => e.Id, e => e.Path!); var items = came.Where(e => e.ItemId != null).ToDictionary(e => e.Id, e => e.ItemId!.Value); var old = feed.SeriesId;
        // Looked at as if they were not here, to see which of them the library has.
        foreach (var e in came) (e.State, e.Path, e.ItemId) = (EpisodeState.Listed, null, null);
        (feed.Folder, feed.LibraryId, feed.SeriesId) = (s.FolderPath, s.LibraryId, s.Id);
        await MatchAsync(db, feed, ct);
        int moved = 0, doubles = 0;
        foreach (var e in came)
        {
            var path = was[e.Id];
            if (e.State == EpisodeState.Downloaded && !string.Equals(e.Path, path, StringComparison.OrdinalIgnoreCase)) { doubles++; continue; }
            (e.State, e.Path, e.Mine) = (EpisodeState.Downloaded, path, true);
            if (!File.Exists(path) || string.Equals(Path.GetDirectoryName(path), feed.Folder, StringComparison.OrdinalIgnoreCase)) continue;
            var to = Path.Combine(feed.Folder, Path.GetFileName(path));
            try { File.Move(path, to); e.Path = to; moved++; if (items.TryGetValue(e.Id, out var item)) await ForgetAsync(db, $"i{item}", ct); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.LogWarning(ex, "Cannot move {Path}", path); }
        }
        // Written again next to the files, where they are now.
        if (old is { } empty && empty != seriesId && doubles == 0) await ForgetAsync(db, $"s{empty}", ct);
        await db.SaveChangesAsync(ct);
        string? left = null;
        try { if (Directory.Exists(from) && !string.Equals(from, feed.Folder, StringComparison.OrdinalIgnoreCase)) { if (Directory.EnumerateFileSystemEntries(from).Any()) left = from; else Directory.Delete(from); } }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { left = from; }
        if (moved > 0) { scans.Enqueue(feed.LibraryId, false); if (before != feed.LibraryId) scans.Enqueue(before, false); }
        Name(seriesId); Wake();
        return (null, moved, doubles, doubles > 0 ? left : null);
    }

    /// <summary>The page of this show follows the feed it is subscribed to, as soon as there is time.</summary>
    public void Name(int seriesId) { _shows.Enqueue(seriesId); Wake(); }
    private async Task NameShowAsync(int seriesId, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.PodcastFeeds.AsNoTracking().FirstOrDefaultAsync(f => f.SeriesId == seriesId, ct) is not { } feed) return;
        await metadata.FollowFeedAsync(seriesId, feed.Url, feed.Title, ct);
    }

    /// <summary>The server no longer follows a show. Its episodes stay, unless those that came from here are to go too.</summary>
    public async Task<(bool Found, int Left)> LeaveAsync(int feedId, bool files, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.PodcastFeeds.FirstOrDefaultAsync(f => f.Id == feedId, ct) is not { } feed) return (false, 0);
        var left = 0;
        foreach (var id in await db.PodcastEpisodes.Where(e => e.FeedId == feedId && e.State == EpisodeState.Waiting).Select(e => e.Id).ToListAsync(ct)) if (_stops.TryGetValue(id, out var s)) s.Cancel();
        if (files)
        {
            var gone = new HashSet<int>();
            foreach (var e in await db.PodcastEpisodes.Where(e => e.FeedId == feedId && e.State == EpisodeState.Downloaded && e.Mine).ToListAsync(ct)) { var item = e.ItemId; await DeleteAsync(db, e, ct); if (e.State == EpisodeState.Downloaded) left++; else if (item != null) gone.Add(item.Value); }
            // Nothing else in the show: its own page and its folder go too.
            if (feed.SeriesId is { } show && !await db.Items.AnyAsync(i => i.SeriesId == show && !gone.Contains(i.Id), ct))
            {
                await ForgetAsync(db, $"s{show}", ct);
                try { if (Directory.Exists(feed.Folder) && !Directory.EnumerateFileSystemEntries(feed.Folder).Any()) Directory.Delete(feed.Folder); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.LogInformation("{Folder} stays: {Message}", feed.Folder, ex.Message); }
            }
            await db.SaveChangesAsync(ct);
            scans.Enqueue(feed.LibraryId, false);
        }
        await db.PodcastFeeds.Where(f => f.Id == feedId).ExecuteDeleteAsync(ct);
        return (true, left);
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
            Background.Desk.Did(Background.Desk.Podcasts); e.Path = done; e.Size = new FileInfo(done).Length; e.State = EpisodeState.Downloaded; e.Mine = true; e.Error = null; e.ItemId = null; e.DownloadedAt = DateTime.UtcNow;
            log.LogInformation("Podcast episode {Title} ({Feed}) downloaded", e.Title, feed.Title);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { e.State = EpisodeState.Listed; e.Error = null; }
        catch (FeedException ex)
        {
            log.LogInformation("Podcast episode {Title} ({Feed}): {Message}", e.Title, feed.Title, ex.Message);
            e.Error = ex.Message;
            // Three goes, each after the others that wait.
            if (++e.Tries >= 3) { e.State = EpisodeState.Failed; Background.Desk.Fail(Background.Desk.Podcasts, $"{feed.Title} · {e.Title}", ex.Message); }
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
            await DeleteAsync(db, e, ct);
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task DeleteAsync(AppDb db, PodcastEpisode e, CancellationToken ct)
    {
        try { if (e.Path != null && File.Exists(e.Path)) File.Delete(e.Path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.LogWarning(ex, "Cannot delete {Path}", e.Path); return; }
        if (e.ItemId is { } item) await ForgetAsync(db, $"i{item}", ct);
        e.State = EpisodeState.Removed; e.Path = null; e.ItemId = null; e.Mine = false;
    }

    /// <summary>What was written next to an episode, or for a show, goes with it.</summary>
    private static async Task ForgetAsync(AppDb db, string owner, CancellationToken ct)
    {
        if (await db.BesideNotes.FindAsync([owner], ct) is not { } note) return;
        BesideService.Remove(note.Files.Split('\n'));
        db.BesideNotes.Remove(note);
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
                case "delete" when e.State == EpisodeState.Downloaded && e.Mine: await DeleteAsync(db, e, ct); scans.Enqueue(feed.LibraryId, false); break;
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
