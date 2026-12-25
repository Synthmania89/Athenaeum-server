using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Api;

/// <summary>The music of a page: "theme.mp3" in its folder, or one that was sent here.</summary>
public static class ThemeEndpoints
{
    private const long Largest = 60_000_000;
    // The address changes with the file, so that a browser may keep it.
    private static string Version(string theme) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(theme)))[..10];
    public static string? Url(Series s) => string.IsNullOrEmpty(s.Theme) ? null : $"api/series/{s.Id}/theme?v={Version(s.Theme)}";
    public static string? Url(Item i) => string.IsNullOrEmpty(i.Theme) ? null : $"api/items/{i.Id}/theme?v={Version(i.Theme)}";

    public static void MapThemes(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();
        var admin = app.MapGroup("/api/admin").RequireAuthorization("admin");

        api.MapGet("/series/{id:int}/theme", async (int id, HttpContext ctx, UserService users, AppDb db, AppOptions options, CancellationToken ct) =>
        {
            var s = await db.Series.AsNoTracking().Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
            return s == null || !users.CanOpen(ctx.User.UserId(), s.LibraryId, s.Adult == true && !s.Library!.Adult) ? Results.NotFound() : Play(ctx, s.Theme, options);
        });
        api.MapGet("/items/{id:int}/theme", async (int id, HttpContext ctx, UserService users, AppDb db, AppOptions options, CancellationToken ct) =>
        {
            var i = await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(s => s!.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
            return i == null || !users.CanOpen(ctx.User.UserId(), i.LibraryId, i.Series!.Adult == true && !i.Series.Library!.Adult) ? Results.NotFound() : Play(ctx, i.Theme, options);
        });

        foreach (var ofItem in new[] { false, true })
        {
            var root = ofItem ? "/items/{id:int}/theme" : "/series/{id:int}/theme";
            admin.MapPost(root, async (int id, HttpRequest request, AppDb db, AppOptions options, ThemeFiles files, CancellationToken ct) =>
            {
                if (request.ContentLength > Largest) return Results.BadRequest(new { error = "Ce fichier est trop gros pour un thème." });
                var form = await request.ReadFormAsync(ct);
                if (form.Files.Count == 0) return Results.BadRequest(new { error = "Aucun fichier." });
                var file = form.Files[0];
                var head = new byte[16];
                await using (var look = file.OpenReadStream()) await look.ReadAtLeastAsync(head, 16, false, ct);
                if (Themes.Extension(head) is not { } ext) return Results.BadRequest(new { error = "Ce fichier n'est pas de la musique (mp3, ogg, opus, wav, flac ou m4a)." });
                if (await Find(db, ofItem, id, ct) is not { } x) return Results.NotFound();
                string name;
                await using (var sent = file.OpenReadStream()) name = await files.KeepAsync(ofItem, id, ext, sent, ct);
                Forget(x.Get(), options);
                x.Set(Themes.Name(name), true);
                await db.SaveChangesAsync(ct);
                return Results.Ok(new { theme = Url(x) });
            }).DisableAntiforgery();
            // Taken away: it stays away, even when the folder has one, until "folder" brings that back.
            admin.MapDelete(root, async (int id, AppDb db, AppOptions options, CancellationToken ct, bool folder = false) =>
            {
                if (await Find(db, ofItem, id, ct) is not { } x) return Results.NotFound();
                Forget(x.Get(), options);
                x.Set(folder ? new Themes.Finder(x.Roots).In(x.Folder) : null, !folder);
                await db.SaveChangesAsync(ct);
                return Results.Ok(new { theme = Url(x) });
            });
            admin.MapGet(root, async (int id, AppDb db, CancellationToken ct) => await Find(db, ofItem, id, ct) is not { } x ? Results.NotFound()
                : Results.Ok(new { theme = Url(x), sent = Themes.Sent(x.Get()), file = Themes.Sent(x.Get()) ? null : x.Get(), inFolder = new Themes.Finder(x.Roots).In(x.Folder) }));
        }
    }

    private sealed record Holder(Series? Series, Item? Item, string Folder, IEnumerable<string> Roots)
    {
        public string? Get() => Item != null ? Item.Theme : Series!.Theme;
        public void Set(string? theme, bool locked)
        {
            string Locks(string now) { var l = now.Split(',', StringSplitOptions.RemoveEmptyEntries).Where(f => f != "theme").ToList(); if (locked) l.Add("theme"); return string.Join(',', l); }
            if (Item != null) (Item.Theme, Item.LockedFields) = (theme, Locks(Item.LockedFields)); else (Series!.Theme, Series.LockedFields) = (theme, Locks(Series.LockedFields));
        }
    }
    private static string? Url(Holder x) => x.Item != null ? Url(x.Item) : Url(x.Series!);

    private static async Task<Holder?> Find(AppDb db, bool ofItem, int id, CancellationToken ct)
    {
        if (!ofItem) return await db.Series.Include(s => s.Library).FirstOrDefaultAsync(s => s.Id == id, ct) is { } s ? new(s, null, s.FolderPath, s.Library!.PathList) : null;
        if (await db.Items.Include(x => x.Series).ThenInclude(x => x!.Library).FirstOrDefaultAsync(x => x.Id == id, ct) is not { } i) return null;
        // The music of its series is not its own: it is not looked for in that folder.
        return new(null, i, Directory.Exists(i.Path) ? i.Path : Path.GetDirectoryName(i.Path) ?? "", i.Series!.Library!.PathList.Append(i.Series.FolderPath));
    }

    private static void Forget(string? theme, AppOptions options)
    {
        if (!Themes.Sent(theme) || Themes.PathOf(theme, options.ThemeDir) is not { } path) return;
        try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static IResult Play(HttpContext ctx, string? theme, AppOptions options)
    {
        if (Themes.PathOf(theme, options.ThemeDir) is not { } path || !File.Exists(path)) return Results.NotFound();
        ctx.Response.Headers.CacheControl = "private, max-age=86400";
        return Results.File(path, Themes.Types.GetValueOrDefault(Path.GetExtension(path)) ?? "application/octet-stream", enableRangeProcessing: true);
    }
}

/// <summary>The music that administrators sent. The name of the file is made here, never taken from what was sent.</summary>
public class ThemeFiles(AppOptions options)
{
    private readonly string _dir = options.ThemeDir;

    public async Task<string> KeepAsync(bool ofItem, int id, string ext, Stream sent, CancellationToken ct)
    {
        Directory.CreateDirectory(_dir);
        var name = $"{(ofItem ? "item" : "series")}-{id}-{Guid.NewGuid().ToString("N")[..8]}{ext}";
        await using var to = File.Create(Path.Combine(_dir, name));
        await sent.CopyToAsync(to, ct);
        return name;
    }
}
