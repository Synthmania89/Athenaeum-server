using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Athenaeum.Plugins;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;

using DeviceBook = Athenaeum.Plugins.DeviceBook;

namespace AthenaeumServer.OtherApps;

/// <summary>
/// What our own plugin for KOReader asks for, beside the place that KOReader sends by itself (<see cref="Koreader"/>): the shelves and the files, and for the book
/// that is open its passages, the time that was read, the stars. The same name and password; the plugin itself is given here, with the address of the server in it.
/// </summary>
public static class KoreaderPlus
{
    public record MarkIn(string At, string? Pos0, string? Pos1, int? Page, string? Text, string? Note, string? Chapter, string? Color, string? Drawer, double Percent, long? Changed, string? Key = null);
    public record SyncIn(string Document, double? Percent, string? Progress, long? At, string? Device, List<MarkIn>? Marks, List<string>? Gone, List<long[]>? Pages, double? Rating, string? Status, string? Review);
    private const int Shown = 40;

    public static void MapKoreaderPlus(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/me/apps/koreader/plugin", (HttpContext ctx) => Results.File(Pack($"{ctx.Request.Scheme}://{ctx.Request.Host}{ctx.Request.PathBase}", ctx.User.Identity?.Name ?? ""), "application/zip", "athenaeum.koplugin.zip")).RequireAuthorization();

        var ko = app.MapGroup("/koreader/athenaeum").AllowAnonymous().AddEndpointFilter(async (c, next) =>
        {
            var ctx = c.HttpContext; if (!ctx.RequestServices.GetRequiredService<SettingsService>().GetBool("apps.others")) return Results.NotFound();
            if ((await ctx.RequestServices.GetRequiredService<AccountCheck>().CheckKoreaderAsync(ctx.Request.Headers["x-auth-user"].FirstOrDefault(), ctx.Request.Headers["x-auth-key"].FirstOrDefault(), ctx.RequestAborted)).User is not { } user) return Results.Json(new { code = 2001, message = "Unauthorized" }, statusCode: 401);
            ctx.Items["ko"] = user; ctx.Response.Headers.CacheControl = "private, no-store"; return await next(c);
        });
        static User U(HttpContext c) => (User)c.Items["ko"]!;

        ko.MapGet("", async (HttpContext ctx, SettingsService settings, UserService users, ILibraryHost library, IDeviceHost host, CancellationToken ct) => Results.Ok(new
        {
            name = U(ctx).Username, site = settings.Get("site.name"), download = library.May(U(ctx).Id, "download"), want = (await host.FindAsync("state=want", U(ctx).Id, 5000, ct)).Count, reading = (await host.FindAsync("state=reading", U(ctx).Id, 5000, ct)).Count,
            libraries = users.Libraries().Where(l => users.AllowedLibraryIds(U(ctx).Id).Contains(l.Id) && l.Kind is not (LibraryKind.Audiobook or LibraryKind.Podcast)).Select(l => new { l.Id, l.Name }),
        }));

        ko.MapGet("/books", async (HttpContext ctx, IDeviceHost host, AppDb db, UserService users, CancellationToken ct, string shelf = "recent", string? q = null, int page = 1) =>
        {
            var uid = U(ctx).Id; IReadOnlyList<int> ids;
            if (!string.IsNullOrWhiteSpace(q))
            {
                var libs = users.AllowedLibraryIds(uid); var some = db.Items.AsNoTracking().Where(i => libs.Contains(i.LibraryId) && i.Format != ItemFormat.Audio).For(users.SeesAdult(uid));
                foreach (var w in Scanning.NameParser.Normalize(q).Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(6)) some = some.Where(i => i.SearchText.Contains(w) || i.Series!.SearchText.Contains(w));
                ids = await some.OrderBy(i => i.Series!.SortName).ThenBy(i => i.SortKey).Select(i => i.Id).Take(400).ToListAsync(ct);
            }
            else ids = shelf switch { "want" or "reading" => await host.FindAsync("state=" + shelf, uid, 2000, ct), _ when shelf.StartsWith("lib:") && int.TryParse(shelf[4..], out var lib) => await SortedAsync(db, users, uid, lib, ct), _ => await host.FindAsync("", uid, 2000, ct) };
            var all = (await host.BooksAsync([.. ids.Skip((Math.Max(1, page) - 1) * Shown).Take(Shown)], uid, ct)).Where(b => b.Format != "audio");
            return Results.Ok(new { total = ids.Count, pages = (ids.Count + Shown - 1) / Shown, books = all.Select(b => new { b.Id, b.Title, b.Authors, b.Series, b.Number, b.Year, summary = b.Summary is { Length: > 900 } s ? s[..900] + "…" : b.Summary, ext = Ext(b), b.Size, percent = b.Place?.Percent ?? 0, finished = b.Place?.Finished == true }) });
        });
        ko.MapGet("/books/{id:int}/file", async (int id, HttpContext ctx, IDeviceHost host, ILibraryHost library, AppDb db, KoreaderIndex index, CancellationToken ct) =>
        {
            if (!library.May(U(ctx).Id, "download")) return Results.Json(new { message = "Ce compte ne peut pas télécharger de fichiers." }, statusCode: 403);
            if ((await host.BooksAsync([id], U(ctx).Id, ct)).FirstOrDefault() is not { } b || !File.Exists(b.File)) return Results.NotFound();
            // Known at once when it comes back with its digest.
            if (await db.Items.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct) is { } item) await index.Add(item, ct);
            return Results.File(b.File, "application/octet-stream", enableRangeProcessing: true);
        });
        ko.MapGet("/books/{id:int}/cover", async (int id, HttpContext ctx, IDeviceHost host, CancellationToken ct, int w = 300, int h = 450) => await host.CoverAsync(id, U(ctx).Id, w, h, false, ct) is { } data ? Results.Bytes(data, "image/jpeg") : Results.NotFound());

        ko.MapPost("/sync", async (SyncIn input, HttpContext ctx, KoreaderIndex index, IDeviceHost host, CancellationToken ct) =>
        {
            var uid = U(ctx).Id; if (input.Document is not { Length: > 0 and <= 200 } || await index.Find(input.Document, ct) is not { } id || (await host.BooksAsync([id], uid, ct)).FirstOrDefault() is not { } b) return Results.Ok(new { known = false, looking = index.Looking });
            var before = b.Place; var device = input.Device is { Length: > 0 and <= 100 } d ? d : "KOReader"; var saved = false;
            if (input is { Percent: { } percent, At: { } at }) saved = await host.SavePlaceAsync(uid, id, new(percent, input.Status == "complete" && percent > .9, When(at)) { Pointer = b.Format == "epub" ? input.Progress : null, Page = b.Format != "epub" && int.TryParse(input.Progress, out var p) ? p - 1 : 0 }, "koreader", device, null, ct);
            // KOReader knows a passage by the moment it was made, and where.
            static string Key(MarkIn m) => m.Key is { Length: > 0 and <= 200 } k ? k : "ko-" + Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes($"{m.At}|{m.Pos0}")))[..24];
            var marks = (input.Marks ?? []).Take(3000).Select(m => new DeviceMark(Key(m), m.Percent, m.Changed is { } c ? When(c) : Local(m.At)) { Text = m.Text, Note = m.Note, Chapter = m.Chapter, Color = Colour(m.Color), Style = m.Drawer switch { "underscore" => "line", "strikeout" => "strike", null or "" => null, _ => "fill" }, Pointer = b.Format == "epub" ? m.Pos0 : null, PointerEnd = b.Format == "epub" ? m.Pos1 : null, Page = b.Format == "epub" ? null : m.Page - 1 })
                .Concat((input.Gone ?? []).Take(3000).Select(k => new DeviceMark(k, 0, DateTime.UtcNow) { Gone = true })).ToList();
            var n = await host.SaveMarksAsync(uid, id, marks, "koreader", ct); var time = await host.SaveSessionsAsync(uid, id, Moments(input.Pages ?? []), "koreader", ct);
            if (input.Rating is > 0 and <= 5 || input.Status is "complete" or "abandoned") await host.SaveReadingsAsync(uid, id, [new(input.Status switch { "complete" => "finished", "abandoned" => "dropped", _ => before?.Finished == true ? "finished" : "reading" }) { Rating = input.Rating, Note = string.IsNullOrWhiteSpace(input.Review) ? null : input.Review, EndedAt = input.Status is "complete" or "abandoned" ? DateTime.UtcNow : null }], ct);
            var here = (await host.MarksAsync(uid, id, true, ct)).Where(m => m.Text != null && (m.Pointer != null || m.Page != null)).ToList();
            return Results.Ok(new
            {
                known = true, id, b.Title, saved = new { marks = n, moments = time },
                // Read further somewhere else since.
                place = !saved && before is { Percent: > 0 } && input.At is { } last && before.At > When(last).AddSeconds(5) ? new { before.Percent, progress = b.Format == "epub" ? before.Pointer : (before.Page + 1).ToString(), at = new DateTimeOffset(DateTime.SpecifyKind(before.At, DateTimeKind.Utc)).ToUnixTimeSeconds() } : null,
                rating = (await host.BooksAsync([id], uid, ct)).FirstOrDefault()?.Place?.Rating,
                marks = here.Where(m => !m.Gone).Select(m => new { m.Key, m.Text, m.Note, m.Chapter, m.Color, drawer = m.Style switch { "line" or "wave" => "underscore", "strike" => "strikeout", _ => "lighten" }, pos0 = m.Pointer, pos1 = m.PointerEnd, page = m.Page + 1, at = new DateTimeOffset(DateTime.SpecifyKind(m.At, DateTimeKind.Utc)).ToUnixTimeSeconds() }),
                gone = here.Where(m => m.Gone).Select(m => m.Key),
                // Under which name each of the device's own is kept.
                keys = (input.Marks ?? []).Take(3000).Select(Key),
            });
        });
    }

    private static async Task<IReadOnlyList<int>> SortedAsync(AppDb db, UserService users, int uid, int lib, CancellationToken ct) => !users.AllowedLibraryIds(uid).Contains(lib) ? [] : await db.Items.AsNoTracking().Where(i => i.LibraryId == lib && i.Format != ItemFormat.Audio).For(users.SeesAdult(uid)).OrderBy(i => i.Series!.SortName).ThenBy(i => i.SortKey).Select(i => i.Id).Take(5000).ToListAsync(ct);
    private static string Ext(DeviceBook b) => b.Format == "epub" ? "epub" : Path.GetExtension(b.FileName).TrimStart('.').ToLowerInvariant() is { Length: > 0 and <= 5 } e ? e : b.Format == "pdf" ? "pdf" : "cbz";
    private static DateTime When(long unix) => unix is > 946_684_800 and < 4_102_444_800 ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime : DateTime.UtcNow;
    private static DateTime Local(string at) => DateTime.TryParse(at, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? DateTime.SpecifyKind(d, DateTimeKind.Utc) is var u && u > DateTime.UtcNow ? DateTime.UtcNow : u : DateTime.UtcNow;
    private static string Colour(string? c) => c switch { "green" or "olive" => "green", "blue" or "cyan" => "blue", "red" or "pink" or "orange" => "pink", "purple" => "violet", _ => "yellow" };

    /// <summary>The device counts page by page: pages that follow each other within ten minutes make one moment.</summary>
    internal static List<DeviceSession> Moments(IEnumerable<long[]> pages)
    {
        var all = new List<DeviceSession>(); long start = 0, end = 0, seconds = 0; double from = 0, to = 0; var turned = 0;
        void Close() { if (seconds >= 15) all.Add(new(When(start), (int)Math.Min(43_200, seconds), from, to, turned)); }
        foreach (var p in pages.Where(p => p.Length >= 4 && p[1] is > 0 and < 7200 && p[3] > 0).OrderBy(p => p[0]).Take(20_000))
        {
            var at = Math.Clamp(p[2] / (double)p[3], 0, 1);
            if (seconds == 0 || p[0] - end > 600) { Close(); start = p[0]; seconds = 0; from = Math.Clamp((p[2] - 1) / (double)p[3], 0, 1); turned = 0; }
            seconds += p[1]; end = p[0] + p[1]; to = at; turned++;
        }
        Close(); return all;
    }

    private static byte[] Pack(string address, string name)
    {
        using var m = new MemoryStream(); var dll = Assembly.GetExecutingAssembly(); static string Lua(string s) => "\"" + string.Concat(s.Where(c => !char.IsControl(c))).Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        using (var zip = new ZipArchive(m, ZipArchiveMode.Create, true))
        {
            foreach (var r in dll.GetManifestResourceNames().Where(r => r.StartsWith("koplugin/"))) { using var o = zip.CreateEntry("athenaeum.koplugin/" + r[9..]).Open(); using var i = dll.GetManifestResourceStream(r)!; i.CopyTo(o); }
            using var w = new StreamWriter(zip.CreateEntry("athenaeum.koplugin/server.lua").Open(), new UTF8Encoding(false)); w.Write($"-- Your server and your name. The password is asked for on the device.\nreturn {{ address = {Lua(address)}, username = {Lua(name)} }}\n");
        }
        return m.ToArray();
    }
}
