using Athenaeum.Plugins;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Plugins;

/// <summary>The folders of plugins beside the books (<see cref="IFolderHost"/>).</summary>
public class FolderHost : IFolderHost
{
    private readonly IDbContextFactory<AppDb> dbf; private readonly ILogger<FolderHost> log;
    public FolderHost(IDbContextFactory<AppDb> dbf, LibraryScanner scanner, ILogger<FolderHost> log) { (this.dbf, this.log) = (dbf, log); scanner.Settled += Tell; }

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
                var at = i.Format == ItemFormat.ImageFolder || i.Format == ItemFormat.Audio && !Media.AudioProbe.AudioExtensions.Contains(Path.GetExtension(i.Path)) ? Slim(i.Path) : Path.GetDirectoryName(i.Path);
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

    public async Task<string?> KeepAsync(int seriesId, string folder, string file, ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        // Never a book, nor what the server itself writes there.
        if (!Good(folder) || !Good(file) || folder.StartsWith('.') || file.StartsWith('.') || Path.GetExtension(file) is not { Length: > 1 } ext || LibraryScanner.BookExtensions.Contains(ext) || Media.AudioProbe.AudioExtensions.Contains(ext) || Beside.Is(file)) return null;
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.Series.AsNoTracking().Include(s => s.Library).FirstOrDefaultAsync(s => s.Id == seriesId, ct) is not { FolderPath.Length: > 0, Library: { KeepBeside: true } lib } s) return null;
        var home = Slim(s.FolderPath); if (!lib.PathList.Any(r => Under(home, r)) || !Directory.Exists(home)) return null;
        try
        {
            var into = Path.Combine(home, folder); Directory.CreateDirectory(into); var path = Path.Combine(into, file); var part = path + ".part";
            await File.WriteAllBytesAsync(part, content, ct); File.Move(part, path, true);
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log.LogWarning("{File} could not be written beside {Series}: {Why}", file, s.Name, e.Message); return null; }
    }
}
