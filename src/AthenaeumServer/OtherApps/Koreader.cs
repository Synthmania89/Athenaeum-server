using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Journals;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.OtherApps;

/// <summary>
/// KOReader knows a file by a digest of twelve pieces of it. This finds the book of the library behind a digest. Files that people download
/// from here are known at once; the whole library is gone through in the background the first time a digest is not recognised.
/// </summary>
public class KoreaderIndex(IDbContextFactory<AppDb> dbf, Journal journal, ILogger<KoreaderIndex> log)
{
    private int _running;
    private DateTime _done = DateTime.MinValue;
    /// <summary>The library is being gone through: a book that is not recognised now may be in a minute.</summary>
    public bool Looking => Volatile.Read(ref _running) == 1;

    /// <summary>The same as util.partialMD5 of KOReader: 1 KB at the start of the file, then at 1 KB, 4 KB, 16 KB... up to 1 GB.</summary>
    public static async Task<string?> DigestAsync(string path, CancellationToken ct)
    {
        try
        {
            await using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1024, FileOptions.Asynchronous | FileOptions.RandomAccess);
            using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            var buffer = new byte[1024];
            for (var i = -1; i <= 10; i++)
            {
                // 1024 shifted by -2 falls out of 32 bits in Lua: the first piece is at the very start.
                f.Position = i < 0 ? 0 : 1024L << (2 * i);
                var n = await f.ReadAtLeastAsync(buffer, buffer.Length, false, ct);
                if (n == 0) break;
                md5.AppendData(buffer, 0, n);
            }
            return Convert.ToHexStringLower(md5.GetHashAndReset());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    public async Task Add(Item i, CancellationToken ct)
    {
        if (i.Format is not (ItemFormat.Epub or ItemFormat.Pdf or ItemFormat.Archive)) return;
        await using var db = await dbf.CreateDbContextAsync(ct);
        var row = await db.FileDigests.FindAsync([i.Id], ct);
        if (row?.Signature == i.Signature || await DigestAsync(i.Path, ct) is not { } digest) return;
        if (row == null) db.FileDigests.Add(row = new FileDigest { ItemId = i.Id });
        row.Digest = digest; row.Signature = i.Signature;
        await db.SaveChangesAsync(ct);
    }

    public async Task<int?> Find(string document, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var hit = await db.FileDigests.AsNoTracking().Where(d => d.Digest == document).Select(d => (int?)d.ItemId).FirstOrDefaultAsync(ct);
        if (hit != null) return hit;
        // KOReader can also go by the name of the file.
        var names = await db.Items.AsNoTracking().Where(i => i.Format == ItemFormat.Epub || i.Format == ItemFormat.Pdf || i.Format == ItemFormat.Archive).Select(i => new { i.Id, i.FileName }).ToListAsync(ct);
        if (names.FirstOrDefault(n => Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(n.FileName))) == document) is { } named) return named.Id;
        if (DateTime.UtcNow - _done > TimeSpan.FromHours(1) && Interlocked.Exchange(ref _running, 1) == 0) _ = Task.Run(FillAsync, CancellationToken.None);
        return null;
    }

    private async Task FillAsync()
    {
        try
        {
            await using var db = await dbf.CreateDbContextAsync();
            var missing = await db.Items.AsNoTracking().Where(i => (i.Format == ItemFormat.Epub || i.Format == ItemFormat.Pdf || i.Format == ItemFormat.Archive) && !db.FileDigests.Any(d => d.ItemId == i.Id && d.Signature == i.Signature)).ToListAsync();
            if (missing.Count > 0) log.LogInformation("Reading the digests of {Count} files for KOReader", missing.Count);
            foreach (var i in missing) await Add(i, CancellationToken.None);
            // The places that came in before their book was recognised.
            await foreach (var p in db.KoreaderPlaces.AsNoTracking().Where(p => db.FileDigests.Any(d => d.Digest == p.Document)).AsAsyncEnumerable())
            {
                await using var other = await dbf.CreateDbContextAsync();
                var id = await other.FileDigests.Where(d => d.Digest == p.Document).Select(d => d.ItemId).FirstAsync();
                var item = await other.Items.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id);
                var now = await other.Progress.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == p.UserId && x.ItemId == id);
                if (item != null && (now == null || now.UpdatedAt < p.At)) await Koreader.Apply(other, journal, p.UserId, item, p, CancellationToken.None);
            }
            _done = DateTime.UtcNow;
        }
        catch (Exception ex) { log.LogWarning(ex, "The digests could not be read"); }
        finally { Interlocked.Exchange(ref _running, 0); }
    }
}

/// <summary>
/// The progress server KOReader can be pointed at (Tools › Progress sync › Custom sync server). The place in a book is shared with the web
/// reader both ways. A file that is not in the library is synchronised between the person's devices all the same.
/// </summary>
public static partial class Koreader
{
    public record Push(string? Document, System.Text.Json.JsonElement Progress, double Percentage, string? Device, string? Device_id);

    public static void MapKoreader(this IEndpointRouteBuilder app)
    {
        var ko = app.MapGroup("/koreader").AllowAnonymous().AddEndpointFilter(async (c, next) => c.HttpContext.RequestServices.GetRequiredService<SettingsService>().GetBool("apps.others") ? await next(c) : Results.NotFound());

        ko.MapGet("", () => Results.Text("KOReader › Progress sync › Custom sync server"));
        ko.MapGet("/healthcheck", () => Results.Ok(new { state = "OK" }));
        // Accounts are made by the administrator. 402 is what KOReader shows as a message.
        ko.MapPost("/users/create", () => Results.Json(new { code = 2002, message = "Log in with your Athenaeum name and password." }, statusCode: 402));
        ko.MapGet("/users/auth", async (HttpContext ctx, AccountCheck accounts, CancellationToken ct) => (await Who(ctx, accounts, ct)).User is null ? No() : Results.Ok(new { authorized = "OK" }));

        ko.MapPut("/syncs/progress", async (Push push, HttpContext ctx, AccountCheck accounts, AppDb db, UserService users, KoreaderIndex index, Plugins.ReadingHost reading, Journal journal, CancellationToken ct) =>
        {
            if ((await Who(ctx, accounts, ct)).User is not { } user) return No();
            if (push.Document is not { Length: > 0 and <= 200 } doc) return Results.Json(new { code = 2004, message = "Field 'document' not provided." }, statusCode: 403);
            var place = await db.KoreaderPlaces.FirstOrDefaultAsync(p => p.UserId == user.Id && p.Document == doc, ct);
            if (place == null) db.KoreaderPlaces.Add(place = new KoreaderPlace { UserId = user.Id, Document = doc });
            place.Progress = Short(push.Progress.ValueKind == System.Text.Json.JsonValueKind.String ? push.Progress.GetString() : push.Progress.ToString(), 1000);
            place.Percentage = double.IsFinite(push.Percentage) ? Math.Clamp(push.Percentage, 0, 1) : 0;
            place.Device = Short(push.Device, 100); place.DeviceId = Short(push.Device_id, 100); place.At = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            if (await index.Find(doc, ct) is { } id && await db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library).For(users.SeesAdult(user.Id)).FirstOrDefaultAsync(i => i.Id == id, ct) is { } item && users.CanOpen(user.Id, item.LibraryId, item.Series!.Adult == true && !item.Series.Library!.Adult))
                reading.Saved(await Apply(db, journal, user.Id, item, place, ct), "koreader", place.Device);
            return Results.Ok(new { document = doc, timestamp = Unix(place.At) });
        });

        ko.MapGet("/syncs/progress/{doc}", async (string doc, HttpContext ctx, AccountCheck accounts, AppDb db, KoreaderIndex index, CancellationToken ct) =>
        {
            if ((await Who(ctx, accounts, ct)).User is not { } user) return No();
            var place = await db.KoreaderPlaces.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == user.Id && p.Document == doc, ct);
            var here = await index.Find(doc, ct) is { } id ? await db.Progress.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == user.Id && p.ItemId == id, ct) : null;
            // Read further in the web reader since: that place, written the way KOReader does.
            if (here is { Percent: > 0 } && (place == null || here.UpdatedAt > place.At.AddSeconds(3)))
            {
                var format = await db.Items.Where(i => i.Id == here.ItemId).Select(i => i.Format).FirstAsync(ct);
                return Results.Ok(new { document = doc, progress = format == ItemFormat.Epub ? here.Pointer ?? Chapter(here.Locator) : (here.Page + 1).ToString(CultureInfo.InvariantCulture), percentage = Math.Round(here.Percent, 4), device = "Athenaeum", device_id = "athenaeum", timestamp = Unix(here.UpdatedAt) });
            }
            return place == null ? Results.Ok(new { }) : Results.Ok(new { document = doc, progress = place.Progress, percentage = place.Percentage, device = place.Device, device_id = place.DeviceId, timestamp = Unix(place.At) });
        });
    }

    internal static async Task<Progress> Apply(AppDb db, Journal journal, int user, Item item, KoreaderPlace place, CancellationToken ct)
    {
        var p = await db.Progress.FirstOrDefaultAsync(x => x.UserId == user && x.ItemId == item.Id, ct);
        var first = p == null;
        if (p == null) { p = new Progress { UserId = user, ItemId = item.Id, SeriesId = item.SeriesId }; db.Progress.Add(p); }
        var before = p.Place(); var was = p.Percent;
        p.Percent = place.Percentage;
        if (item.Format == ItemFormat.Epub) { if (p.Pointer != place.Progress) { p.Pointer = place.Progress; p.Locator = null; } }
        else if (int.TryParse(place.Progress, out var page) && item.PageCount > 0) p.Page = Math.Clamp(page - 1, 0, item.PageCount - 1);
        var done = Scanning.Rules.Read(await db.Libraries.Where(l => l.Id == item.LibraryId).Select(l => l.Rules).FirstOrDefaultAsync(ct)).Done(p.Percent);
        if (done && !p.Finished) p.FinishedAt = place.At;
        p.Finished = done; p.UpdatedAt = place.At;
        p.Back(before);
        await journal.SaveAsync(db, p, before, was, first, "koreader", null, false, ct);
        return p;
    }

    private static Task<CheckedAccount> Who(HttpContext ctx, AccountCheck accounts, CancellationToken ct) => accounts.CheckKoreaderAsync(ctx.Request.Headers["x-auth-user"].FirstOrDefault(), ctx.Request.Headers["x-auth-key"].FirstOrDefault(), ct);
    private static IResult No() => Results.Json(new { code = 2001, message = "Unauthorized" }, statusCode: 401);
    private static long Unix(DateTime d) => new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Utc)).ToUnixTimeSeconds();
    private static string Short(string? s, int max) => s == null ? "" : s.Length > max ? s[..max] : s;

    /// <summary>From the place of the web reader, "epubcfi(/6/14!/4/2...)", the start of the file it is in: the 14 is the seventh one.</summary>
    private static string Chapter(string? cfi) => cfi != null && Spine().Match(cfi) is { Success: true } m && int.TryParse(m.Groups[1].Value, out var n) ? $"/body/DocFragment[{Math.Max(1, n / 2)}]/body" : "/body/DocFragment[1]/body";
    [GeneratedRegex(@"^epubcfi\(/\d+/(\d+)")] private static partial Regex Spine();
}
