using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Athenaeum.Plugins;

namespace Athenaeum.Requests;

/// <summary>What is asked for. Shelfarr calls them "ebook", "audiobook" and "comicbook".</summary>
public static class Types
{
    public const string Ebook = "ebook", Audiobook = "audiobook", Comic = "comicbook", Manga = "manga";
    public static readonly string[] All = [Ebook, Audiobook, Comic, Manga];
    public static MediaKind Kind(string type) => type switch { Audiobook => MediaKind.Audiobook, Comic => MediaKind.Comic, Manga => MediaKind.Manga, _ => MediaKind.Book };
}

/// <summary>Steps of a request, in the words of the interface.</summary>
public static class Steps
{
    /// <summary>Waits for an administrator.</summary>
    public const string Waiting = "waiting";
    public const string Searching = "searching", NotFound = "notfound", Attention = "attention", Downloading = "downloading", Importing = "importing";
    /// <summary>Downloaded and filed; <see cref="BookRequest.ItemId"/> once Athenaeum has it in a library.</summary>
    public const string Arrived = "arrived";
    public const string Failed = "failed", Declined = "declined", Cancelled = "cancelled";
    public static bool Followed(string s) => s is Searching or NotFound or Attention or Downloading or Importing;
    public static bool Open(string s) => s == Waiting || Followed(s);
}

/// <summary>One request. <see cref="Payload"/> is what the service needs to add the book, kept until it is sent.</summary>
public record BookRequest
{
    public required string Id { get; init; }
    public int UserId { get; init; }
    public string UserName { get; init; } = "";
    public string Type { get; init; } = Types.Ebook;
    public string Title { get; init; } = "";
    public string? Author { get; init; }
    public int? Year { get; init; }
    public string? Cover { get; init; }
    /// <summary>"shelfarr", "readarr", "readarrAudio" (a second Readarr), an application of <see cref="LinkStore.Known"/>, or "free".</summary>
    public string Service { get; init; } = "";
    /// <summary>Id of the book at the source (work_id, foreignBookId).</summary>
    public string Work { get; init; } = "";
    public string? Language { get; init; }
    public JsonElement? Payload { get; init; }
    /// <summary>Id of the request in Shelfarr, or of the book in Readarr.</summary>
    public int? RemoteId { get; init; }
    /// <summary>What the applications for comics and manga call the series: not always a number.</summary>
    public string? RemoteKey { get; init; }
    /// <summary>The library where the plugin itself puts the book; null: the first of its kind.</summary>
    public int? Into { get; init; }
    public string Status { get; init; } = Steps.Waiting;
    /// <summary>What the service says when something is wrong.</summary>
    public string? Detail { get; init; }
    public int? ItemId { get; init; }
    public int? LibraryId { get; init; }
    public bool Seen { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; init; } = DateTime.UtcNow;
    public DateTime? ArrivedAt { get; init; }
}

/// <summary>requests.json and key.txt in the plugin's own folder, written atomically.</summary>
public class RequestStore(IPluginStorage storage)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly Lock _lock = new();
    private List<BookRequest>? _all;
    private string? _key;

    private string File(string name) => Path.Combine(storage.Folder(RequestsPlugin.PluginId), name);

    private List<BookRequest> Load()
    {
        if (_all != null) return _all;
        var path = File("requests.json");
        if (!System.IO.File.Exists(path)) return _all = [];
        try { return _all = JsonSerializer.Deserialize<List<BookRequest>>(System.IO.File.ReadAllText(path), Json) ?? []; }
        catch (JsonException)
        {
            // Never overwrite a file that could not be read: keep it aside.
            System.IO.File.Move(path, File($"requests-unreadable-{DateTime.Now:yyyyMMddHHmmss}.json"), true);
            return _all = [];
        }
    }

    private void Save()
    {
        var path = File("requests.json");
        System.IO.File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(_all, Json), new UTF8Encoding(false));
        System.IO.File.Move(path + ".tmp", path, true);
    }

    public List<BookRequest> All() { lock (_lock) return Load().ToList(); }
    public BookRequest? Get(string id) { lock (_lock) return Load().FirstOrDefault(r => r.Id == id); }

    /// <summary>Adds a request unless the same book is already on its way; returns the one that exists.</summary>
    public (BookRequest Request, bool Added) Add(BookRequest r, Func<BookRequest, bool> same)
    {
        lock (_lock)
        {
            var there = Load().FirstOrDefault(x => Steps.Open(x.Status) && same(x));
            if (there != null) return (there, false);
            _all!.Add(r);
            Save();
            return (r, true);
        }
    }

    /// <summary>Changes one request; the date moves only when something did.</summary>
    public BookRequest? Update(string id, Func<BookRequest, BookRequest> change)
    {
        lock (_lock)
        {
            var i = Load().FindIndex(r => r.Id == id);
            if (i < 0) return null;
            var after = change(_all![i]);
            if (after == _all[i]) return after;
            if (after.Status != _all[i].Status) after = after with { UpdatedAt = DateTime.UtcNow };
            _all[i] = after;
            Save();
            return after;
        }
    }

    public bool Remove(string id)
    {
        lock (_lock)
        {
            if (Load().RemoveAll(r => r.Id == id) == 0) return false;
            Save();
            return true;
        }
    }

    /// <summary>The key Shelfarr and Readarr use to talk to Athenaeum: made once, only good for this plugin.</summary>
    public string Key
    {
        get
        {
            lock (_lock)
            {
                if (_key != null) return _key;
                var path = File("key.txt");
                if (System.IO.File.Exists(path) && System.IO.File.ReadAllText(path).Trim() is { Length: > 20 } saved) return _key = saved;
                return _key = NewKey();
            }
        }
    }

    public string NewKey()
    {
        lock (_lock)
        {
            _key = "ath_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(20));
            System.IO.File.WriteAllText(File("key.txt"), _key);
            return _key;
        }
    }

    public bool IsKey(string? given) => given != null &&
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(given)), SHA256.HashData(Encoding.UTF8.GetBytes(Key)));
}
