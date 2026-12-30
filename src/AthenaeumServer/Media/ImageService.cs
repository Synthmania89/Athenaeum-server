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
    /// <summary>Tall pictures behind the page on a phone.</summary>
    public static readonly int[] PosterWidths = [480, 960];

    /// <summary>File to serve for a requested width: the smallest generated one that is wide enough, else the largest there is.</summary>
    public string? Resolve(string key, int requested)
    {
        var all = settings.ThumbWidths.Concat(BackdropWidths).Concat(PosterWidths).Distinct().Order().ToArray();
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
            using var whole = DecodeScaled(source, widths[^1]);
            if (whole == null) return null;
            // A cover cut from a strip (webtoon) keeps the part where there is something to see.
            using var part = sizes == null && whole.Height > whole.Width * 2.2 ? BestPart(whole) : null;
            var full = part ?? whole;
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

    /// <summary>A part of a picture, given from 0 to 1. Null: not a picture.</summary>
    public byte[]? Cut(byte[] source, double x, double y, double w, double h)
    {
        try
        {
            using var whole = DecodeScaled(source, 3000);
            if (whole == null) return null;
            int At(double part, int size) => (int)Math.Round(Math.Clamp(double.IsFinite(part) ? part : 0, 0, 1) * size);
            var box = new SKRectI(Math.Min(At(x, whole.Width), whole.Width - 8), Math.Min(At(y, whole.Height), whole.Height - 8), 0, 0);
            box.Right = Math.Clamp(box.Left + At(w, whole.Width), box.Left + 8, whole.Width); box.Bottom = Math.Clamp(box.Top + At(h, whole.Height), box.Top + 8, whole.Height);
            using var part = new SKBitmap();
            if (!whole.ExtractSubset(part, box)) return null;
            using var image = SKImage.FromBitmap(part);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return data?.ToArray();
        }
        catch (Exception ex) { log.LogWarning(ex, "A picture could not be cut"); return null; }
    }

    /// <summary>
    /// A picture of a few kilobytes can say that it is fifty thousand pixels wide, and take ten gigabytes to draw. The tallest strips and the largest
    /// photos are far under this.
    /// </summary>
    public static bool TooBig(SKCodec codec) => (long)codec.Info.Width * codec.Info.Height > 160_000_000;

    /// <summary>The whole picture, or null when it is not one or is too big.</summary>
    public static SKBitmap? Whole(byte[] source)
    {
        using var data = SKData.CreateCopy(source);
        using var codec = SKCodec.Create(data);
        return codec == null || TooBig(codec) ? null : SKBitmap.Decode(source);
    }

    /// <summary>Width and height, read from the first bytes. Null: not a picture that can be drawn.</summary>
    public static (int Width, int Height)? SizeOf(Stream source)
    {
        using var codec = SKCodec.Create(source);
        return codec == null ? null : (codec.Info.Width, codec.Info.Height);
    }

    /// <summary>True when a page can be sent as it is in the file: about the width asked for, light enough, and in a format every browser knows.</summary>
    public static bool Fits(byte[] source, string mime, int width)
    {
        if (mime is not ("image/jpeg" or "image/webp" or "image/png" or "image/gif") || source.Length > 1_200_000) return false;
        using var data = SKData.CreateCopy(source);
        using var codec = SKCodec.Create(data);
        return codec != null && codec.EncodedOrigin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default && codec.Info.Width <= width * 1.3 && (source.Length < 600_000 || codec.Info.Width <= width);
    }

    /// <summary>
    /// A page of a book at the width of a screen. In JPEG: somebody is waiting for it, and WebP, a quarter smaller, takes ten times longer to
    /// write. A page with see-through parts stays WebP. Null: too tall for either, or not a picture.
    /// </summary>
    public (byte[] Data, string Mime)? Resize(byte[] source, int width, int quality)
    {
        using var bmp = DecodeScaled(source, width);
        if (bmp == null) return null;
        var target = Math.Min(width, bmp.Width);
        var h = Math.Max(1, (int)Math.Round(target * bmp.Height / (double)bmp.Width));
        if (h > 65000) return null;
        using var resized = target == bmp.Width ? null : bmp.Resize(new SKImageInfo(target, h), new SKSamplingOptions(SKCubicResampler.Mitchell));
        var page = resized ?? bmp;
        var clear = SeeThrough(page);
        if (clear && h > 16383) return null;
        using var data = page.Encode(clear ? SKEncodedImageFormat.Webp : SKEncodedImageFormat.Jpeg, quality);
        return data == null ? null : (data.ToArray(), clear ? "image/webp" : "image/jpeg");
    }

    /// <summary>A picture that fits in a frame, as a JPEG: for devices that read nothing else. In greys for paper screens.</summary>
    public static byte[]? Jpeg(byte[] source, int width, int height, bool grey)
    {
        using var whole = SKBitmap.Decode(source); if (whole == null) return null;
        var k = Math.Min(1.0, Math.Min(width / (double)whole.Width, height / (double)whole.Height)); var box = new SKImageInfo(Math.Max(1, (int)(whole.Width * k)), Math.Max(1, (int)(whole.Height * k)));
        using var surface = SKSurface.Create(box); using var paint = new SKPaint(); surface.Canvas.Clear(SKColors.White);
        if (grey) paint.ColorFilter = SKColorFilter.CreateColorMatrix([.21f, .72f, .07f, 0, 0, .21f, .72f, .07f, 0, 0, .21f, .72f, .07f, 0, 0, 0, 0, 0, 1, 0]);
        using var image = SKImage.FromBitmap(whole); surface.Canvas.DrawImage(image, new SKRect(0, 0, box.Width, box.Height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
        using var made = surface.Snapshot(); using var data = made.Encode(SKEncodedImageFormat.Jpeg, 86); return data?.ToArray();
    }

    private static bool SeeThrough(SKBitmap bmp)
    {
        if (bmp.BytesPerPixel != 4) return false;
        var px = bmp.GetPixelSpan();
        for (var i = 3; i < px.Length; i += 4) if (px[i] < 250) return true;
        return false;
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
        if (codec == null || TooBig(codec)) return null;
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

    /// <summary>The piece of a tall picture, in the shape of a cover, that has the most in it: a strip often begins with an empty screen.</summary>
    private static SKBitmap? BestPart(SKBitmap tall)
    {
        const int w = 40;
        var h = Math.Min(8000, tall.Height * w / tall.Width);
        using var small = tall.Resize(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        if (small == null) return null;
        var pixels = small.Pixels;
        const int size = w * 3 / 2;
        var best = (Top: 0, Score: -1d);
        // The beginning first: another place has to be clearly better.
        for (var top = 0; top + size <= Math.Min(h, size * 8); top += size / 4)
        {
            double sum = 0, square = 0;
            for (var i = top * w; i < (top + size) * w; i++) { var c = pixels[i]; var l = c.Red * .3 + c.Green * .59 + c.Blue * .11; sum += l; square += l * l; }
            var n = (double)size * w; var score = square / n - sum / n * (sum / n);
            if (score > best.Score * 1.25 + 60) best = (top, score);
        }
        var y = (int)((long)best.Top * tall.Height / h);
        var rect = new SKRectI(0, y, tall.Width, Math.Min(tall.Height, y + tall.Width * 3 / 2));
        var piece = new SKBitmap(new SKImageInfo(rect.Width, rect.Height, tall.ColorType, tall.AlphaType));
        using var canvas = new SKCanvas(piece);
        using var image = SKImage.FromBitmap(tall);
        canvas.DrawImage(image, rect, new SKRect(0, 0, rect.Width, rect.Height), new SKSamplingOptions(SKFilterMode.Nearest));
        return piece;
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
