using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using Athenaeum.Plugins;

namespace Athenaeum.Links;

/// <summary>A way to reach somebody outside of the site. <see cref="Secret"/> never goes back to the browser.</summary>
/// <param name="Type">"ntfy", "telegram", "discord", "pushover", "mail", "webhook" or "browser".</param>
public record Channel(string Id, string Type)
{
    public string Name { get; init; } = "";
    /// <summary>The server of ntfy, the address of a webhook, the browser's own.</summary>
    public string? Url { get; init; }
    /// <summary>The topic, the number of a chat, the user of Pushover, an address of mail.</summary>
    public string? To { get; init; }
    public string? Secret { get; init; }
    /// <summary>What it is told: "new", "arrived", "asked", "scan", "security", "quay".</summary>
    public List<string> Kinds { get; init; } = [];
    public bool On { get; init; } = true;
    public DateTime? LastAt { get; init; }
    public string? Error { get; init; }
}
public record Address(string Id, string Name, string Mail);
public record Sent(DateTime At, string Title, string To, string? Error);
/// <summary>A service that keeps books or passages too. <see cref="Since"/>: what changed after that goes there.</summary>
public record Mirror(string Secret) { public string? Name { get; init; } public DateTime Since { get; init; } public DateTime? LastAt { get; init; } public string? Error { get; init; } public int Count { get; init; } }
public record Person
{
    public string Language { get; init; } = "en";
    public List<Channel> Channels { get; init; } = [];
    public List<Address> Addresses { get; init; } = [];
    public List<Sent> Sent { get; init; } = [];
    public Mirror? Hardcover { get; init; }
    public Mirror? Readwise { get; init; }
    /// <summary>Their notes are written in the folder that the administrator gave.</summary>
    public bool Vault { get; init; }
    public DateTime VaultAt { get; init; }
}

/// <summary>What each person linked, in a file of their own.</summary>
public class People
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _folder; private readonly ConcurrentDictionary<int, Person> _all = new(); private readonly Lock _gate = new();
    public People(IPluginStorage storage)
    {
        _folder = storage.Folder(LinksPlugin.PluginId);
        foreach (var f in Directory.EnumerateFiles(_folder, "person-*.json")) if (int.TryParse(Path.GetFileNameWithoutExtension(f)[7..], out var id)) try { _all[id] = JsonSerializer.Deserialize<Person>(File.ReadAllBytes(f), Options) ?? new(); } catch (JsonException) { File.Copy(f, $"{f}.{DateTime.UtcNow:yyyyMMddHHmmss}.damaged"); }
    }
    public Person Of(int user) => _all.GetValueOrDefault(user) ?? new();
    public IReadOnlyList<int> Everybody => [.. _all.Keys];
    public Person Change(int user, Func<Person, Person> change)
    {
        lock (_gate) { var now = change(Of(user)); _all[user] = now; var f = Path.Combine(_folder, $"person-{user}.json"); File.WriteAllBytes(f + ".part", JsonSerializer.SerializeToUtf8Bytes(now, Options)); File.Move(f + ".part", f, true); return now; }
    }
    public static string Id() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(5));

    /// <summary>The key with which this server signs what it sends to a browser. Made once: another one would silence every browser.</summary>
    public ECDsa BrowserKey()
    {
        lock (_gate)
        {
            var f = Path.Combine(_folder, "browser-key.txt"); var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            if (File.Exists(f)) key.ImportPkcs8PrivateKey(Convert.FromBase64String(File.ReadAllText(f)), out _); else { File.WriteAllText(f, Convert.ToBase64String(key.ExportPkcs8PrivateKey())); if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(f, UnixFileMode.UserRead | UnixFileMode.UserWrite); }
            return key;
        }
    }
}
