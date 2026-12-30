using System.Text.Json;
using AthenaeumServer.Auth;
using AthenaeumServer.Background;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using AthenaeumServer.Scanning;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core.Features;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Care;

/// <summary>What is known of something on the quay: read in the file, then corrected by whoever puts it away.</summary>
public record Cargo(LibraryKind Kind, string? Title, string? Author = null, string? Series = null, double? Number = null, int? Year = null, string? Narrator = null, string? Language = null, string? Isbn = null, int Files = 1, int? Same = null, string? SameTitle = null);
public record PlaceInput(int LibraryId, int? Root, string? Title, string? Author, string? Series, double? Number, int? Year, string? Narrator, string? Path);

/// <summary>
/// The quay: files come in here, from a page or from a folder where they were dropped; somebody looks at what they are, and each goes to its place in a library.
/// Nothing in the libraries is ever replaced: a place that is taken is refused.
/// </summary>
public class Quay(AppOptions options, SettingsService settings, IDbContextFactory<AppDb> dbf, AudioProbe audio, ArchiveService archives, Plugins.NoticeHost news, ILogger<Quay> log)
{
    public static readonly HashSet<string> Books = new(StringComparer.OrdinalIgnoreCase) { ".epub", ".kepub", ".pdf", ".cbz", ".cbr", ".cb7", ".zip", ".rar", ".7z", ".mobi", ".azw", ".azw3", ".prc", ".fb2", ".fbz", ".txt", ".djvu", ".djv" };
    private static readonly HashSet<string> With = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp", ".opf", ".json", ".nfo", ".cue", ".xml" };
    public static bool Takes(string name) => Path.GetExtension(name) is var e && (Books.Contains(e) || AudioProbe.AudioExtensions.Contains(e) || With.Contains(e));
    private readonly SemaphoreSlim _one = new(1, 1);

    public string Folder { get { var f = settings.Get("quay.folder").Trim(); return f.Length > 0 && Path.IsPathRooted(f) ? f : Path.Combine(options.DataDir, "quay"); } }

    /// <summary>What was dropped in the folder by hand is written down; what went away from it is forgotten.</summary>
    public async Task LookAsync(CancellationToken ct)
    {
        await _one.WaitAsync(ct);
        try
        {
            Directory.CreateDirectory(Folder); await using var db = await dbf.CreateDbContextAsync(ct);
            var known = await db.Arrivals.Where(a => a.State == "waiting").ToListAsync(ct); var there = Directory.EnumerateFileSystemEntries(Folder).Where(p => !Path.GetFileName(p).StartsWith('.')).ToList();
            foreach (var gone in known.Where(a => !File.Exists(At(a)) && !Directory.Exists(At(a)))) db.Arrivals.Remove(gone);
            var fresh = 0;
            foreach (var p in there.Take(500))
            {
                var name = Path.GetFileName(p); if (known.Any(a => a.File.Split('/')[0].Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
                // One that is still being copied: next time.
                if (Newest(p) > DateTime.UtcNow.AddSeconds(-20)) continue;
                if (Directory.Exists(p) ? !Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories).Any(Takes) : !Takes(p) || With.Contains(Path.GetExtension(p))) continue;
                db.Arrivals.Add(new Arrival { File = name, Size = Weigh(p), About = JsonSerializer.Serialize(await ReadAsync(p, ct), Web) }); fresh++;
            }
            await db.SaveChangesAsync(ct); if (fresh > 0) news.Say(new("quay", "") { Count = fresh, Path = "/admin/quay" });
        }
        finally { _one.Release(); }
    }

    public static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };
    public string At(Arrival a) => Path.Combine(Folder, a.File.Replace('/', Path.DirectorySeparatorChar));
    private static DateTime Newest(string p) { try { return Directory.Exists(p) ? Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(Directory.GetLastWriteTimeUtc(p)).Max() : File.GetLastWriteTimeUtc(p); } catch (IOException) { return DateTime.UtcNow; } }
    private static long Weigh(string p) => Directory.Exists(p) ? Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) : new FileInfo(p).Length;

    /// <summary>A file that is sent, piece by piece to the disk. "Dune/01.mp3" belongs to "Dune", which is one thing.</summary>
    public async Task<(int Id, string? Error)> ReceiveAsync(string name, Stream from, int uid, string by, string batch, CancellationToken ct)
    {
        var parts = name.Replace('\\', '/').Split('/').Select(Names.Safe).Where(p => p.Length > 0).ToList(); if (parts.Count == 0 || parts.Count > 6 || !Takes(parts[^1])) return (0, "Ce type de fichier n'est pas un livre.");
        var top = Path.Combine(Folder, ".in", batch); Directory.CreateDirectory(top);
        var target = Names.Under(top, string.Join('/', parts)); if (target == null) return (0, "Ce nom de fichier ne va pas.");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!); var most = Math.Clamp(settings.GetInt("quay.maxMb"), 1, 100_000) * 1024L * 1024;
        try
        {
            await using (var to = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true))
            {
                var buffer = new byte[1 << 16]; long all = 0; int n;
                while ((n = await from.ReadAsync(buffer, ct)) > 0) { if ((all += n) > most) throw new InvalidDataException("Ce fichier est trop gros."); await to.WriteAsync(buffer.AsMemory(0, n), ct); }
            }
        }
        catch (InvalidDataException ex) { File.Delete(target); return (0, ex.Message); }
        catch { try { File.Delete(target); } catch (IOException) { } throw; }
        return (0, null);
    }

    /// <summary>Everything of one sending is here: each book, or each folder, becomes an arrival.</summary>
    public async Task<List<int>> LandAsync(string batch, int uid, string by, CancellationToken ct)
    {
        var top = Path.Combine(Folder, ".in", batch); if (!Directory.Exists(top)) return [];
        await _one.WaitAsync(ct); var made = new List<Arrival>();
        try
        {
            await using var db = await dbf.CreateDbContextAsync(ct);
            foreach (var p in Directory.EnumerateFileSystemEntries(top).ToList())
            {
                if (File.Exists(p) && With.Contains(Path.GetExtension(p))) { File.Delete(p); continue; }
                var name = Path.GetFileName(p); var to = Path.Combine(Folder, name); for (var n = 2; File.Exists(to) || Directory.Exists(to); n++) to = Path.Combine(Folder, $"{Path.GetFileNameWithoutExtension(name)} ({n}){(Directory.Exists(p) ? "" : Path.GetExtension(name))}");
                if (Directory.Exists(p)) Directory.Move(p, to); else File.Move(p, to);
                var a = new Arrival { File = Path.GetFileName(to), Size = Weigh(to), UserId = uid, By = by, About = JsonSerializer.Serialize(await ReadAsync(to, ct), Web) }; db.Arrivals.Add(a); made.Add(a);
            }
            await db.SaveChangesAsync(ct); Directory.Delete(top, true); if (made.Count > 0) news.Say(new("quay", made[0].File) { Count = made.Count, Detail = by, Path = "/admin/quay" });
        }
        finally { _one.Release(); }
        return [.. made.Select(a => a.Id)];
    }

    /// <summary>What the file says of itself, then what its name says; and whether this book is here already.</summary>
    private async Task<Cargo> ReadAsync(string path, CancellationToken ct)
    {
        var folder = Directory.Exists(path); var name = folder ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path); var files = folder ? Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Where(Takes).Order(StringComparer.OrdinalIgnoreCase).ToList() : [path];
        var first = files.FirstOrDefault(f => AudioProbe.AudioExtensions.Contains(Path.GetExtension(f))) ?? files.FirstOrDefault(f => Books.Contains(Path.GetExtension(f))) ?? path; var ext = Path.GetExtension(first).ToLowerInvariant(); Cargo c;
        try
        {
            if (AudioProbe.AudioExtensions.Contains(ext))
            {
                var t = audio.ReadTags(first, false); var p = NameParser.ParseItem(name, null, LibraryKind.Audiobook);
                c = new(LibraryKind.Audiobook, (files.Count(f => AudioProbe.AudioExtensions.Contains(Path.GetExtension(f))) > 1 ? t?.Album : t?.Title ?? t?.Album) ?? p.Title ?? name, t?.AlbumArtist ?? t?.Artist, null, p.Number, t?.Year, t?.Composer);
            }
            else if (ext is ".epub" or ".kepub" or ".mobi" or ".azw" or ".azw3" or ".prc" or ".fb2" or ".fbz" or ".txt")
            {
                var e = EpubService.Read(first); var p = NameParser.ParseItem(name, null, LibraryKind.Book);
                c = new(LibraryKind.Book, e?.Title ?? p.Title ?? name, e is { Authors.Count: > 0 } ? string.Join(", ", e.Authors) : null, e?.Series, e?.SeriesIndex ?? (e?.Series != null ? p.Number : null), e?.Year ?? p.Year, null, e?.Language, e?.Isbn);
            }
            else if (ext is ".pdf" or ".djvu" or ".djv") { var p = NameParser.ParseItem(name, null, LibraryKind.Book); c = new(LibraryKind.Book, p.Title ?? name, null, null, null, p.Year); }
            else
            {
                ComicInfo? ci = null; try { archives.ListArchivePages(first, out ci); } catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException) { }
                var p = NameParser.ParseRootName(name, LibraryKind.Comic) ?? NameParser.ParseItem(name, null, LibraryKind.Comic);
                c = new(LibraryKind.Comic, ci?.Title ?? p.Title, ci?.Writer, ci?.Series ?? p.Series ?? NameParser.CleanSeriesName(name), double.TryParse(ci?.Number, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : p.Number, p.Year);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogInformation("On the quay, {Name} could not be read: {Message}", name.OneLine(100), ex.Message.OneLine(200)); c = new(AudioProbe.AudioExtensions.Contains(ext) ? LibraryKind.Audiobook : LibraryKind.Book, name); }
        c = c with { Files = files.Count };
        await using var db = await dbf.CreateDbContextAsync(ct); var key = NameParser.Normalize(c.Title ?? c.Series ?? name); var isbn = c.Isbn;
        if (key.Length > 2)
        {
            var same = await db.Items.AsNoTracking().Where(i => isbn != null && i.Isbn == isbn || i.SearchText.Contains(key)).OrderBy(i => i.Id).Take(40).Select(i => new { i.Id, i.Title, i.FileName, i.Series!.Name, i.Isbn, i.Series.Library!.Kind, i.Number }).ToListAsync(ct);
            if (same.FirstOrDefault(s => s.Kind == LibraryKind.Audiobook == (c.Kind == LibraryKind.Audiobook) && (isbn != null && s.Isbn == isbn || NameParser.Normalize(s.Title ?? s.Name) == key && (c.Kind != LibraryKind.Comic || s.Number == c.Number))) is { } s) c = c with { Same = s.Id, SameTitle = s.Title ?? s.Name };
        }
        return c;
    }

    /// <summary>To its place. The folders that are missing are made; what is there already stays.</summary>
    public async Task<(string? Went, string? Error)> PlaceAsync(Arrival a, PlaceInput input, Library lib, CancellationToken ct)
    {
        var from = At(a); var folder = Directory.Exists(from); if (!folder && !File.Exists(from)) return (null, "Ce fichier n'est plus sur le quai.");
        var roots = lib.PathList.ToList(); if (roots.Count == 0 || roots[Math.Clamp(input.Root ?? 0, 0, roots.Count - 1)] is not { } root || !Directory.Exists(root)) return (null, "Le dossier de la bibliothèque n'est pas accessible.");
        var relative = input.Path?.Trim() is { Length: > 0 } p ? p : Names.Build(Names.Of(lib.Kind, settings), new(input.Title, input.Author, input.Series, input.Number, input.Year, input.Narrator));
        if (Names.Under(root, relative) is not { } target) return (null, "Donnez au moins un titre.");
        // A folder keeps the names of its files: it takes the place of the folder of the book.
        if (folder) { var parent = Path.GetDirectoryName(target)!; if (Path.GetFileName(parent).Equals(Path.GetFileName(target), StringComparison.OrdinalIgnoreCase) && Names.Under(root, Path.GetRelativePath(root, parent)) is { } up) target = up; } else target += Path.GetExtension(from).ToLowerInvariant();
        if (File.Exists(target) || Directory.Exists(target)) return (null, "Il y a déjà quelque chose à cette place. Changez le nom.");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (folder) await Task.Run(() => MoveFolder(from, target), ct); else await Task.Run(() => MoveFile(from, target), ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (null, ex.Message); }
        log.LogInformation("From the quay to {Library}: {Path}", lib.Name, Path.GetRelativePath(root, target)); return (target, null);
    }

    /// <summary>From one disk to another it is a copy: the first is only taken away once the second is whole.</summary>
    private static void MoveFile(string from, string to) { try { File.Move(from, to, false); } catch (IOException) when (File.Exists(from) && !File.Exists(to)) { var part = to + ".part"; File.Copy(from, part, true); if (new FileInfo(part).Length != new FileInfo(from).Length) throw; File.Move(part, to, false); File.Delete(from); } }
    private static void MoveFolder(string from, string to)
    {
        try { Directory.Move(from, to); return; } catch (IOException) when (Directory.Exists(from) && !Directory.Exists(to)) { }
        foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories)) { var t = Path.Combine(to, Path.GetRelativePath(from, f)); Directory.CreateDirectory(Path.GetDirectoryName(t)!); File.Copy(f, t, false); if (new FileInfo(t).Length != new FileInfo(f).Length) throw new IOException("La copie n'est pas complète."); }
        Directory.Delete(from, true);
    }

    public void Refuse(Arrival a) { var p = At(a); if (File.Exists(p)) File.Delete(p); else if (Directory.Exists(p)) Directory.Delete(p, true); }
}

public static class QuayEndpoints
{
    private static object Tell(Arrival a) => new { a.Id, a.File, a.Size, a.At, a.By, a.State, a.Went, a.Error, about = JsonSerializer.Deserialize<Cargo>(a.About, Quay.Web) };

    public static void MapQuay(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/quay").RequireAuthorization();
        static bool Bad(string batch) => batch.Length is < 8 or > 40 || !batch.All(char.IsAsciiLetterOrDigit);

        // One file, as it is, in the body: ?name=Dune/01.mp3&batch=… Then "land" when all of them are there.
        api.MapPut("/file", async (string name, string batch, HttpContext ctx, UserService users, Quay quay, CancellationToken ct) =>
        {
            if (!users.May(ctx.User, Rights.Add)) return Results.Json(new { error = "Ce compte ne peut pas ajouter de livres." }, statusCode: 403);
            if (Bad(batch) || name.Length is 0 or > 600) return Results.BadRequest();
            if (ctx.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size) size.MaxRequestBodySize = null;
            if (ctx.Features.Get<IHttpMinRequestBodyDataRateFeature>() is { } rate) rate.MinDataRate = null;
            var (_, error) = await quay.ReceiveAsync(name, ctx.Request.Body, ctx.User.UserId(), ctx.User.Identity?.Name ?? "?", $"{ctx.User.UserId()}-{batch}", ct);
            return error == null ? Results.NoContent() : Results.BadRequest(new { error });
        });
        api.MapPost("/land", async (string batch, HttpContext ctx, UserService users, Quay quay, CancellationToken ct) =>
            !users.May(ctx.User, Rights.Add) || Bad(batch) ? Results.StatusCode(403) : Results.Ok(new { ids = await quay.LandAsync($"{ctx.User.UserId()}-{batch}", ctx.User.UserId(), ctx.User.Identity?.Name ?? "?", ct) }));
        // What one brought, and what became of it.
        api.MapGet("/mine", async (HttpContext ctx, AppDb db, CancellationToken ct) => { var id = ctx.User.UserId(); return (await db.Arrivals.AsNoTracking().Where(a => a.UserId == id).OrderByDescending(a => a.Id).Take(40).ToListAsync(ct)).Select(a => new { a.Id, a.File, a.Size, a.At, a.State, a.Error }); });

        var admin = app.MapGroup("/api/admin/quay").RequireAuthorization("admin");
        admin.MapGet("/", async (HttpContext ctx, AppDb db, Quay quay, UserService users, SettingsService settings, CancellationToken ct) =>
        {
            string? wrong = null; try { await quay.LookAsync(ct); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { wrong = ex.Message; }
            var mine = users.AllowedLibraryIds(ctx.User.UserId());
            return Results.Ok(new
            {
                folder = ctx.User.IsAdmin() ? quay.Folder : null, wrong, waiting = (await db.Arrivals.AsNoTracking().Where(a => a.State == "waiting").OrderBy(a => a.Id).Take(300).ToListAsync(ct)).Select(Tell),
                done = (await db.Arrivals.AsNoTracking().Where(a => a.State != "waiting").OrderByDescending(a => a.Id).Take(30).ToListAsync(ct)).Select(Tell),
                libraries = users.Libraries().Where(l => l.Kind != LibraryKind.Podcast && mine.Contains(l.Id)).Select(l => new { l.Id, l.Name, l.Kind, l.Category, roots = l.PathList, model = Names.Of(l.Kind, settings) }),
            });
        });
        // Where it would go, while it is written.
        admin.MapPost("/{id:int}/try", async (int id, PlaceInput input, AppDb db, UserService users, HttpContext ctx, SettingsService settings, CancellationToken ct) =>
            Lib(users, ctx, input.LibraryId) is { } l ? Results.Ok(new { path = Names.Build(Names.Of(l.Kind, settings), new(input.Title, input.Author, input.Series, input.Number, input.Year, input.Narrator)) }) : Results.NotFound());
        admin.MapPost("/{id:int}/place", async (int id, PlaceInput input, HttpContext ctx, AppDb db, UserService users, Quay quay, ScanQueue scans, CancellationToken ct) =>
        {
            if (Lib(users, ctx, input.LibraryId) is not { } lib || await db.Arrivals.FindAsync([id], ct) is not { State: "waiting" } a) return Results.NotFound();
            var (went, error) = await quay.PlaceAsync(a, input, lib, CancellationToken.None);
            if (error != null) { a.Error = error; await db.SaveChangesAsync(CancellationToken.None); return Results.Json(new { error }, statusCode: 409); }
            a.State = "placed"; a.Went = went; a.Error = null; await db.SaveChangesAsync(CancellationToken.None); scans.Enqueue(lib.Id, false); return Results.Ok(new { went = ctx.User.IsAdmin() ? went : null });
        });
        admin.MapDelete("/{id:int}", async (int id, AppDb db, Quay quay, CancellationToken ct, string? why = null) =>
        {
            if (await db.Arrivals.FindAsync([id], ct) is not { State: "waiting" } a) return Results.NotFound();
            try { quay.Refuse(a); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Results.Json(new { error = ex.Message }, statusCode: 500); }
            a.State = "refused"; a.Error = why?.OneLine(200); await db.SaveChangesAsync(ct); return Results.NoContent();
        });
    }
    private static Library? Lib(UserService users, HttpContext ctx, int id) => users.AllowedLibraryIds(ctx.User.UserId()).Contains(id) ? users.Libraries().Find(l => l.Id == id && l.Kind != LibraryKind.Podcast) : null;
}
