using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace Athenaeum.Atlas;

/// <summary>
/// The folder "Arts" in that of a series, of a book or of an author: pictures about it, which stand on its page. The folders inside it are their categories, and their name
/// says what they are and whose: "The bridge - Ada Brook.jpg". They stay in the library; what is kept here is only a small copy of each, to show many of them at once.
/// </summary>
public sealed partial class Gallery(IFolderHost folders, IPluginStorage storage, Bin bin, ILogger<Gallery> log)
{
    public const string Folder = "Arts";
    private static readonly string[] Drawn = [".jpg", ".jpeg", ".png", ".webp", ".gif"];
    private sealed record Art(string Id, string Path, string Name, string? By, string? Shelf, int Width, int Height, long Size, string Mark, HostFolder At);
    private volatile Dictionary<string, Art> _all = []; private DateTime _until; private readonly SemaphoreSlim _one = new(1, 1); private bool _hears;
    private readonly ConcurrentDictionary<string, (string Mark, int Width, int Height)> _sizes = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim Pressing = new(2, 2);

    [GeneratedRegex(@"^\s*(?<t>.+?)\s+[-–—]\s+(?:(?:by|par|de|von|di|por)\s+)?(?<a>[^-–—]+?)\s*$", RegexOptions.IgnoreCase)] private static partial Regex Signed();
    [GeneratedRegex(@"^\s*(?<t>.+?)\s+[\(\[]?(?:by|par)\s+(?<a>\p{Lu}[^\)\]]+)[\)\]]?\s*$")] private static partial Regex Said();
    internal static (string Name, string? By) Titled(string stem)
    {
        var s = stem.Replace('_', ' ').Trim(); var m = Said().Match(s); if (!m.Success) m = Signed().Match(s);
        return m.Success && m.Groups["a"].Value.Any(char.IsLetter) && !m.Groups["a"].Value.Any(char.IsDigit) ? (m.Groups["t"].Value.Trim(), m.Groups["a"].Value.Trim()) : (s, null);
    }
    private static string IdOf(string path) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToLowerInvariant())))[..20];
    public void Again() => _until = default;

    private async Task<Dictionary<string, Art>> AllAsync(CancellationToken ct)
    {
        if (DateTime.UtcNow < _until) return _all;
        await _one.WaitAsync(ct);
        try
        {
            if (DateTime.UtcNow < _until) return _all; if (!_hears) { _hears = true; folders.Changed += Again; }
            var all = new Dictionary<string, Art>();
            foreach (var f in await folders.FindAsync(Folder, ct))
            {
                void Take(string dir, string? shelf)
                {
                    foreach (var p in Directory.EnumerateFiles(dir).Where(p => Drawn.Contains(Path.GetExtension(p).ToLowerInvariant()) && !Path.GetFileName(p).StartsWith('.')).Take(1000))
                    {
                        if (all.Count >= 20_000) return; var info = new FileInfo(p); if (info.Length > 120_000_000) continue; var mark = $"{info.Length}:{info.LastWriteTimeUtc.Ticks}";
                        if (!_sizes.TryGetValue(p, out var z) || z.Mark != mark)
                        {
                            var head = new byte[Math.Min(info.Length, 262_144)]; int n; using (var s = File.OpenRead(p)) n = s.ReadAtLeast(head, head.Length, false);
                            (int Width, int Height)? size = Pack.Kind(head.AsSpan(0, n)) == null ? null : Sizes.Of(head.AsSpan(0, n)) ?? (3, 2); _sizes[p] = z = (mark, size?.Item1 ?? 0, size?.Item2 ?? 0);
                        }
                        if (z.Width == 0) continue; var (name, by) = Titled(Path.GetFileNameWithoutExtension(p)); var id = IdOf(p); all[id] = new(id, p, name, by, shelf, z.Width, z.Height, info.Length, mark, f);
                    }
                }
                try { Take(f.Path, null); foreach (var d in Directory.EnumerateDirectories(f.Path).Where(d => !Path.GetFileName(d).StartsWith('.')).Take(60)) Take(d, Path.GetFileName(d).Replace('_', ' ')); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log.LogInformation("{Path} could not be looked at: {Why}", f.Path, e.Message); }
            }
            _all = all; _until = DateTime.UtcNow.AddMinutes(10); return all;
        }
        finally { _one.Release(); }
    }

    /// <summary>Who may open one of the books of the folder may see what is in it.</summary>
    private static async Task<bool> SeesAsync(Art a, IShelfHost host, int uid, CancellationToken ct) => (a.At.Items.Count > 0 ? (await host.ItemsAsync([.. a.At.Items.Take(200)], uid, ct)).Count : (await host.SeriesAsync([.. a.At.Series.Take(400)], uid, 0, ct)).Count) > 0;

    public record Which(List<string>? Ids);
    internal void Map(RouteGroupBuilder api)
    {
        // Pictures leave the folder, for the bin: each can come back alone.
        api.MapPost("/arts/remove", async (Which which, HttpContext ctx, IShelfHost host, ILibraryHost library, CancellationToken ct) =>
        {
            var uid = AtlasPlugin.Uid(ctx); if (!AtlasPlugin.Admin(ctx) && !library.May(uid, "edit")) return Results.Forbid();
            var all = await AllAsync(ct); var who = await AtlasPlugin.WhoAsync(library, ctx, ct); var gone = new List<string>(); string? error = null;
            foreach (var id in (which.Ids ?? []).Distinct().Take(2000))
            {
                if (!all.TryGetValue(id, out var a) || !await SeesAsync(a, host, uid, ct) || !File.Exists(a.Path)) continue;
                try { var n = Store.New(); var files = Bin.Take([a.Path], a.At.Path, n); bin.Put(new(n, "art", a.Name, a.Shelf == null ? a.At.Name : $"{a.At.Name}, {a.Shelf}", DateTime.UtcNow, uid, who, a.Size) { Files = files }); gone.Add(n); }
                catch (AtlasException e) { error = e.Message; break; }
            }
            Again(); return gone.Count == 0 ? error != null ? Results.BadRequest(new { error }) : Results.NotFound() : Results.Ok(new { bin = gone, error });
        });
        // The pictures of a series, those of its books and of the folders above it; or those of one book first.
        api.MapGet("/arts", async (int? series, int? item, string? of, HttpContext ctx, IShelfHost host, ILibraryHost library, CancellationToken ct) =>
        {
            // Those of a collection: of all its series that this person may open.
            var uid = AtlasPlugin.Uid(ctx); var many = (of ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Take(60).Select(x => int.TryParse(x, out var n) ? n : 0).Where(n => n > 0).ToList(); var some = many.Count > 0 ? await host.SeriesAsync(many, uid, 0, ct) : [];
            var book = item is { } i ? (await host.ItemsAsync([i], uid, ct)).FirstOrDefault() : null; var at = book?.SeriesId ?? series;
            if (many.Count == 0) some = at is { } id ? await host.SeriesAsync([id], uid, 0, ct) : []; if (some.Count == 0) return Results.NotFound();
            // Those of the same series in its other languages are about the same thing.
            var kin = some.SelectMany(s => s.Kin.Append(s.Id)).ToHashSet(); var all = await AllAsync(ct);
            var here = all.Values.Where(a => a.At.Series.Any(kin.Contains) && (a.At.Items.Count == 0 || book == null || a.At.Items.Contains(book.Id))).ToList();
            var names = here.SelectMany(a => a.At.Items).Distinct().ToList() is { Count: > 0 } own ? (await host.ItemsAsync(own, uid, ct)).ToDictionary(x => x.Id) : [];
            return Results.Ok(new
            {
                send = AtlasPlugin.Admin(ctx) || library.May(uid, "edit"),
                arts = here.Where(a => a.At.Items.Count == 0 || a.At.Items.Any(names.ContainsKey)).OrderBy(a => a.At.Items.Count == 0 ? 1 : 0).ThenBy(a => a.At.Shared).ThenBy(a => a.Shelf ?? "", StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Path, StringComparer.OrdinalIgnoreCase).Take(1500)
                    .Select(a => new { a.Id, a.Name, a.By, shelf = a.Shelf, w = a.Width, h = a.Height, v = IdOf(a.Mark)[..8], book = a.At.Items.Select(x => names.GetValueOrDefault(x)?.Title).FirstOrDefault(x => x != null), from = a.At.Shared ? a.At.Name : null }),
            });
        });
        api.MapGet("/arts/{id}", async (string id, int? width, HttpContext ctx, IShelfHost host, CancellationToken ct) =>
        {
            if (!(await AllAsync(ct)).TryGetValue(id, out var a) || !await SeesAsync(a, host, AtlasPlugin.Uid(ctx), ct) || !File.Exists(a.Path)) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, max-age=31536000, immutable"; ctx.Response.Headers.XContentTypeOptions = "nosniff"; ctx.Response.Headers.ContentSecurityPolicy = "default-src 'none'";
            var ext = Path.GetExtension(a.Path).ToLowerInvariant();
            // A picture that moves is shown as it is.
            if (width is not { } w || a.Width <= w && a.Size < 600_000 || ext == ".gif" && a.Size < 4_000_000) return Results.File(a.Path, Pack.Mime(ext), enableRangeProcessing: true);
            w = new[] { 480, 960, 1920, 2560 }.FirstOrDefault(x => x >= w, 2560); var small = Path.Combine(storage.Folder(AtlasPlugin.PluginId), "small"); Directory.CreateDirectory(small);
            var kept = Path.Combine(small, $"{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(a.Id + a.Mark)))[..24]}-{w}.jpg");
            if (!File.Exists(kept))
            {
                await Pressing.WaitAsync(ct);
                try { if (!File.Exists(kept)) { if (folders.Smaller(await File.ReadAllBytesAsync(a.Path, ct), w) is not { } b) return Results.File(a.Path, Pack.Mime(ext)); var part = $"{kept}.{Guid.NewGuid():n}"; await File.WriteAllBytesAsync(part, b, ct); File.Move(part, kept, true); } }
                finally { Pressing.Release(); }
            }
            byte[] head = new byte[12]; await using (var f = File.OpenRead(kept)) await f.ReadAtLeastAsync(head, 12, false, ct);
            return Results.File(kept, Pack.Kind(head) is { } k ? Pack.Mime(k) : "image/jpeg");
        });
        // One more, in the folder of the series or in that of the book. Nothing that is there is ever replaced.
        api.MapPost("/arts", async (int? series, int? item, string? shelf, string? name, HttpContext ctx, IShelfHost host, ILibraryHost library, CancellationToken ct) =>
        {
            var uid = AtlasPlugin.Uid(ctx); if (!AtlasPlugin.Admin(ctx) && !library.May(uid, "edit")) return Results.Forbid();
            var at = item is { } i ? (await host.ItemsAsync([i], uid, ct)).FirstOrDefault()?.SeriesId : series is { } x ? (await host.SeriesAsync([x], uid, 0, ct)).FirstOrDefault()?.Id : null; if (at is not { } id) return Results.NotFound();
            if (ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } f) f.MaxRequestBodySize = Pack.PictureMax + 1024;
            using var all = new MemoryStream(); try { await ctx.Request.Body.CopyToAsync(all, ct); } catch (BadHttpRequestException) { return Results.BadRequest(new { error = "Cette image est trop lourde : 40 Mo au plus." }); }
            var bytes = all.ToArray(); if (bytes.LongLength > Pack.PictureMax) return Results.BadRequest(new { error = "Cette image est trop lourde : 40 Mo au plus." }); if (Pack.Kind(bytes) is not { } ext) return Results.BadRequest(new { error = "Il faut une image JPEG, PNG ou WebP." });
            static string Clean(string? s) { var t = new string([.. (s ?? "").Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '\'' or ',' or '_' or '(' or ')' or '!')]).Trim(' ', '.', '-'); return t.Length > 90 ? t[..90].Trim() : t; }
            var into = Clean(shelf) is { Length: > 0 } k ? $"{Folder}/{k}" : Folder; var stem = Clean(Path.GetFileNameWithoutExtension(name)) is { Length: > 0 } n ? n : "Art"; var known = await AllAsync(ct); string file = $"{stem}.{ext}";
            bool Taken(string q) => known.Values.Any(a => a.At.Series.Contains(id) && Path.GetFileName(a.Path).Equals(q, StringComparison.OrdinalIgnoreCase)); for (var c = 2; Taken(file) && c < 1000; c++) file = $"{stem} {c}.{ext}";
            var path = item is { } it ? await folders.KeepForAsync(it, into, file, bytes, ct) : await folders.KeepAsync(id, into, file, bytes, ct); Again();
            return path == null ? Results.BadRequest(new { error = "Le dossier de cette série ne peut pas être écrit. Dans Administration, sa bibliothèque doit garder ses fiches et ses images dans ses dossiers." }) : Results.Ok(new { id = IdOf(path) });
        }).DisableAntiforgery();
    }
}
