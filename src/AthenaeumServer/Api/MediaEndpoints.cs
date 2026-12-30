using AthenaeumServer.Background;
using System.Text.RegularExpressions;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using AthenaeumServer.Plugins;
using AthenaeumServer.Journals;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace AthenaeumServer.Api;

public static partial class MediaEndpoints
{
    private const string Immutable = "private, max-age=31536000, immutable";
    [GeneratedRegex("^[0-9a-f]{20}$")] private static partial Regex KeyRx();

    private record ItemRef(int Id, int LibraryId, int SeriesId, ItemFormat Format, string Path, string? Pages, int PageCount, double Duration, string Signature, bool Adult);

    public static void MapMedia(this IEndpointRouteBuilder app)
    {
        // Covers: pre-built WebP files, cached by the browser for a year.
        app.MapGet("/img/{key}/{w:int}", (string key, int w, HttpContext ctx, ImageService images) =>
        {
            if (!KeyRx().IsMatch(key)) return Results.NotFound();
            var path = images.Resolve(key, w);
            if (path == null) return Results.NotFound();
            ctx.Response.Headers.CacheControl = Immutable;
            return Results.File(path, "image/webp");
        }).RequireAuthorization();

        var api = app.MapGroup("/api/items/{id:int}").RequireAuthorization();

        // One page of a comic, manga, image folder or PDF. ?w= returns a smaller WebP (thumbnail strip, data saver).
        api.MapGet("/pages/{n:int}", async (int id, int n, HttpContext ctx, AppDb db, IMemoryCache cache, UserService users, PageService pages, CancellationToken ct, int? w = null) =>
        {
            var item = await Lookup(id, db, cache, ct);
            if (item == null || !users.CanOpen(ctx.User.UserId(), item.LibraryId, item.Adult)) return Results.NotFound();
            using var _ = Courtesy.Serving();
            var page = await pages.GetAsync(new Item { Id = item.Id, Path = item.Path, Pages = item.Pages, PageCount = item.PageCount, Format = item.Format, Signature = item.Signature }, n, w is > 0 ? w : null, ct);
            if (page == null) return Results.NotFound();
            ctx.Response.Headers.CacheControl = Immutable;
            return page.File != null ? Results.File(page.File, page.Mime) : Results.Bytes(page.Data!, page.Mime);
        });

        // Asked before an EPUB is opened: a book that cannot be read says why, at once.
        api.MapGet("/epub", async (int id, HttpContext ctx, AppDb db, IMemoryCache cache, UserService users, CancellationToken ct) =>
        {
            var item = await Lookup(id, db, cache, ct);
            if (item == null || item.Format != ItemFormat.Epub || !users.CanOpen(ctx.User.UserId(), item.LibraryId, item.Adult)) return Results.NotFound();
            using var _ = Courtesy.Serving();
            return Results.Ok(new { problem = await Task.Run(() => EpubService.Problem(item.Path), ct) });
        });

        // One file of an EPUB: the reader takes the chapters as they are read, not the whole book first. The version is in the address, so they
        // can be kept for ever. Opened by itself, a chapter is only a document: no script of a book runs here.
        api.MapGet("/epub/{version}/{**path}", async (int id, string version, string path, HttpContext ctx, AppDb db, IMemoryCache cache, UserService users, CancellationToken ct) =>
        {
            var item = await Lookup(id, db, cache, ct);
            if (item == null || item.Format != ItemFormat.Epub || !users.CanOpen(ctx.User.UserId(), item.LibraryId, item.Adult) || !File.Exists(item.Path)) return Results.NotFound();
            using var _ = Courtesy.Serving();
            var file = await EpubService.FileAsync(item.Path, path, ct);
            if (file == null) return Results.NotFound();
            ctx.Response.Headers.CacheControl = Immutable;
            ctx.Response.Headers.ContentSecurityPolicy = "sandbox; script-src 'none'; object-src 'none'";
            ctx.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.Bytes(file.Value.Data, file.Value.Mime);
        });

        // The whole file, with range support: EPUB and PDF readers load it directly; also used for downloads.
        api.MapGet("/file", async (int id, HttpContext ctx, AppDb db, IMemoryCache cache, UserService users, CancellationToken ct, bool download = false) =>
        {
            var item = await Lookup(id, db, cache, ct);
            if (item == null || !users.CanOpen(ctx.User.UserId(), item.LibraryId, item.Adult) || !File.Exists(item.Path)) return Results.NotFound();
            // A reader takes an EPUB or a PDF whole to show it. Nothing needs the file of a comic or of an audiobook but taking it away.
            if ((download || item.Format is not (ItemFormat.Epub or ItemFormat.Pdf)) && !users.May(ctx.User, Rights.Download)) return Results.Json(new { error = "Ce compte ne peut pas télécharger de fichiers." }, statusCode: 403);
            var mime = item.Format == ItemFormat.Pdf ? "application/pdf" : Path.GetExtension(item.Path).ToLowerInvariant() switch
            {
                ".epub" => "application/epub+zip",
                ".pdf" => "application/pdf",
                ".mobi" or ".azw" or ".prc" => "application/x-mobipocket-ebook",
                ".azw3" => "application/vnd.amazon.ebook",
                ".fb2" => "application/x-fictionbook+xml",
                ".djvu" or ".djv" => "image/vnd.djvu",
                ".cbz" or ".zip" => "application/vnd.comicbook+zip",
                ".cbr" or ".rar" => "application/vnd.comicbook-rar",
                _ => "application/octet-stream",
            };
            ctx.Response.Headers.CacheControl = "private, max-age=86400";
            ctx.Response.RegisterForDispose(Courtesy.Serving());
            // To be read, a Kindle book or a text is an EPUB; to be taken away, it is the file as it is.
            if (!download && item.Format == ItemFormat.Epub && !OtherBooks.Straight(item.Path)) try { return Results.File(await Task.Run(() => OtherBooks.Real(item.Path), ct), "application/epub+zip", enableRangeProcessing: true); } catch (InvalidDataException ex) { return Results.Json(new { problem = ex.Message }, statusCode: 422); }
            return Results.File(item.Path, mime, download ? Path.GetFileName(item.Path) : null, enableRangeProcessing: true);
        });

        // Audio track streaming with HTTP ranges (seeking without downloading the file).
        api.MapGet("/tracks/{index:int}", async (int id, int index, HttpContext ctx, AppDb db, IMemoryCache cache, UserService users, CancellationToken ct) =>
        {
            var item = await Lookup(id, db, cache, ct);
            if (item == null || !users.CanOpen(ctx.User.UserId(), item.LibraryId, item.Adult)) return Results.NotFound();
            var track = await cache.GetOrCreateAsync($"track:{id}:{index}", async e =>
            {
                e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30);
                return await db.AudioTracks.AsNoTracking().Where(t => t.ItemId == id && t.Index == index).Select(t => new { t.Path, t.Mime }).FirstOrDefaultAsync(ct);
            });
            // Its files were replaced since: what is remembered is looked up again.
            if (track == null || !File.Exists(track.Path))
            {
                cache.Remove($"track:{id}:{index}");
                track = await db.AudioTracks.AsNoTracking().Where(t => t.ItemId == id && t.Index == index).Select(t => new { t.Path, t.Mime }).FirstOrDefaultAsync(ct);
            }
            if (track == null || !File.Exists(track.Path)) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.File(track.Path, track.Mime, enableRangeProcessing: true);
        });

        api.MapGet("/progress", async (int id, HttpContext ctx, AppDb db, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            var p = await db.Progress.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == uid && x.ItemId == id, ct);
            return Results.Ok(Map.Progress(p));
        });

        api.MapPut("/progress", async (int id, ProgressInput input, HttpContext ctx, AppDb db, IMemoryCache cache, UserService users, ReadingHost reading, Journal journal, CancellationToken ct) =>
        {
            var item = await Lookup(id, db, cache, ct);
            if (item == null || !users.CanOpen(ctx.User.UserId(), item.LibraryId, item.Adult)) return Results.NotFound();
            var uid = ctx.User.UserId();
            var p = await db.Progress.FirstOrDefaultAsync(x => x.UserId == uid && x.ItemId == id, ct);
            var at = DateTime.UtcNow - TimeSpan.FromSeconds(Math.Clamp(input.Ago ?? 0, 0, 400 * 86400.0));
            // Read further on another device in the meantime: that is the place to keep.
            if (p != null && input.Ago > 0 && p.UpdatedAt > at) return Results.Ok(Map.Progress(p));
            var first = p == null;
            if (p == null) { p = new Progress { UserId = uid, ItemId = id, SeriesId = item.SeriesId }; db.Progress.Add(p); }
            var before = p.Place(); var was = p.Percent;
            if (input.Page is { } page) p.Page = Math.Clamp(page, 0, Math.Max(0, item.PageCount - 1));
            // The two ways of writing a place go together: one without the other would be an old one.
            if (input.Locator is { Length: <= 4000 } && input.Pointer is null or { Length: <= 4000 }) { p.Locator = input.Locator; p.Pointer = input.Pointer; }
            if (input.Position is { } pos) p.Position = Math.Clamp(pos, 0, item.Duration > 0 ? item.Duration : double.MaxValue);
            p.Percent = input.Percent ?? (item.Duration > 0 ? p.Position / item.Duration : item.PageCount > 0 ? (p.Page + 1) / (double)item.PageCount : p.Percent);
            p.Percent = Math.Clamp(p.Percent, 0, 1);
            var finished = input.Finished ?? (users.RulesOf(item.LibraryId).Done(p.Percent) || (item.Duration > 300 && p.Position > 0 && item.Duration - p.Position < 20));
            if (finished && !p.Finished) p.FinishedAt = at;
            p.Finished = finished;
            p.UpdatedAt = at;
            p.Back(before);
            // "Read" and "Not read" are buttons: no page was turned.
            var button = input is { Page: null, Locator: null, Position: null, Pointer: null, Finished: not null };
            await journal.SaveAsync(db, p, before, was, first, Via(ctx), input.Spent, button, ct);
            reading.Saved(p, "web");
            return Results.Ok(Map.Progress(p));
        });

        api.MapDelete("/progress", async (int id, HttpContext ctx, AppDb db, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            await db.Progress.Where(x => x.UserId == uid && x.ItemId == id).ExecuteDeleteAsync(ct);
            await JournalEndpoints.UnreadAsync(db, uid, [id], ct);
            return Results.NoContent();
        });

        // Out of "Continue", and back. The place in the book does not change. It is kept here and not in the browser: true on every device.
        api.MapPut("/aside", async (int id, HttpContext ctx, AppDb db, CancellationToken ct) => await Aside(id, DateTime.UtcNow, ctx, db, ct));
        api.MapDelete("/aside", async (int id, HttpContext ctx, AppDb db, CancellationToken ct) => await Aside(id, null, ctx, db, ct));

        // Mark a whole series read or unread.
        app.MapPost("/api/series/{id:int}/read-state", async (int id, bool finished, HttpContext ctx, AppDb db, UserService users, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            var s = await db.Series.AsNoTracking().Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s == null || !users.CanOpen(uid, s.LibraryId, s.Adult == true && !s.Library!.Adult)) return Results.NotFound();
            var was = (await db.Progress.AsNoTracking().Where(p => p.UserId == uid && p.SeriesId == id && p.Finished).Select(p => p.ItemId).ToListAsync(ct)).ToHashSet();
            await db.Progress.Where(p => p.UserId == uid && p.SeriesId == id).ExecuteDeleteAsync(ct);
            if (!finished) await JournalEndpoints.UnreadAsync(db, uid, await db.Items.Where(i => i.SeriesId == id).Select(i => i.Id).ToListAsync(ct), ct);
            if (finished)
            {
                var items = await db.Items.AsNoTracking().Where(i => i.SeriesId == id).Select(i => new { i.Id, i.PageCount, i.Duration }).ToListAsync(ct);
                db.Progress.AddRange(items.Select(i => new Progress
                {
                    UserId = uid, ItemId = i.Id, SeriesId = id, Page = Math.Max(0, i.PageCount - 1), Position = i.Duration, Percent = 1,
                    Finished = true, FinishedAt = DateTime.UtcNow,
                }));
                await db.SaveChangesAsync(ct);
                await JournalEndpoints.AllReadAsync(db, uid, id, was, ct);
            }
            return Results.NoContent();
        }).RequireAuthorization();
    }

    /// <summary>From where it is read: the application on a phone shows the same pages as a browser.</summary>
    private static string Via(HttpContext ctx) => ctx.Request.Headers.UserAgent.ToString().Contains("AthenaeumAndroid", StringComparison.Ordinal) ? "android" : "web";

    private static async Task<IResult> Aside(int id, DateTime? at, HttpContext ctx, AppDb db, CancellationToken ct)
    {
        var uid = ctx.User.UserId();
        return await db.Progress.Where(p => p.UserId == uid && p.ItemId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.AsideAt, at), ct) == 0 ? Results.NotFound() : Results.NoContent();
    }

    private static async Task<ItemRef?> Lookup(int id, AppDb db, IMemoryCache cache, CancellationToken ct) =>
        await cache.GetOrCreateAsync($"item:{id}", async e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            e.Size = 1;
            return await db.Items.AsNoTracking().Where(i => i.Id == id)
                .Select(i => new ItemRef(i.Id, i.LibraryId, i.SeriesId, i.Format, i.Path, i.Pages, i.PageCount, i.Duration, i.Signature, i.Series!.Adult == true && !i.Series.Library!.Adult))
                .FirstOrDefaultAsync(ct);
        });
}
