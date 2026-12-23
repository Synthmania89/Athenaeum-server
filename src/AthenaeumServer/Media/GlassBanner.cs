using SkiaSharp;

namespace AthenaeumServer.Media;

/// <summary>
/// A banner for the books that have none: a stained-glass rose window in the colours of the cover. The cover is laid across the
/// width, each piece of glass takes the colour found under it, and the light comes from the heart of the rose, on the right,
/// where no title is written over it. The same cover always gives the same window. It is a background: a blur keeps it from asking for attention.
/// </summary>
public static class GlassBanner
{
    private const int W = 1920, H = 1080;
    private static readonly SKSamplingOptions Smooth = new(SKFilterMode.Linear, SKMipmapMode.Linear);
    private const float Spread = 150f, Rings = 3.1f, HeartX = W * .76f, HeartY = H * .40f;

    /// <summary>JPEG bytes ready for <see cref="ImageService.Generate"/>, or null when the cover cannot be read.</summary>
    public static byte[]? Compose(byte[] cover, string seed, int blur)
    {
        using var picture = SKBitmap.Decode(cover);
        if (picture == null || picture.Width < 2 || picture.Height < 2) return null;
        // Colours only need a small picture: a quarter of the size, blurred a little (the pieces) and a lot (the room).
        var near = Spread4(picture, 6.5f);
        var far = Spread4(picture, 38f);
        var key = (uint)Convert.ToInt32(ImageService.KeyFor(seed)[..7], 16);

        // Every piece of glass once: its middle and its colour.
        var pieces = new List<Piece[]>();
        for (var ring = 0; ; ring++)
        {
            var n = Petals(ring);
            var row = new Piece[n];
            var inside = false;
            for (var j = 0; j < n; j++)
            {
                var out_ = (ring + .5f + (Noise(ring, j, key) - .5f) * .55f) / Rings;
                var r = (MathF.Exp(out_) - 1) * Spread;
                var a = (j + .5f + (Noise(ring, j, key + 9) - .5f) * .42f) / n * MathF.Tau;
                float x = HeartX + r * MathF.Cos(a), y = HeartY + r * MathF.Sin(a);
                inside |= x > -400 && x < W + 400 && y > -400 && y < H + 400;
                row[j] = new Piece(x, y, Tint(near, far, x, y, r, Noise(ring, j, key + 21)));
            }
            pieces.Add(row);
            if (!inside && ring > 6) break;
        }

        var pixels = new byte[W * H * 4];
        Parallel.For(0, H, y =>
        {
            for (var x = 0; x < W; x++)
            {
                float dx = x - HeartX, dy = y - HeartY, r = MathF.Sqrt(dx * dx + dy * dy);
                var ring = (int)(MathF.Log(1 + r / Spread) * Rings);
                var turn = MathF.Atan2(dy, dx) / MathF.Tau;
                if (turn < 0) turn += 1;
                // The two nearest pieces, among the neighbours.
                float d1 = float.MaxValue, d2 = float.MaxValue; Piece p1 = default, p2 = default;
                for (var k = Math.Max(0, ring - 1); k <= Math.Min(pieces.Count - 1, ring + 2); k++)
                {
                    var row = pieces[k]; var n = row.Length; var at = (int)(turn * n);
                    for (var t = -1; t <= 1; t++)
                    {
                        var p = row[(at + t + n) % n];
                        float ex = x - p.X, ey = y - p.Y, d = ex * ex + ey * ey;
                        if (d < d1) { d2 = d1; p2 = p1; d1 = d; p1 = p; }
                        else if (d < d2) { d2 = d; p2 = p; }
                    }
                }
                // How far the lead between them is.
                float gx = p2.X - p1.X, gy = p2.Y - p1.Y;
                var edge = (d2 - d1) / (2 * MathF.Max(1f, MathF.Sqrt(gx * gx + gy * gy)));
                var glow = MathF.Exp(-MathF.Pow(r / 640f, 1.35f));
                // Glass is a little darker near the lead, and its cut edge catches the light.
                var body = .80f + .20f * Math.Clamp(edge / 26f, 0, 1);
                var lead = Math.Clamp((edge - 1.7f) / 1.3f, 0, 1);
                var shine = Math.Clamp(1 - MathF.Abs(edge - 4.6f) / 1.7f, 0, 1) * .10f * (.35f + glow);
                var grain = (Noise(x >> 1, y >> 1, 3) - .5f) * .018f;
                // The room is darker towards its corners.
                float vx = (x / (float)W - .5f) * 2, vy = (y / (float)H - .5f) * 2;
                var room = 1 - .20f * Math.Clamp((vx * vx + vy * vy) / 2, 0, 1);
                var o = (y * W + x) * 4;
                pixels[o] = Byte(((p1.B * body + grain) * lead + .050f * (1 - lead) + shine) * room);
                pixels[o + 1] = Byte(((p1.G * body + grain) * lead + .030f * (1 - lead) + shine) * room);
                pixels[o + 2] = Byte(((p1.R * body + grain) * lead + .035f * (1 - lead) + shine) * room);
                pixels[o + 3] = 255;
            }
        });

        var info = new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using var glass = new SKBitmap(info);
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, glass.GetPixels(), pixels.Length);
        using var whole = SKImage.FromBitmap(glass);
        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;
        canvas.DrawImage(whole, 0, 0, Smooth);
        // The light spills over the lead.
        using (var bloom = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(26, 26), BlendMode = SKBlendMode.Screen, Color = SKColors.White.WithAlpha(72) })
            canvas.DrawImage(whole, 0, 0, Smooth, bloom);
        if (blur > 0)
        {
            using var sharp = surface.Snapshot();
            using var soft = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(blur * .44f, blur * .44f, SKShaderTileMode.Clamp) };
            canvas.DrawImage(sharp, 0, 0, Smooth, soft);
        }
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 93);
        return data?.ToArray();
    }

    private readonly record struct Piece(float X, float Y, float R, float G, float B)
    {
        public Piece(float x, float y, (float R, float G, float B) c) : this(x, y, c.R, c.G, c.B) { }
    }

    private static int Petals(int ring) => ring switch { 0 => 6, 1 => 12, 2 => 18, 3 or 4 => 26, _ => 34 };

    private static (float, float, float) Tint(SKColor[] near, SKColor[] far, float x, float y, float r, float thickness)
    {
        var at = Math.Clamp((int)y / 4, 0, H / 4 - 1) * (W / 4) + Math.Clamp((int)x / 4, 0, W / 4 - 1);
        SKColor a = near[at], b = far[at];
        float R = (a.Red * .8f + b.Red * .2f) / 255f, G = (a.Green * .8f + b.Green * .2f) / 255f, B = (a.Blue * .8f + b.Blue * .2f) / 255f;
        // Glass is more vivid than paper; a white cover gives milky glass, not a lamp in the eyes.
        var light = (R + G + B) / 3;
        var calm = light > .62f ? .62f / light + (light - .62f) * .35f : 1;
        var glow = MathF.Exp(-MathF.Pow(r / 640f, 1.35f));
        var gain = (1 + (thickness - .5f) * .34f) * (.60f + .66f * glow) * calm;
        float One(float c) => Math.Clamp(MathF.Pow(Math.Clamp(light + (c - light) * 1.45f, .03f, 1f), .9f) * gain + glow * .07f, 0, 1);
        return (One(R), One(G), One(B));
    }

    /// <summary>The cover across the whole width at a quarter of the size, blurred.</summary>
    private static SKColor[] Spread4(SKBitmap picture, float blur)
    {
        int w = W / 4, h = H / 4;
        var scale = Math.Max(w / (float)picture.Width, h / (float)picture.Height);
        float pw = picture.Width * scale, ph = picture.Height * scale;
        using var small = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(small))
        using (var paint = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(blur, blur, SKShaderTileMode.Clamp) })
        {
            canvas.Clear(SKColors.Black);
            var left = (w - pw) / 2; var top = (h - ph) * .32f;
            using var image = SKImage.FromBitmap(picture);
            canvas.DrawImage(image, new SKRect(left, top, left + pw, top + ph), Smooth, paint);
        }
        return small.Pixels;
    }

    private static float Noise(int a, int b, uint seed)
    {
        unchecked
        {
            var h = (uint)a * 374761393u + (uint)b * 668265263u + seed * 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0x1000000;
        }
    }

    private static byte Byte(float v) => (byte)Math.Clamp(v * 255f + .5f, 0, 255);
}
