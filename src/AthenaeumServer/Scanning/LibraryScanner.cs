using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.RegularExpressions;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Scanning;

/// <summary>One thing the scanner found on disk, before it is read.</summary>
public record Candidate(string Path, ItemFormat Format, string GroupKey, string SeriesName, string SeriesFolder,
    string Signature, long Size, List<string> AudioFiles, ParsedName? RootParse);

/// <summary>Everything read from one item, ready to be written.</summary>
public class ItemData
{
    public required Candidate C { get; init; }
    public Item Item { get; } = new();
    public List<AudioTrack> Tracks { get; } = [];
    public List<AudioChapter> Chapters { get; } = [];
    public string? MetaSeries { get; set; }
    public double? MetaSeriesIndex { get; set; }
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
        { ".cbz", ".zip", ".cbr", ".rar", ".cb7", ".7z", ".pdf", ".epub" };

    private static readonly string[] SeriesCoverNames = ["cover", "folder", "poster", "series", "couverture"];

    [GeneratedRegex(@"^(specials?|extras?|bonus|one[- ]?shots?|omake|hors[- ]?s[ée]ries?|(tomes?|vol(ume)?s?|book|livre|t|v)\s*\.?\s*\d+(\s.*)?)$", RegexOptions.IgnoreCase)]
    private static partial Regex ClimbFolder();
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
            status.Error($"{lib.Name}: {msg}");
            var fail = new ScanResult(lib.Id, lib.Name, started, sw.Elapsed.TotalSeconds, 0, 0, 0, 0, 0, 1, msg);
            status.Finish(fail);
            return fail;
        }

        // 1. Discover
        var candidates = new List<Candidate>();
        foreach (var root in roots.Where(Directory.Exists))
        {
            ct.ThrowIfCancellationRequested();
            candidates.AddRange(lib.Kind switch
            {
                LibraryKind.Audiobook => DiscoverAudiobooks(root, lib),
                LibraryKind.Podcast => DiscoverPodcasts(root, lib),
                _ => DiscoverBooks(root, lib),
            });
        }

        // 2. Compare with the database
        Dictionary<string, (int Id, string Signature)> existing;
        await using (var db = await dbf.CreateDbContextAsync(ct))
            existing = await db.Items.Where(i => i.LibraryId == lib.Id).Select(i => new { i.Path, i.Id, i.Signature })
                .ToDictionaryAsync(i => i.Path, i => (i.Id, i.Signature), StringComparer.OrdinalIgnoreCase, ct);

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
                    try { results.Add(Read(c, lib)); }
                    catch (Exception ex)
                    {
                        Interlocked.Increment(ref errors);
                        status.Error($"{Path.GetFileName(c.Path)}: {ex.Message}");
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
        var onlineRoots = roots.Where(Directory.Exists).ToList();
        var gone = existing.Where(e => !present.Contains(e.Key) && onlineRoots.Any(r => e.Key.StartsWith(r, StringComparison.OrdinalIgnoreCase)))
            .Select(e => e.Value.Id).ToList();
        status.SetPhase("finalizing");
        await using (var db = await dbf.CreateDbContextAsync(ct))
        {
            if (gone.Count > 0) await db.Items.Where(i => gone.Contains(i.Id)).ExecuteDeleteAsync(ct);
            await RefreshSeriesAsync(db, lib, ct);
            await db.Libraries.Where(l => l.Id == lib.Id).ExecuteUpdateAsync(s => s.SetProperty(l => l.LastScanAt, DateTime.UtcNow), ct);
        }

        var result = new ScanResult(lib.Id, lib.Name, started, Math.Round(sw.Elapsed.TotalSeconds, 1), candidates.Count, added, updated, gone.Count, unchanged, errors,
            offline.Count > 0 ? $"Dossiers hors ligne ignorés : {string.Join(", ", offline)}" : null);
        status.Finish(result);
        log.LogInformation("Scan {Library}: {Found} found, {Added} added, {Updated} updated, {Removed} removed, {Errors} errors in {Seconds}s",
            lib.Name, result.Found, added, updated, gone.Count, errors, result.Seconds);
        return result;
    }

    // ---------------------------------------------------------------- discovery

    private IEnumerable<Candidate> DiscoverBooks(string root, Library lib)
    {
        foreach (var dir in WalkDirectories(root))
        {
            string[] files;
            try { files = Directory.GetFiles(dir); } catch { continue; }
            var books = files.Where(f => BookExtensions.Contains(Path.GetExtension(f)) && !Path.GetFileName(f).StartsWith('.')).ToList();

            foreach (var f in books)
            {
                var fi = new FileInfo(f);
                var (key, name, folder, rootParse) = GroupForFile(root, f, books.Count, lib);
                var fmt = Path.GetExtension(f).ToLowerInvariant() switch { ".pdf" => ItemFormat.Pdf, ".epub" => ItemFormat.Epub, _ => ItemFormat.Archive };
                yield return new Candidate(f, fmt, key, name, folder, $"{fi.Length}:{fi.LastWriteTimeUtc.Ticks}", fi.Length, [], rootParse);
            }

            // A folder of loose images is one book (the whole Hentai library is like this).
            if (books.Count == 0 && lib.ImageFolders && !PathEquals(dir, root) && !IsUnderIgnoredFolder(root, dir))
            {
                var imgs = files.Where(ArchiveService.IsImageName).Select(f => new FileInfo(f)).ToList();
                if (imgs.Count >= 10)
                {
                    var parent = Path.GetDirectoryName(dir)!;
                    string key, name, folder; ParsedName? rp = null;
                    if (PathEquals(parent, root))
                    {
                        rp = NameParser.ParseRootName(Path.GetFileName(dir), lib.Kind);
                        if (rp?.Series != null) { key = "name:" + NameParser.Normalize(rp.Series); name = rp.Series; folder = dir; }
                        else { key = "dir:" + Rel(root, dir); name = NameParser.CleanSeriesName(Path.GetFileName(dir)); folder = dir; }
                    }
                    else { key = "dir:" + Rel(root, parent); name = NameParser.CleanSeriesName(Path.GetFileName(parent)); folder = parent; }
                    var sig = $"{imgs.Count}:{imgs.Sum(i => i.Length)}:{imgs.Max(i => i.LastWriteTimeUtc.Ticks)}";
                    yield return new Candidate(dir, ItemFormat.ImageFolder, key, name, folder, sig, imgs.Sum(i => i.Length), [], rp);
                }
            }
        }
    }

    /// <summary>Decides which series a book file belongs to.</summary>
    private (string Key, string Name, string Folder, ParsedName? RootParse) GroupForFile(string root, string file, int booksInFolder, Library lib)
    {
        var folder = Path.GetDirectoryName(file)!;
        // Climb out of "Tome 01", "Specials", and single-book folders named like their file ("08.5 - Amongst the Fallen").
        while (!PathEquals(folder, root))
        {
            var name = Path.GetFileName(folder);
            var single = booksInFolder == 1 && NameParser.IsBookFolder(name, Path.GetFileNameWithoutExtension(file));
            if (!ClimbFolder().IsMatch(name) && !single) break;
            folder = Path.GetDirectoryName(folder)!;
            booksInFolder = 0;
        }

        if (PathEquals(folder, root))
        {
            var rp = NameParser.ParseRootName(Path.GetFileNameWithoutExtension(file), lib.Kind);
            if (rp?.Series != null) return ("name:" + NameParser.Normalize(rp.Series), rp.Series, root, rp);
            return ("file:" + Rel(root, file), NameParser.CleanSeriesName(Path.GetFileNameWithoutExtension(file)), root, null);
        }
        return ("dir:" + Rel(root, folder), NameParser.CleanSeriesName(Path.GetFileName(folder)), folder, null);
    }

    private IEnumerable<Candidate> DiscoverAudiobooks(string root, Library lib)
    {
        // Group audio files by book folder; "CD1"/"Disc 2" sub-folders merge into their parent.
        var books = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in WalkDirectories(root))
        {
            List<string> audioFiles;
            try { audioFiles = Directory.EnumerateFiles(dir).Where(f => AudioProbe.AudioExtensions.Contains(Path.GetExtension(f)) && !Themes.Is(f)).ToList(); }
            catch { continue; }
            if (audioFiles.Count == 0) continue;

            if (PathEquals(dir, root))
            {
                // Loose files in the root: one book each.
                foreach (var f in audioFiles) books[f] = [f];
                continue;
            }
            var bookDir = DiscFolder().IsMatch(Path.GetFileName(dir)) && !PathEquals(Path.GetDirectoryName(dir)!, root) ? Path.GetDirectoryName(dir)! : dir;
            if (!books.TryGetValue(bookDir, out var list)) books[bookDir] = list = [];
            list.AddRange(audioFiles);
        }

        foreach (var (bookPath, files) in books)
        {
            files.Sort((a, b) => NaturalComparer.Instance.Compare(Rel(bookPath, a), Rel(bookPath, b)));
            var isFile = File.Exists(bookPath);
            var bookDir = isFile ? Path.GetDirectoryName(bookPath)! : bookPath;
            var infos = files.Select(f => new FileInfo(f)).ToList();
            var extra = isFile ? 0 : Directory.EnumerateFiles(bookDir)
                .Where(f => !AudioProbe.AudioExtensions.Contains(Path.GetExtension(f)))
                .Select(f => File.GetLastWriteTimeUtc(f).Ticks).DefaultIfEmpty(0).Max();
            var sig = $"{infos.Count}:{infos.Sum(i => i.Length)}:{infos.Max(i => i.LastWriteTimeUtc.Ticks)}:{extra}";

            string key, name, folder; ParsedName? rp = null;
            var parent = isFile ? root : Path.GetDirectoryName(bookPath)!;
            var bookName = isFile ? Path.GetFileNameWithoutExtension(bookPath) : Path.GetFileName(bookPath);
            if (PathEquals(parent, root))
            {
                rp = NameParser.ParseRootName(bookName, lib.Kind);
                if (rp?.Series != null) { key = "name:" + NameParser.Normalize(rp.Series); name = rp.Series; folder = bookDir; }
                else { key = (isFile ? "file:" : "dir:") + Rel(root, bookPath); name = NameParser.CleanSeriesName(bookName); folder = bookDir; }
            }
            else { key = "dir:" + Rel(root, parent); name = NameParser.CleanSeriesName(Path.GetFileName(parent)); folder = parent; }

            yield return new Candidate(bookPath, ItemFormat.Audio, key, name, folder, sig, infos.Sum(i => i.Length), files, rp);
        }
    }

    private IEnumerable<Candidate> DiscoverPodcasts(string root, Library lib)
    {
        foreach (var show in SafeDirs(root))
        {
            var showName = NameParser.CleanSeriesName(Path.GetFileName(show));
            foreach (var f in Directory.EnumerateFiles(show, "*", SearchOption.AllDirectories).Where(f => AudioProbe.AudioExtensions.Contains(Path.GetExtension(f)) && !Themes.Is(f)))
            {
                var fi = new FileInfo(f);
                yield return new Candidate(f, ItemFormat.Audio, "dir:" + Rel(root, show), showName, show, $"{fi.Length}:{fi.LastWriteTimeUtc.Ticks}", fi.Length, [f], null);
            }
        }
    }

    // ---------------------------------------------------------------- reading

    private ItemData Read(Candidate c, Library lib)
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
        it.Number = parsed.Number;
        it.NumberLabel = parsed.NumberLabel;
        it.NumberKind = parsed.NumberKind;
        // "Le Bureau des Affaires Occultes T02 Eric Fouassier 2022 FR": the trailer is the author, not a title.
        it.Title = c.RootParse != null && (c.RootParse.Author != null || c.RootParse.Title == null) ? c.RootParse.Title : parsed.Title;
        it.Year = parsed.Year ?? c.RootParse?.Year;
        it.IsSpecial = parsed.IsSpecial;
        it.Language = parsed.Language ?? c.RootParse?.Language;
        if (c.RootParse?.Author != null) it.Authors = c.RootParse.Author;
        if (parsed.Narrator != null) it.Narrators = parsed.Narrator;

        byte[]? cover = null;
        switch (c.Format)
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
                var e = EpubService.Read(c.Path);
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
                    }
                    if (e.CoverEntry != null) cover = EpubService.ReadEntry(c.Path, e.CoverEntry);
                }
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
        Series SeriesFor(ItemData d)
        {
            var key = d.Item.Series?.GroupKey ?? d.C.GroupKey;
            var name = d.Item.Series?.Name ?? d.C.SeriesName;
            if (!series.TryGetValue(key, out var s))
            {
                s = new Series
                {
                    LibraryId = lib.Id, GroupKey = key, Name = name, SortName = NameParser.SortName(name), FolderPath = d.C.SeriesFolder,
                    AddedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
                };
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
            var s = SeriesFor(d);
            var src = d.Item;
            src.Series = null;
            if (!existing.TryGetValue(d.C.Path, out var target))
            {
                target = src;
                target.AddedAt = DateTime.UtcNow;
                target.Series = s;
                target.Tracks = d.Tracks;
                target.Chapters = d.Chapters;
                db.Items.Add(target);
                added++;
            }
            else
            {
                src.Id = target.Id;
                src.AddedAt = target.AddedAt;
                src.SeriesId = target.SeriesId;
                KeepCuratedFields(target, src);
                db.Entry(target).CurrentValues.SetValues(src);
                target.Series = s;
                target.UpdatedAt = DateTime.UtcNow;
                db.AudioTracks.RemoveRange(target.Tracks);
                db.AudioChapters.RemoveRange(target.Chapters);
                target.Tracks = d.Tracks;
                target.Chapters = d.Chapters;
                updated++;
            }
            s.UpdatedAt = DateTime.UtcNow;
            db.ChangeTracker.DetectChanges();
            if (++n % 250 == 0) await db.SaveChangesAsync(ct);
        }
        db.ChangeTracker.DetectChanges();
        await db.SaveChangesAsync(ct);
        return (added, updated);
    }

    /// <summary>Recomputes counts, ordering, covers and searchable text for every series of the library.</summary>
    private async Task RefreshSeriesAsync(AppDb db, Library lib, CancellationToken ct)
    {
        await db.Series.Where(s => s.LibraryId == lib.Id && !db.Items.Any(i => i.SeriesId == s.Id)).ExecuteDeleteAsync(ct);

        var all = await db.Series.Where(s => s.LibraryId == lib.Id).Include(s => s.Items).ToListAsync(ct);
        var themes = new Themes.Finder(lib.PathList);
        foreach (var s in all)
        {
            // Files without a number, of one saga that has a place for each of them.
            var saga = s.Items.Count > 1 && s.Items.All(i => i.Number == null && i.SagaNumber != null && i.Saga != null) && s.Items.Select(i => Metadata.MetadataService.SagaKey(i.Saga)).Distinct().Count() == 1;
            var ordered = s.Items
                .OrderBy(i => i.IsSpecial)
                .ThenBy(i => i.Number ?? (saga ? i.SagaNumber : null) ?? (lib.Kind is LibraryKind.Audiobook or LibraryKind.Podcast ? i.Year ?? double.MaxValue : double.MaxValue))
                .ThenBy(i => i.FileName, NaturalComparer.Instance)
                .ToList();
            if (lib.Kind == LibraryKind.Podcast) ordered = s.Items.OrderByDescending(i => i.PublishedAt).ThenBy(i => i.FileName, NaturalComparer.Instance).ToList();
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
            if (Free("language", s.Language)) s.Language = ordered.Select(i => i.Language).FirstOrDefault(p => p != null);
            // The summary of the only volume, or the one that every volume repeats, is that of the series.
            if (!locked.Contains("summary") && !online && (ordered.Count == 1 || ordered.Select(i => i.Summary).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().Count() == 1))
                s.Summary = lead.Summary ?? ordered.FirstOrDefault(i => !string.IsNullOrWhiteSpace(i.Summary))?.Summary;
            s.SortName = NameParser.SortName(s.Name);
            var parent = Path.GetDirectoryName(s.FolderPath);
            var umbrella = parent != null && !lib.PathList.Any(r => PathEquals(r, parent)) && !lib.PathList.Any(r => PathEquals(r, s.FolderPath)) ? Path.GetFileName(parent) : "";
            s.SearchText = NameParser.Normalize($"{s.Name} {s.OriginalName} {umbrella} {s.Authors} {s.Artists} {s.Narrators} {string.Join(' ', ordered.Select(i => i.Title))}");

            // Music for the page: "theme.mp3" in the folder of the series, or in that of one book.
            if (!locked.Contains("theme") && !Themes.Sent(s.Theme)) s.Theme = themes.In(s.FolderPath);
            foreach (var i in ordered.Where(i => !Themes.Sent(i.Theme) && !i.LockedFields.Split(',').Contains("theme")))
                i.Theme = (i.Format == ItemFormat.Audio && Path.GetExtension(i.Path).Length == 0 || i.Format == ItemFormat.ImageFolder ? i.Path : Path.GetDirectoryName(i.Path)) is { } own && !PathEquals(own, s.FolderPath) ? themes.In(own) : null;

            if (!s.CoverLocked)
            {
                var folderCover = lib.Kind is LibraryKind.Audiobook && ordered.Count == 1 ? null : FindFolderImage(s.FolderPath, anyImage: false);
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
        if (target.Saga != null || locked.Contains("saga")) (src.Saga, src.SagaNumber) = (target.Saga, target.SagaNumber);
        (src.Guests, src.Theme, src.WorkId, src.Sources) = (target.Guests, target.Theme, target.WorkId, target.Sources);
        src.Genres = Pick("genres", src.Genres, target.Genres);
        src.Publisher = Pick("publisher", src.Publisher, target.Publisher);
        src.Language = Pick("language", src.Language, target.Language);
        src.Isbn = Pick("isbn", src.Isbn, target.Isbn);
        src.Year = Pick("year", src.Year, target.Year);
        src.Tags = target.Tags; src.AgeRating = target.AgeRating; src.Rating = target.Rating;
        if (locked.Contains("number")) { src.Number = target.Number; src.NumberKind = target.NumberKind; src.NumberLabel = target.NumberLabel; }
        if (target.CoverLocked) { src.CoverKey = target.CoverKey; src.CoverBlurhash = target.CoverBlurhash; src.CoverAspect = target.CoverAspect; }
        var ids = Metadata.MetadataService.ParseIds(target.ProviderIds);
        foreach (var (k, v) in Metadata.MetadataService.ParseIds(src.ProviderIds)) ids.TryAdd(k, v);
        src.ProviderIds = System.Text.Json.JsonSerializer.Serialize(ids);
        src.LockedFields = target.LockedFields;
        src.CoverLocked = target.CoverLocked;
        src.MetadataFetchedAt = target.MetadataFetchedAt;
        src.MetadataCheckedAt = target.MetadataCheckedAt;
    }

    private static string? FindFolderImage(string folder, bool anyImage)
    {
        if (!Directory.Exists(folder)) return null;
        var imgs = Directory.EnumerateFiles(folder).Where(ArchiveService.IsImageName).ToList();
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
        return rel.Split('/').Any(seg => IgnoredImageFolder().IsMatch(seg));
    }

    private static bool LooksLikeFileName(string s) => Regex.IsMatch(s, @"\.(epub|pdf|cbz|cbr)$|^[\w-]+_\d+$", RegexOptions.IgnoreCase);

    private static string Rel(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    private static bool PathEquals(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);
}
