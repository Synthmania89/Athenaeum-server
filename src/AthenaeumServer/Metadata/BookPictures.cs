using System.IO.Compression;
using Athenaeum.Plugins;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Metadata;

/// <summary>
/// A picture taken from a book: its cover when neither <paramref name="Page"/> nor <paramref name="Path"/> is given, one of its pages, or a
/// picture inside an EPUB. <paramref name="Crop"/>: left, top, width and height of the part to keep, from 0 to 1.
/// </summary>
public record BookPictureInput(int ItemId, int? Page = null, string? Path = null, ImageKind Kind = ImageKind.Cover, double[]? Crop = null);
public record InsidePicture(string Path, int Width, int Height);

/// <summary>Pictures that are already in the books: the cover of one of them, or any page, as a cover, a backdrop, a banner or a poster.</summary>
public static class BookPictures
{
    public static void MapBookPictures(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin").RequireAuthorization("admin");

        // What there is to choose from: the number of pages, or the pictures inside an EPUB.
        admin.MapGet("/items/{id:int}/pictures", async (int id, AppDb db, CancellationToken ct) =>
        {
            if (await db.Items.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) is not { } i) return Results.NotFound();
            var files = i.Format == ItemFormat.Epub ? await Task.Run(() => EpubService.Pictures(i.Path), ct) : [];
            return Results.Ok(new { pages = i.Format is ItemFormat.Archive or ItemFormat.Pdf or ItemFormat.ImageFolder ? i.PageCount : 0, version = Api.BrowseEndpoints.ImageVersion(i), files, cover = i.CoverKey, coverAspect = i.CoverAspect });
        });

        admin.MapPost("/{what}/{id:int}/images/book", async (string what, int id, BookPictureInput input, AppDb db, ImageService images, ArchiveService archives, PdfService pdf, CancellationToken ct) =>
        {
            if (what is not ("series" or "items") || input.Kind is ImageKind.Logo or ImageKind.Portrait) return Results.NotFound();
            var from = await db.Items.Include(x => x.Series).FirstOrDefaultAsync(x => x.Id == input.ItemId, ct);
            var into = what == "items" ? await db.Items.Include(x => x.Series).FirstOrDefaultAsync(x => x.Id == id, ct) : null;
            var series = what == "series" ? await db.Series.FindAsync([id], ct) : into?.Series;
            // Only its own books: a picture does not go from one shelf to another by mistake.
            if (from == null || series == null || from.SeriesId != series.Id || (what == "items" && input.Kind is not (ImageKind.Cover or ImageKind.AudiobookCover))) return Results.NotFound();

            var cover = input.Kind is ImageKind.Cover or ImageKind.AudiobookCover;
            var plain = input.Page == null && string.IsNullOrEmpty(input.Path);
            ThumbResult? t;
            if (plain && cover && input.Crop == null)
            {
                if (from.CoverKey == null) return Results.BadRequest(new { error = "Ce livre n'a pas de couverture." });
                t = new ThumbResult(from.CoverKey, from.CoverBlurhash ?? "", from.CoverAspect);
            }
            else
            {
                if (await SourceAsync(from, input, images, archives, pdf, ct) is not { } bytes) return Results.BadRequest(new { error = "Cette page ne se lit pas." });
                if (input.Crop is { Length: 4 } c && (bytes = images.Cut(bytes, c[0], c[1], c[2], c[3])!) == null) return Results.BadRequest(new { error = "Image illisible" });
                var sizes = MetadataService.Sizes(input.Kind);
                var part = input.Crop == null ? "" : string.Join(',', input.Crop.Select(x => x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)));
                t = await Task.Run(() => images.Generate(bytes, ImageService.KeyFor($"{from.Path}|{from.Signature}|{(plain ? "cover:" + from.CoverKey : $"page:{input.Page}:{input.Path}")}|{part}|{string.Join('-', sizes ?? [])}"), false, sizes), ct);
            }
            if (t == null) return Results.BadRequest(new { error = "Image illisible" });

            if (into != null)
            {
                (into.CoverKey, into.CoverBlurhash, into.CoverAspect, into.CoverLocked) = (t.Key, t.Blurhash, t.Aspect, true);
                await LeadAsync(db, series, into, ct);
            }
            else MetadataService.Put(series, input.Kind, t);
            // The cover of a book keeps the credit it has: it may come from a source.
            if (!plain || await db.Artworks.FindAsync([t.Key], ct) == null)
            {
                var origin = plain && from.CoverKey is { } k ? await db.Artworks.AsNoTracking().FirstOrDefaultAsync(a => a.Key == k, ct) : null;
                if (origin != null) await MetadataService.CreditAsync(db, t.Key, origin.Provider, new RemoteImage(origin.Url ?? "", input.Kind) { Author = origin.Author, License = origin.License, LicenseUrl = origin.LicenseUrl, Page = origin.Page }, ct);
                else if (!plain || !from.CoverLocked) await MetadataService.CreditAsync(db, t.Key, "file", new RemoteImage("", input.Kind), ct);
            }
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { key = t.Key });
        });
    }

    /// <summary>A series without a cover of its own wears that of its first book: it follows when that one changes.</summary>
    public static async Task LeadAsync(AppDb db, Series s, Item i, CancellationToken ct)
    {
        // The picture of an episode is not that of its show.
        if (s.CoverLocked || await db.Libraries.AnyAsync(l => l.Id == s.LibraryId && l.Kind == LibraryKind.Podcast, ct)) return;
        var lead = await db.Items.Where(x => x.SeriesId == s.Id && !x.IsSpecial).OrderBy(x => x.SortKey).Select(x => x.Id).FirstOrDefaultAsync(ct);
        if (lead == i.Id || s.ItemCount == 1) (s.CoverKey, s.CoverBlurhash, s.CoverAspect) = (i.CoverKey, i.CoverBlurhash, i.CoverAspect);
    }

    private static async Task<byte[]?> SourceAsync(Item i, BookPictureInput input, ImageService images, ArchiveService archives, PdfService pdf, CancellationToken ct)
    {
        try
        {
            if (input.Page is { } n)
                return n < 0 || n >= i.PageCount ? null : i.Format switch
                {
                    ItemFormat.Pdf => await pdf.RenderAsync(i.Path, n, 2000, SkiaSharp.SKEncodedImageFormat.Jpeg, 93),
                    ItemFormat.Archive or ItemFormat.ImageFolder => (await archives.ReadPageAsync(i, n, ct))?.Data,
                    _ => null,
                };
            if (!string.IsNullOrEmpty(input.Path)) return i.Format == ItemFormat.Epub ? (await EpubService.FileAsync(i.Path, input.Path, ct))?.Data : null;
            return i.CoverKey is { } key && images.Resolve(key, 4000) is { } file ? await File.ReadAllBytesAsync(file, ct) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { return null; }
    }
}
