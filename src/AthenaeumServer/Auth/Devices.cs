using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Auth;

/// <summary>
/// The devices where people are signed in. Each token has its line, whoever gave it (this server or a portal), under a digest of it: the token itself is not kept.
/// One device can be signed out without the others.
/// </summary>
public class DeviceBook(IDbContextFactory<AppDb> dbf, ILogger<DeviceBook> log)
{
    private readonly ConcurrentDictionary<string, (bool Out, DateTime Seen)> _known = new();
    private DateTime _swept;

    public static string IdOf(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)))[..32];

    /// <summary>False: this device was signed out from elsewhere.</summary>
    public async Task<bool> SeenAsync(int uid, string token, HttpContext ctx)
    {
        var id = IdOf(token); var now = DateTime.UtcNow;
        if (_known.TryGetValue(id, out var k) && (k.Out || now - k.Seen < TimeSpan.FromMinutes(10))) return !k.Out;
        try
        {
            await using var db = await dbf.CreateDbContextAsync();
            // Somebody whose account is made at this very moment: the next request writes it.
            var line = await db.Devices.FindAsync(id);
            if (line == null) db.Devices.Add(line = new Device { Id = id, UserId = uid, CreatedAt = now });
            line.SeenAt = now; line.Name = QuickSignIn.NameOf(ctx.Request.Headers.UserAgent);
            if (ctx.Request.Headers["CF-IPCountry"].FirstOrDefault() is { Length: 2 } country && char.IsAsciiLetter(country[0])) line.Country = country.ToUpperInvariant();
            await db.SaveChangesAsync();
            if (_known.Count > 20_000) _known.Clear();
            _known[id] = (line.OutAt != null, now);
            if (now - _swept > TimeSpan.FromHours(6))
            {
                _swept = now;
                var old = now.AddDays(-45); await db.Devices.Where(d => d.OutAt == null && d.SeenAt < old).ExecuteDeleteAsync();
                // A token that was signed out may be good for long, when a portal gave it.
                var gone = now.AddDays(-400); await db.Devices.Where(d => d.OutAt != null && d.OutAt < gone).ExecuteDeleteAsync();
            }
            return line.OutAt == null;
        }
        catch (Exception ex) when (ex is DbUpdateException or Microsoft.Data.Sqlite.SqliteException) { log.LogDebug(ex, "A device could not be written down"); _known[id] = (false, now); return true; }
    }

    public async Task<List<Device>> OfAsync(int uid) { await using var db = await dbf.CreateDbContextAsync(); return await db.Devices.AsNoTracking().Where(d => d.UserId == uid && d.OutAt == null).OrderByDescending(d => d.SeenAt).Take(60).ToListAsync(); }

    /// <summary>One device, or all of them but one.</summary>
    public async Task<int> SignOutAsync(int uid, string? id, string? but = null)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var lines = await db.Devices.Where(d => d.UserId == uid && d.OutAt == null && (id == null || d.Id == id) && d.Id != but).ToListAsync();
        foreach (var d in lines) { d.OutAt = DateTime.UtcNow; _known[d.Id] = (true, DateTime.UtcNow); }
        await db.SaveChangesAsync(); return lines.Count;
    }
}

/// <summary>What a key may open, for the request that is answered now. Null: no key, or one without limits.</summary>
public static class KeyScope
{
    public record Limits(bool ReadOnly, HashSet<int>? Libraries);
    private static readonly AsyncLocal<Limits?> Here = new();
    public static Limits? Now { get => Here.Value; set => Here.Value = value; }
    public const string Claim = "ath:key";

    /// <summary>A key with limits never comes near what would give more than it has: codes, passwords, devices, administration.</summary>
    public static async Task Follow(HttpContext ctx, Func<Task> next)
    {
        if (ctx.User.FindFirst(Claim)?.Value is not { } said) { await next(); return; }
        var parts = said.Split('|'); var limits = new Limits(parts[0] == "r", parts[1].Length == 0 ? null : [.. parts[1].Split(',').Select(int.Parse)]);
        var path = ctx.Request.Path;
        if (limits.ReadOnly && ctx.Request.Method is not ("GET" or "HEAD" or "OPTIONS") || path.StartsWithSegments("/api/me/quick") || path.StartsWithSegments("/api/me/password") || path.StartsWithSegments("/api/me/devices")
            || path.StartsWithSegments("/api/me/email") || path.StartsWithSegments("/api/me/oidc") || path.StartsWithSegments("/api/auth"))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden; await ctx.Response.WriteAsJsonAsync(new { error = "Cette clé ne permet pas cela." }); return;
        }
        Now = limits; await next();
    }
}

public static class DeviceEndpoints
{
    private static object Line(Device d, string? here) => new { d.Id, d.Name, d.Country, d.CreatedAt, d.SeenAt, here = d.Id == here };
    private static string? Here(HttpContext ctx)
    {
        var auth = ctx.Request.Headers.Authorization.ToString();
        var raw = auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? auth[7..].Trim() : ctx.Request.Cookies[TokenService.CookieName];
        return raw == null ? null : DeviceBook.IdOf(raw);
    }

    public static void MapDevices(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api/me/devices").RequireAuthorization();
        me.MapGet("/", async (HttpContext ctx, DeviceBook book) => (await book.OfAsync(ctx.User.UserId())).Select(d => Line(d, Here(ctx))));
        me.MapDelete("/{id}", async (string id, HttpContext ctx, DeviceBook book) => await book.SignOutAsync(ctx.User.UserId(), id) > 0 ? Results.NoContent() : Results.NotFound());
        // All the others: this one stays.
        me.MapDelete("/", async (HttpContext ctx, DeviceBook book) => Results.Ok(new { count = await book.SignOutAsync(ctx.User.UserId(), null, Here(ctx) ?? "-") }));

        var admin = app.MapGroup("/api/admin/accounts/{id:int}/devices").RequireAuthorization("admin");
        admin.MapGet("/", async (int id, HttpContext ctx, DeviceBook book) => (await book.OfAsync(id)).Select(d => Line(d, Here(ctx))));
        admin.MapDelete("/{device}", async (int id, string device, DeviceBook book) => await book.SignOutAsync(id, device) > 0 ? Results.NoContent() : Results.NotFound());
    }
}
