using System.Security.Cryptography;
using System.Text;
using AthenaeumServer.Data;
using SkiaSharp;

namespace AthenaeumServer.Media;

public record ThumbResult(string Key, string Blurhash, float Aspect);

/// <summary>
/// Builds every cover once, at scan time, as WebP files in several widths. The files are named by
/// a key derived from the source's identity (path + size + date), so a URL never changes meaning
/// and can be cached by the browser for a year.
/// </summary>
public class ImageService(AppOptions options, SettingsService settings, ILogger<ImageService> log)
{
    public static string KeyFor(string identity)
    {
        var hash = SHA1.HashData(Encoding.UTF8.GetBytes(identity));
        return Convert.ToHexStringLower(hash)[..20];
    }

    public string PathFor(string key, int width) =>
        Path.Combine(options.ThumbDir, key[..2], $"{key}-{width}.webp");

    public bool Exists(string key) => File.Exists(PathFor(key, settings.ThumbWidths[^1]));

    /// <summary>Smallest generated width that is at least the requested one.</summary>
    public int PickWidth(int requested)
    {
        var widths = settings.ThumbWidths;
        foreach (var w in widths) if (w >= requested) return w;
        return widths[^1];
    }

    /// <summary>Wide banners behind the series page.</summary>
    public static readonly int[] BackdropWidths = [960, 1920];

    /// <summary>File to serve for a requested width: the smallest generated one that is wide enough, else the largest there is.</summary>
    public string? Resolve(string key, int requested)
    {
        var all = settings.ThumbWidths.Concat(BackdropWidths).Distinct().Order().ToArray();
        string? largest = null;
        foreach (var w in all)
        {
            var p = PathFor(key, w);
            if (!File.Exists(p)) continue;
            if (w >= requested) return p;
            largest = p;
        }
        return largest;
    }

    /// <summary>Decodes the source once and writes every configured width. Returns null if the bytes are not an image.</summary>
    public ThumbResult? Generate(byte[] source, string key, bool force = false, int[]? sizes = null)
    {
        try
        {
            var widths = sizes ?? settings.ThumbWidths;
            var quality = Math.Clamp(settings.GetInt("thumb.quality"), 40, 100);
            using var full = DecodeScaled(source, widths[^1]);
            if (full == null) return null;
            var aspect = full.Width / (float)full.Height;

            Directory.CreateDirectory(Path.GetDirectoryName(PathFor(key, widths[0]))!);
            foreach (var w in widths.Reverse())
            {
                var path = PathFor(key, w);
                if (!force && File.Exists(path)) continue;
                var targetW = Math.Min(w, full.Width);
                var targetH = Math.Max(1, (int)Math.Round(targetW / aspect));
                using var resized = targetW == full.Width ? null : full.Resize(new SKImageInfo(targetW, targetH), new SKSamplingOptions(SKCubicResampler.Mitchell));
                var img = resized ?? full;
                using var data = img.Encode(SKEncodedImageFormat.Webp, quality);
                var tmp = path + ".tmp";
                using (var fs = File.Create(tmp)) data.SaveTo(fs);
                File.Move(tmp, path, true);
            }
            return new ThumbResult(key, BlurhashOf(full), aspect);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Thumbnail failed for {Key}", key);
            return null;
        }
    }

    /// <summary>Resizes a reader page for low-bandwidth or preview strips. Returns WebP bytes.</summary>
    public byte[]? Resize(byte[] source, int width, int quality)
    {
        using var bmp = DecodeScaled(source, width);
        if (bmp == null) return null;
        var target = Math.Min(width, bmp.Width);
        var h = Math.Max(1, (int)Math.Round(target * bmp.Height / (double)bmp.Width));
        using var resized = target == bmp.Width ? null : bmp.Resize(new SKImageInfo(target, h), new SKSamplingOptions(SKCubicResampler.Mitchell));
        using var data = (resized ?? bmp).Encode(SKEncodedImageFormat.Webp, quality);
        return data.ToArray();
    }

    /// <summary>Encodes raw BGRA pixels (PDF renders) on a white background.</summary>
    public static byte[] EncodeBgra(byte[] bgra, int width, int height, SKEncodedImageFormat format, int quality)
    {
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        using var src = new SKBitmap(info);
        System.Runtime.InteropServices.Marshal.Copy(bgra, 0, src.GetPixels(), Math.Min(bgra.Length, info.BytesSize));
        using var dst = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(dst))
        {
            canvas.Clear(SKColors.White);
            using var srcImage = SKImage.FromBitmap(src);
            canvas.DrawImage(srcImage, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
        }
        using var data = dst.Encode(format, quality);
        return data.ToArray();
    }

    /// <summary>
    /// Decodes with JPEG/WebP down-scaling when the source is much larger than needed, which cuts
    /// decode time several fold on 2000 px comic pages.
    /// </summary>
    private static SKBitmap? DecodeScaled(byte[] source, int targetWidth)
    {
        using var ms = new MemoryStream(source, false);
        using var stream = new SKManagedStream(ms);
        using var codec = SKCodec.Create(stream);
        if (codec == null) return null;
        var info = codec.Info;
        var scale = 1f;
        if (info.Width > targetWidth * 2) scale = Math.Max(targetWidth / (float)info.Width, 0.125f);
        var dims = scale < 1f ? codec.GetScaledDimensions(scale) : info.Size;
        var decodeInfo = new SKImageInfo(dims.Width, dims.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        var bmp = new SKBitmap(decodeInfo);
        var result = codec.GetPixels(decodeInfo, bmp.GetPixels());
        if (result is SKCodecResult.Success or SKCodecResult.IncompleteInput) return ApplyOrigin(bmp, codec.EncodedOrigin);
        bmp.Dispose();
        // Codec could not scale this format: decode at full size.
        var fallback = SKBitmap.Decode(source);
        return fallback;
    }

    private static SKBitmap ApplyOrigin(SKBitmap bmp, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default) return bmp;
        var rotate = origin switch { SKEncodedOrigin.RightTop => 90, SKEncodedOrigin.BottomRight => 180, SKEncodedOrigin.LeftBottom => 270, _ => 0 };
        if (rotate == 0) return bmp;
        var swap = rotate % 180 != 0;
        var rotated = new SKBitmap(swap ? bmp.Height : bmp.Width, swap ? bmp.Width : bmp.Height);
        using (var c = new SKCanvas(rotated))
        {
            c.Translate(rotated.Width / 2f, rotated.Height / 2f);
            c.RotateDegrees(rotate);
            c.Translate(-bmp.Width / 2f, -bmp.Height / 2f);
            using var bmpImage = SKImage.FromBitmap(bmp);
            c.DrawImage(bmpImage, 0, 0, new SKSamplingOptions(SKFilterMode.Linear));
        }
        bmp.Dispose();
        return rotated;
    }

    private static string BlurhashOf(SKBitmap bmp)
    {
        const int w = 32;
        var h = Math.Max(1, (int)Math.Round(w * bmp.Height / (double)bmp.Width));
        using var small = bmp.Resize(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul), new SKSamplingOptions(SKFilterMode.Linear));
        var rgb = new byte[w * h * 3];
        var px = small.Pixels;
        for (var i = 0; i < px.Length; i++)
        {
            rgb[i * 3] = px[i].Red; rgb[i * 3 + 1] = px[i].Green; rgb[i * 3 + 2] = px[i].Blue;
        }
        return Blurhash.Encode(rgb, w, h, 4, bmp.Height > bmp.Width ? 4 : 3);
    }
}
