using AthenaeumServer.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Auth;

/// <summary>What somebody may do besides reading. Kept as a number: never change one that is there.</summary>
[Flags]
public enum Rights
{
    None = 0,
    /// <summary>Take the file of a book away.</summary>
    Download = 1,
    /// <summary>Ask for a book that is missing (Requests).</summary>
    Ask = 2,
    /// <summary>Add books, that wait on the quay for an administrator unless <see cref="Shelve"/> is there too.</summary>
    Add = 4,
    /// <summary>Put what was added in a library.</summary>
    Shelve = 8,
    /// <summary>Change what is written about a book.</summary>
    Edit = 16,
    /// <summary>Delete a book, files included.</summary>
    Delete = 32,
    Usual = Download | Ask,
}

/// <summary>
/// For an account with a limit of age, or genres that are kept from it: the lists do not have what it may not see (<see cref="AdultContent.For(IQueryable{Series}, Sight)"/>), and
/// what is asked for by its number is looked at here, whatever the address: a page, a file, a cover to share, the place in a book.
/// </summary>
public sealed class SightGuard(RequestDelegate next)
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(int User, bool Item, int Id), (bool Seen, DateTime At)> Known = new();
    public static void Forget() => Known.Clear();

    public async Task Invoke(HttpContext ctx)
    {
        if (ctx.User.Identity?.IsAuthenticated == true && ctx.GetEndpoint() is RouteEndpoint { RoutePattern.RawText: { } route })
        {
            var item = route.Contains("/items/{", StringComparison.Ordinal) || route.Contains("/books/{", StringComparison.Ordinal) || route.Contains("/peek/{", StringComparison.Ordinal);
            if (item || route.Contains("/series/{", StringComparison.Ordinal))
            {
                var users = ctx.RequestServices.GetRequiredService<UserService>(); var uid = ctx.User.UserId(); var eyes = users.SeesAdult(uid);
                if (eyes.Limited && Number(ctx.Request.RouteValues) is { } id && !await SeesAsync(ctx, uid, item, id, eyes)) { ctx.Response.StatusCode = StatusCodes.Status404NotFound; return; }
            }
        }
        await next(ctx);
    }

    private static int? Number(RouteValueDictionary v) { foreach (var k in new[] { "id", "itemId", "seriesId", "bookId" }) if (v.TryGetValue(k, out var x) && int.TryParse(x?.ToString(), out var n)) return n; return null; }
    private static async Task<bool> SeesAsync(HttpContext ctx, int uid, bool item, int id, Sight eyes)
    {
        if (Known.TryGetValue((uid, item, id), out var k) && DateTime.UtcNow - k.At < TimeSpan.FromMinutes(5)) return k.Seen;
        var db = ctx.RequestServices.GetRequiredService<AppDb>();
        // What does not exist is not hidden: the page says so itself.
        var seen = item ? !await db.Items.AnyAsync(i => i.Id == id, ctx.RequestAborted) || await db.Items.Where(i => i.Id == id).For(eyes).AnyAsync(ctx.RequestAborted) : !await db.Series.AnyAsync(s => s.Id == id, ctx.RequestAborted) || await db.Series.Where(s => s.Id == id).For(eyes).AnyAsync(ctx.RequestAborted);
        if (Known.Count > 20_000) Known.Clear();
        Known[(uid, item, id)] = (seen, DateTime.UtcNow); return seen;
    }
}

/// <summary>Administrators; and, for what is done to one book or one series, whoever was given that right and may open it.</summary>
public class MayRequirement : IAuthorizationRequirement;

public class MayHandler(UserService users, IHttpContextAccessor http) : AuthorizationHandler<MayRequirement>
{
    private static readonly string[] Edits =
    [
        "", "/cover", "/backdrop", "/art/{kind}", "/identify", "/metadata/apply", "/metadata/refresh", "/metadata/compare", "/metadata/forget", "/metadata", "/ids", "/images/remote", "/pictures", "/people/change", "/fields", "/chapters", "/chapters/find", "/wave",
    ];

    /// <summary>What an address of the administration asks of somebody who is not an administrator. Null: nothing opens it.</summary>
    public static Rights? Needed(string? route, string method, string path = "")
    {
        if (route == null) return null;
        route = "/" + route.Trim('/');
        if (route.StartsWith("/api/admin/{what}/{id:int}/art", StringComparison.Ordinal)) return path.StartsWith("/api/admin/items/", StringComparison.Ordinal) || path.StartsWith("/api/admin/series/", StringComparison.Ordinal) ? Rights.Edit : null;
        foreach (var of in new[] { "/api/admin/items/{id:int}", "/api/admin/series/{id:int}" })
            if (route.StartsWith(of, StringComparison.Ordinal))
            {
                var rest = route[of.Length..].TrimEnd('/');
                if (rest == "/files" || rest == "" && method == "DELETE") return Rights.Delete;
                return Edits.Contains(rest) ? Rights.Edit : null;
            }
        if (route.StartsWith("/api/admin/quay", StringComparison.Ordinal)) return Rights.Shelve;
        return null;
    }

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, MayRequirement requirement)
    {
        if (context.User.IsInRole("admin")) { context.Succeed(requirement); return; }
        if (http.HttpContext is not { } ctx || context.User.Identity?.IsAuthenticated != true || KeyScope.Now != null || context.User.HasClaim(c => c.Type == KeyScope.Claim)) return;
        if (Needed((ctx.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText, ctx.Request.Method, ctx.Request.Path.Value ?? "") is not { } right || !users.May(context.User, right)) return;
        if (right == Rights.Shelve) { context.Succeed(requirement); return; }
        // Only what they may open themselves.
        if (!int.TryParse(ctx.Request.RouteValues["id"]?.ToString(), out var id)) return;
        var db = ctx.RequestServices.GetRequiredService<AppDb>(); var uid = context.User.UserId(); var item = ctx.Request.Path.Value!.Contains("/items/", StringComparison.Ordinal); var eyes = users.SeesAdult(uid);
        var library = item ? await db.Items.Where(i => i.Id == id).For(eyes).Select(i => (int?)i.LibraryId).FirstOrDefaultAsync() : await db.Series.Where(s => s.Id == id).For(eyes).Select(s => (int?)s.LibraryId).FirstOrDefaultAsync();
        if (library is { } l && users.AllowedLibraryIds(uid).Contains(l)) context.Succeed(requirement);
    }
}
