using System.Collections.Concurrent;
using System.Text.Json;
using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Auth;

/// <summary>
/// Keeps a local copy of portal users (created the first time a token is seen) and answers
/// "which libraries may this user open" from memory.
/// </summary>
public class UserService(IDbContextFactory<AppDb> dbf)
{
    private readonly ConcurrentDictionary<int, DateTime> _touched = new();
    private readonly ConcurrentDictionary<int, HashSet<int>> _access = new();
    private volatile List<Library>? _libraries;

    private readonly ConcurrentDictionary<int, string> _speaks = new();
    /// <summary>What the browser of somebody asks for first, as long as they have not chosen the language of the interface themselves.</summary>
    public void Hears(int userId, string? accepted) { if (accepted is { Length: >= 2 } && Metadata.Languages.Two(accepted[..2]) is { Length: 2 } two && two.All(char.IsAsciiLetter)) _speaks[userId] = two; }
    /// <summary>The language this person reads in: the one they chose, else that of their browser.</summary>
    public string? TongueOf(int userId, UserPreferences? known = null) => Metadata.Languages.Two((known ?? Preferences(userId)).Language) ?? _speaks.GetValueOrDefault(userId);

    public async Task TouchAsync(TokenPayload p)
    {
        if (_touched.TryGetValue(p.Uid, out var last) && DateTime.UtcNow - last < TimeSpan.FromMinutes(5)) return;
        _touched[p.Uid] = DateTime.UtcNow;
        await using var db = await dbf.CreateDbContextAsync();
        var u = await db.Users.FindAsync(p.Uid);
        if (u == null) db.Users.Add(new User { Id = p.Uid, Username = p.Name, Role = p.Role });
        else { if (u.PasswordHash == null) { u.Username = p.Name; if (!u.RoleSetHere) u.Role = p.Role; } u.LastSeenAt = DateTime.UtcNow; }
        // Role and rights were read before the account existed here, or have just changed on the portal.
        var changed = db.ChangeTracker.Entries<User>().Any(e => e.State == EntityState.Added || e.Property(x => x.Role).IsModified);
        await db.SaveChangesAsync();
        if (changed) { _states.TryRemove(p.Uid, out _); _access.TryRemove(p.Uid, out _); }
    }

    /// <summary>What a library does differently: from where a book is one that somebody reads, and from where it is read.</summary>
    public Scanning.Rules RulesOf(int library) => Libraries().Find(l => l.Id == library) is { } l ? Scanning.Rules.Of(l) : new();

    public List<Library> Libraries()
    {
        var libs = _libraries;
        if (libs != null) return libs;
        using var db = dbf.CreateDbContext();
        return _libraries = db.Libraries.AsNoTracking().OrderBy(l => l.SortOrder).ThenBy(l => l.Name).ToList();
    }

    /// <summary>May this account see 18+ content?</summary>
    public Sight SeesAdult(int userId) => State(userId).Eyes;
    /// <summary>May this account do that? Administrators may do everything.</summary>
    public bool May(System.Security.Claims.ClaimsPrincipal who, Rights right) => who.IsAdmin() || (State(who.UserId()).Rights & right) == right;

    /// <summary>For the interface: what buttons to show.</summary>
    public string[] RightsOf(System.Security.Claims.ClaimsPrincipal who) => [.. new[] { Rights.Download, Rights.Ask, Rights.Add, Rights.Shelve, Rights.Edit, Rights.Delete }.Where(r => May(who, r)).Select(r => r.ToString().ToLowerInvariant())];
    /// <summary>May this account open this book (or series) of this library?</summary>
    public bool CanOpen(int userId, int libraryId, bool adult) => AllowedLibraryIds(userId).Contains(libraryId) && (!adult || SeesAdult(userId));

    /// <summary>Libraries this user may open: the rule set for that person, else every visible one, adult libraries only for those who may see 18+ content.</summary>
    public HashSet<int> AllowedLibraryIds(int userId)
    {
        if (KeyScope.Now is { Libraries: { } only }) { var all = Whole(userId); return [.. all.Where(only.Contains)]; }
        return Whole(userId);
    }

    private HashSet<int> Whole(int userId)
    {
        if (_access.TryGetValue(userId, out var cached)) return cached;
        using var db = dbf.CreateDbContext();
        var rules = db.UserLibraryAccess.AsNoTracking().Where(a => a.UserId == userId).ToDictionary(a => a.LibraryId, a => a.Allowed);
        var adult = SeesAdult(userId);
        var set = Libraries().Where(l => l.Visible && (rules.TryGetValue(l.Id, out var allowed) ? allowed : !l.Adult || adult)).Select(l => l.Id).ToHashSet();
        _access[userId] = set;
        return set;
    }

    /// <summary>Allowed libraries minus the ones the user chose to hide from their own home page.</summary>
    public HashSet<int> HomeLibraryIds(int userId)
    {
        var allowed = new HashSet<int>(AllowedLibraryIds(userId));
        foreach (var id in Preferences(userId).HiddenLibraries) allowed.Remove(id);
        return allowed;
    }

    public UserPreferences Preferences(int userId)
    {
        using var db = dbf.CreateDbContext();
        var json = db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.Preferences).FirstOrDefault();
        try { return JsonSerializer.Deserialize<UserPreferences>(json ?? "{}", JsonOpts) ?? new(); } catch { return new(); }
    }

    /// <summary>False: more than choices take. The database is not a place to keep files.</summary>
    public async Task<bool> SavePreferencesAsync(int userId, UserPreferences prefs)
    {
        var json = JsonSerializer.Serialize(prefs, JsonOpts);
        if (json.Length > 1_000_000) return false;
        await using var db = await dbf.CreateDbContextAsync();
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.Preferences, json));
        return true;
    }

    private readonly SemaphoreSlim choosing = new(1, 1);

    /// <summary>One choice or a few, put among the others. One at a time: two devices that choose together lose nothing.</summary>
    public async Task<bool> ChangePreferencesAsync(int userId, PreferenceChanges changes)
    {
        await choosing.WaitAsync();
        try
        {
            var p = Preferences(userId);
            if (changes.HiddenLibraries is { } hidden) p.HiddenLibraries = hidden;
            p.Theme = changes.Theme ?? p.Theme; p.Font = changes.Font ?? p.Font; p.Language = changes.Language ?? p.Language;
            foreach (var (key, value) in changes.Reader ?? [])
                if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) p.Reader.Remove(key); else p.Reader[key] = value;
            return await SavePreferencesAsync(userId, p);
        }
        finally { choosing.Release(); }
    }

    /// <summary>Call after any change to libraries or access rules.</summary>
    public void Invalidate()
    {
        _libraries = null;
        _access.Clear();
        _states.Clear();
        SightGuard.Forget();
    }

    private readonly ConcurrentDictionary<int, UserState> _states = new();

    /// <summary>Disabled flag and, for local accounts, the current role (a token keeps the role it was issued with).</summary>
    public UserState State(int uid) => _states.GetOrAdd(uid, id =>
    {
        using var db = dbf.CreateDbContext();
        var u = db.Users.AsNoTracking().FirstOrDefault(x => x.Id == id);
        // An account of this server that is not there any more: a session or a key of it opens nothing.
        if (u == null && id >= LocalAccountEndpoints.FirstLocalId) return new UserState(true, "user", null, null);
        return new UserState(u?.Disabled ?? false, u != null && (u.PasswordHash != null || u.RoleSetHere) ? u.Role : null, u?.Username, u?.AvatarUrl, u?.SeesAdult ?? false, u is { SeesAdult: true, AdultInBanner: true },
            u is { PasswordHash: not null, SessionsFrom: { } from } ? new DateTimeOffset(DateTime.SpecifyKind(from, DateTimeKind.Utc)).ToUnixTimeSeconds() : null, u?.Role)
        { Eyes = new(u?.SeesAdult ?? false, u is { IsAdmin: false } ? u.MaxAge : null, u?.Unrated ?? true, u is { IsAdmin: false } ? u.HiddenGenres : null), Rights = u == null ? Rights.Usual : (Rights)u.Rights, Since = u?.FirstSeenAt };
    });

    public static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);
}

public class UserPreferences
{
    public List<int> HiddenLibraries { get; set; } = [];
    /// <summary>Theme, font and language follow the user to every browser; null = the server defaults.</summary>
    public string? Theme { get; set; }
    public string? Font { get; set; }
    public string? Language { get; set; }
    /// <summary>Free-form reader / player settings owned by the frontend (direction, fit, speed, sleep...).</summary>
    public Dictionary<string, JsonElement> Reader { get; set; } = [];
}

/// <summary>What changed in <see cref="UserPreferences"/>: the rest stays as it is. A reader or plugin value that is null goes away.</summary>
public class PreferenceChanges
{
    public List<int>? HiddenLibraries { get; set; }
    public string? Theme { get; set; }
    public string? Font { get; set; }
    public string? Language { get; set; }
    public Dictionary<string, JsonElement>? Reader { get; set; }
}

public record UserState(bool Disabled, string? LocalRole, string? Name, string? Avatar, bool Adult = false, bool AdultInBanner = false, long? SessionsFrom = null, string? Role = null)
{
    /// <summary>When they came for the first time.</summary>
    public DateTime? Since { get; init; }
    /// <summary>What they may see.</summary>
    public Sight Eyes { get; init; }
    public Rights Rights { get; init; } = Rights.Usual;
}
