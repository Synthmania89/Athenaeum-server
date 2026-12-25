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

    public void Enqueue(int libraryId, bool force)
    {
        if (_pending.TryGetValue(libraryId, out var f) && (f || !force)) return;
        _pending[libraryId] = force;
        _channel.Writer.TryWrite((libraryId, force));
    }

    public int[] Pending() => _pending.Keys.ToArray();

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
    ArchiveService archives, Metadata.MetadataService metadata, ILogger<ScanWorker> log) : BackgroundService
{
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly ConcurrentDictionary<int, Timer> _debounce = new();
    private readonly ConcurrentDictionary<int, DateTime> _ran = new();

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        _ = Task.Run(() => ScheduleLoop(ct), ct);
        SetupWatchers();
        await foreach (var (id, force) in queue.ReadAllAsync(ct))
        {
            try
            {
                await scanner.ScanAsync(id, force, ct);
                _ran[id] = DateTime.UtcNow;
                users.Invalidate();
                if (settings.GetBool("metadata.autoAfterScan"))
                {
                    await using var db = await dbf.CreateDbContextAsync(ct);
                    if (await db.Libraries.AnyAsync(l => l.Id == id && l.FetchMetadata, ct)) metadata.Enqueue(id);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogError(ex, "Scan of library {Id} failed", id); }
        }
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
                    if (lib.LastScanAt == null || DateTime.UtcNow - lib.LastScanAt > interval) queue.Enqueue(lib.Id, false);
                archives.TrimPageCache((long)settings.GetInt("cache.pagesMaxGb") * 1024 * 1024 * 1024);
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
