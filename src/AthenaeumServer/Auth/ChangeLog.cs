using System.Text.Json;
using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Auth;

/// <summary>
/// Who changed what, and when: every request that changes something in the administration and that was answered. Which fields, never what was put in them:
/// there are passwords and keys among them. Kept a year, twenty thousand lines at most.
/// </summary>
public static class ChangeLog
{
    private const int Most = 20_000;
    private static DateTime _swept;
    // Tries, looks and orders that change nothing: not worth a line.
    private static readonly string[] Quiet = ["try", "test", "check", "preview", "compare", "seen", "now", "identify", "find", "look", "land", "search", "read"];

    public static async Task Follow(HttpContext ctx, Func<Task> next)
    {
        var path = ctx.Request.Path.Value ?? ""; var method = ctx.Request.Method;
        if (method is not ("POST" or "PUT" or "DELETE" or "PATCH") || !(path.StartsWith("/api/admin/", StringComparison.Ordinal) || path.StartsWith("/api/podcasts/", StringComparison.Ordinal) || path.StartsWith("/api/themes", StringComparison.Ordinal)) || Quiet.Contains(path.TrimEnd('/').Split('/')[^1])) { await next(); return; }
        string? fields = null;
        if (ctx.Request.HasJsonContentType() && ctx.Request.ContentLength is null or (> 0 and < 200_000))
        {
            ctx.Request.EnableBuffering(); 
            try { using var doc = await JsonDocument.ParseAsync(ctx.Request.Body, cancellationToken: ctx.RequestAborted); if (doc.RootElement.ValueKind == JsonValueKind.Object) fields = string.Join(", ", doc.RootElement.EnumerateObject().Where(p => p.Value.ValueKind != JsonValueKind.Null).Select(p => p.Name).Take(30)); }
            catch (JsonException) { }
            ctx.Request.Body.Position = 0;
        }
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Skip(path.StartsWith("/api/admin/", StringComparison.Ordinal) ? 2 : 1).ToList();
        // Its name is asked for before: a deletion takes it away.
        var id = parts.FirstOrDefault(p => int.TryParse(p, out _)); string? name = null;
        try { name = await NameAsync(ctx, parts.FirstOrDefault() ?? "", id); } catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or OperationCanceledException) { }
        await next();
        if (ctx.Response.StatusCode >= 400 || ctx.User.Identity?.IsAuthenticated != true) return;
        try
        {
            await using var db = await ctx.RequestServices.GetRequiredService<IDbContextFactory<AppDb>>().CreateDbContextAsync();
            var last = parts.Count > 0 ? parts[^1] : ""; var now = DateTime.UtcNow; var uid = ctx.User.UserId(); var what = parts.Count > 0 ? parts[0] : "?";
            var action = method == "DELETE" ? "delete" : int.TryParse(last, out _) || parts.Count < 2 ? method == "POST" ? "add" : "edit" : last.OneLine(40);
            // The same thing again within two minutes (a slider, a list put in order) is the same line.
            var near = now.AddMinutes(-2); var same = await db.Changes.OrderByDescending(c => c.Id).FirstOrDefaultAsync(c => c.UserId == uid && c.At > near);
            if (same != null && same.What == what && same.Action == action && same.Target == id) { same.At = now; same.Detail = string.Join(", ", (same.Detail ?? "").Split(", ").Concat((fields ?? "").Split(", ")).Where(x => x.Length > 0).Distinct().Take(40)); }
            else db.Changes.Add(new Change { At = now, UserId = uid, By = ctx.User.Identity?.Name ?? "?", What = what.OneLine(40), Target = id ?? (parts.Count > 1 ? parts[1].OneLine(80) : null), Name = name?.OneLine(160), Action = action, Detail = fields });
            await db.SaveChangesAsync();
            if (now - _swept > TimeSpan.FromHours(12))
            {
                _swept = now; var old = now.AddYears(-1); await db.Changes.Where(c => c.At < old).ExecuteDeleteAsync();
                if (await db.Changes.OrderByDescending(c => c.Id).Skip(Most).Select(c => (int?)c.Id).FirstOrDefaultAsync() is { } from) await db.Changes.Where(c => c.Id <= from).ExecuteDeleteAsync();
            }
        }
        catch (Exception ex) when (ex is DbUpdateException or Microsoft.Data.Sqlite.SqliteException) { ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ChangeLog").LogWarning(ex, "A change could not be written down"); }
    }

    private static async Task<string?> NameAsync(HttpContext ctx, string what, string? id)
    {
        if (!int.TryParse(id, out var n)) return null;
        var db = ctx.RequestServices.GetRequiredService<AppDb>();
        return what switch
        {
            "items" => await db.Items.Where(i => i.Id == n).Select(i => i.Title ?? i.FileName).FirstOrDefaultAsync(),
            "series" => await db.Series.Where(s => s.Id == n).Select(s => s.Name).FirstOrDefaultAsync(),
            "libraries" => await db.Libraries.Where(l => l.Id == n).Select(l => l.Name).FirstOrDefaultAsync(),
            "accounts" or "users" => await db.Users.Where(u => u.Id == n).Select(u => u.Username).FirstOrDefaultAsync(),
            "apikeys" => await db.ApiKeys.Where(k => k.Id == n).Select(k => k.Name).FirstOrDefaultAsync(),
            "groups" => await db.Groups.Where(g => g.Id == n).Select(g => g.Name).FirstOrDefaultAsync(),
            "people" => await db.People.Where(p => p.Id == n).Select(p => p.Name).FirstOrDefaultAsync(),
            _ => null,
        };
    }

    public static void MapChanges(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/admin/changes", async (AppDb db, CancellationToken ct, int? before = null, int? user = null, string? what = null, string? target = null) =>
        {
            var q = db.Changes.AsNoTracking();
            if (before is { } b) q = q.Where(c => c.Id < b); if (user is { } u) q = q.Where(c => c.UserId == u); if (what is { Length: > 0 }) q = q.Where(c => c.What == what); if (target is { Length: > 0 }) q = q.Where(c => c.Target == target);
            return new { lines = await q.OrderByDescending(c => c.Id).Take(60).ToListAsync(ct), kinds = await db.Changes.GroupBy(c => c.What).Select(g => new { what = g.Key, n = g.Count() }).ToListAsync(ct), people = await db.Changes.GroupBy(c => new { c.UserId }).Select(g => new { id = g.Key.UserId, name = g.Max(c => c.By), n = g.Count() }).ToListAsync(ct) };
        }).RequireAuthorization("admin");
}
