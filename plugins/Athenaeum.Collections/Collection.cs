using System.Text.Json;
using System.Text.Json.Serialization;
using Athenaeum.Plugins;

namespace Athenaeum.Collections;

/// <summary>
/// A series or a book that somebody put in by hand. Its number changes when a saga gets a page of its own or when a file is replaced: what is kept
/// next to it finds it again.
/// </summary>
public record Member(string Type, int Id)
{
    public DateTime At { get; init; } = DateTime.UtcNow;
    public string? Title { get; init; }
    public string? Author { get; init; }
    public MediaKind? Kind { get; init; }
    /// <summary>For a series: some of its books.</summary>
    public List<int>? Books { get; init; }
    [JsonIgnore] public string Key => Type == "series" ? $"s{Id}" : $"i{Id}";
}

/// <summary>Where a picture comes from: "own" (sent by somebody, <see cref="V"/> changes with it), or the cover or banner of a "series" or a "book".</summary>
public record Picture(string From, int? Id = null, string? V = null, string? Type = null);

/// <summary>What comes in by itself: the books that agree with every line that is filled.</summary>
public record Rules
{
    public bool On { get; init; }
    public List<string> Words { get; init; } = [];
    public List<string> People { get; init; } = [];
    public List<string> Genres { get; init; } = [];
    public List<string> Kinds { get; init; } = [];
    public List<int> Libraries { get; init; } = [];
    public int? From { get; init; }
    public int? To { get; init; }
    /// <summary>A filter of the pages, as in their address: "genre=Fantasy&amp;state=unread". What is read or not is that of the person who looks.</summary>
    public string? Filter { get; init; }
}

/// <summary>
/// A folder that makes this collection. Name: what the server called it the last time, to know that somebody gave it another name there. Those of one
/// name in several libraries make one collection.
/// </summary>
public record FolderOf(int Id, int Library, string Folder, string Name);

public record Collection(string Id, string Kind, string Name)
{
    public List<FolderOf> Folders { get; init; } = [];
    /// <summary>One that a folder makes, and that an administrator does not want: kept, so that the next scan does not bring it back.</summary>
    public bool Hidden { get; init; }
    public string? Text { get; init; }
    public int Owner { get; init; }
    /// <summary>Only its owner sees it.</summary>
    public bool Personal { get; init; }
    /// <summary>The accounts to which its owner shows it, although it is personal.</summary>
    public List<int> With { get; init; } = [];
    /// <summary>For the accounts that see 18+ content only.</summary>
    public bool Adult { get; init; }
    public Picture? Cover { get; init; }
    public Picture? Banner { get; init; }
    public List<Member> Members { get; init; } = [];
    public Rules? Rules { get; init; }
    /// <summary>Taken out by hand, although the rules find them: "s12", "i345".</summary>
    public List<string> Left { get; init; } = [];
    /// <summary>"year", "name", "added", or "hand" for the order of the members.</summary>
    public string Order { get; init; } = "year";
    /// <summary>Each saga in a row of its own ("rows"), or a cover for each ("covers"); "auto" chooses by their number.</summary>
    public string Sagas { get; init; } = "auto";
    public bool Home { get; init; } = true;
    public int Place { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; init; } = DateTime.UtcNow;

    [JsonIgnore] public bool Listen => Kind == "listen";
    public bool Accepts(MediaKind kind) => Listen == (kind == MediaKind.Podcast);
}

/// <summary>The collections, in one file of the plugin's folder, and the pictures that were sent for them beside it.</summary>
public class Store
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, WriteIndented = true, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };
    private readonly string _folder, _file;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private List<Collection> _all = [];

    public Store(IPluginStorage storage)
    {
        _folder = storage.Folder(CollectionsPlugin.PluginId);
        _file = Path.Combine(_folder, "collections.json");
        if (!File.Exists(_file)) return;
        try { _all = JsonSerializer.Deserialize<List<Collection>>(File.ReadAllBytes(_file), Options) ?? []; }
        catch (JsonException)
        {
            // Kept aside, rather than written over by the next collection.
            File.Copy(_file, $"{_file}.{DateTime.UtcNow:yyyyMMddHHmmss}.damaged");
        }
    }

    public IReadOnlyList<Collection> All => _all;
    public Collection? Get(string id) => _all.FirstOrDefault(c => c.Id == id);

    /// <summary>Changes the list, and writes it before anybody sees it.</summary>
    public async Task<T> ChangeAsync<T>(Func<List<Collection>, T> change)
    {
        await _lock.WaitAsync();
        try
        {
            var next = _all.ToList();
            var answer = change(next);
            var part = _file + ".part";
            await File.WriteAllBytesAsync(part, JsonSerializer.SerializeToUtf8Bytes(next, Options));
            File.Move(part, _file, overwrite: true);
            _all = next;
            return answer;
        }
        finally { _lock.Release(); }
    }

    public Task<Collection?> UpdateAsync(string id, Func<Collection, Collection> change, bool touch = true) => ChangeAsync(all =>
    {
        var at = all.FindIndex(c => c.Id == id);
        if (at < 0) return null;
        return all[at] = change(all[at]) with { UpdatedAt = touch ? DateTime.UtcNow : all[at].UpdatedAt };
    });

    // ------------------------------------------------------------ pictures

    private static readonly (string Ext, string Mime, byte[] Start, byte[]? At8)[] Formats =
    [
        (".webp", "image/webp", "RIFF"u8.ToArray(), "WEBP"u8.ToArray()), (".jpg", "image/jpeg", [0xFF, 0xD8, 0xFF], null), (".png", "image/png", [0x89, 0x50, 0x4E, 0x47], null),
    ];

    public (string Path, string Mime)? PictureFile(string id, string which) =>
        Formats.Select(f => (Path: Path.Combine(_folder, $"{id}-{which}{f.Ext}"), f.Mime)).Where(f => File.Exists(f.Path)).Select(f => ((string, string)?)f).FirstOrDefault();

    /// <summary>False when it is not a picture.</summary>
    public async Task<bool> SavePictureAsync(string id, string which, byte[] data)
    {
        var format = Formats.FirstOrDefault(f => data.Length > 12 && data.AsSpan().StartsWith(f.Start) && (f.At8 == null || data.AsSpan(8).StartsWith(f.At8)));
        if (format.Ext == null) return false;
        DropPicture(id, which);
        await File.WriteAllBytesAsync(Path.Combine(_folder, $"{id}-{which}{format.Ext}"), data);
        return true;
    }

    public void DropPicture(string id, string which)
    {
        while (PictureFile(id, which) is { } old) File.Delete(old.Path);
    }
}
