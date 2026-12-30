using System.Collections.Concurrent;
using Docnet.Core;
using Docnet.Core.Models;
using SkiaSharp;

namespace AthenaeumServer.Media;

/// <summary>
/// PDF page count and page rendering through PDFium (Docnet). PDFium is not thread-safe, so every
/// call goes through one gate. Rendered pages are cached on disk by the caller.
/// </summary>
public class PdfService(PdfKeys keys, ILogger<PdfService> log)
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static int _readers;
    private readonly ConcurrentDictionary<string, (int W, int H)> _nativeSize = new();

    /// <summary>For the scan: whoever is waiting for a page goes first, or a library of PDF would keep it waiting for hours.</summary>
    private static void WaitLast()
    {
        while (true)
        {
            while (Volatile.Read(ref _readers) > 0) Thread.Sleep(40);
            Gate.Wait();
            if (Volatile.Read(ref _readers) == 0) return;
            Gate.Release();
        }
    }

    /// <summary>A page for somebody who is reading.</summary>
    public async Task<byte[]?> RenderAsync(string path, int index, int width, SKEncodedImageFormat format, int quality)
    {
        Interlocked.Increment(ref _readers);
        try
        {
            await Gate.WaitAsync();
            try { return await Task.Run(() => Draw(path, index, width, format, quality)); }
            finally { Gate.Release(); }
        }
        finally { Interlocked.Decrement(ref _readers); }
    }

    /// <summary>Something else than a picture of a page, for somebody who is reading. Null: the file cannot be opened.</summary>
    internal async Task<T?> AskAsync<T>(string path, Func<Pdfium.Doc, T> what, string? password = null) where T : class
    {
        Interlocked.Increment(ref _readers);
        try
        {
            await Gate.WaitAsync();
            try
            {
                return await Task.Run(() =>
                {
                    try { using var doc = new Pdfium.Doc(path, password ?? keys.Of(path)); return what(doc); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OverflowException) { log.LogWarning("PDF unreadable: {Path}: {Message}", path, ex.Message); return null; }
                });
            }
            finally { Gate.Release(); }
        }
        finally { Interlocked.Decrement(ref _readers); }
    }
    internal void Remember(string path, string password) { keys.Keep(path, password); foreach (var k in _nativeSize.Keys.Where(k => k.StartsWith(path + "|"))) _nativeSize.TryRemove(k, out _); }

    /// <summary>By its first bytes, whatever its name is.</summary>
    public static bool IsPdf(string path)
    {
        try
        {
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1);
            Span<byte> b = stackalloc byte[5];
            return f.ReadAtLeast(b, 5, false) == 5 && b.SequenceEqual("%PDF-"u8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public int PageCount(string path)
    {
        WaitLast();
        try
        {
            using var doc = DocLib.Instance.GetDocReader(path, keys.Of(path), new PageDimensions(1.0));
            return doc.GetPageCount();
        }
        catch (Exception ex) { log.LogWarning(ex, "PDF unreadable: {Path}", path); return 0; }
        finally { Gate.Release(); }
    }

    /// <summary>Renders one page at the given width and returns encoded bytes (JPEG for pages, it is far smaller than PNG for scans).</summary>
    public byte[]? Render(string path, int index, int width, SKEncodedImageFormat format = SKEncodedImageFormat.Jpeg, int quality = 85)
    {
        WaitLast();
        try { return Draw(path, index, width, format, quality); }
        finally { Gate.Release(); }
    }

    private byte[]? Draw(string path, int index, int width, SKEncodedImageFormat format, int quality)
    {
        try
        {
            var key = $"{path}|{index}";
            if (!_nativeSize.TryGetValue(key, out var native))
            {
                using var probe = DocLib.Instance.GetDocReader(path, keys.Of(path), new PageDimensions(1.0));
                if (index < 0 || index >= probe.GetPageCount()) return null;
                using var pr = probe.GetPageReader(index);
                native = (pr.GetPageWidth(), pr.GetPageHeight());
                _nativeSize[key] = native;
            }
            var scale = Math.Clamp(width / (double)Math.Max(1, native.W), 0.1, 6.0);
            using var doc = DocLib.Instance.GetDocReader(path, keys.Of(path), new PageDimensions(scale));
            using var page = doc.GetPageReader(index);
            var bgra = page.GetImage();
            return ImageService.EncodeBgra(bgra, page.GetPageWidth(), page.GetPageHeight(), format, quality);
        }
        catch (Exception ex) { log.LogWarning(ex, "PDF render failed: {Path} p{Page}", path, index); return null; }
    }
}
