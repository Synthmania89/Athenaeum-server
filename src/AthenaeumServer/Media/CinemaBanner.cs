using SkiaSharp;

namespace AthenaeumServer.Media;

/// <summary>
/// The other background the server can draw: the cover itself, out of focus across the whole width, in a room where the light is low and
/// falls on the right. It is a mood, not a picture of the publisher, and it is credited as drawn by the server.
/// </summary>
public static class CinemaBanner
{
    private const int W = 1920, H = 1080;

    public static byte[]? Compose(byte[] cover)
    {
        using var picture = SKBitmap.Decode(cover);
        if (picture == null || picture.Width < 2 || picture.Height < 2) return null;
        var info = new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using var surface = SKSurface.Create(info);
        var c = surface.Canvas;
        using var image = SKImage.FromBitmap(picture);
        var smooth = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
        // Across the width, a little larger than the frame, so that the blur has something to take at the edges.
        var scale = Math.Max(W / (float)picture.Width, H / (float)picture.Height) * 1.12f;
        float w = picture.Width * scale, h = picture.Height * scale;
        c.Clear(SKColors.Black);
        using (var soft = new SKPaint
        {
            ImageFilter = SKImageFilter.CreateBlur(30, 30, SKShaderTileMode.Clamp),
            // Richer colours, less light.
            ColorFilter = SKColorFilter.CreateColorMatrix([1.18f, -.12f, -.06f, 0, -.03f, -.06f, 1.12f, -.06f, 0, -.03f, -.06f, -.12f, 1.18f, 0, -.03f, 0, 0, 0, 1, 0]),
        })
            c.DrawImage(image, new SKRect((W - w) / 2, (H - h) * .3f, (W + w) / 2, (H - h) * .3f + h), smooth, soft);
        // The lamp is on the right, the text on the left, and the corners go dark.
        using (var dark = new SKPaint { Shader = SKShader.CreateRadialGradient(new SKPoint(W * .70f, H * .38f), W * .72f, [SKColors.Black.WithAlpha(24), SKColors.Black.WithAlpha(120), SKColors.Black.WithAlpha(205)], [0f, .55f, 1f], SKShaderTileMode.Clamp) })
            c.DrawRect(0, 0, W, H, dark);
        using (var beam = new SKPaint { BlendMode = SKBlendMode.Screen, Shader = SKShader.CreateRadialGradient(new SKPoint(W * .74f, H * .30f), W * .34f, [SKColors.White.WithAlpha(46), SKColors.White.WithAlpha(0)], [0f, 1f], SKShaderTileMode.Clamp) })
            c.DrawRect(0, 0, W, H, beam);
        // A grain, or the slow changes of tone would show their steps.
        using (var grain = new SKPaint { BlendMode = SKBlendMode.Overlay, Shader = SKShader.CreatePerlinNoiseFractalNoise(.9f, .9f, 2, 7), Color = SKColors.White.WithAlpha(26) })
            c.DrawRect(0, 0, W, H, grain);
        using var done = surface.Snapshot();
        using var data = done.Encode(SKEncodedImageFormat.Jpeg, 92);
        return data?.ToArray();
    }
}
