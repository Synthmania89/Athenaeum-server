using System.Collections.Concurrent;
using OfficeIMO.DjVu;
using SkiaSharp;

namespace AthenaeumServer.Media;

/// <summary>DjVu, the format of old books that were scanned: each page is drawn here, and then it is read as any book of pictures.</summary>
public static class DjvuBooks
{
    private const int Tall = 2400;
    private sealed record Open(DjVuDocument Book, Timer Close); private static readonly ConcurrentDictionary<string, Lazy<Open>> Books = new(); private static readonly SemaphoreSlim Drawing = new(2, 2);
    public static bool Is(string path) => Path.GetExtension(path).ToLowerInvariant() is ".djvu" or ".djv";

    /// <summary>A book stays open a few minutes after its last page.</summary>
    private static DjVuDocument Book(string path)
    {
        var key = path + "|" + File.GetLastWriteTimeUtc(path).Ticks;
        var o = Books.GetOrAdd(key, _ => new(() => new(DjVuDocument.Load(path, new DjVuLoadOptions { MaxInputBytes = 1_500_000_000 }), new Timer(__ => { if (Books.TryRemove(key, out var x) && x.IsValueCreated) { x.Value.Close.Dispose(); } }))));
        try { o.Value.Close.Change(TimeSpan.FromMinutes(4), Timeout.InfiniteTimeSpan); return o.Value.Book; } catch (ObjectDisposedException) { return Book(path); } catch { Books.TryRemove(key, out _); throw; }
    }

    public static List<string> Pages(string path) => [.. Enumerable.Range(1, Book(path).Pages.Count).Select(n => $"{n:D5}.jpg")];
    public static List<PdfChapter> Chapters(string path)
    {
        var all = new List<PdfChapter>(); void Walk(IEnumerable<DjVuBookmark> some, int level) { foreach (var b in some) { if (b.PageNumber is { } p && p > 0 && !string.IsNullOrWhiteSpace(b.Title)) all.Add(new(b.Title.Trim(), p - 1, level)); Walk(b.Children, level + 1); } }
        try { Walk(Book(path).Bookmarks, 0); } catch (Exception ex) when (ex is not OutOfMemoryException) { } return all;
    }

    public static byte[]? Page(string path, int index)
    {
        Drawing.Wait();
        try
        {
            var book = Book(path); if (index < 0 || index >= book.Pages.Count) return null; var page = book.Pages[index]; var dpi = page.Dpi > 0 ? page.Dpi : 300d;
            var most = Math.Max(page.DisplayWidth, page.DisplayHeight); var at = most > Tall ? Math.Max(36, dpi * Tall / most) : dpi;
            var image = page.Render(new DjVuRenderOptions { Dpi = (int)Math.Round(at), RenderTimeout = TimeSpan.FromSeconds(40) }).Image; var pixels = image.GetPixels();
            using var map = new SKBitmap(new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Opaque)); System.Runtime.InteropServices.Marshal.Copy(pixels, 0, map.GetPixels(), Math.Min(pixels.Length, map.ByteCount));
            using var data = map.Encode(SKEncodedImageFormat.Jpeg, 88); return data.ToArray();
        }
        finally { Drawing.Release(); }
    }
}
