using System.Text.RegularExpressions;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using AthenaeumServer.Plugins;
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
        api.MapGet("/pages/{n:int}", async (int id, int n, HttpContext ctx, AppDb db, IMemoryCache cache, UserService users,
            ArchiveService archives, PdfService pdf, ImageService images, AppOptions options, SettingsService settings, CancellationToken ct, int? w = null) =>
        {
            var item = await Lookup(id, db, cache, ct);
            if (item == null || !users.CanOpen(ctx.User.UserId(), item.LibraryId, item.Adult)) return Results.NotFound();
            if (n < 0 || n >= item.PageCount) return Results.NotFound();
            var version = ImageService.KeyFor(item.Signature)[..8];
            var quality = Math.Clamp(settings.GetInt("reader.pageQuality"), 50, 100);
            ctx.Response.Headers.CacheControl = Immutable;

            if (item.Format == ItemFormat.Pdf)
            {
                var width = Math.Clamp(w ?? 1600, 200, 3000);
                var file = Path.Combine(options.PageCacheDir, "pdf", $"{id}-{version}", $"{n}-{width}.jpg");
                if (!File.Exists(file))
                {
                    var bytes = await Task.Run(() => pdf.Render(item.Path, n, width, SkiaSharp.SKEncodedImageFormat.Jpeg, quality), ct);
                    if (bytes == null) return Results.NotFound();
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    await File.WriteAllBytesAsync(file, bytes, ct);
                }
                return Results.File(file, "image/jpeg");
            }

            var entity = new Item { Id = item.Id, Path = item.Path, Pages = item.Pages, Format = item.Format, Signature = item.Signature };
            if (w is > 0)
            {
                var width = Math.Clamp(w.Value, 64, 3000);
                var file = Path.Combine(options.PageCacheDir, "resized", $"{id}-{version}", $"{n}-{width}.webp");
                if (!File.Exists(file))
                {
                    var page = await archives.ReadPageAsync(entity, n, ct);
                    if (page == null) return Results.NotFound();
                    var small = await Task.Run(() => images.Resize(page.Value.Data, width, quality), ct);
                    if (small == null) return Results.File(page.Value.Data, page.Value.Mime);
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    await File.WriteAllBytesAsync(file, small, ct);
                }
                return Results.File(file, "image/webp");
            }

            var original = await archives.ReadPageAsync(entity, n, ct);
            return original == null ? Results.NotFound() : Results.File(original.Value.Data, original.Value.Mime);
        });

        // The whole file, with range support: EPUB and PDF readers load it directly; also used for downloads.
        api.MapGet("/file", async (int id, HttpContext ctx, AppDb db, IMemoryCache cache, UserService users, CancellationToken ct, bool download = false) =>
        {
            var item = await Lookup(id, db, cache, ct);
            if (item == null || !users.CanOpen(ctx.User.UserId(), item.LibraryId, item.Adult) || !File.Exists(item.Path)) return Results.NotFound();
            var mime = Path.GetExtension(item.Path).ToLowerInvariant() switch
            {
                ".epub" => "application/epub+zip",
                ".pdf" => "application/pdf",
                ".cbz" or ".zip" => "application/vnd.comicbook+zip",
                ".cbr" or ".rar" => "application/vnd.comicbook-rar",
                _ => "application/octet-stream",
            };
            ctx.Response.Headers.CacheControl = "private, max-age=86400";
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

        api.MapPut("/progress", async (int id, ProgressInput input, HttpContext ctx, AppDb db, IMemoryCache cache, UserService users, ReadingHost reading, CancellationToken ct) =>
        {
            var item = await Lookup(id, db, cache, ct);
            if (item == null || !users.CanOpen(ctx.User.UserId(), item.LibraryId, item.Adult)) return Results.NotFound();
            var uid = ctx.User.UserId();
            var p = await db.Progress.FirstOrDefaultAsync(x => x.UserId == uid && x.ItemId == id, ct);
            var at = DateTime.UtcNow - TimeSpan.FromSeconds(Math.Clamp(input.Ago ?? 0, 0, 400 * 86400.0));
            // Read further on another device in the meantime: that is the place to keep.
            if (p != null && input.Ago > 0 && p.UpdatedAt > at) return Results.Ok(Map.Progress(p));
            if (p == null) { p = new Progress { UserId = uid, ItemId = id, SeriesId = item.SeriesId }; db.Progress.Add(p); }
            if (input.Page is { } page) p.Page = Math.Clamp(page, 0, Math.Max(0, item.PageCount - 1));
            // The two ways of writing a place go together: one without the other would be an old one.
            if (input.Locator != null) { p.Locator = input.Locator; p.Pointer = input.Pointer; }
            if (input.Position is { } pos) p.Position = Math.Clamp(pos, 0, item.Duration > 0 ? item.Duration : double.MaxValue);
            p.Percent = input.Percent ?? (item.Duration > 0 ? p.Position / item.Duration : item.PageCount > 0 ? (p.Page + 1) / (double)item.PageCount : p.Percent);
            p.Percent = Math.Clamp(p.Percent, 0, 1);
            var finished = input.Finished ?? (p.Percent >= 0.985 || (item.Duration > 300 && p.Position > 0 && item.Duration - p.Position < 20));
            if (finished && !p.Finished) p.FinishedAt = at;
            p.Finished = finished;
            p.UpdatedAt = at;
            await db.SaveChangesAsync(ct);
            reading.Saved(p, "web");
            return Results.Ok(Map.Progress(p));
        });

        api.MapDelete("/progress", async (int id, HttpContext ctx, AppDb db, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            await db.Progress.Where(x => x.UserId == uid && x.ItemId == id).ExecuteDeleteAsync(ct);
            return Results.NoContent();
        });

        // Mark a whole series read or unread.
        app.MapPost("/api/series/{id:int}/read-state", async (int id, bool finished, HttpContext ctx, AppDb db, UserService users, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            var s = await db.Series.AsNoTracking().Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s == null || !users.CanOpen(uid, s.LibraryId, s.Adult == true && !s.Library!.Adult)) return Results.NotFound();
            await db.Progress.Where(p => p.UserId == uid && p.SeriesId == id).ExecuteDeleteAsync(ct);
            if (finished)
            {
                var items = await db.Items.AsNoTracking().Where(i => i.SeriesId == id).Select(i => new { i.Id, i.PageCount, i.Duration }).ToListAsync(ct);
                db.Progress.AddRange(items.Select(i => new Progress
                {
                    UserId = uid, ItemId = i.Id, SeriesId = id, Page = Math.Max(0, i.PageCount - 1), Position = i.Duration, Percent = 1,
                    Finished = true, FinishedAt = DateTime.UtcNow,
                }));
                await db.SaveChangesAsync(ct);
            }
            return Results.NoContent();
        }).RequireAuthorization();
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
