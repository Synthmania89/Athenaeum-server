using AthenaeumServer.Auth;
using AthenaeumServer.Background;
using AthenaeumServer.Data;
using AthenaeumServer.Hosting;
using AthenaeumServer.Metadata;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Api;

/// <summary>
/// What the administration sees of the life of the server: its pulse, what it sends, how many people come, and how its libraries are. Only totals: who
/// reads what is written nowhere here, and no address either.
/// </summary>
public static class ObservatoryEndpoints
{
    private static readonly Dictionary<string, (TimeSpan Back, TimeSpan Step)> Ranges = new()
    {
        ["day"] = (TimeSpan.FromHours(24), TimeSpan.FromHours(1)), ["week"] = (TimeSpan.FromDays(7), TimeSpan.FromHours(6)),
        ["month"] = (TimeSpan.FromDays(30), TimeSpan.FromDays(1)), ["year"] = (TimeSpan.FromDays(364), TimeSpan.FromDays(7)),
    };
    private static (DateTime At, long Bytes, long Files)? _cache;
    private static readonly SemaphoreSlim Measuring = new(1, 1);

    public static void MapObservatory(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin/observatory").RequireAuthorization("admin"); var o = app.ServiceProvider.GetRequiredService<AppOptions>();

        // What moves: asked every few seconds by the page that is open.
        admin.MapGet("/now", (Traffic traffic, Vitals vitals) =>
        {
            var (requests, bytes) = traffic.LastMinute(); var (cpu, memory) = vitals.Last();
            return new { requests, bytes, cpu, memory, open = traffic.Now, startedAt = SystemAdmin.StartedAt, cores = Environment.ProcessorCount, machine = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes };
        });

        // `zone`: the minutes between the clock of whoever looks and UTC, so that a day is one of their days.
        admin.MapGet("/", async (AppDb db, Traffic traffic, CancellationToken ct, string range = "day", int zone = 0) =>
        {
            var (back, step) = Ranges.GetValueOrDefault(range, Ranges["day"]); var shift = TimeSpan.FromMinutes(Math.Clamp(zone, -840, 840));
            await traffic.WriteAsync(ct);
            DateTime Of(DateTime t) { var local = t + shift; return new DateTime(local.Ticks - local.Ticks % step.Ticks, DateTimeKind.Utc) - shift; }
            var first = Of(DateTime.UtcNow - back + step); var count = (int)Math.Round((Of(DateTime.UtcNow) - first) / step) + 1;
            var rows = await db.HourTotals.AsNoTracking().Where(h => h.Hour >= first.AddHours(-1)).ToListAsync(ct);
            // The time before, for "more than last week".
            var earlier = await db.HourTotals.AsNoTracking().Where(h => h.Hour >= first - back && h.Hour < first).GroupBy(h => h.Name).Select(g => new { g.Key, n = g.Sum(h => h.Count), bytes = g.Sum(h => h.Bytes) }).ToListAsync(ct);
            var names = rows.Select(r => r.Name).Distinct().Where(n => !n.StartsWith("country.", StringComparison.Ordinal)).ToList();
            var most = new HashSet<string> { "people", "people.day" };
            var series = names.ToDictionary(n => n, n =>
            {
                var c = new long[count]; var b = new long[count]; var ms = new long[count];
                foreach (var r in rows.Where(r => r.Name == n))
                {
                    var i = (int)Math.Floor((r.Hour - first) / step); if (i < 0 || i >= count) continue;
                    c[i] = most.Contains(n) ? Math.Max(c[i], r.Count) : c[i] + r.Count; b[i] += r.Bytes; ms[i] += r.Ms;
                }
                return new { count = c, bytes = b, ms };
            });
            // At what hour of the day, and on which day of the week: one square for each.
            var week = new long[7 * 24];
            foreach (var r in rows.Where(r => r.Name.StartsWith("kind.", StringComparison.Ordinal))) { var local = r.Hour + shift; week[((int)local.DayOfWeek + 6) % 7 * 24 + local.Hour] += r.Count; }
            return new
            {
                range, step = step.TotalHours, at = Enumerable.Range(0, count).Select(i => first + step * i), series, week,
                before = earlier.ToDictionary(e => e.Key, e => new { count = e.n, e.bytes }),
                countries = rows.Where(r => r.Name.StartsWith("country.", StringComparison.Ordinal)).GroupBy(r => r.Name[8..]).Select(g => new { code = g.Key, n = g.Sum(x => x.Count) }).OrderByDescending(x => x.n).Take(40),
            };
        });

        // What changes slowly: the disks, the weight of things, the sources, the accounts, the libraries.
        admin.MapGet("/state", async (AppDb db, AccountCheck accounts, Scanning.ScanStatus scan, CancellationToken ct, bool measure = false) =>
        {
            var month = DateTime.UtcNow.AddDays(-30);
            var people = await db.Users.AsNoTracking().Select(u => new { u.Id, u.Username, u.LastSeenAt, u.FirstSeenAt, u.Disabled, u.PasswordHash, u.Role, u.AvatarUrl }).ToListAsync(ct);
            var locked = people.Count == 0 ? [] : (await db.Users.AsNoTracking().ToListAsync(ct)).Where(u => accounts.LockedUntil(u) != null).Select(u => u.Id).ToHashSet();
            // Portal accounts that never came do not exist here; a local one that was made and never used does.
            object Line(int id, string name, string? picture, string why) => new { id, name, avatar = Media.Owls.Of(picture, name), why };
            var asking = people.Where(p => locked.Contains(p.Id)).Select(p => Line(p.Id, p.Username, p.AvatarUrl, "locked"))
                .Concat(people.Where(p => p.PasswordHash != null && !p.Disabled && (p.LastSeenAt - p.FirstSeenAt).TotalMinutes < 1 && p.FirstSeenAt < DateTime.UtcNow.AddDays(-2)).Select(p => Line(p.Id, p.Username, p.AvatarUrl, "never")));
            var last = await db.ScanRuns.AsNoTracking().OrderByDescending(r => r.At).Take(400).ToListAsync(ct);
            var use = ResponseCache.Current?.Use.ToArray() ?? []; var (answers, bytes) = ResponseCache.Current?.Size() ?? default;
            return new
            {
                disks = Disks([("data", o.DataDir), ("metadata", o.MetadataRoot), ("cache", o.CacheRoot)], await db.Libraries.AsNoTracking().OrderBy(l => l.SortOrder).ToListAsync(ct)),
                database = Weigh(o.DbPath) + Weigh(o.DbPath + "-wal"), cache = await CacheAsync(o, measure, ct),
                accounts = new { all = people.Count, active = people.Count(p => p.LastSeenAt >= month && !p.Disabled), local = people.Count(p => p.PasswordHash != null), portal = people.Count(p => p.PasswordHash == null), disabled = people.Count(p => p.Disabled), admins = people.Count(p => p.Role == "admin"), asking },
                sources = new
                {
                    answers, bytes, saved = use.Sum(u => (long)u.Value.Kept), asked = use.Sum(u => (long)u.Value.Asked),
                    broken = use.Where(u => u.Value.ErrorAt is { } e && e > DateTime.UtcNow.AddDays(-1) && (u.Value.LastAt == null || e >= u.Value.LastAt.Value.AddSeconds(-90))).Select(u => new { key = u.Key, error = u.Value.LastError, at = u.Value.ErrorAt }),
                },
                scans = last.GroupBy(r => r.LibraryId).Select(g => new { library = g.Key, at = g.First().At, seconds = g.First().Seconds, errors = g.First().Errors, added = g.Where(r => r.At >= month).Sum(r => r.Added), removed = g.Where(r => r.At >= month).Sum(r => r.Removed) }),
                errors = scan.RecentErrors.Take(8),
            };
        });
    }

    private static long Weigh(string file) { try { return new FileInfo(file) is { Exists: true } f ? f.Length : 0; } catch (IOException) { return 0; } }

    /// <summary>Each disk once, with what the server keeps on it. A share on the network that does not answer is passed over.</summary>
    private static List<object> Disks((string Use, string Path)[] own, List<Library> libraries)
    {
        var found = new Dictionary<string, (long Free, long Total, List<string> Uses, List<string> Libraries)>(StringComparer.OrdinalIgnoreCase);
        (string, long, long)? At(string path)
        {
            try
            {
                var full = Path.GetFullPath(path);
                var drive = OperatingSystem.IsWindows() ? new DriveInfo(Path.GetPathRoot(full)!) : DriveInfo.GetDrives().Where(d => d.IsReady && (full + "/").StartsWith(d.RootDirectory.FullName.TrimEnd('/') + "/", StringComparison.Ordinal)).OrderByDescending(d => d.RootDirectory.FullName.Length).FirstOrDefault();
                return drive is { IsReady: true } ? (drive.Name, drive.AvailableFreeSpace, drive.TotalSize) : null;
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or NotSupportedException) { return null; }
        }
        void Add(string path, string? use, string? library)
        {
            if (At(path) is not var (name, free, total)) return;
            if (!found.TryGetValue(name, out var d)) found[name] = d = (free, total, [], []);
            if (use != null && !d.Uses.Contains(use)) d.Uses.Add(use);
            if (library != null && !d.Libraries.Contains(library)) d.Libraries.Add(library);
        }
        foreach (var (use, path) in own) Add(path, use, null);
        foreach (var l in libraries) foreach (var p in l.PathList) Add(p, null, l.Name);
        return [.. found.Select(d => (object)new { name = d.Key, free = d.Value.Free, total = d.Value.Total, uses = d.Value.Uses, libraries = d.Value.Libraries })];
    }

    /// <summary>The weight of the cache: looked at once an hour at most, as there may be a hundred thousand files.</summary>
    private static async Task<object?> CacheAsync(AppOptions o, bool again, CancellationToken ct)
    {
        if ((_cache == null || again || DateTime.UtcNow - _cache.Value.At > TimeSpan.FromHours(1)) && await Measuring.WaitAsync(0, ct))
            _ = Task.Run(() =>
            {
                try
                {
                    long bytes = 0, files = 0;
                    if (Directory.Exists(o.CacheRoot)) foreach (var f in new DirectoryInfo(o.CacheRoot).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })) { bytes += f.Length; files++; }
                    _cache = (DateTime.UtcNow, bytes, files);
                }
                catch (IOException) { _cache = (DateTime.UtcNow, 0, 0); }
                finally { Measuring.Release(); }
            }, CancellationToken.None);
        return _cache is { } c ? new { c.Bytes, c.Files, c.At } : null;
    }
}
