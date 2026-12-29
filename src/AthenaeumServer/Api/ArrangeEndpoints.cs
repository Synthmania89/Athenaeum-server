using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Metadata;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Api;

/// <summary>What one folder stands for. Role: null lets the library decide again.</summary>
public record FolderSaid(string Path, FolderRole? Role);
public record GroupEditInput(string? Name = null, string? Summary = null, bool AutoName = false);
public record MergeInput(int Into);
public record MakerInput(string Key, List<ShelfOn>? Parts = null, int? Rows = null, string? Name = null);

/// <summary>For an administrator: how the folders of a library are read, and how it is shown.</summary>
public static class ArrangeEndpoints
{
    /// <summary>A proxy hangs up after a minute or so: the answer comes before, and the work goes on.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(25);

    private static async Task<IResult> Doing(Task<int?> work)
    {
        if (await Task.WhenAny(work, Task.Delay(Patience)) != work) return Results.Ok(new { running = true });
        return await work is { } moved ? Results.Ok(new { moved }) : Results.BadRequest(new { error = "Aucun dossier de cette bibliothèque n'est accessible." });
    }

    public static void MapArrange(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin").RequireAuthorization("admin");

        // ---------------- folders
        admin.MapGet("/libraries/{id:int}/layout", async (int id, AppDb db, CancellationToken ct) =>
        {
            if (await db.Libraries.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, ct) is not { } lib) return Results.NotFound();
            return Results.Ok(new
            {
                lib.Id, lib.Name, lib.Kind, lib.Category, lib.SagaPages, layout = Layout.Of(lib), usual = Layout.Default(lib.Kind), changed = lib.Layout != null, scanned = lib.LastScanAt,
                before = await db.Arrangements.AsNoTracking().Where(a => a.LibraryId == id).OrderByDescending(a => a.Id).Select(a => new { a.Id, a.At, a.Why }).ToListAsync(ct),
            });
        });
        // Nothing is changed: what would be, folder by folder and series by series.
        admin.MapPost("/libraries/{id:int}/layout/try", async (int id, Layout input, AppDb db, LibraryScanner scanner, CancellationToken ct) =>
        {
            if (await db.Libraries.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, ct) is not { } lib) return Results.NotFound();
            var layout = Layout.Of(new Library { Kind = lib.Kind, Layout = input.Text(lib.Kind) });
            if (await scanner.TryAsync(id, layout, ct) is not { } t) return Results.BadRequest(new { error = "Aucun dossier de cette bibliothèque n'est accessible." });
            var folders = t.Plan.Holders.Concat(t.Plan.Series).OrderBy(n => n.Rel, NaturalComparer.Instance).ToList();
            var alone = t.Plan.Books.GroupBy(b => b.GroupKey).Where(g => !g.Key.StartsWith("dir:", StringComparison.Ordinal) || g.First().SeriesFolder == g.First().Path).ToList();
            var known = (await db.Items.AsNoTracking().Where(i => i.LibraryId == id && i.MetadataFetchedAt == null && i.Authors == null && i.Artists == null && i.Series!.MetadataFetchedAt == null && i.Series.Authors == null).OrderBy(i => i.Path).Select(i => i.Path).ToListAsync(ct));
            const int most = 1500, some = 300;
            return Results.Ok(new
            {
                t.Books, t.Moves,
                counts = new
                {
                    authors = t.Plan.Holders.Count(h => h.Role == FolderRole.Author), artists = t.Plan.Holders.Count(h => h.Role == FolderRole.Artist), studios = t.Plan.Holders.Count(h => h.Role == FolderRole.Studio),
                    collections = t.Plan.Holders.Count(h => h.Role == FolderRole.Collection), series = t.Plan.Series.Count, alone = alone.Count(g => g.Count() == 1), unknown = known.Count,
                },
                folders = folders.Take(most).Select(n => new { path = n.Rel, name = n.Name, role = n.Role, sure = Math.Round(n.Sure, 2), why = n.Why, books = n.All().Count(), direct = n.Books.Count, holds = n.Inside.Count }),
                // The ones the server is not sure of, or that are not what their floor says.
                doubts = folders.Where(n => n.Why != "hand" && (n.Sure < .7 || (n.Why == "books" && n.Rel.Count(c => c == '/') is var f && f < layout.Levels.Count && layout.Levels[f] != n.Role && layout.Levels[f] != FolderRole.Auto && !(n.Role == FolderRole.Series)))).Take(some).Select(n => n.Rel),
                more = Math.Max(0, folders.Count - most), alone = alone.Where(g => g.Count() == 1).Take(some).Select(g => new { name = g.First().SeriesName, within = g.First().Within }), unknown = known.Take(100).Select(Path.GetFileName),
                made = t.Made.Take(some), changed = t.Changed.Take(some), gone = t.Gone.Take(some), totals = new { made = t.Made.Count, changed = t.Changed.Count, gone = t.Gone.Count },
            });
        });
        admin.MapPut("/libraries/{id:int}/layout", async (int id, Layout input, AppDb db, UserService users, LibraryScanner scanner, Background.ScanQueue queue, CancellationToken ct) =>
        {
            if (await db.Libraries.FindAsync([id], ct) is not { } lib) return Results.NotFound();
            var before = lib.Layout; var recordings = Layout.Of(lib).Audio;
            lib.Layout = input.Text(lib.Kind);
            await db.SaveChangesAsync(ct);
            users.Invalidate(); scanner.ForgetPlan(id);
            // One book for each file, or one for the folder: other books, that have to be read.
            if (lib.Kind == LibraryKind.Audiobook && Layout.Of(lib).Audio != recordings) { queue.Enqueue(id, false); return Results.Ok(new { running = true }); }
            return await Doing(scanner.ArrangeAsync(id, "layout", before, CancellationToken.None));
        });
        // One folder, without touching the rest: "this is an author".
        admin.MapPut("/libraries/{id:int}/layout/folder", async (int id, FolderSaid input, AppDb db, UserService users, LibraryScanner scanner, CancellationToken ct) =>
        {
            if (await db.Libraries.FindAsync([id], ct) is not { } lib) return Results.NotFound();
            var before = lib.Layout; var now = Layout.Of(lib); var said = new Dictionary<string, FolderRole>(now.Folders); var path = input.Path.Replace('\\', '/').Trim('/');
            if (path.Length == 0) return Results.BadRequest(new { error = "Dossier introuvable" });
            if (input.Role is { } role && role != FolderRole.Auto) said[path] = role; else said.Remove(path);
            lib.Layout = (now with { Folders = said }).Text(lib.Kind);
            await db.SaveChangesAsync(ct);
            users.Invalidate(); scanner.ForgetPlan(id);
            return await Doing(scanner.ArrangeAsync(id, "folder", before, CancellationToken.None));
        });
        admin.MapPost("/libraries/{id:int}/layout/back/{arrangement:int}", async (int id, int arrangement, UserService users, LibraryScanner scanner) =>
        {
            var work = scanner.GoBackAsync(id, arrangement, CancellationToken.None).ContinueWith(t => { users.Invalidate(); return t.Result; }, TaskScheduler.Default);
            if (await Task.WhenAny(work, Task.Delay(Patience)) != work) return Results.Ok(new { running = true });
            return await work ? Results.NoContent() : Results.NotFound();
        });

        // ---------------- shelves
        admin.MapGet("/libraries/{id:int}/view", async (int id, AppDb db, CancellationToken ct) =>
            await db.Libraries.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, ct) is { } lib ? Results.Ok(new { lib.Id, lib.Name, lib.Kind, lib.Category, view = LibraryView.Of(lib), usual = LibraryView.Default(lib.Kind) }) : Results.NotFound());
        admin.MapPut("/libraries/{id:int}/view", async (int id, LibraryView input, AppDb db, UserService users, CancellationToken ct) =>
        {
            if (await db.Libraries.FindAsync([id], ct) is not { } lib) return Results.NotFound();
            lib.View = input.Text(lib.Kind);
            await db.SaveChangesAsync(ct);
            users.Invalidate();
            return Results.NoContent();
        });
        // One author, one studio or one collection. Nothing in it: as the others again.
        admin.MapPut("/libraries/{id:int}/view/maker", async (int id, MakerInput input, AppDb db, UserService users, CancellationToken ct) =>
        {
            if (await db.Libraries.FindAsync([id], ct) is not { } lib || string.IsNullOrWhiteSpace(input.Key)) return Results.NotFound();
            var view = LibraryView.Of(lib); var makers = new Dictionary<string, MakerView>(view.Makers);
            if (input.Parts is { Count: > 0 } || input.Rows != null) makers[input.Key] = new(input.Parts, input.Rows, input.Name); else makers.Remove(input.Key);
            lib.View = (view with { Makers = makers }).Text(lib.Kind);
            await db.SaveChangesAsync(ct);
            users.Invalidate();
            return Results.NoContent();
        });

        // ---------------- one collection, one series
        admin.MapPut("/groups/{id:int}", async (int id, GroupEditInput input, AppDb db, CancellationToken ct) =>
        {
            if (await db.Groups.FindAsync([id], ct) is not { } g) return Results.NotFound();
            var locks = ByHand.Locks(g.LockedFields);
            if (input.AutoName) { locks.Remove("name"); g.Name = NameParser.CleanSeriesName(Path.GetFileName(g.Key)) is { Length: > 0 } name ? name : g.Name; }
            else if (!string.IsNullOrWhiteSpace(input.Name) && input.Name.Trim() != g.Name) { g.Name = input.Name.Trim() is { Length: > 200 } l ? l[..200] : input.Name.Trim(); locks.Add("name"); }
            if (input.Summary != null) { g.Summary = string.IsNullOrWhiteSpace(input.Summary) ? null : input.Summary.Trim(); locks.Add("summary"); }
            g.SortName = NameParser.SortName(g.Name); g.LockedFields = string.Join(',', locks); g.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        foreach (var which in new[] { "cover", "backdrop" })
        {
            admin.MapPost($"/groups/{{id:int}}/{which}", async (int id, IFormFile file, AppDb db, Media.ImageService images, CancellationToken ct) =>
            {
                if (await db.Groups.FindAsync([id], ct) is not { } g) return Results.NotFound();
                using var ms = new MemoryStream();
                await file.CopyToAsync(ms, ct);
                var bytes = ms.ToArray(); var key = Media.ImageService.KeyFor(Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(bytes)) + "|group-" + which);
                if ((which == "cover" ? images.Generate(bytes, key) : images.Generate(bytes, key, false, Media.ImageService.BackdropWidths)) is not { } t) return Results.BadRequest(new { error = "Image illisible" });
                if (which == "cover") g.CoverKey = t.Key; else g.BackdropKey = t.Key;
                g.LockedFields = string.Join(',', ByHand.Locks(g.LockedFields).Append(which).Distinct()); g.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
                return Results.Ok(new { key = t.Key });
            }).DisableAntiforgery();
            admin.MapDelete($"/groups/{{id:int}}/{which}", async (int id, AppDb db, CancellationToken ct) =>
            {
                if (await db.Groups.FindAsync([id], ct) is not { } g) return Results.NotFound();
                if (which == "cover") g.CoverKey = null; else g.BackdropKey = null;
                g.LockedFields = string.Join(',', ByHand.Locks(g.LockedFields).Where(l => l != which)); g.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
                return Results.NoContent();
            });
        }

        // Two pages that are the same saga: the books of this one go to the other.
        admin.MapPost("/series/{id:int}/merge", async (int id, MergeInput input, AppDb db, MetadataService meta, LibraryScanner scanner) =>
        {
            var ct = CancellationToken.None;
            var two = await db.Series.AsNoTracking().Include(s => s.Library).Where(s => s.Id == id || s.Id == input.Into).ToDictionaryAsync(s => s.Id, ct);
            if (id == input.Into || !two.TryGetValue(id, out var from) || !two.TryGetValue(input.Into, out var to)) return Results.NotFound();
            if (from.LibraryId != to.LibraryId || from.Library!.Kind is not (LibraryKind.Book or LibraryKind.Audiobook)) return Results.BadRequest(new { error = "Seules deux séries de livres d'une même bibliothèque peuvent être réunies." });
            var name = Titles.Shelf(to.Name);
            var before = ByHand.Now; ByHand.Now = null;
            // Those of the other page too: from now on somebody says that they are all of that saga.
            foreach (var i in await db.Items.Where(i => i.SeriesId == id || i.SeriesId == input.Into).ToListAsync(ct))
            {
                ByHand.Now = new(ByHand.Hand.Writes, true, i.Id);
                if (i.SeriesId == id) i.SagaNumber = i.SagaNumber ?? i.Number;
                i.Saga = name; i.LockedFields = string.Join(',', ByHand.Locks(i.LockedFields).Append("saga").Distinct());
                await db.SaveChangesAsync(ct);
            }
            ByHand.Now = null;
            await meta.ShelveAsync(from.LibraryId, name, ct);
            ByHand.Now = before;
            var there = await db.Items.AsNoTracking().Where(i => i.LibraryId == from.LibraryId && i.Saga == name).GroupBy(i => i.SeriesId).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefaultAsync(ct);
            return Results.Ok(new { series = there == 0 ? input.Into : there });
        });
    }
}
