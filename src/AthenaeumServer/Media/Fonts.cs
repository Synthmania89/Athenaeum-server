using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using AthenaeumServer.Api;
using AthenaeumServer.Auth;

namespace AthenaeumServer.Media;

public record FontDto(string Id, string Name, string Style, int Weight, bool Mine, long Size, string Url);

/// <summary>
/// The fonts that people bring for the reader: those of one account, and those that an administrator puts there for everybody. A folder of files, and
/// nothing else: "fonts/all" and "fonts/12".
/// </summary>
public static partial class Fonts
{
    private const long Largest = 25 * 1024 * 1024; private const int Most = 60;
    private static readonly Dictionary<string, string> Kinds = new() { [".ttf"] = "font/ttf", [".otf"] = "font/otf", [".woff"] = "font/woff", [".woff2"] = "font/woff2" };
    [GeneratedRegex(@"^[a-f0-9]{16}\.(ttf|otf|woff2?)$")] private static partial Regex Good();

    public static void MapFonts(this IEndpointRouteBuilder app, string dataDir)
    {
        var root = Path.Combine(dataDir, "fonts");
        string Folder(int? user) => Path.Combine(root, user is { } u ? u.ToString(System.Globalization.CultureInfo.InvariantCulture) : "all");
        var api = app.MapGroup("/api/fonts").RequireAuthorization();
        api.MapGet("", (HttpContext ctx) => Results.Ok(List(Folder(null), "all", false).Concat(List(Folder(ctx.User.UserId()), "mine", true))));
        api.MapGet("/{whose}/{file}", (string whose, string file, HttpContext ctx) =>
        {
            if (whose is not ("all" or "mine") || !Good().IsMatch(file)) return Results.NotFound();
            var path = Path.Combine(Folder(whose == "all" ? null : ctx.User.UserId()), file);
            if (!File.Exists(path)) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
            return Results.File(path, Kinds[Path.GetExtension(file)]);
        });
        api.MapPost("", async (IFormFile file, HttpContext ctx, CancellationToken ct, bool everybody = false) =>
        {
            if (everybody && !ctx.User.IsInRole("admin")) return Results.Forbid();
            if (file.Length is 0 or > Largest) return Results.BadRequest(new { error = "Une police fait 25 Mo au plus." });
            using var all = new MemoryStream(); await file.CopyToAsync(all, ct); var data = all.ToArray();
            if (Kind(data) is not { } ext) return Results.BadRequest(new { error = "Ce fichier n'est pas une police (TTF, OTF, WOFF ou WOFF2)." });
            var folder = Folder(everybody ? null : ctx.User.UserId()); Directory.CreateDirectory(folder);
            if (Directory.GetFiles(folder).Length >= Most * 2) return Results.BadRequest(new { error = "60 polices au plus." });
            var id = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(data))[..16] + ext;
            var (name, style, weight) = Names(data) ?? FromFile(file.FileName);
            await File.WriteAllBytesAsync(Path.Combine(folder, id), data, ct);
            await File.WriteAllTextAsync(Path.Combine(folder, id + ".txt"), $"{name}\n{style}\n{weight}", ct);
            return Results.Ok(List(folder, everybody ? "all" : "mine", !everybody).First(f => f.Id == id));
        }).DisableAntiforgery();
        api.MapDelete("/{whose}/{file}", (string whose, string file, HttpContext ctx) =>
        {
            if (whose is not ("all" or "mine") || !Good().IsMatch(file)) return Results.NotFound();
            if (whose == "all" && !ctx.User.IsInRole("admin")) return Results.Forbid();
            var path = Path.Combine(Folder(whose == "all" ? null : ctx.User.UserId()), file);
            if (!File.Exists(path)) return Results.NotFound();
            File.Delete(path); File.Delete(path + ".txt");
            return Results.NoContent();
        });
    }

    private static List<FontDto> List(string folder, string whose, bool mine)
    {
        var fonts = new List<FontDto>();
        if (Directory.Exists(folder))
            foreach (var f in Directory.GetFiles(folder).Where(f => Good().IsMatch(Path.GetFileName(f))))
            {
                string[] said; try { said = File.ReadAllLines(f + ".txt"); } catch (IOException) { said = []; }
                var id = Path.GetFileName(f);
                fonts.Add(new FontDto(id, said.ElementAtOrDefault(0) is { Length: > 0 } n ? n : id, said.ElementAtOrDefault(1) ?? "normal", int.TryParse(said.ElementAtOrDefault(2), out var w) ? w : 400, mine, new FileInfo(f).Length, $"api/fonts/{whose}/{id}"));
            }
        return [.. fonts.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Weight).ThenBy(f => f.Style)];
    }

    /// <summary>What it is, from its first bytes: the name of a file says nothing.</summary>
    private static string? Kind(byte[] d) => d.Length < 64 ? null : BinaryPrimitives.ReadUInt32BigEndian(d) switch
    {
        0x00010000 or 0x74727565 => ".ttf", 0x4F54544F => ".otf", 0x774F4646 => ".woff", 0x774F4632 => ".woff2", _ => null,
    };

    /// <summary>The name of the family, whether it leans, and how bold it is, as the font says ("name" and "OS/2"). Null for the packed kinds.</summary>
    private static (string, string, int)? Names(byte[] d)
    {
        try
        {
            if (Kind(d) is not (".ttf" or ".otf")) return null;
            int U16(int at) => BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(at)); int U32(int at) => checked((int)BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(at)));
            int name = 0, os2 = 0;
            for (var i = 0; i < U16(4); i++) { var t = 12 + 16 * i; var tag = Encoding.ASCII.GetString(d, t, 4); if (tag == "name") name = U32(t + 8); else if (tag == "OS/2") os2 = U32(t + 8); }
            if (name == 0) return null;
            string? family = null, typo = null;
            for (var i = 0; i < U16(name + 2); i++)
            {
                var r = name + 6 + 12 * i; int platform = U16(r), what = U16(r + 6), len = U16(r + 8), at = name + U16(name + 4) + U16(r + 10);
                if (what is not (1 or 16)) continue;
                var text = platform is 0 or 3 ? Encoding.BigEndianUnicode.GetString(d, at, len) : Encoding.Latin1.GetString(d, at, len);
                if (what == 16) typo ??= text; else if (platform is 0 or 3 || family == null) family = text;
            }
            var weight = os2 > 0 ? Math.Clamp(U16(os2 + 4), 100, 900) : 400; var leans = os2 > 0 && (U16(os2 + 62) & 1) == 1;
            return Tidy(typo ?? family) is { } n ? (n, leans ? "italic" : "normal", weight) : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or OverflowException) { return null; }
    }

    private static (string, string, int) FromFile(string file)
    {
        var n = Path.GetFileNameWithoutExtension(file); var low = n.ToLowerInvariant();
        var name = Regex.Replace(n, @"[-_ ]?(thin|extralight|light|regular|book|medium|semibold|extrabold|bold|black|italic|oblique|variable.*)+$", "", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(200)).Replace('_', ' ').Replace('-', ' ');
        return (Tidy(name) ?? Tidy(n) ?? "Police", low.Contains("italic") || low.Contains("oblique") ? "italic" : "normal", low.Contains("black") ? 900 : low.Contains("semibold") ? 600 : low.Contains("bold") ? 700 : low.Contains("medium") ? 500 : low.Contains("light") ? 300 : 400);
    }

    private static string? Tidy(string? s) => s == null ? null : new string([.. s.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '.' or '+')]).Trim() is { Length: > 0 } t ? t[..Math.Min(t.Length, 60)] : null;
}
