using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AthenaeumServer.Data;
using AthenaeumServer.Hosting;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Auth;

public record InviteInput(string? Note, int Rights, Dictionary<int, bool>? Access, int? MaxAge, int MaxUses, int Days);
public record InviteUse(string? Code, string? Username, string? Password);
public record ForgotInput(string? Who);
public record ResetInput(string? Code, string? Password);
public record EmailInput(string? Email, string? Password = null);

/// <summary>
/// The other ways in, besides a name and a password: a link of invitation, a forgotten password, one account for the whole house (OpenID Connect).
/// What is in a link is never kept, only a digest of it.
/// </summary>
public class Doors(SettingsService settings, IHttpClientFactory http, ILogger<Doors> log)
{
    public static string Secret() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
    public static string Digest(string code) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(code.Trim())));

    /// <summary>
    /// The address of this site, for a link that is sent by mail. It is the one an administrator wrote: the one of the request can be made up by whoever asks,
    /// and the link would lead to them. Null: nothing was written.
    /// </summary>
    public string? Site => settings.Get("site.url").Trim().TrimEnd('/') is { Length: > 8 } u && Uri.TryCreate(u, UriKind.Absolute, out var x) && x.Scheme is "http" or "https" ? u : null;
    public static string Origin(HttpContext ctx) => $"{ctx.Request.Scheme}://{ctx.Request.Host}{ctx.Request.PathBase}";

    // ---------------- forgotten passwords: an hour, one use, forgotten when the server stops
    private readonly ConcurrentDictionary<string, (int User, DateTime Until)> _resets = new();
    private readonly ConcurrentDictionary<int, DateTime> _asked = new();
    public string? NewReset(int user)
    {
        if (_asked.TryGetValue(user, out var last) && DateTime.UtcNow - last < TimeSpan.FromMinutes(5)) return null;
        _asked[user] = DateTime.UtcNow;
        foreach (var (k, v) in _resets) if (v.Until < DateTime.UtcNow || v.User == user) _resets.TryRemove(k, out _);
        var code = Secret(); _resets[Digest(code)] = (user, DateTime.UtcNow.AddHours(1)); return code;
    }
    public int? UseReset(string? code) => code is { Length: 48 } && _resets.TryRemove(Digest(code), out var r) && r.Until > DateTime.UtcNow ? r.User : null;

    // ---------------- one account for everything
    public record Trip(string Nonce, string Verifier, string To, string Back, int? For, DateTime Until);
    private readonly ConcurrentDictionary<string, Trip> _trips = new();
    private (string Issuer, DateTime At, JsonElement Said)? _book;
    public bool SingleOn => settings.GetBool("oidc.on") && settings.Get("oidc.issuer").Trim().Length > 0 && settings.Get("oidc.client").Trim().Length > 0;
    public string Issuer => settings.Get("oidc.issuer").Trim().TrimEnd('/');

    /// <summary>What the provider says of itself: where to go, where to ask.</summary>
    public async Task<JsonElement> BookAsync(CancellationToken ct)
    {
        if (_book is { } b && b.Issuer == Issuer && DateTime.UtcNow - b.At < TimeSpan.FromHours(6)) return b.Said;
        using var client = http.CreateClient(); client.Timeout = TimeSpan.FromSeconds(15);
        var at = Issuer.EndsWith("/.well-known/openid-configuration", StringComparison.Ordinal) ? Issuer : Issuer + "/.well-known/openid-configuration";
        using var doc = JsonDocument.Parse(await client.GetStringAsync(at, ct));
        var said = doc.RootElement.Clone(); foreach (var k in new[] { "issuer", "authorization_endpoint", "token_endpoint" }) if (Text(said, k) == null) throw new InvalidOperationException($"no {k}");
        _book = (Issuer, DateTime.UtcNow, said); return said;
    }
    private static string? Text(JsonElement e, string key) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public async Task<(string Url, string State)> LeaveAsync(string to, string back, int? forUser, CancellationToken ct)
    {
        var book = await BookAsync(ct);
        foreach (var (k, v) in _trips) if (v.Until < DateTime.UtcNow || _trips.Count > 2000) _trips.TryRemove(k, out _);
        var state = Secret(); var trip = new Trip(Secret(), B64(RandomNumberGenerator.GetBytes(48)), to, back, forUser, DateTime.UtcNow.AddMinutes(10)); _trips[state] = trip;
        var url = Text(book, "authorization_endpoint")!; var q = new Dictionary<string, string>
        {
            ["response_type"] = "code", ["client_id"] = settings.Get("oidc.client").Trim(), ["redirect_uri"] = back, ["scope"] = "openid profile email" + (settings.Get("oidc.adminGroup").Trim().Length > 0 ? " groups" : ""), ["state"] = state, ["nonce"] = trip.Nonce,
            ["code_challenge"] = B64(SHA256.HashData(Encoding.ASCII.GetBytes(trip.Verifier))), ["code_challenge_method"] = "S256",
        };
        return (url + (url.Contains('?') ? "&" : "?") + string.Join("&", q.Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value)}")), state);
    }

    public record Known(string Subject, string Name, string? Email, IReadOnlyList<string> Groups);

    /// <summary>
    /// Back from the provider. The token is asked for by this server itself, to the address the provider gave, with the secret of the application: whose token it is, for whom,
    /// until when and for which trip are checked here (OpenID Connect Core, 3.1.3.7: over TLS that stands for the signature).
    /// </summary>
    public async Task<(Known? Who, Trip? Trip, string? Error)> ArriveAsync(string state, string code, CancellationToken ct)
    {
        if (!_trips.TryRemove(state, out var trip) || trip.Until < DateTime.UtcNow) return (null, null, "Cette connexion a expiré. Recommencez.");
        var book = await BookAsync(ct); var id = settings.Get("oidc.client").Trim(); var secret = settings.Get("oidc.secret");
        using var client = http.CreateClient(); client.Timeout = TimeSpan.FromSeconds(20);
        var form = new Dictionary<string, string> { ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = trip.Back, ["code_verifier"] = trip.Verifier };
        using var ask = new HttpRequestMessage(HttpMethod.Post, Text(book, "token_endpoint"));
        var post = book.TryGetProperty("token_endpoint_auth_methods_supported", out var ways) && ways.ValueKind == JsonValueKind.Array && !ways.EnumerateArray().Any(w => w.GetString() == "client_secret_basic");
        if (secret.Length > 0 && !post) ask.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Uri.EscapeDataString(id)}:{Uri.EscapeDataString(secret)}")));
        else { form["client_id"] = id; if (secret.Length > 0) form["client_secret"] = secret; }
        ask.Content = new FormUrlEncodedContent(form); ask.Headers.Accept.Add(new("application/json"));
        using var answer = await client.SendAsync(ask, ct); var body = await answer.Content.ReadAsStringAsync(ct);
        if (!answer.IsSuccessStatusCode) { log.LogWarning("The identity provider refused the code: {Status} {Body}", (int)answer.StatusCode, body.OneLine(200)); return (null, trip, "Le compte unique a refusé cette connexion."); }
        using var doc = JsonDocument.Parse(body); if (Text(doc.RootElement, "id_token") is not { } token || token.Split('.') is not { Length: 3 } parts) return (null, trip, "Le compte unique n'a pas dit qui vous êtes.");
        using var said = JsonDocument.Parse(Convert.FromBase64String(parts[1].Replace('-', '+').Replace('_', '/').PadRight(parts[1].Length + (4 - parts[1].Length % 4) % 4, '='))); var c = said.RootElement;
        var audience = c.TryGetProperty("aud", out var aud) ? aud.ValueKind == JsonValueKind.Array ? aud.EnumerateArray().Select(x => x.GetString()).ToList() : [aud.GetString()] : [];
        var until = c.TryGetProperty("exp", out var exp) && exp.TryGetInt64(out var x) ? x : 0;
        if (Text(c, "iss") != Text(book, "issuer") || !audience.Contains(id) || audience.Count > 1 && Text(c, "azp") != id || until < DateTimeOffset.UtcNow.AddMinutes(-2).ToUnixTimeSeconds()
            || Text(c, "nonce") is not { } nonce || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(nonce), Encoding.UTF8.GetBytes(trip.Nonce)) || Text(c, "sub") is not { Length: > 0 and <= 255 } sub)
            return (null, trip, "La réponse du compte unique n'est pas valable.");
        // Some say little in the token and the rest when asked.
        var more = c;
        if ((Text(c, "preferred_username") ?? Text(c, "name")) == null && Text(book, "userinfo_endpoint") is { } info && Text(doc.RootElement, "access_token") is { } access)
        {
            using var q = new HttpRequestMessage(HttpMethod.Get, info); q.Headers.Authorization = new("Bearer", access); using var a = await client.SendAsync(q, ct);
            if (a.IsSuccessStatusCode) { using var i = JsonDocument.Parse(await a.Content.ReadAsStringAsync(ct)); if (Text(i.RootElement, "sub") == sub) more = i.RootElement.Clone(); }
        }
        string? Say(string k) => Text(c, k) ?? Text(more, k);
        var groups = new[] { c, more }.SelectMany(e => e.TryGetProperty("groups", out var g) || e.TryGetProperty("roles", out g) ? g.ValueKind == JsonValueKind.Array ? g.EnumerateArray().Select(v => v.ToString()) : [g.ToString()] : []).Distinct().ToList();
        var mail = Say("email"); var name = (Say("preferred_username") ?? Say("name") ?? mail?.Split('@')[0] ?? "").Trim();
        return (new Known($"{Text(book, "issuer")} {sub}", name.Length < 2 ? "membre" : name.Length > 60 ? name[..60] : name, Mailer.IsAddress(mail) ? mail : null, groups), trip, null);
    }
}

public static class DoorEndpoints
{
    /// <summary>Only a page of this site: never another address, whatever is asked.</summary>
    private static string Local(string? to) => to is { Length: > 0 and < 500 } && to[0] == '/' && !to.StartsWith("//", StringComparison.Ordinal) && !to.Contains('\\') && !to.Any(char.IsControl) ? to : "/";
    private const string Bound = "ath_trip";

    public static void MapDoors(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin/invites").RequireAuthorization("admin");
        admin.MapGet("/", async (AppDb db, CancellationToken ct) => (await db.Invites.AsNoTracking().OrderByDescending(i => i.CreatedAt).Take(100).ToListAsync(ct))
            .Select(i => new { i.Id, i.Note, i.Rights, access = JsonSerializer.Deserialize<Dictionary<int, bool>>(i.Access ?? "{}"), i.MaxAge, i.Uses, i.MaxUses, i.CreatedAt, i.ExpiresAt, i.By, over = i.ExpiresAt < DateTime.UtcNow || i.Uses >= i.MaxUses }));
        admin.MapPost("/", async (InviteInput input, HttpContext ctx, AppDb db, Doors doors, CancellationToken ct) =>
        {
            var old = DateTime.UtcNow.AddDays(-60); await db.Invites.Where(i => i.ExpiresAt < old).ExecuteDeleteAsync(ct);
            var code = Doors.Secret();
            var invite = new Invite
            {
                Hash = Doors.Digest(code), Note = input.Note?.Trim() is { Length: > 0 } n ? n[..Math.Min(n.Length, 120)] : null, Rights = input.Rights & 63, Access = input.Access is { Count: > 0 } a ? JsonSerializer.Serialize(a) : null, MaxAge = input.MaxAge is >= 0 and <= 21 ? input.MaxAge : null,
                MaxUses = Math.Clamp(input.MaxUses, 1, 50), ExpiresAt = DateTime.UtcNow.AddDays(Math.Clamp(input.Days, 1, 90)), By = ctx.User.Identity?.Name ?? "",
            };
            db.Invites.Add(invite); await db.SaveChangesAsync(ct);
            return Results.Ok(new { invite.Id, link = (doors.Site ?? Doors.Origin(ctx)) + "/invitation/" + code, invite.ExpiresAt });
        });
        admin.MapDelete("/{id:int}", async (int id, AppDb db, CancellationToken ct) => await db.Invites.Where(i => i.Id == id).ExecuteDeleteAsync(ct) > 0 ? Results.NoContent() : Results.NotFound());

        // Whoever has the link: is it still good? Then a name, a password, and they are in.
        app.MapGet("/api/auth/invite/{code}", async (string code, AppDb db, SettingsService settings, CancellationToken ct) =>
        {
            var d = Doors.Digest(code); var i = await db.Invites.AsNoTracking().FirstOrDefaultAsync(x => x.Hash == d, ct);
            return i == null || i.ExpiresAt < DateTime.UtcNow || i.Uses >= i.MaxUses ? Results.Json(new { error = "Cette invitation n'est plus valable. Demandez-en une autre." }, statusCode: 410) : Results.Ok(new { by = i.By, site = settings.Get("site.name"), i.ExpiresAt });
        }).AllowAnonymous();
        app.MapPost("/api/auth/invite", async (InviteUse input, HttpContext ctx, AppDb db, SettingsService settings, TokenService tokens, UserService users, CancellationToken ct) =>
        {
            if (LocalAccountEndpoints.Validate(input.Username, input.Password) is { } wrong) return Results.BadRequest(new { error = wrong });
            var name = input.Username!.Trim(); if (name.Length > 60) return Results.BadRequest(new { error = "Ce nom est trop long." });
            if (await db.Users.AnyAsync(u => u.Username.ToLower() == name.ToLower(), ct)) return Results.Conflict(new { error = "Ce nom existe déjà." });
            var d = Doors.Digest(input.Code ?? ""); var now = DateTime.UtcNow;
            // Taken before the account is made: two people at the same time do not share the last place.
            if (await db.Invites.Where(x => x.Hash == d && x.ExpiresAt > now && x.Uses < x.MaxUses).ExecuteUpdateAsync(s => s.SetProperty(x => x.Uses, x => x.Uses + 1), ct) == 0) return Results.Json(new { error = "Cette invitation n'est plus valable. Demandez-en une autre." }, statusCode: 410);
            var i = await db.Invites.AsNoTracking().FirstAsync(x => x.Hash == d, ct);
            var user = await LocalAccountEndpoints.NewAsync(db, settings, name, ct); user.PasswordHash = Passwords.Hash(input.Password!); user.SessionsFrom = now; user.Rights = i.Rights; user.MaxAge = i.MaxAge; user.LastSeenAt = now;
            AccountCheck.Remember(user, input.Password!); db.Users.Add(user);
            foreach (var (library, open) in JsonSerializer.Deserialize<Dictionary<int, bool>>(i.Access ?? "{}")!) if (users.Libraries().Any(l => l.Id == library)) db.UserLibraryAccess.Add(new UserLibraryAccess { UserId = user.Id, LibraryId = library, Allowed = open });
            await db.SaveChangesAsync(ct); users.Invalidate(); return await LocalAccountEndpoints.SignInAsync(ctx, tokens, user);
        }).AllowAnonymous();

        // ---------------- a forgotten password. The answer is the same whether the name exists or not.
        app.MapPost("/api/auth/forgot", async (ForgotInput input, IDbContextFactory<AppDb> dbf, Doors doors, Mailer mail, SettingsService settings, SecurityLog security, CancellationToken ct) =>
        {
            if (!mail.Ready || doors.Site == null) return Results.Json(new { error = "Ce serveur n'envoie pas de courriel. Demandez un nouveau mot de passe à l'administrateur." }, statusCode: 409);
            var who = (input.Who ?? "").Trim().ToLowerInvariant(); if (who.Length is < 2 or > 254) return Results.NoContent();
            // Off the request: how long it takes says nothing either.
            _ = Task.Run(async () =>
            {
                await using var db = await dbf.CreateDbContextAsync();
                foreach (var user in await db.Users.AsNoTracking().Where(u => u.PasswordHash != null && !u.Disabled && u.Email != null && (u.Username.ToLower() == who || u.Email.ToLower() == who)).Take(3).ToListAsync())
                    if (doors.NewReset(user.Id) is { } code)
                    {
                        var link = $"{doors.Site}/mot-de-passe/{code}"; var site = settings.Get("site.name"); var text = $"{user.Username}, quelqu'un a demandé un nouveau mot de passe pour ce compte. Le lien est bon une heure et ne sert qu'une fois.\nSi ce n'est pas vous, ne faites rien : rien n'a changé.";
                        await mail.SendAsync(new Letter(user.Email!, $"{site} : un nouveau mot de passe", $"{text}\n\n{link}", Mailer.Page(site, "Un nouveau mot de passe", text, "Choisir mon mot de passe", link)), CancellationToken.None);
                    }
            }, CancellationToken.None);
            await Task.CompletedTask; return Results.NoContent();
        }).AllowAnonymous();
        app.MapPost("/api/auth/reset", async (ResetInput input, HttpContext ctx, AppDb db, Doors doors, AccountCheck accounts, UserService users, TokenService tokens, SecurityLog security, CancellationToken ct) =>
        {
            if (input.Password is not { Length: >= 6 }) return Results.BadRequest(new { error = "Mot de passe : 6 caractères minimum." });
            if (doors.UseReset(input.Code) is not { } id || await db.Users.FindAsync([id], ct) is not { PasswordHash: not null, Disabled: false } user) return Results.Json(new { error = "Ce lien n'est plus valable. Demandez-en un autre." }, statusCode: 410);
            user.PasswordHash = Passwords.Hash(input.Password); AccountCheck.Remember(user, input.Password); accounts.Forget(); user.SessionsFrom = DateTime.UtcNow;
            await db.SaveChangesAsync(ct); users.Invalidate(); accounts.Unlock(user); await security.NoteAsync(SecurityLog.Password, id, user.Username);
            return await LocalAccountEndpoints.SignInAsync(ctx, tokens, user);
        }).AllowAnonymous();
        app.MapGet("/api/me/email", async (HttpContext ctx, AppDb db, Mailer mail, CancellationToken ct) => { var id = ctx.User.UserId(); return Results.Ok(new { ready = mail.Ready, email = await db.Users.Where(u => u.Id == id).Select(u => u.Email).FirstOrDefaultAsync(ct) }); }).RequireAuthorization();
        app.MapPut("/api/me/email", async (EmailInput input, HttpContext ctx, AppDb db, AccountCheck accounts, CancellationToken ct) =>
        {
            var mail = input.Email?.Trim(); if (mail is { Length: > 0 } && !Mailer.IsAddress(mail)) return Results.BadRequest(new { error = "Cette adresse n'est pas valable." });
            var id = ctx.User.UserId(); mail = mail is { Length: > 0 } ? mail : null;
            // A new password can be asked for at that address: whoever changes it says the one they have.
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct); if (user == null) return Results.NotFound();
            if (user.PasswordHash != null && user.Email != mail && !await accounts.IsPasswordAsync(user, input.Password, ct)) return Results.Json(new { error = "Le mot de passe actuel n'est pas le bon." }, statusCode: 403);
            await db.Users.Where(u => u.Id == id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Email, mail), ct); return Results.NoContent();
        }).RequireAuthorization();
        app.MapPost("/api/admin/mail/try", async (EmailInput input, Mailer mail, SettingsService settings, CancellationToken ct) =>
        {
            var site = settings.Get("site.name"); const string text = "Le courriel de ce serveur fonctionne.";
            return await mail.SendAsync(new Letter(input.Email?.Trim() ?? "", $"{site} : essai", text, Mailer.Page(site, "Tout va bien", text)), ct) is { } error ? Results.Json(new { error }, statusCode: 502) : Results.NoContent();
        }).RequireAuthorization("admin");

        // ---------------- one account for everything (OpenID Connect)
        // Tying an account to it starts from a page of this site only (a POST): a link elsewhere could tie somebody's account to a stranger's.
        async Task<IResult> Leave(HttpContext ctx, Doors doors, string? to, int? forUser, CancellationToken ct)
        {
            if (!doors.SingleOn) return Results.NotFound();
            try
            {
                var (url, state) = await doors.LeaveAsync(Local(to), (doors.Site ?? Doors.Origin(ctx)) + "/api/auth/oidc/back", forUser, ct);
                // Tied to this browser: a link made elsewhere cannot sign somebody in as another person.
                ctx.Response.Cookies.Append(Bound, state, new CookieOptions { HttpOnly = true, Secure = ctx.Request.IsHttps, SameSite = SameSiteMode.Lax, Path = ctx.Request.PathBase + "/api/auth/oidc", MaxAge = TimeSpan.FromMinutes(10) });
                return forUser == null ? Results.Redirect(url) : Results.Ok(new { url });
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or TaskCanceledException or UriFormatException)
            { ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("SingleAccount").LogWarning("The identity provider does not answer: {Message}", ex.Message.OneLine(200)); return forUser == null ? Back(ctx, "Le compte unique ne répond pas.") : Results.Json(new { error = "Le compte unique ne répond pas." }, statusCode: 502); }
        }
        static IResult Back(HttpContext ctx, string error) => Results.Redirect($"{ctx.Request.PathBase}/?signin={Uri.EscapeDataString(error)}");
        app.MapGet("/api/auth/oidc", (HttpContext ctx, Doors doors, CancellationToken ct, string? to = null) => Leave(ctx, doors, to, null, ct)).AllowAnonymous();
        app.MapPost("/api/me/oidc", (HttpContext ctx, Doors doors, CancellationToken ct) => Leave(ctx, doors, "/profile", ctx.User.UserId(), ct)).RequireAuthorization();
        app.MapGet("/api/me/oidc", async (HttpContext ctx, Doors doors, AppDb db, SettingsService settings, CancellationToken ct) => { var id = ctx.User.UserId(); return Results.Ok(new { on = doors.SingleOn, name = settings.Get("oidc.name"), tied = await db.Users.AnyAsync(u => u.Id == id && u.Subject != null, ct), password = await db.Users.AnyAsync(u => u.Id == id && u.PasswordHash != null, ct) }); }).RequireAuthorization();
        app.MapDelete("/api/me/oidc", async (HttpContext ctx, AppDb db, CancellationToken ct) => { var id = ctx.User.UserId(); return await db.Users.Where(u => u.Id == id && u.PasswordHash != null && u.Subject != null).ExecuteUpdateAsync(s => s.SetProperty(u => u.Subject, (string?)null), ct) > 0 ? Results.NoContent() : Results.NotFound(); }).RequireAuthorization();
        app.MapGet("/api/auth/oidc/back", async (HttpContext ctx, Doors doors, AppDb db, SettingsService settings, UserService users, TokenService tokens, CancellationToken ct, string? code = null, string? state = null, string? error = null) =>
        {
            var bound = ctx.Request.Cookies[Bound]; ctx.Response.Cookies.Delete(Bound, new CookieOptions { Path = ctx.Request.PathBase + "/api/auth/oidc" });
            if (error != null) return Back(ctx, "Connexion annulée.");
            if (code is not { Length: > 0 } || state is not { Length: 48 } || bound != state) return Back(ctx, "Cette connexion a expiré. Recommencez.");
            Doors.Known? who; Doors.Trip? trip; string? wrong;
            try { (who, trip, wrong) = await doors.ArriveAsync(state, code, ct); }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or TaskCanceledException or FormatException) { return Back(ctx, "Le compte unique ne répond pas."); }
            if (who == null || trip == null) return Back(ctx, wrong ?? "?");
            var group = settings.Get("oidc.adminGroup").Trim(); var user = await db.Users.FirstOrDefaultAsync(u => u.Subject == who.Subject, ct);
            if (trip.For is { } mine)
            {
                // Somebody signed in ties their account to it, from their profile. The browser that comes back has to be theirs.
                if (user != null && user.Id != mine) return Back(ctx, "Ce compte unique est déjà relié à une autre personne.");
                user = await db.Users.FindAsync([mine], ct); if (user == null) return Results.NotFound();
                user.Subject = who.Subject; user.Email ??= who.Email; await db.SaveChangesAsync(ct); return Results.Redirect(ctx.Request.PathBase + trip.To);
            }
            if (user == null && settings.GetBool("oidc.byName")) { var name = who.Name.ToLower(); user = await db.Users.FirstOrDefaultAsync(u => u.Subject == null && u.Username.ToLower() == name && u.Role != "admin", ct); if (user != null) user.Subject = who.Subject; }
            if (user == null)
            {
                if (!settings.GetBool("oidc.create")) return Back(ctx, "Aucun compte d'ici n'est relié à ce compte unique. Demandez à l'administrateur.");
                var name = who.Name; for (var n = 2; await db.Users.AnyAsync(u => u.Username.ToLower() == name.ToLower(), ct); n++) name = $"{who.Name} {n}";
                user = await LocalAccountEndpoints.NewAsync(db, settings, name, ct); user.Subject = who.Subject; user.Email = who.Email; user.RoleSetHere = true; db.Users.Add(user);
            }
            if (user.Disabled) return Back(ctx, "Ce compte est désactivé.");
            // Who runs the server is said by the group, when one was chosen: in it, an administrator; out of it, only those that came this way lose it.
            if (group.Length > 0 && user.PasswordHash == null) { user.Role = who.Groups.Contains(group) ? "admin" : "user"; user.RoleSetHere = true; }
            user.LastSeenAt = DateTime.UtcNow; await db.SaveChangesAsync(ct); users.Invalidate();
            await LocalAccountEndpoints.SignInAsync(ctx, tokens, user); return Results.Redirect(ctx.Request.PathBase + trip.To);
        }).AllowAnonymous();
    }
}
