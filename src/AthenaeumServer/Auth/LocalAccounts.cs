using System.Collections.Concurrent;
using System.Security.Cryptography;
using AthenaeumServer.Api;
using AthenaeumServer.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Auth;

/// <summary>PBKDF2-SHA256 password hashes: "pbkdf2$iterations$salt$hash".</summary>
public static class Passwords
{
    private const int Iterations = 210_000;

    public static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
        return $"pbkdf2${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string password, string? stored)
    {
        var parts = stored?.Split('$');
        if (parts is not { Length: 4 } || parts[0] != "pbkdf2" || !int.TryParse(parts[1], out var it)) return false;
        var salt = Convert.FromBase64String(parts[2]);
        var expected = Convert.FromBase64String(parts[3]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, it, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}

public record LoginInput(string Username, string Password);
public record SetupInput(string Username, string Password, string? ServerName);
public record NewUserInput(string Username, string Password, string? Role);
public record PasswordInput(string Password);

/// <summary>
/// Accounts on the server itself: a setup page creates the first administrator, then a
/// login page. Portal users keep signing in through the portal's signed cookie; both kinds coexist.
/// Local ids start at 1,000,001 so they never collide with portal ids.
/// </summary>
public static class LocalAccountEndpoints
{
    /// <summary>Short hash of the custom CSS: changes the stylesheet URL so browsers fetch the new one.</summary>
    private static string? CssVersion(string css) => string.IsNullOrWhiteSpace(css) ? null
        : Convert.ToHexStringLower(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(css)))[..10];

    private const int FirstLocalId = 1_000_001;
    private static readonly ConcurrentDictionary<string, (int Count, DateTime Until)> Failures = new();

    public static void MapLocalAccounts(this IEndpointRouteBuilder app)
    {
        // What the web interface needs before anything else: setup to do? who am I?
        app.MapGet("/api/auth/state", async (HttpContext ctx, AppDb db, SettingsService settings, CancellationToken ct) =>
        {
            var result = await ctx.AuthenticateAsync(TokenAuthHandler.SchemeName);
            var setup = !await db.Users.AnyAsync(u => u.PasswordHash != null || u.Role == "admin", ct);
            return Results.Ok(new
            {
                setupRequired = setup,
                signedIn = result.Succeeded,
                user = result.Succeeded ? new { id = result.Principal!.UserId(), name = result.Principal.Identity!.Name, isAdmin = result.Principal.IsAdmin() } : null,
                siteName = settings.Get("site.name"),
                ui = new { font = settings.Get("ui.font"), theme = settings.Get("ui.theme"), logo = settings.Get("ui.logo"), css = CssVersion(settings.Get("ui.customCss")) },
                portal = settings.Get("auth.portalUrl") is { Length: > 0 } purl ? new { url = purl, name = settings.Get("auth.portalName") } : null,
                quick = settings.GetBool("login.quick"),
                version = SystemEndpoints.Version,
            });
        }).AllowAnonymous();

        app.MapPost("/api/auth/setup", async (SetupInput input, HttpContext ctx, AppDb db, TokenService tokens, SettingsService settings, CancellationToken ct) =>
        {
            if (await db.Users.AnyAsync(u => u.PasswordHash != null || u.Role == "admin", ct)) return Results.Conflict(new { error = "Le serveur est déjà configuré." });
            var error = Validate(input.Username, input.Password);
            if (error != null) return Results.BadRequest(new { error });
            var user = new User { Id = FirstLocalId, Username = input.Username.Trim(), Role = "admin", PasswordHash = Passwords.Hash(input.Password) };
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);
            if (!string.IsNullOrWhiteSpace(input.ServerName)) settings.Save(new Dictionary<string, string> { ["site.name"] = input.ServerName.Trim() });
            return SignIn(ctx, tokens, user);
        }).AllowAnonymous();

        // Members to pick from on the login page. Names and pictures only, and only while the setting is on.
        app.MapGet("/api/auth/profiles", async (AppDb db, SettingsService settings, CancellationToken ct) =>
        {
            if (!settings.GetBool("login.showProfiles")) return Results.Ok(Array.Empty<object>());
            return Results.Ok((await db.Users.AsNoTracking().Where(u => !u.Disabled && !u.HiddenOnLogin).Select(u => new { u.Id, u.Username, u.AvatarUrl }).ToListAsync(ct))
                .OrderBy(u => u.Username, StringComparer.CurrentCultureIgnoreCase).Select(u => new { u.Id, name = u.Username, avatar = Media.Owls.Of(u.AvatarUrl, u.Username) }));
        }).AllowAnonymous();

        // Pictures of the members shown there (other images need a signed-in user).
        app.MapGet("/api/auth/profiles/{id:int}/avatar", async (int id, HttpContext ctx, AppDb db, SettingsService settings, Media.Owls owls, CancellationToken ct) =>
        {
            if (!settings.GetBool("login.showProfiles")) return Results.NotFound();
            var who = await db.Users.AsNoTracking().Where(u => u.Id == id && !u.Disabled && !u.HiddenOnLogin).Select(u => new { u.AvatarUrl, u.Username }).FirstOrDefaultAsync(ct);
            var path = who == null ? null : owls.FileOf(Media.Owls.Of(who.AvatarUrl, who.Username), 200);
            if (path == null) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "public, max-age=604800";
            return Results.File(path, "image/webp");
        }).AllowAnonymous();

        app.MapPost("/api/auth/login", async (LoginInput input, HttpContext ctx, AppDb db, TokenService tokens, UserService users, PortalLogin portal, CancellationToken ct) =>
        {
            var key = (input.Username ?? "").Trim().ToLowerInvariant();
            if (Failures.TryGetValue(key, out var f) && f.Count >= 5 && f.Until > DateTime.UtcNow)
                return Results.Json(new { error = "Compte temporairement verrouillé (15 min)." }, statusCode: 429);
            var user = await db.Users.FirstOrDefaultAsync(u => u.PasswordHash != null && u.Username.ToLower() == key, ct);
            if (user != null && Passwords.Verify(input.Password ?? "", user.PasswordHash))
            {
                Failures.TryRemove(key, out _);
                if (user.Disabled) return Results.Json(new { error = "Ce compte est désactivé." }, statusCode: 403);
                user.LastSeenAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
                return SignIn(ctx, tokens, user);
            }

            // Not a password of this server: a portal member types their portal password.
            var answer = await portal.CheckAsync(input.Username ?? "", input.Password ?? "", ct);
            if (answer.Ok)
            {
                Failures.TryRemove(key, out _);
                if (users.State(answer.Id).Disabled) return Results.Json(new { error = "Ce compte est désactivé." }, statusCode: 403);
                await users.TouchAsync(new TokenPayload(answer.Id, answer.Name, answer.Role, 0));
                var member = await db.Users.AsNoTracking().FirstAsync(u => u.Id == answer.Id, ct);
                return SignIn(ctx, tokens, member);
            }
            if (answer.Setup) return Results.Json(new { error = "Choisissez d'abord votre mot de passe sur le portail.", portal = true }, statusCode: 409);
            if (answer.LockedMinutes > 0) return Results.Json(new { error = "Compte temporairement verrouillé (15 min)." }, statusCode: 429);
            if (answer.Unreachable && user == null) return Results.Json(new { error = "Le portail ne répond pas. Réessayez dans un instant." }, statusCode: 502);
            Failures.AddOrUpdate(key, _ => (1, DateTime.UtcNow.AddMinutes(15)), (_, v) => (v.Until < DateTime.UtcNow ? 1 : v.Count + 1, DateTime.UtcNow.AddMinutes(15)));
            await Task.Delay(400, ct);
            return Results.Json(new { error = "Identifiant ou mot de passe invalide." }, statusCode: 401);
        }).AllowAnonymous();

        // Local accounts management (portal users are managed in the portal).
        var admin = app.MapGroup("/api/admin/accounts").RequireAuthorization("admin");
        admin.MapPost("/", async (NewUserInput input, AppDb db, CancellationToken ct) =>
        {
            var error = Validate(input.Username, input.Password);
            if (error != null) return Results.BadRequest(new { error });
            var name = input.Username.Trim();
            if (await db.Users.AnyAsync(u => u.PasswordHash != null && u.Username.ToLower() == name.ToLower(), ct)) return Results.Conflict(new { error = "Ce nom existe déjà." });
            var next = Math.Max(FirstLocalId, (await db.Users.Where(u => u.Id >= FirstLocalId).MaxAsync(u => (int?)u.Id, ct) ?? FirstLocalId - 1) + 1);
            var user = new User { Id = next, Username = name, Role = input.Role == "admin" ? "admin" : "user", PasswordHash = Passwords.Hash(input.Password) };
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { user.Id });
        });
        admin.MapPut("/{id:int}/password", async (int id, PasswordInput input, AppDb db, CancellationToken ct) =>
        {
            var user = await db.Users.FindAsync([id], ct);
            if (user?.PasswordHash == null) return Results.NotFound();
            if (input.Password.Length < 6) return Results.BadRequest(new { error = "6 caractères minimum." });
            user.PasswordHash = Passwords.Hash(input.Password);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        admin.MapDelete("/{id:int}", async (int id, HttpContext ctx, AppDb db, UserService users, CancellationToken ct) =>
        {
            if (id == ctx.User.UserId()) return Results.BadRequest(new { error = "Impossible de supprimer son propre compte." });
            var user = await db.Users.FindAsync([id], ct);
            if (user?.PasswordHash == null) return Results.NotFound();
            await db.Progress.Where(p => p.UserId == id).ExecuteDeleteAsync(ct);
            await db.UserLibraryAccess.Where(a => a.UserId == id).ExecuteDeleteAsync(ct);
            db.Users.Remove(user);
            await db.SaveChangesAsync(ct);
            users.Invalidate();
            return Results.NoContent();
        });
    }

    private static string? Validate(string? username, string? password)
    {
        if (string.IsNullOrWhiteSpace(username) || username.Trim().Length < 2) return "Nom d'utilisateur trop court.";
        if (string.IsNullOrEmpty(password) || password.Length < 6) return "Mot de passe : 6 caractères minimum.";
        return null;
    }

    internal static IResult SignIn(HttpContext ctx, TokenService tokens, User user)
    {
        var token = tokens.Issue(user.Id, user.Username, user.Role, TimeSpan.FromDays(30));
        SystemEndpoints.SetCookie(ctx, token);
        return Results.Ok(new { token, user = new { id = user.Id, name = user.Username, isAdmin = user.IsAdmin } });
    }
}
