using System.Security.Cryptography;
using AthenaeumServer.Api;
using AthenaeumServer.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Auth;

/// <summary>PBKDF2-SHA256 password hashes: "pbkdf2$iterations$salt$hash".</summary>
public static class Passwords
{
    /// <summary>What OWASP asks for with SHA-256. Older hashes say how many they were made with, and are made again at the next sign-in.</summary>
    private const int Iterations = 600_000;
    /// <summary>Checked when a name does not exist, so that it takes as long as one that does.</summary>
    public static readonly string Nobody = Hash(Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
    public static bool IsOld(string? stored) => stored?.Split('$') is not { Length: 4 } parts || !int.TryParse(parts[1], out var it) || it < Iterations;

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

    internal const int FirstLocalId = 1_000_001;
    private const string LastId = "accounts.last";

    public static void MapLocalAccounts(this IEndpointRouteBuilder app)
    {
        // What the web interface needs before anything else: setup to do? who am I?
        app.MapGet("/api/auth/state", async (HttpContext ctx, AppDb db, SettingsService settings, Doors doors, Hosting.Mailer mail, CancellationToken ct) =>
        {
            var result = await ctx.AuthenticateAsync(TokenAuthHandler.SchemeName);
            var setup = !await db.Users.AnyAsync(u => u.PasswordHash != null || u.Role == "admin", ct);
            return Results.Ok(new
            {
                setupRequired = setup,
                signedIn = result.Succeeded,
                user = result.Succeeded ? new { id = result.Principal!.UserId(), name = result.Principal.Identity!.Name, isAdmin = result.Principal.IsAdmin() } : null,
                siteName = settings.Get("site.name"),
                ui = new { font = settings.Get("ui.font"), theme = settings.Get("ui.theme"), logo = settings.Get("ui.logo"), css = CssVersion(settings.Get("ui.customCss")), scene = settings.Get("login.scene"), titles = Titles.Order(settings.Get(Titles.Setting)) },
                portal = settings.Get("auth.portalUrl") is { Length: > 0 } purl ? new { url = purl, name = settings.Get("auth.portalName") } : null,
                quick = settings.GetBool("login.quick"),
                single = doors.SingleOn ? new { name = settings.Get("oidc.name") } : null,
                forgot = mail.Ready && doors.Site != null,
                version = SystemEndpoints.Version,
            });
        }).AllowAnonymous();

        app.MapPost("/api/auth/setup", async (SetupInput input, HttpContext ctx, AppDb db, TokenService tokens, SettingsService settings, CancellationToken ct) =>
        {
            if (await db.Users.AnyAsync(u => u.PasswordHash != null || u.Role == "admin", ct)) return Results.Conflict(new { error = "Le serveur est déjà configuré." });
            var error = Validate(input.Username, input.Password);
            if (error != null) return Results.BadRequest(new { error });
            var user = new User { Id = FirstLocalId, Username = input.Username.Trim(), Role = "admin", PasswordHash = Passwords.Hash(input.Password), SessionsFrom = DateTime.UtcNow };
            AccountCheck.Remember(user, input.Password);
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);
            if (!string.IsNullOrWhiteSpace(input.ServerName)) settings.Save(new Dictionary<string, string> { ["site.name"] = input.ServerName.Trim() });
            return await SignInAsync(ctx, tokens, user);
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

        app.MapPost("/api/auth/login", async (LoginInput input, HttpContext ctx, AccountCheck accounts, TokenService tokens, CancellationToken ct) =>
        {
            var answer = await accounts.CheckAsync(input.Username, input.Password, ct);
            return answer.User is { } user ? await SignInAsync(ctx, tokens, user) : Results.Json(new { error = answer.Error, portal = answer.Portal }, statusCode: answer.Status);
        }).AllowAnonymous();

        // Local accounts management (portal users are managed in the portal).
        var admin = app.MapGroup("/api/admin/accounts").RequireAuthorization("admin");
        admin.MapPost("/", async (NewUserInput input, AppDb db, SettingsService settings, UserService users, CancellationToken ct) =>
        {
            var error = Validate(input.Username, input.Password);
            if (error != null) return Results.BadRequest(new { error });
            var name = input.Username.Trim();
            if (await db.Users.AnyAsync(u => u.PasswordHash != null && u.Username.ToLower() == name.ToLower(), ct)) return Results.Conflict(new { error = "Ce nom existe déjà." });
            var user = await NewAsync(db, settings, name, ct); user.Role = input.Role == "admin" ? "admin" : "user"; user.PasswordHash = Passwords.Hash(input.Password); user.SessionsFrom = DateTime.UtcNow;
            AccountCheck.Remember(user, input.Password);
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);
            users.Invalidate();
            return Results.Ok(new { user.Id });
        });
        admin.MapPut("/{id:int}/password", async (int id, PasswordInput input, HttpContext ctx, AppDb db, AccountCheck accounts, SecurityLog security, UserService users, TokenService tokens, CancellationToken ct) =>
        {
            var user = await db.Users.FindAsync([id], ct);
            if (user?.PasswordHash == null) return Results.NotFound();
            if (input.Password.Length < 6) return Results.BadRequest(new { error = "6 caractères minimum." });
            user.PasswordHash = Passwords.Hash(input.Password);
            AccountCheck.Remember(user, input.Password); accounts.Forget();
            user.SessionsFrom = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            users.Invalidate();
            // Too many wrong ones is often why a password is changed.
            accounts.Unlock(user);
            await security.NoteAsync(id == ctx.User.UserId() ? SecurityLog.Password : SecurityLog.Reset, id, user.Username, ctx.User.Identity?.Name);
            if (id == ctx.User.UserId()) SignIn(ctx, tokens, user);
            return Results.NoContent();
        });
        admin.MapDelete("/{id:int}", async (int id, HttpContext ctx, AppDb db, UserService users, AccountCheck accounts, ApiKeyService keys, SettingsService settings, Plugins.JournalHost journal, CancellationToken ct) =>
        {
            if (id == ctx.User.UserId()) return Results.BadRequest(new { error = "Impossible de supprimer son propre compte." });
            var user = await db.Users.FindAsync([id], ct);
            if (user == null || user.PasswordHash == null && user.Subject == null) return Results.NotFound();
            await db.Progress.Where(p => p.UserId == id).ExecuteDeleteAsync(ct);
            await db.UserLibraryAccess.Where(a => a.UserId == id).ExecuteDeleteAsync(ct);
            await db.KoreaderPlaces.Where(p => p.UserId == id).ExecuteDeleteAsync(ct);
            await db.ReadingSessions.Where(p => p.UserId == id).ExecuteDeleteAsync(ct);
            await db.BookReads.Where(p => p.UserId == id).ExecuteDeleteAsync(ct);
            await db.Marks.Where(p => p.UserId == id).ExecuteDeleteAsync(ct);
            await db.WantedBooks.Where(p => p.UserId == id).ExecuteDeleteAsync(ct);
            await db.ApiKeys.Where(k => k.UserId == id).ExecuteDeleteAsync(ct);
            await db.Devices.Where(d => d.UserId == id).ExecuteDeleteAsync(ct);
            await db.SecurityEvents.Where(e => e.UserId == id).ExecuteDeleteAsync(ct);
            accounts.Unlock(user);
            db.Users.Remove(user);
            await db.SaveChangesAsync(ct);
            if (id > settings.GetInt(LastId)) settings.Save(new Dictionary<string, string> { [LastId] = id.ToString() });
            users.Invalidate(); accounts.Forget(); keys.Invalidate(); journal.SayErased(id);
            return Results.NoContent();
        });
    }

    /// <summary>A new account, not yet saved. The number of one that was deleted is not given again: what plugins and devices kept of it would go to somebody else.</summary>
    internal static async Task<User> NewAsync(AppDb db, SettingsService settings, string name, CancellationToken ct)
    {
        var last = Math.Max(settings.GetInt(LastId), await db.Users.Where(u => u.Id >= FirstLocalId).MaxAsync(u => (int?)u.Id, ct) ?? FirstLocalId - 1);
        last = Math.Max(last, await db.Progress.Where(p => p.UserId >= FirstLocalId).MaxAsync(p => (int?)p.UserId, ct) ?? 0);
        settings.Save(new Dictionary<string, string> { [LastId] = (last + 1).ToString() });
        return new User { Id = last + 1, Username = name };
    }

    internal static string? Validate(string? username, string? password)
    {
        if (string.IsNullOrWhiteSpace(username) || username.Trim().Length < 2) return "Nom d'utilisateur trop court.";
        if (string.IsNullOrEmpty(password) || password.Length < 6) return "Mot de passe : 6 caractères minimum.";
        return null;
    }

    /// <summary>Somebody came in: the device is written down for the administrators.</summary>
    internal static async Task<IResult> SignInAsync(HttpContext ctx, TokenService tokens, User user)
    {
        await ctx.RequestServices.GetRequiredService<SecurityLog>().NoteAsync(SecurityLog.Device, user.Id, user.Username);
        return SignIn(ctx, tokens, user);
    }

    internal static IResult SignIn(HttpContext ctx, TokenService tokens, User user)
    {
        var token = tokens.Issue(user.Id, user.Username, user.Role, TokenService.Life);
        SystemEndpoints.SetCookie(ctx, token);
        return Results.Ok(new { token, user = new { id = user.Id, name = user.Username, isAdmin = user.IsAdmin } });
    }
}
