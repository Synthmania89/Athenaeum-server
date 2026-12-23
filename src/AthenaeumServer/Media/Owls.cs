using System.Text.RegularExpressions;
using SkiaSharp;

namespace AthenaeumServer.Media;

/// <summary>
/// The owls people can have as their picture instead of a photo. An account keeps "owl:look-plumage-backdrop", for
/// example "owl:wizard-blue-night"; the drawings are in wwwroot/avatars (made by deploy/tools/logo/avatars.js).
/// Without a choice, everyone is Athena's owl in the rainbow, on a backdrop that depends on the name.
/// </summary>
public partial class Owls(ImageService images)
{
    [GeneratedRegex("^owl:([a-z]{1,16})-([a-z]{1,16})-([a-z]{1,16})$")] private static partial Regex Rx();
    private static readonly string[] Usual = ["night", "sun", "teal", "rose", "violet", "forest", "ruby", "sky"];

    public static string Default(string name)
    {
        var h = 7;
        foreach (var c in name) h = (h * 31 + c) % 9973;
        return $"owl:athena-rainbow-{Usual[h % Usual.Length]}";
    }

    /// <summary>The picture of an account: its photo, the owl it picked, or the usual owl.</summary>
    public static string Of(string? avatar, string name) => string.IsNullOrEmpty(avatar) ? Default(name) : avatar;

    public static bool IsOwl(string key) => key.StartsWith("owl:", StringComparison.Ordinal);

    private string? Drawing(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "wwwroot", "avatars", name + ".webp");
        return File.Exists(path) ? path : null;
    }

    public bool Exists(string key) => Rx().Match(key) is { Success: true } m && Drawing($"{m.Groups[1]}-{m.Groups[2]}") != null && Drawing($"back-{m.Groups[3]}") != null;

    /// <summary>The file of a picture, photo or owl. An owl is put on its backdrop the first time someone asks for it.</summary>
    public string? FileOf(string key, int width)
    {
        if (!IsOwl(key)) return images.Resolve(key, width);
        if (Rx().Match(key) is not { Success: true } m || Drawing($"{m.Groups[1]}-{m.Groups[2]}") is not { } owl || Drawing($"back-{m.Groups[3]}") is not { } back) return null;
        var made = ImageService.KeyFor($"{key}:{File.GetLastWriteTimeUtc(owl).Ticks}:{File.GetLastWriteTimeUtc(back).Ticks}");
        if (images.Resolve(made, width) is { } known) return known;
        using var a = SKBitmap.Decode(back);
        using var b = SKBitmap.Decode(owl);
        if (a == null || b == null) return null;
        using var both = new SKBitmap(new SKImageInfo(b.Width, b.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(both))
        using (var ia = SKImage.FromBitmap(a))
        using (var ib = SKImage.FromBitmap(b))
        {
            canvas.DrawImage(ia, new SKRect(0, 0, both.Width, both.Height), new SKSamplingOptions(SKFilterMode.Linear));
            canvas.DrawImage(ib, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
        }
        using var png = both.Encode(SKEncodedImageFormat.Png, 100);
        return images.Generate(png.ToArray(), made, force: true, [200]) == null ? null : images.Resolve(made, width);
    }
}
