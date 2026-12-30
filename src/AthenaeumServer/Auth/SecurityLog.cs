using System.Net;
using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Auth;

/// <summary>
/// What an administrator wants to know about the accounts: wrong passwords, accounts that were locked, devices that signed in, passwords and rights that
/// changed. The same thing again is one line with a number. Kept for ninety days. A password is never written, nor a name that does not exist here:
/// people type their password in the wrong box.
/// </summary>
public class SecurityLog(IDbContextFactory<AppDb> dbf, IHttpContextAccessor http, Plugins.NoticeHost news, ILogger<SecurityLog> log)
{
    public const string Failed = "failed", Locked = "locked", Unknown = "unknown", Device = "device", Password = "password", Reset = "reset",
        MadeAdmin = "admin", NotAdmin = "notAdmin", Disabled = "disabled", Enabled = "enabled", Key = "key", Unlocked = "unlocked";
    private const int Days = 90, Most = 5000;
    private readonly SemaphoreSlim _one = new(1, 1);
    private DateTime _swept;

    /// <summary>Worth a mark for the administrator: somebody may be trying.</summary>
    public static bool IsAlert(SecurityEvent e) => e.Kind == Locked || e.Kind == Failed && e.Count >= 3 || e.Kind == Unknown && e.Count >= 10;

    public async Task NoteAsync(string kind, int? userId, string name, string? by = null)
    {
        var ctx = http.HttpContext;
        var from = ctx?.Connection.RemoteIpAddress is { } ip ? (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString() : null;
        var device = QuickSignIn.NameOf(ctx?.Request.Headers.UserAgent) is { Length: > 1 } d ? d : null;
        await _one.WaitAsync();
        try
        {
            await using var db = await dbf.CreateDbContextAsync();
            var now = DateTime.UtcNow;
            // A device is known for good; the rest is the same thing for half a day.
            var since = kind == Device ? DateTime.MinValue : now.AddHours(-12);
            var same = kind is Failed or Locked or Unknown or Device
                ? await db.SecurityEvents.Where(e => e.Kind == kind && e.UserId == userId && e.Device == device && e.At >= since && (kind == Device || e.From == from)).OrderByDescending(e => e.At).FirstOrDefaultAsync() : null;
            if (same == null) db.SecurityEvents.Add(new SecurityEvent { Kind = kind, UserId = userId, Name = name, From = from, Device = device, By = by, Count = 1, FirstAt = now, At = now });
            else { same.Count++; same.At = now; same.From = from; if (kind != Device) same.Seen = false; }
            await db.SaveChangesAsync();
            // Once, when it becomes worth it: not at each new try.
            if (kind == Locked && same == null || kind == Failed && same?.Count == 3 || kind == Unknown && same?.Count == 10) news.Say(new("security", kind) { Detail = name, Path = "/admin/users" });
            if (now - _swept > TimeSpan.FromHours(1))
            {
                _swept = now;
                var old = now.AddDays(-Days);
                await db.SecurityEvents.Where(e => e.At < old).ExecuteDeleteAsync();
                if (await db.SecurityEvents.CountAsync() - Most is > 0 and var extra) await db.SecurityEvents.Where(e => db.SecurityEvents.OrderBy(x => x.At).Take(extra).Select(x => x.Id).Contains(e.Id)).ExecuteDeleteAsync();
            }
        }
        // Signing in does not depend on it.
        catch (Exception ex) when (ex is DbUpdateException or Microsoft.Data.Sqlite.SqliteException) { log.LogWarning(ex, "A security event could not be written"); }
        finally { _one.Release(); }
    }
}

public static class SecurityEndpoints
{
    public static void MapSecurity(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin").RequireAuthorization("admin");

        // What happened to the accounts, the latest first. ?user= for one of them.
        admin.MapGet("/security", async (AppDb db, CancellationToken ct, int? user = null, int limit = 100) =>
        {
            var list = await db.SecurityEvents.AsNoTracking().Where(e => user == null || e.UserId == user).OrderByDescending(e => e.At).Take(Math.Clamp(limit, 1, 500)).ToListAsync(ct);
            return Results.Ok(new
            {
                alerts = (await db.SecurityEvents.AsNoTracking().Where(e => !e.Seen && (user == null || e.UserId == user)).ToListAsync(ct)).Count(SecurityLog.IsAlert),
                events = list.Select(e => new { e.Id, e.At, e.FirstAt, e.UserId, e.Name, e.Kind, from = e.From, e.Device, e.Count, e.By, alert = SecurityLog.IsAlert(e), e.Seen }),
            });
        });
        admin.MapPost("/security/seen", async (AppDb db, CancellationToken ct, int? user = null) =>
        {
            await db.SecurityEvents.Where(e => !e.Seen && (user == null || e.UserId == user)).ExecuteUpdateAsync(s => s.SetProperty(e => e.Seen, true), ct);
            return Results.NoContent();
        });
        admin.MapPost("/accounts/{id:int}/unlock", async (int id, HttpContext ctx, AppDb db, AccountCheck accounts, SecurityLog security, CancellationToken ct) =>
        {
            if (await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct) is not { } user) return Results.NotFound();
            if (accounts.Unlock(user)) await security.NoteAsync(SecurityLog.Unlocked, id, user.Username, ctx.User.Identity?.Name);
            return Results.NoContent();
        });
    }
}
