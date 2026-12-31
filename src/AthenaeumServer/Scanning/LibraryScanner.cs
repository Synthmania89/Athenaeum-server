using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.RegularExpressions;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Scanning;

/// <summary>One thing the scanner found on disk, before it is read.</summary>
public record Candidate(string Path, ItemFormat Format, string GroupKey, string SeriesName, string SeriesFolder,
    string Signature, long Size, List<string> AudioFiles, ParsedName? RootParse)
{
    /// <summary>The folder of the collection, or of the author, that its series is in: its path inside the library.</summary>
    public string? Within { get; init; }
}

/// <summary>Everything read from one item, ready to be written.</summary>
public class ItemData
{
    public required Candidate C { get; init; }
    public Item Item { get; } = new();
    public List<AudioTrack> Tracks { get; } = [];
    public List<AudioChapter> Chapters { get; } = [];
    public string? MetaSeries { get; set; }
    public double? MetaSeriesIndex { get; set; }
    /// <summary>What was written next to it, for a book that is new here.</summary>
    public (BesideInfo Info, string Folder)? Kept { get; set; }
}

/// <summary>
/// Walks a library's folders, reads new or changed files in parallel, builds covers, and writes
/// series and items. Unchanged files (same size and date) are skipped, so a rescan of an idle
/// library only lists folders.
/// </summary>
public partial class LibraryScanner(IDbContextFactory<AppDb> dbf, ArchiveService archives, PdfService pdf, AudioProbe audio,
    ImageService images, SettingsService settings, ScanStatus status, ILogger<LibraryScanner> log)
{
    public static readonly HashSet<string> BookExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".cbz", ".zip", ".cbr", ".rar", ".cb7", ".7z", ".pdf", ".epub", ".djvu", ".djv", ".kepub", ".azw3", ".mobi", ".azw", ".prc", ".fb2", ".fbz", ".txt" };

    private static readonly string[] SeriesCoverNames = ["cover", "folder", "poster", "series", "couverture"];

    [GeneratedRegex(@"^(cd|disc|disk|part|partie)\s*\d+$", RegexOptions.IgnoreCase)]
    private static partial Regex DiscFolder();
    [GeneratedRegex(@"^(covers?|couvertures?|scans?|artworks?|__macosx|\.[^.]+)$", RegexOptions.IgnoreCase)]
    private static partial Regex IgnoredImageFolder();

    public async Task<ScanResult> ScanAsync(int libraryId, bool force, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var started = DateTime.UtcNow;
        Library lib;
        await using (var db = await dbf.CreateDbContextAsync(ct))
            lib = await db.Libraries.AsNoTracking().FirstAsync(l => l.Id == libraryId, ct);
        status.Start(lib.Id, lib.Name);

        var roots = lib.PathList.ToList();
        var offline = roots.Where(r => !Directory.Exists(r)).ToList();
        if (offline.Count == roots.Count)
        {
            var msg = $"Aucun dossier accessible ({string.Join(", ", roots)}). Rien n'a été supprimé.";
            status.Error($"{lib.Name}: {msg}"); Background.Desk.Fail(Background.Desk.Scan, lib.Name, msg, lib.Id);
            var fail = new ScanResult(lib.Id, lib.Name, started, sw.Elapsed.TotalSeconds, 0, 0, 0, 0, 0, 1, msg);
            status.Finish(fail);
            await KeepAsync(fail);
            return fail;
        }

        // 1. Discover, and place each book by its folders. What the books themselves say is looked at again once they are read.
        var found = lib.Kind == LibraryKind.Podcast ? null : Discover(lib);
        ct.ThrowIfCancellationRequested();
        FolderPlan plan;
        await using (var db = await dbf.CreateDbContextAsync(ct)) plan = await PlanAsync(db, lib, found, ct);
        var candidates = plan.Books;

        // 2. Compare with the database
        Dictionary<string, (int Id, string Signature)> existing;
        await using (var db = await dbf.CreateDbContextAsync(ct))
            existing = await db.Items.Where(i => i.LibraryId == lib.Id).Select(i => new { i.Path, i.Id, i.Signature })
                .ToDictionaryAsync(i => i.Path, i => (i.Id, i.Signature), StringComparer.OrdinalIgnoreCase, ct);

        var online = roots.Where(Directory.Exists).ToList();
        await FollowMovedAsync(lib, candidates, existing, online, ct);

        var toRead = candidates.Where(c => force || !existing.TryGetValue(c.Path, out var e) || e.Signature != c.Signature).ToList();
        var unchanged = candidates.Count - toRead.Count;

        // 3. Read new and changed items in parallel, and write them as they come: a scan that is stopped has not worked for nothing,
        // and the first books of a big library can be read long before the last ones are found.
        status.SetPhase("reading", toRead.Count);
        int errors = 0, added = 0, updated = 0;
        var part = 0;
        foreach (var some in toRead.Chunk(200))
        {
            var results = new ConcurrentBag<ItemData>();
            await Parallel.ForEachAsync(some, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(settings.GetInt("scan.threads"), 1, 16), CancellationToken = ct },
                async (c, stop) =>
                {
                    // Somebody is reading: their pages come from the same disk.
                    await Background.Courtesy.GiveWayAsync(stop);
                    try { results.Add(Read(c, lib, !existing.ContainsKey(c.Path))); }
                    catch (Exception ex)
                    {
                        Interlocked.Increment(ref errors);
                        status.Error($"{Path.GetFileName(c.Path)}: {ex.Message}"); Background.Desk.Fail(Background.Desk.Scan, Path.GetFileName(c.Path), ex.Message, lib.Id);
                        log.LogWarning(ex, "Failed to read {Path}", c.Path);
                    }
                    status.Tick(c.Path);
                });
            var (a, u) = await WriteAsync(lib, results.ToList(), candidates, ct);
            added += a; updated += u;
            if (++part % 5 == 0 && toRead.Count > 1000)
            {
                await using var db = await dbf.CreateDbContextAsync(ct);
                await RefreshSeriesAsync(db, lib, ct);
            }
        }

        // 5. Remove what disappeared (only under roots that are online)
        var present = new HashSet<string>(candidates.Select(c => c.Path), StringComparer.OrdinalIgnoreCase);
        var gone = existing.Where(e => !present.Contains(e.Key) && online.Any(r => e.Key.StartsWith(r, StringComparison.OrdinalIgnoreCase)))
            .Select(e => e.Value.Id).ToList();
        status.SetPhase("finalizing");
        await using (var db = await dbf.CreateDbContextAsync(ct))
        {
            foreach (var some in gone.Chunk(500)) await db.Items.Where(i => some.Contains(i.Id)).ExecuteDeleteAsync(ct);
            plan = _plans[lib.Id] = await PlanAsync(db, lib, found, ct);
            // Before 3.0 every folder was a series: the first time, how it was is kept, to go back.
            var first = lib.Kind != LibraryKind.Podcast && lib.LastScanAt != null && !await ArrangedAsync(db, lib.Id, ct);
            await SettleAsync(db, lib, plan, first ? "upgrade" : null, first ? new Layout { Levels = Layout.Default(lib.Kind).Levels, Classic = true }.Text(lib.Kind) : null, ct);
            await ArrangedAsync(db, lib.Id, ct, true);
            await db.Libraries.Where(l => l.Id == lib.Id).ExecuteUpdateAsync(s => s.SetProperty(l => l.LastScanAt, DateTime.UtcNow), ct);
        }

        var result = new ScanResult(lib.Id, lib.Name, started, Math.Round(sw.Elapsed.TotalSeconds, 1), candidates.Count, added, updated, gone.Count, unchanged, errors,
            offline.Count > 0 ? $"Dossiers hors ligne ignorés : {string.Join(", ", offline)}" : null);
        status.Finish(result);
        await KeepAsync(result);
        log.LogInformation("Scan {Library}: {Found} found, {Added} added, {Updated} updated, {Removed} removed, {Errors} errors in {Seconds}s",
            lib.Name, result.Found, added, updated, gone.Count, errors, result.Seconds);
        return result;
    }

    /// <summary>
    /// A file that was renamed or moved is the same book: it keeps its page, what was written on it, and where everybody is in it. The file itself says so
    /// (same size, same date); failing that, the same place with another extension or the same volume in the same folder. A folder that was renamed is still the same series.
    /// </summary>
    private async Task FollowMovedAsync(Library lib, List<Candidate> candidates, Dictionary<string, (int Id, string Signature)> existing, List<string> online, CancellationToken ct)
    {
        var at = new HashSet<string>(candidates.Select(c => c.Path), StringComparer.Ordinal);
        var names = existing.Keys.ToDictionary(k => k, StringComparer.OrdinalIgnoreCase);
        // On Linux, "dune.epub" is not "Dune.epub".
        var fresh = candidates.Where(c => !names.TryGetValue(c.Path, out var same) || (same != c.Path && !at.Contains(same))).ToList();
        if (fresh.Count == 0) return;

        await using var db = await dbf.CreateDbContextAsync(ct);
        var rows = new List<Was>();
        var lost = existing.Where(e => !at.Contains(e.Key) && online.Any(r => e.Key.StartsWith(r, StringComparison.OrdinalIgnoreCase))).Select(e => e.Value.Id).ToList();
        foreach (var ids in lost.Chunk(500))
            rows.AddRange(await db.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).Select(i => new Was(i.Id, i.LibraryId, i.SeriesId, i.Path, i.Format, i.Signature, i.Series!.GroupKey)).ToListAsync(ct));
        // From one library to another.
        var there = (await db.Libraries.AsNoTracking().Where(l => l.Id != lib.Id).ToListAsync(ct)).ToDictionary(l => l.Id, l => l.PathList.Where(Directory.Exists).ToList());
        foreach (var signs in fresh.Select(c => c.Signature).Distinct().Chunk(500))
            rows.AddRange((await db.Items.AsNoTracking().Where(i => i.LibraryId != lib.Id && signs.Contains(i.Signature)).Select(i => new Was(i.Id, i.LibraryId, i.SeriesId, i.Path, i.Format, i.Signature, i.Series!.GroupKey)).ToListAsync(ct))
                .Where(w => there.GetValueOrDefault(w.LibraryId)?.Any(r => w.Path.StartsWith(r, StringComparison.OrdinalIgnoreCase)) == true && !File.Exists(w.Path) && !Directory.Exists(w.Path)));
        if (rows.Count == 0) return;

        var moved = new List<(Was From, Candidate To)>();
        void Same(Func<Was, string?> from, Func<Candidate, string?> to)
        {
            var there = fresh.Select(c => (C: c, Key: to(c))).Where(x => x.Key != null).GroupBy(x => x.Key!).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First().C);
            foreach (var g in rows.Select(w => (W: w, Key: from(w))).Where(x => x.Key != null).GroupBy(x => x.Key!).Where(g => g.Count() == 1).ToList())
                if (there.TryGetValue(g.Key, out var c)) { moved.Add((g.First().W, c)); rows.Remove(g.First().W); fresh.Remove(c); }
        }
        // The same file under the same name somewhere else; then under another name.
        Same(w => $"{As(w.Path, w.Format)}|{w.Signature}|{Path.GetFileName(w.Path)}", c => $"{c.Format}|{c.Signature}|{Path.GetFileName(c.Path)}");
        Same(w => $"{As(w.Path, w.Format)}|{w.Signature}", c => $"{c.Format}|{c.Signature}");
        // Another file in its place: packed again, or a better copy.
        Same(w => w.LibraryId == lib.Id ? $"{As(w.Path, w.Format)}|{Stem(w.Path, w.Format, true)}" : null, c => $"{c.Format}|{Stem(c.Path, c.Format, true)}");
        if (lib.Kind != LibraryKind.Podcast)
        {
            var names2 = candidates.GroupBy(c => c.GroupKey).ToDictionary(g => g.Key, g => g.First().SeriesName);
            string? Volume(string group, string path, ItemFormat format)
            {
                if (!names2.TryGetValue(group, out var name) || !group.StartsWith("dir:")) return null;
                var p = NameParser.ParseItem(Stem(path, format, false), name, lib.Kind);
                return p.Number != null || p.NumberLabel != null ? $"{format}|{group}|{p.NumberKind}|{p.Number}|{p.NumberLabel}" : p.Title is { Length: > 3 } t ? $"{format}|{group}|{NameParser.Normalize(t)}" : null;
            }
            Same(w => w.LibraryId == lib.Id ? Volume(w.GroupKey, w.Path, As(w.Path, w.Format)) : null, c => Volume(c.GroupKey, c.Path, c.Format));
        }
        if (moved.Count == 0) return;

        foreach (var (from, to) in moved)
        {
            await db.Items.Where(i => i.Id == from.Id).ExecuteUpdateAsync(u => u.SetProperty(i => i.Path, to.Path).SetProperty(i => i.LibraryId, lib.Id), ct);
            existing.Remove(from.Path);
            // Read again: its number and its tracks may have changed with its name.
            existing[to.Path] = (from.Id, "");
        }
        // Everything that was in a folder is in another one: it is the folder that has another name.
        foreach (var g in moved.GroupBy(m => m.From.SeriesId))
        {
            var to = g.Select(m => m.To).DistinctBy(c => c.GroupKey).ToList();
            var s = await db.Series.AsNoTracking().FirstOrDefaultAsync(x => x.Id == g.Key, ct);
            if (s == null || to.Count != 1 || (to[0].GroupKey == s.GroupKey && s.LibraryId == lib.Id) || s.GroupKey.StartsWith("meta:") || s.GroupKey.StartsWith(SagaPrefix) || lib.Grouping == GroupingMode.EmbeddedMetadata) continue;
            var mine = g.Select(m => m.From.Id).ToHashSet();
            if ((await db.Items.AsNoTracking().Where(i => i.SeriesId == s.Id).Select(i => new { i.Id, i.Path }).ToListAsync(ct)).Any(i => !mine.Contains(i.Id) && (File.Exists(i.Path) || Directory.Exists(i.Path)))) continue;
            if (await db.Series.AnyAsync(x => x.LibraryId == lib.Id && x.GroupKey == to[0].GroupKey, ct)) continue;
            // The name of the folder, as long as nobody and no source has given a better one.
            var name = s.Custom || s.MetadataFetchedAt != null || Data.ByHand.Locks(s.LockedFields).Contains("name") ? s.Name : to[0].SeriesName;
            await db.Series.Where(x => x.Id == s.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.LibraryId, lib.Id).SetProperty(x => x.GroupKey, to[0].GroupKey).SetProperty(x => x.FolderPath, to[0].SeriesFolder)
                .SetProperty(x => x.Name, name).SetProperty(x => x.SortName, NameParser.SortName(name)), ct);
        }
        log.LogInformation("Scan {Library}: {Count} books were renamed or moved", lib.Name, moved.Count);
    }

    /// <summary>What its name says it is: a candidate has not been opened yet.</summary>
    private static ItemFormat As(string path, ItemFormat format) => format == ItemFormat.Pdf && !Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase) ? ItemFormat.Archive : format;

    /// <summary>A book as it was before the scan.</summary>
    private sealed record Was(int Id, int LibraryId, int SeriesId, string Path, ItemFormat Format, string Signature, string GroupKey);

    private static string Stem(string path, ItemFormat format, bool folder)
    {
        var name = Path.GetFileName(path);
        if (format != ItemFormat.ImageFolder && Path.GetExtension(name) is var e && (BookExtensions.Contains(e) || AudioProbe.AudioExtensions.Contains(e))) name = Path.GetFileNameWithoutExtension(name);
        return folder ? $"{Path.GetDirectoryName(path)}|{name}".ToLowerInvariant() : name;
    }

    /// <summary>These books of a series are read again from their files, as if they had just come, and what its page takes from them is gathered again: after somebody asked to forget everything.</summary>
    public Task ReadAgainAsync(int series, IReadOnlyCollection<int> ids, CancellationToken ct) => ReadAgainAsync([series], ids, ct);

    public async Task ReadAgainAsync(IReadOnlyCollection<int> series, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var places = new List<(int Library, int Id)>(); foreach (var some in series.Chunk(800)) places.AddRange((await db.Series.AsNoTracking().Where(s => some.Contains(s.Id)).Select(s => new { s.LibraryId, s.Id }).ToListAsync(ct)).Select(s => (s.LibraryId, s.Id)));
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (var some in ids.Chunk(800)) paths.UnionWith(await db.Items.AsNoTracking().Where(i => some.Contains(i.Id)).Select(i => i.Path).ToListAsync(ct));
        foreach (var g in places.GroupBy(p => p.Library))
        {
            var lib = await db.Libraries.AsNoTracking().FirstAsync(l => l.Id == g.Key, ct);
            if (paths.Count > 0) ForgetPlan(lib.Id);
            var plan = paths.Count > 0 ? await LastPlanAsync(db, lib, ct) : null;
            foreach (var some in (plan?.Books ?? []).Where(c => paths.Contains(c.Path)).Chunk(100))
            {
                var data = new ConcurrentBag<ItemData>();
                await Parallel.ForEachAsync(some, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(settings.GetInt("scan.threads"), 1, 16), CancellationToken = ct }, (c, _) =>
                {
                    try { data.Add(Read(c, lib)); }
                    catch (Exception ex) { log.LogWarning(ex, "Failed to read {Path}", c.Path); }
                    return ValueTask.CompletedTask;
                });
                if (!data.IsEmpty) await WriteAsync(lib, [.. data.OrderBy(d => d.C.Path, StringComparer.Ordinal)], [], ct);
            }
            var done = await ShelveSagasAsync(db, lib, null, ct);
            if (done.Touched.Count > 0) await GroupsAsync(db, lib, await LastPlanAsync(db, lib, ct), ct);
            db.ChangeTracker.Clear();
            await RefreshSeriesAsync(db, lib, ct, [.. g.Select(p => p.Id), .. done.Touched]);
        }
    }

    /// <summary>Has this library been arranged by its folders already?</summary>
    private static async Task<bool> ArrangedAsync(AppDb db, int lib, CancellationToken ct, bool now = false)
    {
        var row = await db.Settings.FindAsync(["folders.arranged"], ct); var ids = (row?.Value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        if (ids.Contains(lib.ToString(System.Globalization.CultureInfo.InvariantCulture))) return true;
        if (!now) return false;
        ids.Add(lib.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (row == null) db.Settings.Add(new Setting { Key = "folders.arranged", Value = string.Join(',', ids) }); else row.Value = string.Join(',', ids);
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>The line of this scan in the history of its library. One where nothing moved is kept only when it is the last: the sixty that matter stay.</summary>
    private async Task KeepAsync(ScanResult r)
    {
        try
        {
            await using var db = await dbf.CreateDbContextAsync();
            var last = await db.ScanRuns.Where(x => x.LibraryId == r.LibraryId).OrderByDescending(x => x.At).FirstOrDefaultAsync();
            static bool Quiet(int added, int updated, int removed, int errors) => added + updated + removed + errors == 0;
            var line = last != null && Quiet(last.Added, last.Updated, last.Removed, last.Errors) && Quiet(r.Added, r.Updated, r.Removed, r.Errors) ? last : db.ScanRuns.Add(new ScanRun { LibraryId = r.LibraryId }).Entity;
            (line.At, line.Seconds, line.Found, line.Added, line.Updated, line.Removed, line.Errors, line.Message) = (r.StartedAt, Math.Round(r.Seconds, 1), r.Found, r.Added, r.Updated, r.Removed, r.Errors, r.Message);
            await db.SaveChangesAsync();
            var old = await db.ScanRuns.Where(x => x.LibraryId == r.LibraryId).OrderByDescending(x => x.At).Skip(60).Select(x => x.Id).ToListAsync();
            if (old.Count > 0) await db.ScanRuns.Where(x => old.Contains(x.Id)).ExecuteDeleteAsync();
        }
        catch (Exception ex) { log.LogDebug(ex, "The scan was not written in the history"); }
    }

    // ---------------------------------------------------------------- discovery

    /// <summary>Every book there is under the folders of a library that can be reached, as they lie on the disk.</summary>
    private static List<Found> Discover(Library lib)
    {
        var layout = Layout.Of(lib);
        return lib.PathList.Where(Directory.Exists).SelectMany(root => lib.Kind == LibraryKind.Audiobook ? DiscoverAudiobooks(root, layout, Rules.Of(lib).Takes(root)) : DiscoverBooks(root, lib, Rules.Of(lib).Takes(root))).ToList();
    }

    private static IEnumerable<Found> DiscoverBooks(string root, Library lib, Func<string, bool> takes)
    {
        foreach (var dir in WalkDirectories(root))
        {
            string[] files;
            try { files = Directory.GetFiles(dir); } catch { continue; }
            var books = files.Where(f => BookExtensions.Contains(Path.GetExtension(f)) && !Path.GetFileName(f).StartsWith('.') && takes(f)).ToList();
            books = OneOfEach(books, lib.Kind);

            foreach (var f in books)
            {
                var fi = new FileInfo(f);
                var fmt = Path.GetExtension(f).ToLowerInvariant() switch { ".pdf" => ItemFormat.Pdf, _ when OtherBooks.Is(f) => ItemFormat.Epub, _ => ItemFormat.Archive };
                yield return new(root, f, fmt, LiesIn(root, f, books.Count, lib.Kind), $"{fi.Length}:{fi.LastWriteTimeUtc.Ticks}", fi.Length, []);
            }

            // A folder of loose images is one book (the whole Hentai library is like this).
            if (books.Count == 0 && lib.ImageFolders && !PathEquals(dir, root) && !IsUnderIgnoredFolder(root, dir) && takes(dir))
            {
                var imgs = files.Where(f => ArchiveService.IsImageName(f) && !Beside.IsPicture(f)).Select(f => new FileInfo(f)).ToList();
                if (imgs.Count >= 10)
                    yield return new(root, dir, ItemFormat.ImageFolder, LiesIn(root, dir, 0, lib.Kind), $"{imgs.Count}:{imgs.Sum(i => i.Length)}:{imgs.Max(i => i.LastWriteTimeUtc.Ticks)}", imgs.Sum(i => i.Length), []);
            }
        }
    }

    /// <summary>
    /// The same book in several formats side by side ("Dune.epub", "Dune.mobi", "Dune.azw3"): the one that reads best. A PDF or a comic of the same name is something else, and stays.
    /// Texts are books only in a library of books, when they are long enough, and alone: a folder of comics is full of "readme.txt".
    /// </summary>
    private static List<string> OneOfEach(List<string> books, LibraryKind kind)
    {
        if (!books.Any(f => OtherBooks.Is(f) && !OtherBooks.Straight(f))) return books;
        static string Stem(string f) => (f.EndsWith(".fb2.zip", StringComparison.OrdinalIgnoreCase) ? f[..^8] : Path.ChangeExtension(f, null)).ToLowerInvariant();
        var texts = kind == LibraryKind.Book && books.All(f => OtherBooks.Way(f) == ".txt");
        return [.. books.Where(f => !OtherBooks.Is(f) || OtherBooks.Straight(f)), .. books.Where(f => OtherBooks.Is(f) && !OtherBooks.Straight(f) && (OtherBooks.Way(f) != ".txt" || texts && new FileInfo(f).Length >= 20_000))
            .GroupBy(Stem).Where(g => !books.Any(b => OtherBooks.Straight(b) && Stem(b) == g.Key)).Select(g => g.OrderBy(f => Array.IndexOf(OtherBooks.Ways, OtherBooks.Way(f))).First())];
    }

    /// <summary>The folder a book lies in, out of "Tome 01", "Specials", and of a folder that is named like its only file ("08.5 - Amongst the Fallen").</summary>
    private static string LiesIn(string root, string book, int booksInFolder, LibraryKind kind)
    {
        var folder = Path.GetDirectoryName(book)!;
        while (!PathEquals(folder, root))
        {
            var name = Path.GetFileName(folder);
            var single = booksInFolder == 1 && NameParser.IsBookFolder(name, Path.GetFileNameWithoutExtension(book));
            // "Volume 1" at the top of the library is all there is: the title of a book perhaps.
            if (!single && !(Folders.IsPart(name, kind) && (Folders.Technical().IsMatch(name) || !PathEquals(Path.GetDirectoryName(folder)!, root)))) break;
            folder = Path.GetDirectoryName(folder)!;
            booksInFolder = 0;
        }
        return folder;
    }

    private static IEnumerable<Found> DiscoverAudiobooks(string root, Layout layout, Func<string, bool> takes)
    {
        // Audio files by the folder of their book; "CD1"/"Disc 2" sub-folders merge into their parent.
        var folders = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in WalkDirectories(root))
        {
            List<string> audioFiles;
            try { audioFiles = Directory.EnumerateFiles(dir).Where(f => AudioProbe.AudioExtensions.Contains(Path.GetExtension(f)) && !Themes.Is(f) && takes(f)).ToList(); }
            catch { continue; }
            if (audioFiles.Count == 0) continue;
            var bookDir = !PathEquals(dir, root) && DiscFolder().IsMatch(Path.GetFileName(dir)) && !PathEquals(Path.GetDirectoryName(dir)!, root) ? Path.GetDirectoryName(dir)! : dir;
            if (!folders.TryGetValue(bookDir, out var list)) folders[bookDir] = list = [];
            list.AddRange(audioFiles);
        }
        // Folders that have other books further down: the shelf of an author, or a trilogy.
        var above = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in folders.Keys) for (var up = Path.GetDirectoryName(dir); up != null && Under(up, root) && above.Add(up); up = Path.GetDirectoryName(up)) { }

        foreach (var (dir, files) in folders)
        {
            files.Sort((a, b) => NaturalComparer.Instance.Compare(Rel(dir, a), Rel(dir, b)));
            var infos = files.Select(f => new FileInfo(f)).ToList();
            // Loose files at the top of the library: one book each.
            if (PathEquals(dir, root) || (files.All(f => PathEquals(Path.GetDirectoryName(f)!, dir)) && layout.Audio switch { "file" => true, "folder" => false, _ => BooksApart([.. infos.Select(i => (i.Name, i.Length))], above.Contains(dir)) }))
            {
                for (var n = 0; n < files.Count; n++) yield return new(root, files[n], ItemFormat.Audio, dir, $"1:{infos[n].Length}:{infos[n].LastWriteTimeUtc.Ticks}:0", infos[n].Length, [files[n]]);
                continue;
            }
            var extra = Directory.EnumerateFiles(dir).Where(f => !AudioProbe.AudioExtensions.Contains(Path.GetExtension(f)) && !Beside.Is(f)).Select(f => File.GetLastWriteTimeUtc(f).Ticks).DefaultIfEmpty(0).Max();
            yield return new(root, dir, ItemFormat.Audio, Path.GetDirectoryName(dir)!, $"{infos.Count}:{infos.Sum(i => i.Length)}:{infos.Max(i => i.LastWriteTimeUtc.Ticks)}:{extra}", infos.Sum(i => i.Length), files);
        }
    }

    [GeneratedRegex(@"\b(part|partie|parte|teil|cd|dis[ck]|disque|track|piste|chap(ter|itre)?|ch|section|face|side)\s*\.?\s*\d+|\(?\d+\s*(of|sur|de|/)\s*\d+\)?", RegexOptions.IgnoreCase)] private static partial Regex PieceOf();
    [GeneratedRegex(@"\b(book|livre|tome|vol(ume)?|buch|libro)\s*\.?\s*\d+", RegexOptions.IgnoreCase)] private static partial Regex VolumeOf();

    /// <summary>
    /// Several recordings side by side in a folder: the pieces of one book, or books? "Book 01", "Book 02" are books, "Part 1", "Part 2" are pieces, and so
    /// are files that only differ by a number. Else, books when each is as long as one, or when the folder has other books in its own folders.
    /// </summary>
    internal static bool BooksApart(IReadOnlyList<(string Name, long Size)> files, bool shelf)
    {
        var stems = files.Select(f => Path.GetFileNameWithoutExtension(f.Name)).ToList();
        if (files.Count == 1) return shelf && !PieceOf().IsMatch(stems[0]);
        if (stems.Count(s => PieceOf().IsMatch(s)) * 2 >= stems.Count) return false;
        var whole = files.All(f => Path.GetExtension(f.Name).ToLowerInvariant() is ".m4b" or ".m4a" or ".aax" && f.Size > 25_000_000);
        var volumes = stems.Select(s => VolumeOf().Match(s) is { Success: true } m ? m.Value.ToLowerInvariant() : null).ToList();
        if (volumes.All(v => v != null) && volumes.Distinct().Count() == volumes.Count) return whole || shelf || files.All(f => f.Name.EndsWith(".m4b", StringComparison.OrdinalIgnoreCase));
        // Without their numbers they have one name, or none at all.
        var names = stems.Select(s => NameParser.Normalize(Regex.Replace(s, @"\d+", " "))).Distinct().ToList();
        return names.Count > 1 && names.Count * 3 >= stems.Count * 2 && names.All(n => n.Length > 1) && (whole || shelf);
    }

    private static IEnumerable<Candidate> DiscoverPodcasts(string root, Func<string, bool> takes)
    {
        foreach (var show in SafeDirs(root))
        {
            var showName = NameParser.CleanSeriesName(Path.GetFileName(show));
            foreach (var f in Directory.EnumerateFiles(show, "*", SearchOption.AllDirectories).Where(f => AudioProbe.AudioExtensions.Contains(Path.GetExtension(f)) && !Themes.Is(f) && takes(f)))
            {
                var fi = new FileInfo(f);
                yield return new Candidate(f, ItemFormat.Audio, "dir:" + Rel(root, show), showName, show, $"{fi.Length}:{fi.LastWriteTimeUtc.Ticks}", fi.Length, [f], null);
            }
        }
    }

    // ---------------------------------------------------------------- reading

    private ItemData Read(Candidate c, Library lib, bool fresh = false)
    {
        var d = new ItemData { C = c };
        var it = d.Item;
        it.LibraryId = lib.Id;
        it.Path = c.Path;
        it.FileName = Path.GetFileName(c.Path);
        it.Format = c.Format;
        it.Size = c.Size;
        it.Signature = c.Signature;

        var stem = c.Format is ItemFormat.ImageFolder || (c.Format == ItemFormat.Audio && Directory.Exists(c.Path)) ? Path.GetFileName(c.Path) : Path.GetFileNameWithoutExtension(c.Path);
        if (lib.Kind == LibraryKind.Podcast) (it.PublishedAt, stem) = NameParser.SplitDate(stem);
        var parsed = c.RootParse != null
            ? NameParser.ParseItem(stem, c.RootParse.Series, lib.Kind) with { Number = c.RootParse.Number, NumberKind = c.RootParse.NumberKind }
            : NameParser.ParseItem(stem, c.SeriesName, lib.Kind);
        // "03 - Reckoning/Reckoning.epub": the number is on the folder of the book.
        if (parsed is { Number: null, IsSpecial: false } && c.RootParse == null && lib.Kind != LibraryKind.Podcast && Path.GetFileName(Path.GetDirectoryName(c.Path)) is { Length: > 0 } around && NameParser.IsBookFolder(around, stem) && NameParser.ParseItem(around, c.SeriesName, lib.Kind) is { Number: not null } outside)
            parsed = parsed with { Number = outside.Number, NumberKind = outside.NumberKind };
        it.Number = parsed.Number;
        it.NumberLabel = parsed.NumberLabel;
        it.NumberKind = parsed.NumberKind;
        // "Le Bureau des Affaires Occultes T02 Eric Fouassier 2022 FR": the trailer is the author, not a title.
        it.Title = c.RootParse != null && (c.RootParse.Author != null || c.RootParse.Title == null) ? c.RootParse.Title : parsed.Title;
        it.Year = parsed.Year ?? c.RootParse?.Year;
        it.IsSpecial = parsed.IsSpecial;
        it.Language = NameParser.LanguageOf(c.Path, lib.PathList) ?? parsed.Language ?? c.RootParse?.Language;
        if (c.RootParse?.Author != null) it.Authors = c.RootParse.Author;
        if (parsed.Narrator != null) it.Narrators = parsed.Narrator;
        if (lib.Category == Issues.Category)
        {
            var issue = Issues.Read(stem, c.SeriesName);
            (it.PublishedAt, it.Number, it.NumberLabel, it.NumberKind, it.Title, it.IsSpecial, it.Year) = (issue.At, issue.Number, null, issue.Number != null ? NumberKind.Issue : NumberKind.None, issue.Title, issue.Special, issue.At?.Year ?? it.Year);
        }

        byte[]? cover = null;
        // A PDF that somebody called ".cbr" is still a PDF.
        if (c.Format == ItemFormat.Archive && PdfService.IsPdf(c.Path)) it.Format = ItemFormat.Pdf;
        switch (it.Format)
        {
            case ItemFormat.Archive:
            {
                var pages = archives.ListArchivePages(c.Path, out var ci);
                it.PageCount = pages.Count;
                it.Pages = string.Join('\n', pages);
                if (ci != null && lib.UseLocalMetadata) ApplyComicInfo(d, ci);
                var coverEntry = ArchiveService.PickCoverEntry(pages);
                if (coverEntry != null) cover = archives.ReadEntry(c.Path, coverEntry);
                break;
            }
            case ItemFormat.ImageFolder:
            {
                var pages = ArchiveService.ListFolderPages(c.Path);
                it.PageCount = pages.Count;
                it.Pages = string.Join('\n', pages);
                var coverEntry = ArchiveService.PickCoverEntry(pages);
                if (coverEntry != null) cover = File.ReadAllBytes(Path.Combine(c.Path, coverEntry));
                break;
            }
            case ItemFormat.Pdf:
                it.PageCount = pdf.PageCount(c.Path);
                cover = pdf.Render(c.Path, 0, settings.ThumbWidths[^1], SkiaSharp.SKEncodedImageFormat.Jpeg, 90);
                break;
            case ItemFormat.Epub:
            {
                EpubInfo? e = null;
                // One that is locked has its page all the same: it says why it cannot be read.
                try { e = EpubService.Read(c.Path); } catch (InvalidDataException) when (!OtherBooks.Straight(c.Path)) { }
                if (OtherBooks.Way(c.Path) == ".txt" && it.Authors == null && stem.Split(" - ") is { Length: 2 } said && said[0].Split(' ').Length is >= 2 and <= 4 && said[0].All(x => char.IsLetter(x) || x is ' ' or '.' or '-' or '\'')) (it.Authors, it.Title) = (said[0].Trim(), said[1].Trim());
                if (e != null)
                {
                    it.PageCount = e.SpineCount;
                    if (lib.UseLocalMetadata)
                    {
                        if (it.Title == null || e.Title != null && !LooksLikeFileName(e.Title)) it.Title = e.Title ?? it.Title;
                        if (e.Authors.Count > 0) it.Authors = string.Join(", ", e.Authors);
                        if (e.Artists.Count > 0) it.Artists = string.Join(", ", e.Artists);
                        it.Summary = e.Summary;
                        it.Publisher = e.Publisher;
                        it.Language ??= e.Language;
                        it.Year ??= e.Year;
                        it.Isbn = e.Isbn;
                        if (e.Subjects.Count > 0) it.Genres = string.Join(", ", e.Subjects.Take(8));
                        d.MetaSeries = e.Series;
                        d.MetaSeriesIndex = e.SeriesIndex;
                        if (!string.IsNullOrWhiteSpace(e.Series)) (it.Saga, it.SagaNumber) = (e.Series.Trim(), e.SeriesIndex);
                        if (it.Number == null && e.SeriesIndex != null) { it.Number = e.SeriesIndex; it.NumberKind = NumberKind.Volume; }
                        if (string.IsNullOrWhiteSpace(e.Series) && NameParser.IsInTitle(it.Number, stem, e.Title)) { it.Number = null; it.NumberLabel = null; it.NumberKind = NumberKind.None; }
                    }
                    if (e.CoverEntry != null) cover = EpubService.ReadEntry(c.Path, e.CoverEntry);
                }
                Hear(it, lib);
                break;
            }
            case ItemFormat.Audio:
                cover = ReadAudio(d, lib);
                break;
        }

        if (cover != null)
        {
            var key = ImageService.KeyFor($"{c.Path}|{c.Signature}|cover");
            var thumb = images.Generate(cover, key);
            if (thumb != null) { it.CoverKey = thumb.Key; it.CoverBlurhash = thumb.Blurhash; it.CoverAspect = thumb.Aspect; }
        }

        // What a server knew of it, this one or another: nothing to look for again.
        if (fresh && lib.UseLocalMetadata && Beside.ForItem(c, lib.Kind) is { } kept)
        {
            Beside.Fill(it, kept.Info, Beside.Take(kept.Info, kept.Folder, "cover", images));
            d.Kept = kept;
        }

        it.SearchText = NameParser.Normalize($"{it.Title} {it.FileName} {it.Authors} {it.Artists} {it.Narrators}");
        return d;
    }

    private byte[]? ReadAudio(ItemData d, Library lib)
    {
        var c = d.C;
        var it = d.Item;
        var isFolder = Directory.Exists(c.Path);
        var folder = isFolder ? c.Path : Path.GetDirectoryName(c.Path)!;

        double offset = 0;
        AudioTags? first = null;
        for (var i = 0; i < c.AudioFiles.Count; i++)
        {
            var f = c.AudioFiles[i];
            var tags = audio.ReadTags(f, i == 0);
            if (i == 0) first = tags;
            var dur = tags?.Duration ?? 0;
            d.Tracks.Add(new AudioTrack
            {
                Index = i, Path = f, Title = tags?.Title, Duration = dur, Offset = offset, Mime = AudioProbe.MimeFor(f),
                Size = new FileInfo(f).Length, Bitrate = tags?.Bitrate ?? 0,
            });
            offset += dur;
        }
        it.Duration = offset;

        // Chapters: metadata.json (exact) > embedded markers (single M4B) > one per track.
        var local = lib.UseLocalMetadata && isFolder && lib.Kind == LibraryKind.Audiobook ? LocalMetadata.ReadFolder(folder) : null;
        if (local?.Chapters.Count > 0 && Math.Abs(local.Chapters[^1].End - offset) < Math.Max(30, offset * 0.02))
            d.Chapters.AddRange(local.Chapters.Select((ch, i) => new AudioChapter { Index = i, Title = ch.Title, Start = ch.Start, End = ch.End }));
        else if (c.AudioFiles.Count == 1 && (lib.Kind == LibraryKind.Podcast || Path.GetExtension(c.AudioFiles[0]).ToLowerInvariant() is ".m4b" or ".m4a" or ".mka" or ".mp4"))
            d.Chapters.AddRange(audio.ReadChapters(c.AudioFiles[0]).Select((ch, i) => new AudioChapter { Index = i, Title = ch.Title, Start = ch.Start, End = ch.End }));
        if (d.Chapters.Count == 0 && d.Tracks.Count > 1)
            d.Chapters.AddRange(d.Tracks.Select((t, i) => new AudioChapter
            {
                Index = i, Title = TrackTitle(t, i), Start = t.Offset, End = t.Offset + t.Duration,
            }));

        // Metadata: tags first, then metadata.json wins (edited by hand).
        if (first != null && lib.Kind != LibraryKind.Podcast)
        {
            it.Authors ??= first.AlbumArtist ?? first.Artist;
            it.Narrators ??= first.Composer;
            it.Year ??= first.Year;
            it.Genres ??= first.Genre;
            it.Summary ??= first.Comment is { Length: > 40 } cm ? cm : null;
        }
        if (lib.Kind == LibraryKind.Podcast && first != null)
        {
            it.Title = first.Title ?? it.Title;
            it.Summary = first.Comment;
            it.PublishedAt ??= File.GetLastWriteTimeUtc(c.Path);
        }
        if (local != null)
        {
            it.Title = local.Title ?? it.Title;
            if (local.Authors.Count > 0) it.Authors = string.Join(", ", local.Authors);
            if (local.Artists.Count > 0) it.Artists = string.Join(", ", local.Artists);
            if (local.Narrators.Count > 0) it.Narrators = string.Join(", ", local.Narrators);
            it.Summary = local.Description ?? it.Summary;
            it.Year = local.Year ?? it.Year;
            it.Publisher = local.Publisher ?? it.Publisher;
            it.Isbn = local.Isbn ?? it.Isbn;
            it.Language = local.Language ?? it.Language;
            if (!string.IsNullOrWhiteSpace(local.Asin))
                it.ProviderIds = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string> { ["audible"] = local.Asin.Trim() });
            if (local.Genres.Count > 0) it.Genres = string.Join(", ", local.Genres);
            d.MetaSeries = local.Series;
            d.MetaSeriesIndex = local.SeriesIndex;
            if (!string.IsNullOrWhiteSpace(local.Series)) (it.Saga, it.SagaNumber) = (local.Series.Trim(), local.SeriesIndex);
            if (local.SeriesIndex != null && it.Number == null) { it.Number = local.SeriesIndex; it.NumberKind = NumberKind.Volume; }
            if (local.Series == null && NameParser.IsInTitle(it.Number, isFolder ? Path.GetFileName(c.Path) : Path.GetFileNameWithoutExtension(c.Path), local.Title)) { it.Number = null; it.NumberLabel = null; it.NumberKind = NumberKind.None; }
        }

        // Cover: an image file in the book folder, else the art embedded in the first track.
        if (isFolder)
        {
            var img = FindFolderImage(folder, anyImage: true);
            if (img != null) return File.ReadAllBytes(img);
        }
        return first?.Picture;
    }

    private static string TrackTitle(AudioTrack t, int i)
    {
        if (!string.IsNullOrWhiteSpace(t.Title)) return t.Title!;
        var stem = Path.GetFileNameWithoutExtension(t.Path);
        stem = Regex.Replace(stem, @"^\d+[\s._-]*(\d+[\s._-]+)?(-\s*)?", "").Trim();
        return stem.Length > 0 ? stem : $"Partie {i + 1}";
    }

    private static void ApplyComicInfo(ItemData d, ComicInfo ci)
    {
        var it = d.Item;
        if (ci.Title != null) it.Title = ci.Title;
        it.Summary = Metadata.ProviderBase.Plain(ci.Summary) ?? it.Summary;
        it.Authors = ci.Writer ?? it.Authors;
        it.Artists = ci.Artists ?? it.Artists;
        it.Publisher = ci.Publisher ?? it.Publisher;
        it.Genres = ci.Genre ?? it.Genres;
        it.Language = ci.LanguageISO ?? it.Language;
        it.Year = ci.Year ?? it.Year;
        it.PublishedAt = ci.Published ?? it.PublishedAt;
        // Who may see it depends on this. "Unknown" and "Rating Pending" say nothing.
        if (ci.AgeRating is { } age && !age.Equals("Unknown", StringComparison.OrdinalIgnoreCase) && !age.Contains("Pending", StringComparison.OrdinalIgnoreCase)) it.AgeRating = age;
        d.MetaSeries = ci.Series;
        if (it.Number == null)
        {
            if (double.TryParse(ci.Number, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n)) { it.Number = n; it.NumberKind = NumberKind.Issue; }
            else if (double.TryParse(ci.Volume, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) { it.Number = v; it.NumberKind = NumberKind.Volume; }
        }
    }

    // ---------------------------------------------------------------- writing

    private async Task<(int Added, int Updated)> WriteAsync(Library lib, List<ItemData> data, List<Candidate> all, CancellationToken ct)
    {
        int added = 0, updated = 0;
        await using var db = await dbf.CreateDbContextAsync(ct);
        db.ChangeTracker.AutoDetectChangesEnabled = false;

        // Embedded-metadata grouping overrides folder grouping for every item that carries a series name.
        if (lib.Grouping == GroupingMode.EmbeddedMetadata)
            foreach (var d in data.Where(x => !string.IsNullOrWhiteSpace(x.MetaSeries)))
                d.Item.Series = new Series { GroupKey = "meta:" + NameParser.Normalize(d.MetaSeries), Name = d.MetaSeries!.Trim(), FolderPath = d.C.SeriesFolder };

        var series = await db.Series.Where(s => s.LibraryId == lib.Id).ToDictionaryAsync(s => s.GroupKey, ct);
        var credits = new List<(string Key, string Kind, BesidePicture Picture)>();
        // A book that stands with its saga stays there while its file is read again.
        var sagas = HasSagaPages(lib) ? series.Values.Where(s => s.GroupKey.StartsWith(SagaPrefix)).ToDictionary(s => s.Id) : [];
        Series SeriesFor(ItemData d)
        {
            var key = d.Item.Series?.GroupKey ?? d.C.GroupKey;
            var name = d.Item.Series?.Name ?? d.C.SeriesName;
            if (!series.TryGetValue(key, out var s))
            {
                s = NewSeries(lib, key, name, d.C.SeriesFolder, lib.UseLocalMetadata ? Beside.ForSeries(key, d.C, lib.Kind) : null, credits);
                db.Series.Add(s);
                series[key] = s;
            }
            return s;
        }

        var paths = data.Select(d => d.C.Path).ToList();
        var existing = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
        foreach (var chunk in paths.Chunk(500))
            foreach (var i in await db.Items.Include(x => x.Tracks).Include(x => x.Chapters).Where(x => x.LibraryId == lib.Id && chunk.Contains(x.Path)).ToListAsync(ct))
                existing[i.Path] = i;

        var n = 0;
        foreach (var d in data)
        {
            var s = existing.TryGetValue(d.C.Path, out var target) && sagas.TryGetValue(target.SeriesId, out var page) ? page : SeriesFor(d);
            var src = d.Item;
            src.Series = null;
            if (target == null)
            {
                target = src;
                if (lib.Kind is LibraryKind.Book or LibraryKind.Audiobook) Titles.Tidy(target);
                target.AddedAt = Earlier(d.Kept?.Info.Added);
                if (d.Kept != null && target.CoverLocked) credits.Add((target.CoverKey!, "cover", d.Kept.Value.Info.Pictures!["cover"]));
                target.Series = s;
                target.Tracks = d.Tracks;
                target.Chapters = d.Chapters;
                db.Items.Add(target);
                added++;
            }
            else
            {
                var mine = target.LockedFields.Split(',').Contains(Api.ChapterEndpoints.Lock); var length = target.Duration;
                src.Id = target.Id;
                src.AddedAt = target.AddedAt;
                src.SeriesId = target.SeriesId;
                KeepCuratedFields(target, src);
                if (lib.Kind is LibraryKind.Book or LibraryKind.Audiobook) Titles.Tidy(src);
                db.Entry(target).CurrentValues.SetValues(src);
                target.Series = s;
                target.UpdatedAt = DateTime.UtcNow;
                db.AudioTracks.RemoveRange(target.Tracks);
                target.Tracks = d.Tracks;
                // Chapters that somebody put right stay, as long as it is the same recording.
                if (!mine || Math.Abs(length - src.Duration) > 30) { db.AudioChapters.RemoveRange(target.Chapters); target.Chapters = d.Chapters; }
                updated++;
            }
            s.UpdatedAt = DateTime.UtcNow;
            db.ChangeTracker.DetectChanges();
            if (++n % 250 == 0) await db.SaveChangesAsync(ct);
        }
        await CreditAsync(db, credits, ct);
        db.ChangeTracker.DetectChanges();
        await db.SaveChangesAsync(ct);
        return (added, updated);
    }

    /// <summary>The day it came to the collection, not that of this server.</summary>
    private static DateTime Earlier(DateTime? was) => was is { } day && day < DateTime.UtcNow && day.Year > 1990 ? DateTime.SpecifyKind(day, DateTimeKind.Utc) : DateTime.UtcNow;

    /// <summary>A series that is new here, with what was written next to its books when there is something.</summary>
    private Series NewSeries(Library lib, string key, string name, string folder, (BesideInfo Info, string Folder)? kept, List<(string Key, string Kind, BesidePicture Picture)> credits)
    {
        var s = new Series { LibraryId = lib.Id, GroupKey = key, Name = name, SortName = NameParser.SortName(name), FolderPath = folder, AddedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
        if (kept is not { } was) return s;
        Beside.Fill(s, was.Info, kind =>
        {
            var t = Beside.Take(was.Info, was.Folder, kind, images);
            if (t != null) credits.Add((t.Key, kind, was.Info.Pictures![kind]));
            return t;
        });
        s.AddedAt = Earlier(was.Info.Added);
        return s;
    }

    private static async Task CreditAsync(AppDb db, List<(string Key, string Kind, BesidePicture Picture)> credits, CancellationToken ct)
    {
        foreach (var (key, kind, p) in credits.DistinctBy(c => c.Key))
            if (p.Provider != null && !await db.Artworks.AnyAsync(a => a.Key == key, ct))
                db.Artworks.Add(new Artwork { Key = key, Kind = Beside.KindOf(kind), Provider = p.Provider, Url = p.Url, Page = p.Page, Author = p.Author, License = p.License, LicenseUrl = p.LicenseUrl });
    }

    /// <summary>A book that went to another page took its readers and its people along; a page without a book goes.</summary>
    private static async Task SweepAsync(AppDb db, Library lib, CancellationToken ct)
    {
        await db.Progress.Where(p => db.Items.Any(i => i.Id == p.ItemId && i.LibraryId == lib.Id && i.SeriesId != p.SeriesId))
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.SeriesId, p => db.Items.Where(i => i.Id == p.ItemId).Select(i => i.SeriesId).First()), ct);
        await db.Credits.Where(c => c.ItemId != null && db.Items.Any(i => i.Id == c.ItemId && i.LibraryId == lib.Id && i.SeriesId != c.SeriesId))
            .ExecuteUpdateAsync(u => u.SetProperty(c => c.SeriesId, c => db.Items.Where(i => i.Id == c.ItemId).Select(i => i.SeriesId).First()), ct);
        await db.Series.Where(s => s.LibraryId == lib.Id && !db.Items.Any(i => i.SeriesId == s.Id)).ExecuteDeleteAsync(ct);
    }

    /// <summary>Recomputes counts, ordering, covers and searchable text for every series of the library.</summary>
    private async Task RefreshSeriesAsync(AppDb db, Library lib, CancellationToken ct, IReadOnlyCollection<int>? only = null)
    {
        await SweepAsync(db, lib, ct);

        var all = await db.Series.Where(s => s.LibraryId == lib.Id && (only == null || only.Contains(s.Id))).Include(s => s.Items).ToListAsync(ct);
        var themes = new Themes.Finder(lib.PathList);
        var order = Titles.Order(settings.Get(Titles.Setting));
        foreach (var s in all)
        {
            OneName(s, s.Items, lib.Kind);
            // The language written on a folder or a file is what somebody said: it comes before what the file says of itself.
            foreach (var i in s.Items)
                if (!i.Custom && !ByHand.Locks(i.LockedFields).Contains("language") && NameParser.LanguageOf(i.Path, lib.PathList) is { } said && Metadata.Languages.Two(i.Language) != said) i.Language = said;
            var ordered = Shelving.Order(s.Items, lib.Kind);
            for (var k = 0; k < ordered.Count; k++) ordered[k].SortKey = k;

            var locked = s.LockedFields.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
            s.ItemCount = ordered.Count;
            s.TotalPages = ordered.Sum(i => (long)i.PageCount);
            s.TotalDuration = ordered.Sum(i => i.Duration);
            var lead = ordered.FirstOrDefault(i => !i.IsSpecial) ?? ordered[0];
            // Once a provider filled the series, its values win; files only fill what is still empty.
            var online = s.MetadataFetchedAt != null;
            bool Free(string field, object? current) => !locked.Contains(field) && (!online || current == null || current is string { Length: 0 });
            if (Free("authors", s.Authors)) s.Authors = ordered.Select(i => i.Authors).FirstOrDefault(a => !string.IsNullOrWhiteSpace(a));
            if (Free("artists", s.Artists)) s.Artists = ordered.Select(i => i.Artists).FirstOrDefault(a => !string.IsNullOrWhiteSpace(a));
            if (Free("narrators", s.Narrators)) s.Narrators = ordered.Select(i => i.Narrators).FirstOrDefault(a => !string.IsNullOrWhiteSpace(a));
            if (Free("year", s.Year)) s.Year = ordered.Where(i => i.Year != null).Select(i => i.Year).Min();
            if (Free("genres", s.Genres))
                s.Genres = string.Join(", ", ordered.SelectMany(i => (i.Genres ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    .GroupBy(g => g, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).Take(6).Select(g => g.Key)) is { Length: > 0 } gs ? gs : null;
            if (Free("publisher", s.Publisher)) s.Publisher = ordered.Select(i => i.Publisher).FirstOrDefault(p => p != null);
            // One volume for adults makes the series one for adults.
            if (Free("ageRating", s.AgeRating) && ordered.Select(i => i.AgeRating).Where(a => !string.IsNullOrWhiteSpace(a)).ToList() is { Count: > 0 } ages)
                s.AgeRating = ages.FirstOrDefault(a => AdultContent.Is(a, null, null)) ?? ages.GroupBy(a => a).OrderByDescending(g => g.Count()).First().Key;
            if (Free("language", s.Language)) s.Language = ordered.Select(i => i.Language).FirstOrDefault(p => p != null);
            else if (!locked.Contains("language") && !s.Custom && ordered.Select(i => NameParser.LanguageOf(i.Path, lib.PathList)).Distinct().ToList() is [{ } marked]) s.Language = marked;
            // The summary of the only volume, or the one that every volume repeats, is that of the series.
            if (!locked.Contains("summary") && !online && (ordered.Count == 1 || ordered.Select(i => i.Summary).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().Count() == 1))
                s.Summary = lead.Summary ?? ordered.FirstOrDefault(i => !string.IsNullOrWhiteSpace(i.Summary))?.Summary;
            s.SortName = Titles.Sort(s, ordered.Count == 1 ? ordered[0] : null, lib.Kind, order);
            var parent = Path.GetDirectoryName(s.FolderPath);
            var umbrella = parent != null && !lib.PathList.Any(r => PathEquals(r, parent)) && !lib.PathList.Any(r => PathEquals(r, s.FolderPath)) ? Path.GetFileName(parent) : "";
            s.SearchText = NameParser.Normalize($"{s.Name} {s.OriginalName} {umbrella} {s.Authors} {s.Artists} {s.Narrators} {s.Studios} {string.Join(' ', ordered.Select(i => $"{i.Title} {i.Saga}"))}");

            if (lib.Kind != LibraryKind.Podcast)
                foreach (var i in ordered) i.SearchText = NameParser.Normalize($"{i.Title} {i.Saga} {i.FileName} {i.Authors} {i.Artists} {i.Narrators}");

            // Music for the page: "theme.mp3" in the folder of the series, or in that of one book.
            // The page of a saga has no folder of its own.
            var saga = s.GroupKey.StartsWith(SagaPrefix);
            s.Alone = Forms.Alone(s, ordered, lib.Kind);
            if (!locked.Contains("theme") && !Themes.Sent(s.Theme)) s.Theme = saga ? null : themes.In(s.FolderPath);
            foreach (var i in ordered.Where(i => !Themes.Sent(i.Theme) && !i.LockedFields.Split(',').Contains("theme")))
                i.Theme = (i.Format == ItemFormat.Audio && Path.GetExtension(i.Path).Length == 0 || i.Format == ItemFormat.ImageFolder ? i.Path : Path.GetDirectoryName(i.Path)) is { } own && !PathEquals(own, s.FolderPath) ? themes.In(own) : null;

            if (!s.CoverLocked)
            {
                var folderCover = saga || (lib.Kind is LibraryKind.Audiobook && ordered.Count == 1) ? null : FindFolderImage(s.FolderPath, anyImage: false);
                if (folderCover != null)
                {
                    var fi = new FileInfo(folderCover);
                    var key = ImageService.KeyFor($"{folderCover}|{fi.Length}:{fi.LastWriteTimeUtc.Ticks}|series");
                    if (s.CoverKey != key)
                    {
                        var t = images.Exists(key) ? null : images.Generate(File.ReadAllBytes(folderCover), key);
                        if (t != null || images.Exists(key)) { s.CoverKey = key; if (t != null) { s.CoverBlurhash = t.Blurhash; s.CoverAspect = t.Aspect; } }
                    }
                }
                else
                {
                    var withCover = ordered.FirstOrDefault(i => !i.IsSpecial && i.CoverKey != null) ?? ordered.FirstOrDefault(i => i.CoverKey != null);
                    s.CoverKey = withCover?.CoverKey;
                    s.CoverBlurhash = withCover?.CoverBlurhash;
                    s.CoverAspect = withCover?.CoverAspect ?? 0.7f;
                }
            }
        }
        await db.SaveChangesAsync(ct);
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>
    /// A changed file is read again, but what an admin locked or a provider filled survives:
    /// provider values win over the file, locked fields never move, ids are merged.
    /// </summary>
    private static void KeepCuratedFields(Item target, Item src)
    {
        var locked = target.LockedFields.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var online = target.MetadataFetchedAt != null;
        T Pick<T>(string field, T fromFile, T current) => locked.Contains(field) || (online && current is not null && current is not string { Length: 0 }) ? current : fromFile;
        src.Title = Pick("title", src.Title, target.Title);
        src.Summary = Pick("summary", src.Summary, target.Summary);
        src.Authors = Pick("authors", src.Authors, target.Authors);
        src.Artists = Pick("artists", src.Artists, target.Artists);
        src.Narrators = Pick("narrators", src.Narrators, target.Narrators);
        src.Custom = target.Custom;
        // The name of a saga that came from a file follows the file; the one that somebody or a source gave stays.
        if (locked.Contains("saga") || (target.Saga != null && (target.Custom || online || src.Saga == null))) (src.Saga, src.SagaNumber) = (target.Saga, target.SagaNumber);
        (src.Guests, src.Theme, src.WorkId, src.Sources) = (target.Guests, target.Theme, target.WorkId, target.Sources);
        src.Genres = Pick("genres", src.Genres, target.Genres);
        src.Publisher = Pick("publisher", src.Publisher, target.Publisher);
        src.Language = Pick("language", src.Language, target.Language);
        src.Isbn = Pick("isbn", src.Isbn, target.Isbn);
        src.Year = Pick("year", src.Year, target.Year);
        src.Tags = target.Tags; src.AgeRating = Pick("ageRating", src.AgeRating ?? target.AgeRating, target.AgeRating); src.Rating = target.Rating;
        // The place a saga gave to a file that says nothing of it.
        if (locked.Contains("number") || (src.Number == null && src.NumberLabel == null && target.Saga != null)) { src.Number = target.Number; src.NumberKind = target.NumberKind; src.NumberLabel = target.NumberLabel; }
        if (target.CoverLocked) { src.CoverKey = target.CoverKey; src.CoverBlurhash = target.CoverBlurhash; src.CoverAspect = target.CoverAspect; }
        var ids = Metadata.MetadataService.ParseIds(target.ProviderIds);
        foreach (var (k, v) in Metadata.MetadataService.ParseIds(src.ProviderIds)) ids.TryAdd(k, v);
        src.ProviderIds = System.Text.Json.JsonSerializer.Serialize(ids);
        src.LockedFields = target.LockedFields;
        src.CoverLocked = target.CoverLocked;
        src.MetadataFetchedAt = target.MetadataFetchedAt;
        src.MetadataCheckedAt = target.MetadataCheckedAt;
    }

    /// <summary>The language of a book of text: what its folders say, else what its own words say, else what the file says of itself, which is often wrong.</summary>
    internal static void Hear(Item i, Library lib)
    {
        if (NameParser.LanguageOf(i.Path, lib.PathList) is { } marked) { i.Language = marked; i.LanguageFrom = "name"; return; }
        if (i.Format == ItemFormat.Epub && Metadata.Tongue.Of(Metadata.Tongue.Passage(i.Path), Metadata.Languages.Two(i.Language)) is { } heard) { i.Language = heard; i.LanguageFrom = "text"; return; }
        i.LanguageFrom = "file";
    }

    private static string? FindFolderImage(string folder, bool anyImage)
    {
        if (!Directory.Exists(folder)) return null;
        var imgs = Directory.EnumerateFiles(folder).Where(f => ArchiveService.IsImageName(f) && !Beside.IsPicture(f)).ToList();
        var named = imgs.FirstOrDefault(f => SeriesCoverNames.Contains(Path.GetFileNameWithoutExtension(f).ToLowerInvariant()));
        if (named != null) return named;
        if (!anyImage) return null;
        return imgs.Count == 1 ? imgs[0] : imgs.OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault();
    }

    private static IEnumerable<string> WalkDirectories(string root)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            yield return dir;
            foreach (var sub in SafeDirs(dir).OrderByDescending(d => d, NaturalComparer.Instance)) stack.Push(sub);
        }
    }

    private static IEnumerable<string> SafeDirs(string dir)
    {
        try
        {
            return Directory.GetDirectories(dir).Where(d =>
            {
                var n = Path.GetFileName(d);
                if (n.StartsWith('.') || n.Equals("__MACOSX", StringComparison.OrdinalIgnoreCase) || n.Equals("@eaDir", StringComparison.OrdinalIgnoreCase)) return false;
                try { return (File.GetAttributes(d) & (FileAttributes.Hidden | FileAttributes.System)) == 0; } catch { return false; }
            }).ToList();
        }
        catch { return []; }
    }

    private static bool IsUnderIgnoredFolder(string root, string dir)
    {
        var rel = Rel(root, dir);
        // "Maps" and "Arts" in the folder of a series hold the maps of its world and pictures about it, and are not books of pictures. At the top of the library, it is a series like any other.
        return rel.Split('/') is var parts && (parts.Any(seg => IgnoredImageFolder().IsMatch(seg)) || parts.Skip(1).Any(seg => seg.ToLowerInvariant() is "maps" or "arts"));
    }

    private static bool LooksLikeFileName(string s) => Regex.IsMatch(s, @"\.(epub|pdf|cbz|cbr)$|^[\w-]+_\d+$", RegexOptions.IgnoreCase);

    private static string Rel(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    private static bool PathEquals(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);
}
