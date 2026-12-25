using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Auth;

/// <summary>A name and a password were checked: the person, or why not (with the HTTP status to answer).</summary>
public record CheckedAccount(User? User, string? Error = null, int Status = 401, bool Portal = false);

/// <summary>
/// Checks names and passwords, for the sign-in page and for the other apps (e-readers, comic readers) that send them with every request.
/// An account of this server first, then a member of the portal. Five mistakes on a name lock it for a quarter of an hour.
/// </summary>
public class AccountCheck(IDbContextFactory<AppDb> dbf, PortalLogin portal, UserService users, SecurityLog security, ILogger<AccountCheck> log)
{
    private readonly ConcurrentDictionary<string, (int Count, DateTime Until)> _failures = new();
    /// <summary>An app asks for a hundred pages in a row: a password that has just been checked is not hashed again. Only a keyed digest is kept.</summary>
    private readonly ConcurrentDictionary<string, (int UserId, DateTime Until)> _recent = new();
    /// <summary>An app with an old password asks again and again: the same mistake counts once, or it would lock its owner out of the site.</summary>
    private readonly ConcurrentDictionary<string, DateTime> _refused = new();
    private readonly byte[] _salt = RandomNumberGenerator.GetBytes(32);

    public async Task<CheckedAccount> CheckAsync(string? username, string? password, CancellationToken ct)
    {
        var key = (username ?? "").Trim().ToLowerInvariant();
        if (Locked(key)) return Lock;
        await using var db = await dbf.CreateDbContextAsync(ct);
        var user = await db.Users.FirstOrDefaultAsync(u => u.PasswordHash != null && u.Username.ToLower() == key, ct);
        if (Passwords.Verify(password ?? "", user?.PasswordHash ?? Passwords.Nobody) && user != null)
        {
            _failures.TryRemove(key, out _);
            if (user.Disabled) return new(null, "Ce compte est désactivé.", 403);
            user.LastSeenAt = DateTime.UtcNow;
            if (Passwords.IsOld(user.PasswordHash)) user.PasswordHash = Passwords.Hash(password!);
            Remember(user, password!);
            await db.SaveChangesAsync(ct);
            return new(user);
        }

        // Not a password of this server: a portal member types their portal password.
        var answer = await portal.CheckAsync(username ?? "", password ?? "", ct);
        if (answer.Ok)
        {
            _failures.TryRemove(key, out _);
            if (users.State(answer.Id).Disabled) return new(null, "Ce compte est désactivé.", 403);
            await users.TouchAsync(new TokenPayload(answer.Id, answer.Name, answer.Role, 0));
            var member = await db.Users.FirstAsync(u => u.Id == answer.Id, ct);
            Remember(member, password!);
            await db.SaveChangesAsync(ct);
            return new(member);
        }
        if (answer.Setup) return new(null, "Choisissez d'abord votre mot de passe sur le portail.", 409, true);
        if (answer.LockedMinutes > 0) return Lock;
        if (answer.Unreachable && user == null) return new(null, "Le portail ne répond pas. Réessayez dans un instant.", 502);
        await Failed(key, user ?? await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Username.ToLower() == key, ct), ct);
        return new(null, "Identifiant ou mot de passe invalide.");
    }

    /// <summary>Asked before a change: five mistakes lock this too.</summary>
    public async Task<bool> IsPasswordAsync(User user, string? password, CancellationToken ct)
    {
        var key = $"own:{user.Id}";
        if (Locked(key)) return false;
        if (Passwords.Verify(password ?? "", user.PasswordHash)) { _failures.TryRemove(key, out _); return true; }
        await Failed(key, user, ct);
        return false;
    }

    private static readonly CheckedAccount Lock = new(null, "Compte temporairement verrouillé (15 min).", 429);
    private bool Locked(string key) => _failures.TryGetValue(key.Length > 100 ? key[..100] : key, out var f) && f.Count >= 5 && f.Until > DateTime.UtcNow;
    /// <summary>Until when nobody can sign in with this name; null: it is not locked.</summary>
    public DateTime? LockedUntil(User user) => new[] { user.Username.ToLowerInvariant(), $"own:{user.Id}" }.Where(Locked).Select(k => (DateTime?)_failures[k].Until).Max();
    /// <summary>An administrator let the person try again at once. True: it was locked.</summary>
    public bool Unlock(User user)
    {
        var was = LockedUntil(user) != null;
        _failures.TryRemove(user.Username.ToLowerInvariant(), out _); _failures.TryRemove($"own:{user.Id}", out _); _refused.Clear();
        return was;
    }
    private async Task Failed(string key, User? user, CancellationToken ct)
    {
        // Names that were made up: those of the last quarter of an hour are enough.
        if (_failures.Count > 5000) foreach (var (k, v) in _failures) if (v.Until < DateTime.UtcNow || _failures.Count > 20_000) _failures.TryRemove(k, out _);
        _failures.AddOrUpdate(key.Length > 100 ? key[..100] : key, _ => (1, DateTime.UtcNow.AddMinutes(15)), (_, v) => (v.Until < DateTime.UtcNow ? 1 : v.Count + 1, DateTime.UtcNow.AddMinutes(15)));
        await security.NoteAsync(user == null ? SecurityLog.Unknown : Locked(key) ? SecurityLog.Locked : SecurityLog.Failed, user?.Id, user?.Username ?? "");
        await Task.Delay(400, ct);
    }

    /// <summary>"Authorization: Basic", from an app that sends it with every request.</summary>
    public async Task<CheckedAccount?> CheckBasicAsync(string header, CancellationToken ct)
    {
        string name, password;
        try
        {
            var text = Encoding.UTF8.GetString(Convert.FromBase64String(header.Trim()));
            var colon = text.IndexOf(':');
            if (colon < 1) return null;
            name = text[..colon]; password = text[(colon + 1)..];
        }
        catch (FormatException) { return null; }
        return await Quick("basic", name, password, () => CheckAsync(name, password, ct));
    }

    /// <summary>KOReader never sends the password, only its MD5. What is kept of it here is hashed like a password, when somebody signs in with it.</summary>
    public async Task<CheckedAccount> CheckKoreaderAsync(string? username, string? md5, CancellationToken ct)
    {
        var key = (username ?? "").Trim().ToLowerInvariant();
        if (key.Length == 0 || md5 is not { Length: 32 }) return new(null, "Unauthorized");
        return await Quick("koreader", key, md5.ToLowerInvariant(), async () =>
        {
            if (Locked(key)) return Lock;
            await using var db = await dbf.CreateDbContextAsync(ct);
            var known = await db.Users.AsNoTracking().Where(u => u.KoreaderHash != null && u.Username.ToLower() == key).ToListAsync(ct);
            foreach (var u in known)
                if (Passwords.Verify(md5.ToLowerInvariant(), u.KoreaderHash)) { _failures.TryRemove(key, out _); return u.Disabled ? new(null, "Forbidden", 403) : new(u); }
            await Failed(key, known.FirstOrDefault(), ct);
            return new CheckedAccount(null, "Unauthorized");
        });
    }

    private async Task<CheckedAccount> Quick(string kind, string name, string secret, Func<Task<CheckedAccount>> check)
    {
        var id = Convert.ToHexString(HMACSHA256.HashData(_salt, Encoding.UTF8.GetBytes($"{kind}\n{name.ToLowerInvariant()}\n{secret}")));
        if (_recent.TryGetValue(id, out var hit) && hit.Until > DateTime.UtcNow)
        {
            await using var db = await dbf.CreateDbContextAsync();
            if (await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == hit.UserId && !u.Disabled) is { } known) return new(known);
        }
        if (_refused.TryGetValue(id, out var until) && until > DateTime.UtcNow) return new(null, "Identifiant ou mot de passe invalide.");
        var result = await check();
        if (result.User is { } u)
        {
            if (_recent.Count > 500) _recent.Clear();
            _recent[id] = (u.Id, DateTime.UtcNow.AddMinutes(10));
        }
        else if (result.Status == 401)
        {
            if (_refused.Count > 2000) _refused.Clear();
            _refused[id] = DateTime.UtcNow.AddMinutes(15);
            log.LogInformation("Refused sign-in of {Name} by an app ({Kind})", name.OneLine(), kind);
        }
        return result;
    }

    /// <summary>The password was changed: whatever was remembered of the old one is forgotten.</summary>
    public void Forget() { _recent.Clear(); _refused.Clear(); }

    /// <summary>For KOReader, which signs in with the MD5 of the password.</summary>
    public static void Remember(User user, string password)
    {
        var md5 = Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(password)));
        if (user.KoreaderHash == null || !Passwords.Verify(md5, user.KoreaderHash)) user.KoreaderHash = Passwords.Hash(md5);
    }
}
