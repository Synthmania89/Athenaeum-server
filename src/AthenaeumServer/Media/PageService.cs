using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Channels;
using AthenaeumServer.Background;
using AthenaeumServer.Data;
using SkiaSharp;

namespace AthenaeumServer.Media;

/// <summary>A page ready to be sent: a file of the cache, or bytes as they are in the book.</summary>
public record ReadyPage(string? File, byte[]? Data, string Mime);

/// <summary>
/// The pages of comics, folders of pictures and PDF. Each page is made once, whoever asks and however often, and goes on being made
/// when the reader has already turned it. The next ones are prepared while the first is being read, so that they are there when asked for.
/// </summary>
public class PageService(ArchiveService archives, PdfService pdf, ImageService images, AppOptions options, SettingsService settings, ILogger<PageService> log) : BackgroundService
{
    private readonly ConcurrentDictionary<string, Lazy<Task<ReadyPage?>>> _making = new();
    private readonly Channel<(Item Item, int N, int Width)> _next = Channel.CreateBounded<(Item, int, int)>(new BoundedChannelOptions(6) { FullMode = BoundedChannelFullMode.DropOldest });
    /// <summary>Pages sent as they are in the file have no copy in the cache: the ones prepared in advance wait here, a few at a time.</summary>
    private readonly ConcurrentDictionary<string, (ReadyPage Page, long At)> _warm = new();
    private long _warned;

    /// <summary><paramref name="width"/> null: the page as it is in the file.</summary>
    public async Task<ReadyPage?> GetAsync(Item item, int n, int? width, CancellationToken ct)
    {
        if (n < 0 || n >= item.PageCount) return null;
        var w = item.Format == ItemFormat.Pdf ? Math.Clamp(width ?? 1600, 200, 3000) : width is { } asked ? Math.Clamp(asked, 64, 3000) : 0;
        var watch = Stopwatch.StartNew();
        var page = await MakeAsync(item, n, w).WaitAsync(ct);
        // So that a slow disk can be told from a slow network in the log.
        if (watch.ElapsedMilliseconds > 3000 && Environment.TickCount64 - Interlocked.Exchange(ref _warned, Environment.TickCount64) > 20_000)
            log.LogWarning("Page {Page} of {Path} took {Seconds:0.0} s to read: the disk is slow or busy", n + 1, item.Path, watch.Elapsed.TotalSeconds);
        if (page != null) for (var k = 1; k <= 2 && n + k < item.PageCount; k++) _next.Writer.TryWrite((item, n + k, w));
        return page;
    }

    private string FileOf(Item item, int n, int w) => Path.Combine(options.PageCacheDir, item.Format == ItemFormat.Pdf ? "pdf" : "resized", $"{item.Id}-{ImageService.KeyFor(item.Signature)[..8]}", $"{n}-{w}.jpg");
    /// <summary>Pages with see-through parts, and those drawn before 2.1, are WebP.</summary>
    private static ReadyPage? Kept(string file) => File.Exists(file) ? new(file, null, "image/jpeg") : File.Exists(Path.ChangeExtension(file, ".webp")) ? new(Path.ChangeExtension(file, ".webp"), null, "image/webp") : null;

    private Task<ReadyPage?> MakeAsync(Item item, int n, int w)
    {
        var file = FileOf(item, n, w);
        if (w > 0 && Kept(file) is { } kept) return Task.FromResult<ReadyPage?>(kept);
        if (_warm.TryRemove(file, out var warm)) return Task.FromResult<ReadyPage?>(warm.Page);
        // Not tied to the request: someone who turns the page before it arrives will want it again.
        var mine = new Lazy<Task<ReadyPage?>>(() => Task.Run(async () =>
        {
            try { return await WorkAsync(item, n, w, file); }
            catch (Exception ex) { log.LogWarning("Page {Page} of {Path} cannot be read: {Message}", n + 1, item.Path, ex.Message); return null; }
        }));
        var one = _making.GetOrAdd(file, mine);
        if (one == mine) _ = one.Value.ContinueWith(_ => _making.TryRemove(new(file, mine)), TaskScheduler.Default);
        return one.Value;
    }

    private async Task<ReadyPage?> WorkAsync(Item item, int n, int w, string file)
    {
        var quality = Math.Clamp(settings.GetInt("reader.pageQuality"), 50, 100);
        if (item.Format == ItemFormat.Pdf)
        {
            var bytes = await pdf.RenderAsync(item.Path, n, w, SKEncodedImageFormat.Jpeg, quality);
            if (bytes == null) return null;
            await KeepAsync(file, bytes);
            return new(null, bytes, "image/jpeg");
        }
        if (await archives.ReadPageAsync(item, n, CancellationToken.None) is not { } page) return null;
        // Already the right size and not heavy: drawing it again would cost time and quality for nothing.
        if (w == 0 || ImageService.Fits(page.Data, page.Mime, w)) return new(null, page.Data, page.Mime);
        if (images.Resize(page.Data, w, quality) is not { } small) return new(null, page.Data, page.Mime);
        await KeepAsync(small.Mime == "image/webp" ? Path.ChangeExtension(file, ".webp") : file, small.Data);
        return new(null, small.Data, small.Mime);
    }

    private static async Task KeepAsync(string file, byte[] bytes)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var tmp = $"{file}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllBytesAsync(tmp, bytes);
            File.Move(tmp, file, true);
        }
        // The cache is a comfort: a full or read-only disk must not keep a page from its reader.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The next pages, one after the other.</summary>
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await foreach (var (item, n, w) in _next.Reader.ReadAllAsync(ct))
        {
            try
            {
                var file = FileOf(item, n, w);
                if ((w > 0 && Kept(file) != null) || _warm.ContainsKey(file) || _making.ContainsKey(file)) continue;
                if (await MakeAsync(item, n, w) is { File: null, Data: not null } page && !(w > 0 && Kept(file) != null)) _warm[file] = (page, Environment.TickCount64);
                foreach (var (key, old) in _warm.OrderBy(x => x.Value.At).ToList())
                    if (_warm.Count > 12 || Environment.TickCount64 - old.At > 90_000) _warm.TryRemove(key, out _);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogDebug(ex, "Page {N} not prepared", n); }
        }
    }
}
