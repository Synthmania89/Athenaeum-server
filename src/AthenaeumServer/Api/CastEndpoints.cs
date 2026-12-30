using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Api;

/// <summary>
/// A speaker or a television fetches the sound by itself, and has no account. It is given an address that opens one recording only, for one evening,
/// for as long as the person who sent it may still open that recording.
/// </summary>
public static class CastEndpoints
{
    private static readonly TimeSpan Evening = TimeSpan.FromHours(14);

    public static void MapCast(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/items/{id:int}/cast", async (int id, HttpContext ctx, AppDb db, UserService users, AppOptions options, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            if (!await OpensAsync(db, users, uid, id, ct)) return Results.NotFound();
            return Results.Ok(new { token = Make(options, uid, id, DateTimeOffset.UtcNow.Add(Evening).ToUnixTimeSeconds()) });
        }).RequireAuthorization();

        app.MapGet("/cast/{token}/{index:int}", async (string token, int index, HttpContext ctx, AppDb db, UserService users, AppOptions options, CancellationToken ct) =>
        {
            if (Read(options, token) is not { } t || !await OpensAsync(db, users, t.User, t.Item, ct)) return Results.NotFound();
            var track = await db.AudioTracks.AsNoTracking().Where(x => x.ItemId == t.Item && x.Index == index).Select(x => new { x.Path, x.Mime }).FirstOrDefaultAsync(ct);
            if (track == null || !File.Exists(track.Path)) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, no-store"; ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
            return Results.File(track.Path, track.Mime, enableRangeProcessing: true);
        }).AllowAnonymous();
    }

    private static async Task<bool> OpensAsync(AppDb db, UserService users, int uid, int id, CancellationToken ct) =>
        await db.Items.AsNoTracking().Where(i => i.Id == id && i.Format == ItemFormat.Audio).Select(i => new { i.LibraryId, Adult = i.Series!.Adult == true && !i.Series.Library!.Adult }).FirstOrDefaultAsync(ct) is { } i && users.CanOpen(uid, i.LibraryId, i.Adult);

    private static byte[] Sign(AppOptions options, string what) => HMACSHA256.HashData(SHA256.HashData(Encoding.UTF8.GetBytes("cast:" + options.TokenSecret)), Encoding.UTF8.GetBytes(what));

    internal static string Make(AppOptions options, int user, int item, long until)
    {
        var what = $"{user}.{item}.{until}";
        return $"{what}.{Base64Url.EncodeToString(Sign(options, what))}";
    }

    internal static (int User, int Item)? Read(AppOptions options, string token)
    {
        var p = token.Split('.');
        if (token.Length > 200 || p.Length != 4 || !int.TryParse(p[0], out var user) || !int.TryParse(p[1], out var item) || !long.TryParse(p[2], out var until)) return null;
        byte[] sign; try { sign = Base64Url.DecodeFromChars(p[3]); } catch (FormatException) { return null; }
        return CryptographicOperations.FixedTimeEquals(sign, Sign(options, $"{user}.{item}.{until}")) && until >= DateTimeOffset.UtcNow.ToUnixTimeSeconds() ? (user, item) : null;
    }
}
