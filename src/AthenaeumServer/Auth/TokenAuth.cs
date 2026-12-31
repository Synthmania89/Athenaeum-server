using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using AthenaeumServer.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace AthenaeumServer.Auth;

/// <summary>Iat: when it was given. The tokens of a portal and those from before 2.8.1 do not say.</summary>
public record TokenPayload(int Uid, string Name, string Role, long Exp, long? Iat = null);

/// <summary>
/// Signed tokens: base64url(json) + "." + base64url(HMAC-SHA256). Another website that has the same key can sign
/// its own members in (docs/single-sign-on.md): this server only checks the signature.
/// </summary>
public class TokenService(AppOptions options)
{
    public const string CookieName = "ath_token";
    public static readonly TimeSpan Life = TimeSpan.FromDays(30);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private byte[] Key => Encoding.UTF8.GetBytes(options.TokenSecret);

    public string Issue(int uid, string name, string role, TimeSpan ttl)
    {
        var payload = B64(JsonSerializer.SerializeToUtf8Bytes(new { uid, name, role, exp = DateTimeOffset.UtcNow.Add(ttl).ToUnixTimeSeconds(), iat = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), n = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6)) }, Json));
        return payload + "." + B64(HMACSHA256.HashData(Key, Encoding.ASCII.GetBytes(payload)));
    }

    public TokenPayload? Validate(string? token)
    {
        if (string.IsNullOrEmpty(token) || options.TokenSecret.Length < 16) return null;
        var dot = token.IndexOf('.');
        if (dot <= 0 || dot == token.Length - 1) return null;
        var payload = token[..dot];
        var expected = HMACSHA256.HashData(Key, Encoding.ASCII.GetBytes(payload));
        byte[] given;
        try { given = UnB64(token[(dot + 1)..]); } catch { return null; }
        if (!CryptographicOperations.FixedTimeEquals(expected, given)) return null;
        try
        {
            var p = JsonSerializer.Deserialize<TokenPayload>(UnB64(payload), Json);
            if (p == null || p.Uid <= 0 || p.Exp < DateTimeOffset.UtcNow.ToUnixTimeSeconds()) return null;
            return p;
        }
        catch { return null; }
    }

    private static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static byte[] UnB64(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }
}

public class TokenAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e, TokenService tokens, UserService users, ApiKeyService apiKeys, AccountCheck accounts, DeviceBook devices, SettingsService settings)
    : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
{
    public const string SchemeName = "AthToken";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // API keys: X-Api-Key header or ?api_key= (also ?ApiKey=).
        var key = Request.Headers["X-Api-Key"].FirstOrDefault()
            ?? Request.Query["api_key"].FirstOrDefault() ?? Request.Query["ApiKey"].FirstOrDefault();
        if (key != null)
        {
            var owner = await apiKeys.ValidateAsync(key);
            if (owner == null) return AuthenticateResult.Fail("invalid api key");
            var st = users.State(owner.UserId);
            if (st.Disabled) return AuthenticateResult.Fail("disabled");
            // With the rights that its owner has today, not those of the day it was made.
            // One with limits is never an administrator, even an administrator's.
            return owner.Limited ? Success(owner.UserId, st.Name ?? "api", "user", $"{(owner.ReadOnly ? "r" : "w")}|{owner.Libraries}") : Success(owner.UserId, st.Name ?? "api", st.LocalRole ?? st.Role ?? "user");
        }

        string? raw = null;
        var auth = Request.Headers.Authorization.ToString();
        // Other apps (OPDS readers, Mihon) send the name and the password. Only at their own addresses: a proxy in front of the
        // server may have a password of its own, sent along with everything.
        if (auth.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase) && OtherApps.Paths.Mine(Request.Path) && settings.GetBool("apps.others"))
        {
            var who = await accounts.CheckBasicAsync(auth[6..], Context.RequestAborted);
            if (who?.User is not { } person) return AuthenticateResult.Fail(who?.Error ?? "invalid credentials");
            return Success(person.Id, person.Username, users.State(person.Id).LocalRole ?? person.Role);
        }
        if (auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) raw = auth[7..].Trim();
        raw ??= Request.Cookies[TokenService.CookieName];
        // Media elements and future mobile clients can pass the token in the query string.
        raw ??= Request.Query["token"].FirstOrDefault();
        if (raw == null) return AuthenticateResult.NoResult();

        var p = tokens.Validate(raw);
        if (p == null) return AuthenticateResult.Fail("invalid token");
        var state = users.State(p.Uid);
        if (state.Disabled) return AuthenticateResult.Fail("disabled");
        // The tokens of this server live thirty days: that tells when an old one was given.
        if (state.SessionsFrom is { } from && (p.Iat ?? p.Exp - (long)TokenService.Life.TotalSeconds) < from) return AuthenticateResult.Fail("password changed");
        await users.TouchAsync(p); users.Hears(p.Uid, Request.Headers.AcceptLanguage);
        if (!await devices.SeenAsync(p.Uid, raw, Context)) return AuthenticateResult.Fail("signed out");
        return Success(p.Uid, p.Name, state.LocalRole ?? p.Role);
    }

    /// <summary>Only the addresses made for other apps ask for a name and a password this way: elsewhere a browser would open its own window for it.</summary>
    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        if (OtherApps.Paths.Mine(Request.Path)) Response.Headers.WWWAuthenticate = "Basic realm=\"Athenaeum\", charset=\"UTF-8\"";
        return base.HandleChallengeAsync(properties);
    }

    private static AuthenticateResult Success(int uid, string name, string role, string? limits = null)
    {
        var identity = new ClaimsIdentity(
        [
            .. limits == null ? Array.Empty<Claim>() : [new Claim(KeyScope.Claim, limits)],
            new Claim(ClaimTypes.NameIdentifier, uid.ToString()),
            new Claim(ClaimTypes.Name, name),
            new Claim(ClaimTypes.Role, role),
        ], SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }
}

public static class ClaimsExtensions
{
    public static int UserId(this ClaimsPrincipal u) => int.Parse(u.FindFirstValue(ClaimTypes.NameIdentifier) ?? "0");
    public static bool IsAdmin(this ClaimsPrincipal u) => u.IsInRole("admin");
}
