using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Auth;

/// <summary>Named API keys. Only a hash is stored.</summary>
/// <summary>Whose key it is, and what it may not do.</summary>
public record KeyOwner(int Id, int UserId, bool ReadOnly, string? Libraries, DateTime? Until) { public bool Limited => ReadOnly || !string.IsNullOrEmpty(Libraries); }

public class ApiKeyService(IDbContextFactory<AppDb> dbf)
{
    private readonly ConcurrentDictionary<string, KeyOwner?> _cache = new();
    private readonly ConcurrentDictionary<int, DateTime> _used = new();

    public static string Hash(string key) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key.Trim())));

    public static string NewKey() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));

    /// <summary>The owner's user id for a valid key.</summary>
    public async Task<KeyOwner?> ValidateAsync(string key)
    {
        if (key.Length < 16 || key.Length > 128) return null;
        var hash = Hash(key);
        if (!_cache.TryGetValue(hash, out var hit))
        {
            await using var db = await dbf.CreateDbContextAsync();
            var row = await db.ApiKeys.AsNoTracking().FirstOrDefaultAsync(k => k.KeyHash == hash);
            hit = row == null ? null : new(row.Id, row.UserId, row.ReadOnly, row.Libraries, row.ExpiresAt);
            // Keys that were made up are not kept without end.
            if (hit != null || _cache.Count < 2000) _cache[hash] = hit;
        }
        if (hit is not { } h || h.Until < DateTime.UtcNow) return null;
        if (!_used.TryGetValue(h.Id, out var last) || DateTime.UtcNow - last > TimeSpan.FromMinutes(5))
        {
            _used[h.Id] = DateTime.UtcNow;
            await using var db = await dbf.CreateDbContextAsync();
            await db.ApiKeys.Where(k => k.Id == h.Id).ExecuteUpdateAsync(u => u.SetProperty(k => k.LastUsedAt, DateTime.UtcNow));
        }
        return h;
    }

    public void Invalidate() => _cache.Clear();
}

public record ApiKeyInput(string Name, bool ReadOnly = false, List<int>? Libraries = null, int? Days = null);
public record AccountUpdateInput(string? Role, bool? Disabled, bool? HiddenOnLogin = null, bool? AllowAdult = null, bool? AdultInBanner = null,
    int? Rights = null, int? MaxAge = null, bool? Unrated = null, string? HiddenGenres = null, string? Email = null);
public record OwnPasswordInput(string? Current, string Password);

public static class AccountEndpoints
{
    public static void MapAccounts(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin").RequireAuthorization("admin");

        admin.MapGet("/apikeys", async (AppDb db, CancellationToken ct) =>
            await db.ApiKeys.AsNoTracking().OrderBy(k => k.Name)
                .Select(k => new { k.Id, k.Name, k.Prefix, k.CreatedAt, k.LastUsedAt, k.ReadOnly, k.Libraries, k.ExpiresAt, owner = db.Users.Where(u => u.Id == k.UserId).Select(u => u.Username).FirstOrDefault() })
                .ToListAsync(ct));

        // The key is returned once; only its hash is kept.
        admin.MapPost("/apikeys", async (ApiKeyInput input, HttpContext ctx, AppDb db, SecurityLog security, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(input.Name)) return Results.BadRequest(new { error = "Nom requis." });
            var key = ApiKeyService.NewKey();
            var row = new ApiKey { Name = input.Name.Trim(), KeyHash = ApiKeyService.Hash(key), Prefix = key[..8], UserId = ctx.User.UserId(), ReadOnly = input.ReadOnly, Libraries = input.Libraries is { Count: > 0 } l ? string.Join(',', l.Distinct()) : null, ExpiresAt = input.Days is > 0 and <= 3650 ? DateTime.UtcNow.AddDays(input.Days.Value) : null };
            db.ApiKeys.Add(row);
            await db.SaveChangesAsync(ct);
            await security.NoteAsync(SecurityLog.Key, row.UserId, ctx.User.Identity?.Name ?? "", ctx.User.Identity?.Name);
            return Results.Ok(new { row.Id, row.Name, key });
        });

        admin.MapDelete("/apikeys/{id:int}", async (int id, AppDb db, ApiKeyService keys, CancellationToken ct) =>
        {
            await db.ApiKeys.Where(k => k.Id == id).ExecuteDeleteAsync(ct);
            keys.Invalidate();
            return Results.NoContent();
        });

        // Promote / demote a local account, disable any account.
        admin.MapPut("/accounts/{id:int}", async (int id, AccountUpdateInput input, HttpContext ctx, AppDb db, UserService users, SecurityLog security, CancellationToken ct) =>
        {
            var user = await db.Users.FindAsync([id], ct);
            if (user == null) return Results.NotFound();
            if (id == ctx.User.UserId() && (input.Disabled == true || input.Role == "user"))
                return Results.BadRequest(new { error = "Impossible de retirer ses propres droits." });
            var (wasAdmin, wasDisabled) = (user.IsAdmin, user.Disabled);
            if (input.Role != null)
            {
                user.Role = input.Role == "admin" ? "admin" : "user";
                if (user.PasswordHash == null) user.RoleSetHere = true;   // portal account: Athenaeum's choice wins from now on
            }
            if (input.Disabled != null) user.Disabled = input.Disabled.Value;
            if (input.HiddenOnLogin != null) user.HiddenOnLogin = input.HiddenOnLogin.Value;
            if (input.AllowAdult != null) user.AllowAdult = input.AllowAdult.Value;
            if (input.AdultInBanner != null) user.AdultInBanner = input.AdultInBanner.Value;
            if (input.Rights is { } rights) user.Rights = rights & 63;
            // Below zero: no limit any more.
            if (input.MaxAge is { } age) user.MaxAge = age is >= 0 and <= 21 ? age : null;
            if (input.Unrated != null) user.Unrated = input.Unrated.Value;
            if (input.HiddenGenres is { } hidden) user.HiddenGenres = string.Join(", ", hidden.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).Take(40)) is { Length: > 0 } h ? h : null;
            if (input.Email is { } mail)
            {
                if (mail.Trim().Length > 0 && !Hosting.Mailer.IsAddress(mail.Trim())) return Results.BadRequest(new { error = "Cette adresse n'est pas valable." });
                user.Email = mail.Trim() is { Length: > 0 } m ? m : null;
            }
            await db.SaveChangesAsync(ct);
            users.Invalidate();
            var by = ctx.User.Identity?.Name;
            if (user.IsAdmin != wasAdmin) await security.NoteAsync(user.IsAdmin ? SecurityLog.MadeAdmin : SecurityLog.NotAdmin, id, user.Username, by);
            if (user.Disabled != wasDisabled) await security.NoteAsync(user.Disabled ? SecurityLog.Disabled : SecurityLog.Enabled, id, user.Username, by);
            return Results.NoContent();
        });

        // Avatars: each user sets their own; admins can set anyone's.
        app.MapPost("/api/me/avatar", (IFormFile file, HttpContext ctx, AppDb db, ImageService images, UserService users, CancellationToken ct) =>
            SetAvatar(ctx.User.UserId(), file, db, images, users, ct)).RequireAuthorization().DisableAntiforgery();
        app.MapDelete("/api/me/avatar", (HttpContext ctx, AppDb db, UserService users, CancellationToken ct) =>
            ClearAvatar(ctx.User.UserId(), db, users, ct)).RequireAuthorization();
        admin.MapPost("/accounts/{id:int}/avatar", (int id, IFormFile file, AppDb db, ImageService images, UserService users, CancellationToken ct) =>
            SetAvatar(id, file, db, images, users, ct)).DisableAntiforgery();
        admin.MapDelete("/accounts/{id:int}/avatar", (int id, AppDb db, UserService users, CancellationToken ct) => ClearAvatar(id, db, users, ct));

        // One of the server's owls instead of a photo. Body: { "owl": "owl:wizard-blue-night" }
        app.MapPut("/api/me/avatar", (OwlInput input, HttpContext ctx, AppDb db, Owls owls, UserService users, CancellationToken ct) =>
            SetOwl(ctx.User.UserId(), input, db, owls, users, ct)).RequireAuthorization();
        admin.MapPut("/accounts/{id:int}/avatar", (int id, OwlInput input, AppDb db, Owls owls, UserService users, CancellationToken ct) => SetOwl(id, input, db, owls, users, ct));
        // Anyone's picture as an image, for plugins and other apps.
        app.MapGet("/api/users/{id:int}/avatar", async (int id, HttpContext ctx, AppDb db, Owls owls, CancellationToken ct) =>
        {
            var who = await db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => new { u.AvatarUrl, u.Username }).FirstOrDefaultAsync(ct);
            var path = owls.FileOf(Owls.Of(who?.AvatarUrl, who?.Username ?? ""), 200);
            if (path == null) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, max-age=300";
            return Results.File(path, "image/webp");
        }).RequireAuthorization();

        // Users change their own password (local accounts).
        app.MapPut("/api/me/password", async (OwnPasswordInput input, HttpContext ctx, AppDb db, AccountCheck accounts, SecurityLog security, UserService users, TokenService tokens, CancellationToken ct) =>
        {
            var user = await db.Users.FindAsync([ctx.User.UserId()], ct);
            if (user?.PasswordHash == null) return Results.BadRequest(new { error = "Ce compte se connecte par le portail." });
            if (!await accounts.IsPasswordAsync(user, input.Current, ct)) return Results.BadRequest(new { error = "Mot de passe actuel incorrect." });
            if (input.Password.Length < 6) return Results.BadRequest(new { error = "6 caractères minimum." });
            user.PasswordHash = Passwords.Hash(input.Password);
            AccountCheck.Remember(user, input.Password); accounts.Forget();
            // The other devices sign in again; this one goes on.
            user.SessionsFrom = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            users.Invalidate();
            await security.NoteAsync(SecurityLog.Password, user.Id, user.Username);
            LocalAccountEndpoints.SignIn(ctx, tokens, user);
            return Results.NoContent();
        }).RequireAuthorization();
    }

    private static async Task<IResult> SetAvatar(int userId, IFormFile file, AppDb db, ImageService images, UserService users, CancellationToken ct)
    {
        if (file.Length is 0 or > 10_000_000) return Results.BadRequest(new { error = "Image illisible." });
        var user = await db.Users.FindAsync([userId], ct);
        if (user == null) return Results.NotFound();
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        var key = ImageService.KeyFor($"avatar:{userId}:{DateTime.UtcNow.Ticks}");
        if (images.Generate(ms.ToArray(), key, force: true, [200, 400]) == null) return Results.BadRequest(new { error = "Image illisible." });
        user.AvatarUrl = key;
        await db.SaveChangesAsync(ct);
        users.Invalidate();
        return Results.Ok(new { avatar = key });
    }

    private record OwlInput(string? Owl);

    private static async Task<IResult> SetOwl(int userId, OwlInput input, AppDb db, Owls owls, UserService users, CancellationToken ct)
    {
        if (input.Owl == null || !owls.Exists(input.Owl)) return Results.BadRequest(new { error = "Cette chouette n'existe pas." });
        if (await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(u => u.SetProperty(x => x.AvatarUrl, input.Owl), ct) == 0) return Results.NotFound();
        users.Invalidate();
        return Results.Ok(new { avatar = input.Owl });
    }

    private static async Task<IResult> ClearAvatar(int userId, AppDb db, UserService users, CancellationToken ct)
    {
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(u => u.SetProperty(x => x.AvatarUrl, (string?)null), ct);
        users.Invalidate();
        return Results.NoContent();
    }
}
