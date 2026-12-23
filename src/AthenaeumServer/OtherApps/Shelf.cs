using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace AthenaeumServer.OtherApps;

public static class Paths
{
    /// <summary>The addresses made for other apps. Only there does a name and password sent with the request count.</summary>
    public static bool Mine(PathString path) => path.StartsWithSegments("/opds") || path.StartsWithSegments("/api/v1") || path.StartsWithSegments("/api/v2");
}

/// <summary>What one person may open, and the files themselves, for the apps that are not ours.</summary>
public class Shelf(AppDb db, UserService users, ArchiveService archives, PdfService pdf, ImageService images, AppOptions options, SettingsService settings, Plugins.ReadingHost reading)
{
    public AppDb Db => db;
    public UserService Users => users;
    public ImageService Images => images;

    public List<Library> Libraries(int user) { var ok = users.AllowedLibraryIds(user); return users.Libraries().Where(l => ok.Contains(l.Id)).ToList(); }

    public IQueryable<Series> Series(int user, params LibraryKind[] kinds)
    {
        var ids = Libraries(user).Where(l => kinds.Length == 0 || kinds.Contains(l.Kind)).Select(l => l.Id).ToList();
        return db.Series.AsNoTracking().Include(s => s.Library).Where(s => ids.Contains(s.LibraryId)).For(users.SeesAdult(user));
    }

    public async Task<Item?> Item(int user, int id, CancellationToken ct)
    {
        var i = await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(s => s!.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
        return i != null && users.CanOpen(user, i.LibraryId, i.Series!.Adult == true && !i.Series.Library!.Adult) ? i : null;
    }

    public static bool Readable(ItemFormat f) => f is ItemFormat.Archive or ItemFormat.Pdf or ItemFormat.Epub or ItemFormat.ImageFolder;

    /// <summary>One page, as it is in the file, or drawn again as JPEG or PNG for the apps that cannot show WebP or AVIF.</summary>
    public async Task<(byte[] Data, string Mime)?> Page(Item i, int n, int? width, SKEncodedImageFormat? format, CancellationToken ct)
    {
        if (n < 0 || n >= i.PageCount) return null;
        var quality = Math.Clamp(settings.GetInt("reader.pageQuality"), 50, 100);
        if (i.Format == ItemFormat.Pdf)
        {
            var w = Math.Clamp(width ?? 1600, 200, 3000);
            var file = Path.Combine(options.PageCacheDir, "pdf", $"{i.Id}-{ImageService.KeyFor(i.Signature)[..8]}", $"{n}-{w}.jpg");
            if (File.Exists(file)) return (await File.ReadAllBytesAsync(file, ct), "image/jpeg");
            var bytes = await Task.Run(() => pdf.Render(i.Path, n, w, SKEncodedImageFormat.Jpeg, quality), ct);
            if (bytes == null) return null;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllBytesAsync(file, bytes, ct);
            return (bytes, "image/jpeg");
        }
        if (await archives.ReadPageAsync(i, n, ct) is not { } page) return null;
        if (format == null && width == null) return page;
        return await Task.Run(() => Redraw(page.Data, width, format ?? SKEncodedImageFormat.Jpeg, quality), ct) ?? page;
    }

    private static (byte[], string)? Redraw(byte[] source, int? width, SKEncodedImageFormat format, int quality)
    {
        using var bmp = SKBitmap.Decode(source);
        if (bmp == null) return null;
        using var small = width is { } w && w < bmp.Width ? bmp.Resize(new SKImageInfo(w, Math.Max(1, bmp.Height * w / bmp.Width)), new SKSamplingOptions(SKCubicResampler.Mitchell)) : null;
        using var data = (small ?? bmp).Encode(format, quality);
        return data == null ? null : (data.ToArray(), format == SKEncodedImageFormat.Png ? "image/png" : "image/jpeg");
    }

    /// <summary>A cover as JPEG: the thumbnails are WebP, which old e-readers do not know.</summary>
    public async Task<byte[]?> Cover(string? key, int width, CancellationToken ct)
    {
        if (key == null || images.Resolve(key, width) is not { } path) return null;
        var bytes = await File.ReadAllBytesAsync(path, ct);
        return Redraw(bytes, width, SKEncodedImageFormat.Jpeg, 85)?.Item1;
    }

    public async Task Save(int user, Item item, Action<Progress> change, CancellationToken ct)
    {
        var p = await db.Progress.FirstOrDefaultAsync(x => x.UserId == user && x.ItemId == item.Id, ct);
        if (p == null) { p = new Progress { UserId = user, ItemId = item.Id, SeriesId = item.SeriesId }; db.Progress.Add(p); }
        var before = p.Finished;
        change(p);
        p.Percent = Math.Clamp(p.Percent, 0, 1);
        if (p.Finished && !before) p.FinishedAt = DateTime.UtcNow;
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        reading.Saved(p, "mihon");
    }
}
