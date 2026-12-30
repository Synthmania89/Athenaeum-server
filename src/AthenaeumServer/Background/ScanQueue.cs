using System.Collections.Concurrent;
using System.Threading.Channels;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Background;

/// <summary>Scan requests, one library at a time, duplicates collapsed.</summary>
public class ScanQueue
{
    private readonly Channel<(int Id, bool Force)> _channel = Channel.CreateUnbounded<(int, bool)>();
    private readonly ConcurrentDictionary<int, bool> _pending = new();
    private readonly Lock _round = new();
    /// <summary>The libraries asked for since the last time that nothing was left to scan, in their order; and those that are done.</summary>
    private readonly List<int> _asked = [], _done = [];
    private bool _all;

    public void Enqueue(int libraryId, bool force)
    {
        if (_pending.TryGetValue(libraryId, out var f) && (f || !force)) return;
        _pending[libraryId] = force;
        lock (_round) { _done.Remove(libraryId); if (!_asked.Contains(libraryId)) _asked.Add(libraryId); }
        _channel.Writer.TryWrite((libraryId, force));
    }
    /// <summary>All of the libraries, one after the other: it is one scan for whoever looks at it.</summary>
    public void EnqueueAll(IEnumerable<int> libraries, bool force)
    {
        lock (_round) _all = true;
        foreach (var id in libraries) Enqueue(id, force);
    }

    public int[] Pending() { lock (_round) return [.. _asked.Where(_pending.ContainsKey)]; }

    /// <summary>One is finished. The round is over when nothing waits.</summary>
    public void Finished(int libraryId)
    {
        lock (_round)
        {
            if (!_done.Contains(libraryId)) _done.Add(libraryId);
            if (_pending.IsEmpty) { _asked.Clear(); _done.Clear(); _all = false; }
        }
    }
    public object Round() { lock (_round) return new { all = _all, asked = _asked.ToArray(), done = _done.ToArray() }; }

    public async IAsyncEnumerable<(int Id, bool Force)> ReadAllAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var req in _channel.Reader.ReadAllAsync(ct))
        {
            if (!_pending.TryRemove(req.Id, out var force)) continue;
            yield return (req.Id, force || req.Force);
        }
    }
}

/// <summary>Runs queued scans, schedules periodic scans, watches folders, and trims the page cache.</summary>
public class ScanWorker(ScanQueue queue, LibraryScanner scanner, IDbContextFactory<AppDb> dbf, SettingsService settings, UserService users,
    ArchiveService archives, Metadata.MetadataService metadata, Metadata.CatalogService catalog, Plugins.NoticeHost news, ScanStatus status, ILogger<ScanWorker> log) : BackgroundService
{
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly ConcurrentDictionary<int, Timer> _debounce = new();
    private readonly ConcurrentDictionary<int, DateTime> _ran = new();

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        _ = Task.Run(() => ScheduleLoop(ct), ct);
        SetupWatchers();
        await SagaPagesOnceAsync(ct);
        await FoldersOnceAsync(ct);
        await foreach (var (id, force) in queue.ReadAllAsync(ct))
        {
            await Desk.TurnAsync(Desk.Scan, ct);
            try
            {
                // The first scan of a library is no news: it is all of it.
                var began = DateTime.UtcNow; var before = users.Libraries().Find(l => l.Id == id);
                await scanner.ScanAsync(id, force, ct); Desk.Did(Desk.Scan);
                if (before?.LastScanAt != null) await news.ScannedAsync(id, before.Name, began, status.LastResults.GetValueOrDefault(id)?.Errors ?? 0, ct);
                _ran[id] = DateTime.UtcNow;
                users.Invalidate();
                // Authors have their shelves as soon as their books are there.
                catalog.Nudge();
                if (settings.GetBool("metadata.autoAfterScan"))
                {
                    await using var db = await dbf.CreateDbContextAsync(ct);
                    if (await db.Libraries.AnyAsync(l => l.Id == id && l.FetchMetadata, ct)) metadata.Enqueue(id);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogError(ex, "Scan of library {Id} failed", id); Desk.Fail(Desk.Scan, users.Libraries().Find(l => l.Id == id)?.Name ?? $"#{id}", ex.Message, id); }
            finally { queue.Finished(id); }
        }
    }

    /// <summary>2.7.1: the books of a saga that are each in their own folder have a page together. Once, for what was here before.</summary>
    private async Task SagaPagesOnceAsync(CancellationToken ct)
    {
        try
        {
            await using var db = await dbf.CreateDbContextAsync(ct);
            if (await db.Settings.FindAsync(["upgrade.sagaPages"], ct) != null) return;
            db.Settings.Add(new Setting { Key = "upgrade.sagaPages", Value = "2.7.1" });
            await db.SaveChangesAsync(ct);
            // "Dune Chronicles [07] - Hunters of Dune" is "Hunters of Dune", its seventh; and "Chapterhouse: Dune" had lost its end: its file is read again.
            db.Settling = true; var again = new HashSet<int>();
            foreach (var i in await db.Items.Where(i => !i.Custom && i.Saga != null && i.Title != null && (i.Series!.Library!.Kind == LibraryKind.Book || i.Series.Library.Kind == LibraryKind.Audiobook)).ToListAsync(ct))
            {
                Titles.Tidy(i);
                if (Metadata.MetadataService.SagaKey(i.Saga) is { Length: > 1 } key && !key.Contains(' ') && NameParser.Normalize(i.Title) is var title && title != key && !$" {title} ".Contains($" {key} ") && NameParser.Normalize(i.FileName).Contains($"{title} {key} ")) { i.Signature = ""; again.Add(i.LibraryId); }
            }
            await db.SaveChangesAsync(ct);
            foreach (var id in await db.Libraries.Where(l => l.Kind == LibraryKind.Book || l.Kind == LibraryKind.Audiobook).Select(l => l.Id).ToListAsync(ct)) await metadata.ShelveAsync(id, null, ct);
            foreach (var id in again) queue.Enqueue(id, false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "The pages of the sagas could not be made"); }
    }

    /// <summary>3.0: a server that was updated reads its folders at once, rather than at the next scan: authors, collections and books that stand alone are there at the first visit.</summary>
    private async Task FoldersOnceAsync(CancellationToken ct)
    {
        try
        {
            await using var db = await dbf.CreateDbContextAsync(ct);
            var done = ((await db.Settings.AsNoTracking().FirstOrDefaultAsync(x => x.Key == "folders.arranged", ct))?.Value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
            var left = (await db.Libraries.AsNoTracking().Where(l => l.Kind != LibraryKind.Podcast && l.LastScanAt != null).OrderBy(l => l.SortOrder).Select(l => l.Id).ToListAsync(ct)).Where(id => !done.Contains(id.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToList();
            foreach (var id in left) queue.Enqueue(id, false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "The folders could not be read again"); }
    }

    private async Task ScheduleLoop(CancellationToken ct)
    {
        // First pass shortly after start, then every N hours.
        await Task.Delay(TimeSpan.FromSeconds(20), ct);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var db = await dbf.CreateDbContextAsync(ct);
                var interval = TimeSpan.FromHours(Math.Max(1, settings.GetInt("scan.intervalHours")));
                foreach (var lib in await db.Libraries.AsNoTracking().ToListAsync(ct))
                    if (Rules.Of(lib).Due(lib.LastScanAt, interval, DateTime.UtcNow)) queue.Enqueue(lib.Id, false);
                OtherBooks.Trim(); archives.TrimPageCache((long)settings.GetInt("cache.pagesMaxGb") * 1024 * 1024 * 1024);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "Scheduler pass failed"); }
            await Task.Delay(TimeSpan.FromMinutes(10), ct);
        }
    }

    /// <summary>One minute after the last change, but ten minutes after the last scan: a folder where something is always being written would never leave the disk alone.</summary>
    private TimeSpan Soon(int id)
    {
        var calm = TimeSpan.FromSeconds(60);
        var rest = _ran.TryGetValue(id, out var last) ? last + TimeSpan.FromMinutes(10) - DateTime.UtcNow : TimeSpan.Zero;
        return rest > calm ? rest : calm;
    }

    /// <summary>A change in a library folder triggers a quick rescan of that library.</summary>
    public void SetupWatchers()
    {
        foreach (var w in _watchers) w.Dispose();
        _watchers.Clear();
        if (!settings.GetBool("scan.watchFolders")) return;
        using var db = dbf.CreateDbContext();
        foreach (var lib in db.Libraries.AsNoTracking().ToList())
        foreach (var path in lib.PathList.Where(Directory.Exists))
        {
            try
            {
                var w = new FileSystemWatcher(path) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite, InternalBufferSize = 64 * 1024 };
                var id = lib.Id;
                void Changed(object? _, FileSystemEventArgs e)
                {
                    // What the server writes there itself is no news.
                    if (Beside.Is(e.FullPath)) return;
                    _debounce.AddOrUpdate(id,
                        _ => new Timer(_ => queue.Enqueue(id, false), null, Soon(id), Timeout.InfiniteTimeSpan),
                        (_, t) => { t.Change(Soon(id), Timeout.InfiniteTimeSpan); return t; });
                }
                w.Created += Changed; w.Deleted += Changed; w.Changed += Changed; w.Renamed += Changed;
                w.EnableRaisingEvents = true;
                _watchers.Add(w);
            }
            catch (Exception ex) { log.LogWarning(ex, "Cannot watch {Path}", path); }
        }
    }

    public override void Dispose()
    {
        foreach (var w in _watchers) w.Dispose();
        foreach (var t in _debounce.Values) t.Dispose();
        base.Dispose();
    }
}
