using System.Text.RegularExpressions;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using AthenaeumServer.Podcasts;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Api;

/// <summary>
/// An administrator deletes a book, an episode or a whole series, files included. What would go is shown first; nothing outside of the folders of the
/// library is ever touched, and what is in a folder without being known here stays unless it is asked for.
/// </summary>
public static partial class DeleteEndpoints
{
    /// <summary>What goes: the books themselves, what came with them (covers, information, playlists), and what else is in their folders.</summary>
    private sealed record Plan(Library Library, List<Item> Items, List<string> Media, List<string> Companions, List<string> Others, List<string> Folders, long Bytes, string? Problem);

    public static void MapDeletion(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin").RequireAuthorization("admin");
        foreach (var of in new[] { "items", "series" })
        {
            var item = of == "items";
            admin.MapGet($"/{of}/{{id:int}}/files", async (int id, AppDb db, CancellationToken ct) => await PlanAsync(db, item, id, ct) is { } p ? Results.Ok(new
            {
                files = p.Media.Count + p.Companions.Count, media = p.Media.Count, books = p.Items.Count, bytes = p.Bytes, p.Problem,
                sample = p.Media.Take(6), others = p.Others.Count, otherNames = p.Others.Take(6).Select(Path.GetFileName), folders = p.Folders.Count(f => Directory.Exists(f)),
                feed = item ? null : await db.PodcastFeeds.Where(f => f.SeriesId == id).Select(f => new { f.Id, f.Title }).FirstOrDefaultAsync(ct),
            }) : Results.NotFound());

            // "expect" is the number of files that were shown: if there are others since, it is asked again.
            admin.MapDelete($"/{of}/{{id:int}}", async (int id, int expect, HttpContext ctx, AppDb db, LibraryScanner scanner, UserService users, ILoggerFactory logs, CancellationToken ct, bool others = false, bool unsubscribe = true) =>
            {
                if (await PlanAsync(db, item, id, ct) is not { } p) return Results.NotFound();
                if (p.Problem != null) return Results.BadRequest(new { error = p.Problem });
                if (p.Media.Count + p.Companions.Count != expect) return Results.Json(new { error = "Le dossier a changé entre-temps. Regardez de nouveau ce qui sera effacé." }, statusCode: 409);
                var log = logs.CreateLogger("Deletion");
                log.LogWarning("{User} deletes {Count} files of {Library}: {First}", ctx.User.Identity?.Name, expect + (others ? p.Others.Count : 0), p.Library.Name, p.Media.FirstOrDefault());
                // From here on it goes to the end, whether the browser waits or not.
                return Results.Ok(await RunAsync(db, p, item ? null : id, others, unsubscribe, scanner, users, log, CancellationToken.None));
            });
        }
    }

    /// <summary>What comes with books: pictures, information, playlists, checksums. Anything else may be somebody's.</summary>
    [GeneratedRegex(@"\.(?:jpe?g|png|webp|gif|bmp|nfo|info|json|opf|xml|url|webloc|cue|m3u8?|pls|log|sfv|md5|sha\d*|torrent|lrc|srt|vtt|txt)$|^(?:thumbs\.db|desktop\.ini|\.ds_store|\._.*)$", RegexOptions.IgnoreCase)] private static partial Regex ComesWith();

    private static async Task<Plan?> PlanAsync(AppDb db, bool item, int id, CancellationToken ct)
    {
        var items = await db.Items.AsNoTracking().Include(i => i.Tracks).Where(i => item ? i.Id == id : i.SeriesId == id).ToListAsync(ct);
        if (items.Count == 0 || await db.Libraries.AsNoTracking().FirstOrDefaultAsync(l => l.Id == items[0].LibraryId, ct) is not { } lib) return null;
        var roots = lib.PathList.Select(Full).ToList();
        string? problem = null;
        if (items.Any(i => !roots.Any(r => Under(r, i.Path) && Directory.Exists(r)))) problem = "Le dossier de la bibliothèque n'est pas accessible.";
        // The folders of every library, this one or another: none of them goes, even empty.
        var every = (await db.Libraries.AsNoTracking().ToListAsync(ct)).SelectMany(l => l.PathList).Select(Full).ToList();

        var media = new List<string>(); var mine = items.Select(i => i.Id).ToHashSet();
        foreach (var i in items)
            media.AddRange((i.Format switch
            {
                ItemFormat.Audio => i.Tracks.Select(t => t.Path),
                ItemFormat.ImageFolder => (i.Pages ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(p => Path.Combine(i.Path, p)),
                _ => [i.Path],
            }).Where(File.Exists));
        media = media.Select(Full).Where(f => roots.Any(r => Under(r, f))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        // The folders where nothing else that is known here lives, from the one of the book upwards.
        var rest = (await db.Items.AsNoTracking().Where(i => !mine.Contains(i.Id)).Select(i => i.Path).ToListAsync(ct)).Select(Full).ToList();
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var busy = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Every folder above a book that stays, stays.
        foreach (var r in rest) for (var d = r; d != null && busy.Add(d); d = Path.GetDirectoryName(d)) { }
        foreach (var r in every) for (var d = r; d != null && busy.Add(d); d = Path.GetDirectoryName(d)) { }
        foreach (var f in media.Select(Path.GetDirectoryName).Concat(items.Where(i => i.Format is ItemFormat.Audio or ItemFormat.ImageFolder && Directory.Exists(i.Path)).Select(i => Full(i.Path))).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
            for (var d = f; d != null && !busy.Contains(d) && roots.Any(r => Under(r, d)); d = Path.GetDirectoryName(d)) folders.Add(d);

        var companions = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var others = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var known = media.ToHashSet(StringComparer.OrdinalIgnoreCase);
        // What was written next to them.
        var owners = items.Select(i => $"i{i.Id}").ToList();
        if (!item || !await db.Items.AnyAsync(i => i.SeriesId == items[0].SeriesId && i.Id != id, ct)) owners.Add($"s{items[0].SeriesId}");
        foreach (var some in owners.Chunk(500))
            foreach (var n in await db.BesideNotes.AsNoTracking().Where(n => some.Contains(n.Owner)).Select(n => n.Files).ToListAsync(ct)) foreach (var f in n.Split('\n').Where(f => f.Length > 0 && File.Exists(f) && Beside.Is(f))) companions.Add(Full(f));
        // The same name as the book: "Dune.nfo", "Dune.jpg".
        var stays = rest.Select(r => Path.ChangeExtension(r, null)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var g in items.Where(i => i.Format is not ItemFormat.ImageFolder && File.Exists(i.Path)).GroupBy(i => Path.GetDirectoryName(Full(i.Path))!, StringComparer.OrdinalIgnoreCase))
        {
            var stems = g.Select(i => Path.ChangeExtension(Full(i.Path), null)).Where(s => !stays.Contains(s)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Files(g.Key, false)) if (ComesWith().IsMatch(Path.GetFileName(f)) && !known.Contains(f) && stems.Contains(Path.ChangeExtension(f, null))) companions.Add(f);
        }
        foreach (var top in folders.Where(f => Path.GetDirectoryName(f) is not { } up || !folders.Contains(up)))
            foreach (var f in Files(top, true)) if (!known.Contains(f) && !companions.Contains(f)) (ComesWith().IsMatch(Path.GetFileName(f)) || Themes.Is(f) || Beside.Is(f) ? companions : others).Add(f);

        long Size(string f) { try { return new FileInfo(f).Length; } catch (IOException) { return 0; } }
        return new(lib, items, media, [.. companions], [.. others.Order(StringComparer.OrdinalIgnoreCase)], [.. folders.OrderByDescending(f => f.Length)], media.Concat(companions).Sum(Size), problem);
    }

    private static string Full(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    private static bool Under(string root, string path) => Full(path).StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>A link to another place is not followed: what it leads to is not in this folder.</summary>
    private static List<string> Files(string folder, bool deep)
    {
        try { return Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = deep, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint, MatchType = MatchType.Simple }).Select(Full).ToList(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    private static async Task<object> RunAsync(AppDb db, Plan p, int? series, bool others, bool unsubscribe, LibraryScanner scanner, UserService users, ILogger log, CancellationToken ct)
    {
        // What is left of a series is not "changed by hand" for having lost a book.
        ByHand.Now = null;
        var failed = new List<object>(); var done = 0;
        void Delete(string f)
        {
            try
            {
                if (!File.Exists(f)) { done++; return; }
                if ((File.GetAttributes(f) & FileAttributes.ReadOnly) != 0) File.SetAttributes(f, File.GetAttributes(f) & ~FileAttributes.ReadOnly);
                File.Delete(f); done++;
            }
            catch (UnauthorizedAccessException) { failed.Add(new { file = f, why = "Le serveur n'a pas le droit d'effacer ce fichier." }); }
            catch (IOException ex) { log.LogWarning(ex, "Cannot delete {File}", f); failed.Add(new { file = f, why = "Ce fichier est utilisé en ce moment." }); }
        }
        await Task.Run(() =>
        {
            foreach (var f in p.Media) Delete(f);
            // Some of the books are still there: what goes with them stays too.
            if (failed.Count == 0) foreach (var f in p.Companions.Concat(others ? p.Others : [])) Delete(f);
            foreach (var d in p.Folders)
                try { if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.LogInformation("{Folder} stays: {Message}", d, ex.Message); }
        }, ct);

        bool Gone(Item i) => i.Format switch { ItemFormat.Audio => i.Tracks.All(t => !File.Exists(t.Path)), ItemFormat.ImageFolder => (i.Pages ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).All(x => !File.Exists(Path.Combine(i.Path, x))), _ => !File.Exists(i.Path) };
        var gone = p.Items.Where(Gone).Select(i => i.Id).ToList(); var shelf = p.Items[0].SeriesId;
        foreach (var ids in gone.Chunk(500))
        {
            // The subscription does not bring back what was deleted.
            await db.PodcastEpisodes.Where(e => e.ItemId != null && ids.Contains(e.ItemId.Value)).ExecuteUpdateAsync(u => u.SetProperty(e => e.State, EpisodeState.Removed).SetProperty(e => e.Path, (string?)null).SetProperty(e => e.ItemId, (int?)null).SetProperty(e => e.Mine, false), ct);
            await db.Progress.Where(x => ids.Contains(x.ItemId)).ExecuteDeleteAsync(ct);
            await db.Items.Where(i => ids.Contains(i.Id)).ExecuteDeleteAsync(ct);
            var notes = ids.Select(i => $"i{i}").ToList();
            await db.BesideNotes.Where(n => notes.Contains(n.Owner)).ExecuteDeleteAsync(ct);
        }
        var left = await db.Items.AnyAsync(i => i.SeriesId == shelf, ct);
        if (!left)
        {
            if (series != null && unsubscribe) await db.PodcastFeeds.Where(f => f.SeriesId == series).ExecuteDeleteAsync(ct);
            else await db.PodcastFeeds.Where(f => f.SeriesId == shelf).ExecuteUpdateAsync(u => u.SetProperty(f => f.SeriesId, (int?)null), ct);
            await db.BesideNotes.Where(n => n.Owner == $"s{shelf}").ExecuteDeleteAsync(ct);
            await db.Series.Where(s => s.Id == shelf).ExecuteDeleteAsync(ct);
        }
        // Its numbers, its cover and its authors without the book that went.
        else await scanner.ReadAgainAsync(shelf, [], ct);
        users.Invalidate();
        log.LogInformation("Deleted: {Done} files, {Failed} could not be", done, failed.Count);
        return new { deleted = done, failed, left = others ? 0 : p.Others.Count, series = left ? shelf : (int?)null, books = gone.Count };
    }
}
