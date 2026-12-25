using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using AthenaeumServer.Api;
using AthenaeumServer.Data;

namespace AthenaeumServer.Auth;

/// <summary>
/// Quick sign-in: a new device without typing a password. Two ways, both with a code that lives a few minutes and works once.
/// <list type="bullet">
/// <item>"My code": someone who is signed in opens Quick sign-in in the account menu, and types the code that it shows on the new device.</item>
/// <item>The other way round: the new device shows six digits, approved from a device that is signed in.</item>
/// </list>
/// Codes are kept in memory only: a restart forgets them. A code of an account is 6 letters and digits out of 32 (a billion), and
/// wrong ones are counted, so that nobody finds one by trying.
/// </summary>
public class QuickSignIn
{
    public static readonly TimeSpan MineLives = TimeSpan.FromMinutes(5), DeviceLives = TimeSpan.FromMinutes(10);
    private const string Letters = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ"; // no 0 O 1 I
    private const int Waiting = 500, WrongFromOne = 10, WrongFromAll = 100;

    public sealed class Mine { public required string Code; public required int User; public required DateTime Until; public string? UsedBy; }
    public sealed class Device { public required string Code, Secret, Name; public required DateTime Until; public int? User; }

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Mine> _mine = [];
    private readonly Dictionary<string, Device> _devices = [];
    private readonly Dictionary<string, (int Count, DateTime Until)> _wrong = [];

    private void Sweep()
    {
        var now = DateTime.UtcNow;
        foreach (var k in _mine.Where(x => x.Value.Until < now).Select(x => x.Key).ToList()) _mine.Remove(k);
        foreach (var k in _devices.Where(x => x.Value.Until < now).Select(x => x.Key).ToList()) _devices.Remove(k);
        foreach (var k in _wrong.Where(x => x.Value.Until < now).Select(x => x.Key).ToList()) _wrong.Remove(k);
    }
    public static string Clean(string? code) => new((code ?? "").Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).Take(12).ToArray());

    /// <summary>A new code for an account; the one before stops working.</summary>
    public Mine ForUser(int user)
    {
        lock (_gate)
        {
            Sweep();
            foreach (var k in _mine.Where(x => x.Value.User == user).Select(x => x.Key).ToList()) _mine.Remove(k);
            string code;
            do code = RandomNumberGenerator.GetString(Letters, 6); while (_mine.ContainsKey(code) || code.All(char.IsAsciiDigit));
            return _mine[code] = new Mine { Code = code, User = user, Until = DateTime.UtcNow + MineLives };
        }
    }
    /// <summary>The code this account was given last, to say on its screen that it was used, and by what.</summary>
    public Mine? OfUser(int user) { lock (_gate) { Sweep(); return _mine.Values.FirstOrDefault(m => m.User == user); } }

    /// <summary>The account behind a code, once. Null: wrong or too old. "Locked" after too many wrong ones.</summary>
    public (int? User, bool Locked) Use(string code, string from, string device)
    {
        lock (_gate)
        {
            Sweep();
            if (_wrong.GetValueOrDefault(from).Count >= WrongFromOne || _wrong.GetValueOrDefault("*").Count >= WrongFromAll) return (null, true);
            if (_mine.TryGetValue(code, out var m) && m.UsedBy == null) { m.UsedBy = device; return (m.User, false); }
            foreach (var k in new[] { from, "*" }) _wrong[k] = (_wrong.GetValueOrDefault(k).Count + 1, DateTime.UtcNow.AddMinutes(10));
            return (null, false);
        }
    }

    public Device? ForDevice(string name)
    {
        lock (_gate)
        {
            Sweep();
            if (_devices.Count >= Waiting) return null;
            string code;
            do code = RandomNumberGenerator.GetString("0123456789", 6); while (_devices.Values.Any(d => d.Code == code));
            var d = new Device { Code = code, Secret = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24)), Name = name, Until = DateTime.UtcNow + DeviceLives };
            return _devices[d.Secret] = d;
        }
    }
    public Device? Showing(string code) { lock (_gate) { Sweep(); return _devices.Values.FirstOrDefault(d => d.Code == code && d.User == null); } }
    public bool Approve(string code, int user) { lock (_gate) { Sweep(); if (_devices.Values.FirstOrDefault(d => d.Code == code && d.User == null) is not { } d) return false; d.User = user; return true; } }
    /// <summary>What the waiting device asks every other second. Its secret works once after the approval.</summary>
    public (bool Known, int? User) Ask(string secret)
    {
        lock (_gate)
        {
            Sweep();
            if (!_devices.TryGetValue(secret, out var d)) return (false, null);
            if (d.User != null) _devices.Remove(secret);
            return (true, d.User);
        }
    }

    /// <summary>"Firefox, Windows": what a person calls the device, from what its browser says of itself.</summary>
    public static string NameOf(string? agent)
    {
        var a = agent ?? "";
        bool Has(string s) => a.Contains(s, StringComparison.OrdinalIgnoreCase);
        var system = Has("iPhone") ? "iPhone" : Has("iPad") ? "iPad" : Has("Android") ? (Has("TV") ? "Android TV" : "Android") : Has("Windows") ? "Windows" : Has("Mac OS") ? "Mac" : Has("CrOS") ? "Chromebook" : Has("Linux") ? "Linux" : "";
        var program = Has("Athenaeum") ? "Athenaeum" : Has("Edg") ? "Edge" : Has("OPR") ? "Opera" : Has("Firefox") || Has("FxiOS") ? "Firefox" : Has("Chrome") || Has("CriOS") ? "Chrome" : Has("Safari") ? "Safari" : "";
        return string.Join(", ", new[] { program, system }.Where(x => x.Length > 0)) is { Length: > 0 } name ? name : "?";
    }
}

public record QuickCodeInput(string? Code);
public record QuickSecretInput(string? Secret);

public static class QuickSignInEndpoints
{
    public static void MapQuickSignIn(this IEndpointRouteBuilder app)
    {
        static bool Off(SettingsService s) => !s.GetBool("login.quick");
        static IResult No() => Results.Json(new { error = "La connexion rapide est désactivée sur ce serveur." }, statusCode: 403);
        static string Device(HttpContext ctx) => QuickSignIn.NameOf(ctx.Request.Headers.UserAgent);
        static object Left(DateTime until) => (int)Math.Max(0, (until - DateTime.UtcNow).TotalSeconds);

        async Task<IResult> Enter(int id, HttpContext ctx, AppDb db, TokenService tokens, CancellationToken ct)
        {
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
            if (user == null || user.Disabled) return Results.Json(new { error = "Ce compte est désactivé." }, statusCode: 403);
            user.LastSeenAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return await LocalAccountEndpoints.SignInAsync(ctx, tokens, user);
        }

        // ---------------- on the new device, nobody signed in yet
        app.MapPost("/api/auth/quick", (HttpContext ctx, QuickSignIn quick, SettingsService settings) =>
        {
            if (Off(settings)) return No();
            return quick.ForDevice(Device(ctx)) is { } d
                ? Results.Ok(new { code = d.Code, secret = d.Secret, seconds = Left(d.Until) })
                : Results.Json(new { error = "Trop de demandes. Réessayez dans quelques minutes." }, statusCode: 429);
        }).AllowAnonymous();

        app.MapPost("/api/auth/quick/check", async (QuickSecretInput input, HttpContext ctx, QuickSignIn quick, SettingsService settings, AppDb db, TokenService tokens, CancellationToken ct) =>
        {
            if (Off(settings)) return No();
            var (known, user) = quick.Ask(input.Secret ?? "");
            return !known ? Results.Json(new { error = "Ce code n'est plus valable." }, statusCode: 410) : user is { } id ? await Enter(id, ctx, db, tokens, ct) : Results.Ok(new { waiting = true });
        }).AllowAnonymous();

        app.MapPost("/api/auth/quick/use", async (QuickCodeInput input, HttpContext ctx, QuickSignIn quick, SettingsService settings, AppDb db, TokenService tokens, CancellationToken ct) =>
        {
            if (Off(settings)) return No();
            var (user, locked) = quick.Use(QuickSignIn.Clean(input.Code), ctx.Connection.RemoteIpAddress?.ToString() ?? "?", Device(ctx));
            if (user is { } id) return await Enter(id, ctx, db, tokens, ct);
            await Task.Delay(400, ct);
            return locked ? Results.Json(new { error = "Trop de codes faux. Réessayez dans 10 minutes, ou utilisez votre mot de passe." }, statusCode: 429)
                : Results.Json(new { error = "Ce code n'est pas le bon, ou il n'est plus valable." }, statusCode: 401);
        }).AllowAnonymous();

        // ---------------- on a device that is signed in: the account menu
        var me = app.MapGroup("/api/me/quick").RequireAuthorization();
        me.MapPost("/code", (HttpContext ctx, QuickSignIn quick, SettingsService settings) =>
        {
            if (Off(settings)) return No();
            var m = quick.ForUser(ctx.User.UserId());
            return Results.Ok(new { code = m.Code, seconds = Left(m.Until) });
        });
        me.MapGet("/code", (HttpContext ctx, QuickSignIn quick) => Results.Ok(new { usedBy = quick.OfUser(ctx.User.UserId())?.UsedBy }));
        me.MapGet("/device/{code}", (string code, QuickSignIn quick, SettingsService settings) => Off(settings) ? No()
            : quick.Showing(QuickSignIn.Clean(code)) is { } d ? Results.Ok(new { device = d.Name }) : Results.Json(new { error = "Aucun appareil n'affiche ce code." }, statusCode: 404));
        me.MapPost("/approve", (QuickCodeInput input, HttpContext ctx, QuickSignIn quick, SettingsService settings) => Off(settings) ? No()
            : quick.Approve(QuickSignIn.Clean(input.Code), ctx.User.UserId()) ? Results.NoContent() : Results.Json(new { error = "Aucun appareil n'affiche ce code." }, statusCode: 404));
    }
}
