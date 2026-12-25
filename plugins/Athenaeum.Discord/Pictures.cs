using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Athenaeum.Plugins;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace Athenaeum.Discord;

/// <summary>
/// Discord fetches the pictures of a card by itself, from an address that everybody can reach: this server when it is on the Internet,
/// else Open Library for a book with an ISBN, else one of our owls.
/// </summary>
public class Pictures(ILibraryHost library, Store store, IHttpClientFactory http, ILogger<Pictures> log)
{
    public const string Prefix = "api/plugins/discord";
    private const string Drawings = "https://raw.githubusercontent.com/Synthmania89/athenaeum-server/main/plugins/Athenaeum.Discord/art/";
    public static readonly string[] Styles = ["soft", "full", "frame"];
    private readonly ConcurrentDictionary<string, (bool Ok, DateTime At)> _reached = new();
    private readonly ConcurrentDictionary<string, (string? Url, DateTime At)> _web = new();

    // ---------------------------------------------------------------- this server, seen from outside

    /// <summary>Ends with "/". Null: none that others could reach.</summary>
    public string? Address => Clean(store.Setup.Address) ?? Clean(store.Setup.Seen);

    /// <summary>https, and not an address of a home network.</summary>
    public static string? Clean(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u) || u.Scheme != "https" || u.UserInfo.Length > 0) return null;
        if ((u.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6) ? !Public(IPAddress.Parse(u.Host.Trim('[', ']'))) : !u.Host.Contains('.') || u.Host.EndsWith(".local") || u.Host.EndsWith(".lan") || u.Host.EndsWith(".home") || u.Host.EndsWith(".internal") || u.Host.EndsWith(".localhost")) return null;
        var path = u.AbsolutePath.TrimEnd('/') + "/";
        return $"{u.GetLeftPart(UriPartial.Authority)}{path}";
    }

    private static bool Public(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal || ip.IsIPv6SiteLocal) return false;
        if (ip.AddressFamily != AddressFamily.InterNetwork) return true;
        var b = ip.GetAddressBytes();
        return (b[0], b[1]) switch
        {
            (0 or 10 or 127, _) or (172, >= 16 and < 32) or (192, 168) or (169, 254) or (100, >= 64 and < 128) => false,
            _ => true,
        };
    }

    /// <summary>A word that only this server knows, to be sure that it is the one that answers at an address.</summary>
    public string Word => Convert.ToHexStringLower(HMACSHA256.HashData(store.Key, "ping"u8))[..20];

    public async Task<bool> ReachedAsync(string address, bool again, CancellationToken ct)
    {
        if (!again && _reached.TryGetValue(address, out var known) && DateTime.UtcNow - known.At < (known.Ok ? TimeSpan.FromHours(6) : TimeSpan.FromMinutes(10))) return known.Ok;
        var ok = false;
        try
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            stop.CancelAfter(TimeSpan.FromSeconds(10));
            using var client = http.CreateClient("discord-presence");
            ok = (await client.GetStringAsync($"{address}{Prefix}/ping", stop.Token)).Trim() == Word;
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException || ex is OperationCanceledException && !ct.IsCancellationRequested) { log.LogInformation("Discord pictures: {Address} does not lead here ({Message})", address, ex.Message); }
        _reached[address] = (ok, DateTime.UtcNow);
        return ok;
    }

    // ---------------------------------------------------------------- addresses

    private string Sign(string what) => Convert.ToHexStringLower(HMACSHA256.HashData(store.Key, Encoding.UTF8.GetBytes(what)))[..16];
    public string Path(int item, string style) => $"{Prefix}/cover/{item}-{style}-{Sign($"{item}-{style}")}.jpg";
    /// <summary>The book of an address made by <see cref="Path"/>, or null.</summary>
    public (int Item, string Style)? Read(string file)
    {
        var p = System.IO.Path.GetFileNameWithoutExtension(file).Split('-');
        return p.Length == 3 && int.TryParse(p[0], out var item) && Styles.Contains(p[1]) && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(p[2]), Encoding.ASCII.GetBytes(Sign($"{item}-{p[1]}"))) ? (item, p[1]) : null;
    }

    public async Task<(string? Big, string? Small)> ForAsync(Card card, HostBookDetails book, CancellationToken ct)
    {
        var here = store.Setup.Covers is "auto" or "here" && Address is { } a && await ReachedAsync(a, false, ct) ? a : null;
        string Drawing(string name) => here != null ? $"{here}{Prefix}/art/{name}.png" : $"{Drawings}{name}.png";
        string? big = null;
        if (card.Style != "owl" && store.Setup.Covers != "owl" && !book.Book.Adult)
        {
            if (here != null && await library.CoverAsync(book.Book.Id, 300, ct) != null) big = here + Path(book.Book.Id, card.Style);
            else if (store.Setup.Covers is "auto" or "web") big = await OpenLibraryAsync(book, ct);
        }
        return (big ?? Drawing(card.Drawing), card.Icon is { } i ? Drawing(i) : null);
    }

    private async Task<string?> OpenLibraryAsync(HostBookDetails b, CancellationToken ct)
    {
        if ((b.Book.Isbn ?? b.Ids.GetValueOrDefault("isbn")) is not { Length: >= 10 } isbn) return null;
        isbn = new string(isbn.Where(char.IsLetterOrDigit).ToArray());
        if (_web.TryGetValue(isbn, out var known) && DateTime.UtcNow - known.At < TimeSpan.FromDays(1)) return known.Url;
        var url = $"https://covers.openlibrary.org/b/isbn/{isbn}-L.jpg?default=false";
        try
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            stop.CancelAfter(TimeSpan.FromSeconds(10));
            using var client = http.CreateClient("discord-presence");
            using var res = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, stop.Token);
            _web[isbn] = (res.IsSuccessStatusCode ? url : null, DateTime.UtcNow);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested) { return null; }
        return _web[isbn].Url;
    }

    // ---------------------------------------------------------------- the cover, in the square of a card

    /// <summary>Discord cuts pictures into squares, and the title of a book with them: the cover is laid whole on a square of its own.</summary>
    public async Task<byte[]?> DrawAsync(int item, string style, CancellationToken ct)
    {
        if (await library.BookAsync(item, null, ct) is not { Book.Adult: false } || await library.CoverAsync(item, 600, ct) is not { } cover) return null;
        var file = System.IO.Path.Combine(store.Folder("covers"), $"{item}-{style}-{Convert.ToHexStringLower(SHA256.HashData(cover))[..12]}.jpg");
        if (File.Exists(file)) return await File.ReadAllBytesAsync(file, ct);
        if (await Task.Run(() => Square(cover, style), ct) is not { } made) return null;
        try
        {
            await File.WriteAllBytesAsync(file, made, ct);
            foreach (var old in new DirectoryInfo(store.Folder("covers")).GetFiles().OrderByDescending(f => f.LastWriteTimeUtc).Skip(400)) old.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* drawn again next time */ }
        return made;
    }

    private const int Side = 640;
    private static byte[]? Square(byte[] data, string style)
    {
        using var cover = SKBitmap.Decode(data);   // a cover made by the server: never bigger than its widest
        if (cover == null || cover.Width < 2 || cover.Height < 2) return null;
        using var picture = SKImage.FromBitmap(cover);
        using var surface = SKSurface.Create(new SKImageInfo(Side, Side, SKColorType.Rgba8888, SKAlphaType.Premul));
        var c = surface.Canvas;
        c.Clear(new SKColor(0x14, 0x10, 0x20));
        var smooth = new SKSamplingOptions(SKCubicResampler.Mitchell);
        var ratio = cover.Width / (float)cover.Height;
        SKRect Fill(float grow) { var s = Side * grow; var (w, h) = ratio > 1 ? (s * ratio, s) : (s, s / ratio); return SKRect.Create((Side - w) / 2, (Side - h) / 2, w, h); }
        if (style == "full" || ratio is > .92f and < 1.09f && style == "soft")
        {
            // The top of a cover says more than its middle.
            var r = Fill(1);
            if (ratio < 1) r.Offset(0, -r.Top * .7f);
            c.DrawImage(picture, r, smooth);
        }
        else
        {
            if (style == "soft")
            {
                using var blur = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(34, 34, SKShaderTileMode.Clamp) };
                c.DrawImage(picture, Fill(1.25f), smooth, blur);
                using var shade = new SKPaint { Shader = SKShader.CreateLinearGradient(new(0, 0), new(0, Side), [new SKColor(0, 0, 0, 70), new SKColor(0, 0, 0, 130)], SKShaderTileMode.Clamp) };
                c.DrawRect(0, 0, Side, Side, shade);
            }
            else
            {
                // Two colours of the cover, and a thin line of gold.
                using var tiny = cover.Resize(new SKImageInfo(1, 2, SKColorType.Rgba8888, SKAlphaType.Premul), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                SKColor Dark(SKColor x) { x.ToHsv(out var h, out var s, out _); return SKColor.FromHsv(h, Math.Min(85, s * 1.3f), 34); }
                var (a, b) = tiny == null ? (new SKColor(0x3b, 0x1d, 0x6e), new SKColor(0x0e, 0x3a, 0x4a)) : (Dark(tiny.GetPixel(0, 0)), Dark(tiny.GetPixel(0, 1)));
                using var wall = new SKPaint { Shader = SKShader.CreateLinearGradient(new(0, 0), new(Side, Side), [a, b], SKShaderTileMode.Clamp) };
                c.DrawRect(0, 0, Side, Side, wall);
                using var gold = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 7, Color = new SKColor(0xd8, 0xb0, 0x5a) };
                c.DrawRoundRect(SKRect.Create(13, 13, Side - 26, Side - 26), 30, 30, gold);
            }
            var room = style == "soft" ? Side * .9f : Side * .82f;
            var (w, h) = ratio > 1 ? (room, room / ratio) : (room * ratio, room);
            var box = SKRect.Create((Side - w) / 2, (Side - h) / 2, w, h);
            using var under = new SKPaint { IsAntialias = true, Color = SKColors.Black.WithAlpha(150), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 16) };
            c.DrawRoundRect(SKRect.Create(box.Left, box.Top + 8, box.Width, box.Height), 14, 14, under);
            c.Save();
            using var clip = new SKRoundRect(box, 14, 14);
            c.ClipRoundRect(clip, antialias: true);
            c.DrawImage(picture, box, smooth);
            c.Restore();
        }
        using var image = surface.Snapshot();
        using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        return jpeg?.ToArray();
    }
}
