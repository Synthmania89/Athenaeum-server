using Athenaeum.Plugins;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Plugins;

/// <summary>The folders of plugins beside the books (<see cref="IFolderHost"/>).</summary>
public class FolderHost : IFolderHost
{
    private readonly IDbContextFactory<AppDb> dbf; private readonly ILogger<FolderHost> log; private readonly Media.ImageService images;
    public FolderHost(IDbContextFactory<AppDb> dbf, LibraryScanner scanner, Media.ImageService images, ILogger<FolderHost> log) { (this.dbf, this.images, this.log) = (dbf, images, log); scanner.Settled += Tell; }

    public event Action? Changed;
    private void Tell()
    {
        foreach (var one in Changed?.GetInvocationList() ?? [])
            try { ((Action)one)(); } catch (Exception e) { log.LogWarning(e, "A plugin that looks after folders failed"); }
    }

    private static bool Good(string name) => name.Length is > 0 and <= 120 && name.Trim(' ', '.') == name && name.IndexOfAny([.. Path.GetInvalidFileNameChars(), '/', '\\', ':', '*', '?', '"', '<', '>', '|']) < 0;
    private static string Slim(string path) => Path.TrimEndingDirectorySeparator(path);
    private static bool Under(string path, string folder) => path.StartsWith(Slim(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    public async Task<IReadOnlyList<HostFolder>> FindAsync(string name, CancellationToken ct)
    {
        if (!Good(name)) return [];
        await using var db = await dbf.CreateDbContextAsync(ct); var answer = new List<HostFolder>();
        foreach (var lib in await db.Libraries.AsNoTracking().Where(l => l.Kind != LibraryKind.Podcast).ToListAsync(ct))
        {
            var roots = lib.PathList.Where(Directory.Exists).Select(Slim).ToList(); if (roots.Count == 0) continue;
            var series = (await db.Series.AsNoTracking().Where(s => s.LibraryId == lib.Id && s.FolderPath != "").Select(s => new { s.Id, s.FolderPath }).ToListAsync(ct)).Select(s => (s.Id, Path: Slim(s.FolderPath))).ToList();
            // The folder of each series, and those above it, up to that of the library and not that one.
            var places = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase); var own = series.Select(s => s.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var s in series)
                for (var p = s.Path; p != null && roots.Any(r => Under(p, r)); p = Path.GetDirectoryName(p)) { if (!places.TryGetValue(p, out var list)) places[p] = list = []; list.Add(s.Id); }
            // A book that has a folder of its own inside that of the series.
            var folders = new Dictionary<string, (int Series, List<int> Items)>(StringComparer.OrdinalIgnoreCase); var homes = series.ToDictionary(s => s.Id, s => s.Path);
            foreach (var i in await db.Items.AsNoTracking().Where(i => i.LibraryId == lib.Id).Select(i => new { i.Id, i.SeriesId, i.Path, i.Format }).ToListAsync(ct))
            {
                if (!homes.TryGetValue(i.SeriesId, out var home)) continue;
                var at = OwnFolder(i.Path, i.Format);
                if (at == null || !Under(at, home) || places.ContainsKey(at)) continue;
                if (!folders.TryGetValue(at, out var f)) folders[at] = f = (i.SeriesId, []); f.Items.Add(i.Id);
            }
            foreach (var (at, f) in folders)
            {
                ct.ThrowIfCancellationRequested();
                var path = Path.Combine(at, name); if (Directory.Exists(path)) answer.Add(new(path, lib.Id, Path.GetFileName(at), [f.Series]) { Items = f.Items });
            }
            foreach (var (at, ids) in places)
            {
                ct.ThrowIfCancellationRequested();
                var path = Path.Combine(at, name);
                if (Directory.Exists(path)) answer.Add(new(path, lib.Id, Path.GetFileName(at), ids) { Shared = !own.Contains(at) });
            }
        }
        return answer;
    }

    public byte[]? Smaller(byte[] picture, int width) { try { return images.Resize(picture, Math.Clamp(width, 40, 4000), 84)?.Data; } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return null; } }

    public Task<string?> KeepAsync(int seriesId, string folder, string file, ReadOnlyMemory<byte> content, CancellationToken ct) => WriteAsync(seriesId, null, folder, file, content, ct);
    public async Task<string?> KeepForAsync(int itemId, string folder, string file, ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.Items.AsNoTracking().Include(i => i.Series).FirstOrDefaultAsync(i => i.Id == itemId, ct) is not { } i) return null;
        var at = OwnFolder(i.Path, i.Format);
        // A folder that other books are in too is not that of this one.
        var alone = at != null && i.Series!.FolderPath.Length > 0 && Under(at, i.Series.FolderPath) && !(await db.Items.AsNoTracking().Where(x => x.SeriesId == i.SeriesId && x.Id != i.Id).Select(x => new { x.Path, x.Format }).ToListAsync(ct)).Any(x => OwnFolder(x.Path, x.Format) is { } o && (o.Equals(at, StringComparison.OrdinalIgnoreCase) || Under(o, at)));
        return await WriteAsync(i.SeriesId, alone ? at : null, folder, file, content, ct);
    }
    private static string? OwnFolder(string path, ItemFormat format) => format == ItemFormat.ImageFolder || format == ItemFormat.Audio && !Media.AudioProbe.AudioExtensions.Contains(Path.GetExtension(path)) ? Slim(path) : Path.GetDirectoryName(path);

    private async Task<string?> WriteAsync(int seriesId, string? own, string folder, string file, ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        // Never a book, nor what the server itself writes there.
        var parts = folder.Split('/'); if (parts.Length > 2 || parts.Any(p => !Good(p) || p.StartsWith('.'))) return null;
        if (!Good(file) || file.StartsWith('.') || Path.GetExtension(file) is not { Length: > 1 } ext || LibraryScanner.BookExtensions.Contains(ext) || Media.AudioProbe.AudioExtensions.Contains(ext) || Beside.Is(file)) return null;
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.Series.AsNoTracking().Include(s => s.Library).FirstOrDefaultAsync(s => s.Id == seriesId, ct) is not { FolderPath.Length: > 0, Library: { KeepBeside: true } lib } s) return null;
        var home = own ?? Slim(s.FolderPath); if (!lib.PathList.Any(r => Under(home, r)) || !Directory.Exists(home)) return null;
        try
        {
            var into = Path.Combine([home, .. parts]); Directory.CreateDirectory(into); var path = Path.Combine(into, file); var part = path + ".part";
            await File.WriteAllBytesAsync(part, content, ct); File.Move(part, path, true);
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log.LogWarning("{File} could not be written beside {Series}: {Why}", file, s.Name, e.Message); return null; }
    }
}
