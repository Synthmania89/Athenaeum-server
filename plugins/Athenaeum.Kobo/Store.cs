using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Athenaeum.Plugins;

namespace Athenaeum.Kobo;

/// <summary>What the device has of a book: the book as it was told, and the last place that went to it.</summary>
public record Had(string Stamp, DateTime PlaceAt);
/// <summary>A shelf of the device, that fills itself with a filter of the pages: "state=want".</summary>
public record Shelf(string Id, string Name, string Query);
public record Line(DateTime At, string What, int Count);

public record Device(string Id, int User, string Name, string Secret)
{
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime? SeenAt { get; init; }
    /// <summary>How the device calls itself: its annotations come without the address that was given to it.</summary>
    public string? Serial { get; init; }
    public string? Model { get; init; }
    public List<Shelf> Shelves { get; init; } = [];
    /// <summary>Books that were sent one by one.</summary>
    public List<int> Books { get; init; } = [];
    /// <summary>Those that were thrown away on the device: they do not come back by themselves.</summary>
    public List<int> Out { get; init; } = [];
    /// <summary>The Kobo shop goes on working on the device.</summary>
    public bool Shop { get; init; } = true;
    public bool Passages { get; init; } = true;
    // ---- what it has
    public int Turn { get; init; }
    public Dictionary<int, Had> Has { get; init; } = [];
    public Dictionary<string, string> Tags { get; init; } = [];
    /// <summary>What was sent and is not known to have arrived: it counts when the device comes back with this turn.</summary>
    public Dictionary<int, Had?> Going { get; init; } = [];
    public Dictionary<string, string?> GoingTags { get; init; } = [];
    public List<Line> Log { get; init; } = [];
}

/// <summary>The devices, in one file. Their secret is kept as a digest: whoever reads the file cannot pass for one of them.</summary>
public class Store
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    private readonly string _file; private readonly ConcurrentDictionary<string, Device> _all = new(); private readonly Lock _gate = new(); private readonly Timer _later;
    public string Folder { get; }

    public Store(IPluginStorage storage)
    {
        Folder = storage.Folder(KoboPlugin.PluginId); _file = Path.Combine(Folder, "devices.json"); _later = new(_ => Write(), null, Timeout.Infinite, Timeout.Infinite);
        if (!File.Exists(_file)) return;
        try { foreach (var d in JsonSerializer.Deserialize<List<Device>>(File.ReadAllBytes(_file), Options) ?? []) _all[d.Id] = d; } catch (JsonException) { File.Copy(_file, $"{_file}.{DateTime.UtcNow:yyyyMMddHHmmss}.damaged"); }
    }
    private void Write() { lock (_gate) { File.WriteAllBytes(_file + ".part", JsonSerializer.SerializeToUtf8Bytes(_all.Values.ToList(), Options)); File.Move(_file + ".part", _file, true); } }

    public static string Digest(string secret) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
    public static string Secret() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(20));
    public IEnumerable<Device> Of(int user) => _all.Values.Where(d => d.User == user).OrderBy(d => d.CreatedAt);
    public Device? Get(string id) => _all.GetValueOrDefault(id);
    public Device? By(string secret) { if (secret.Length is < 30 or > 60) return null; var d = Encoding.ASCII.GetBytes(Digest(secret)); return _all.Values.FirstOrDefault(x => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(x.Secret), d)); }
    public Device? BySerial(string? serial) => serial is { Length: >= 16 } ? _all.Values.FirstOrDefault(x => x.Serial == Digest(serial)) : null;
    public void Put(Device d) { _all[d.Id] = d; Write(); }
    public void Drop(string id) { _all.TryRemove(id, out _); Write(); }
    /// <summary>Small changes, many in a row while a device talks: written a little later, together.</summary>
    public Device? Change(string id, Func<Device, Device> change)
    {
        lock (_gate) { if (!_all.TryGetValue(id, out var d)) return null; d = change(d); _all[id] = d; _later.Change(1500, Timeout.Infinite); return d; }
    }
}
