using System.Collections.Concurrent;
using System.Text.Json;
using Athenaeum.Plugins;

namespace Athenaeum.Journal;

/// <summary>A dated line that somebody writes about a book, for themselves.</summary>
public record Entry(string Id, int ItemId, string Book, DateTime At, string Text, double? Percent = null, DateTime? Edited = null);

/// <summary>What somebody aims at: nothing, unless they say so.</summary>
public record Goals
{
    /// <summary>In a year: books finished, hours read and listened to.</summary>
    public int Books { get; init; }
    public int Hours { get; init; }
    /// <summary>From how many minutes a day counts for the streak.</summary>
    public int Minutes { get; init; } = 5;
    /// <summary>One day off in a week does not end the streak.</summary>
    public bool Rest { get; init; } = true;
}

/// <summary>What this plugin keeps about one person, besides the journal of the server.</summary>
public record Mine
{
    public Goals Goals { get; init; } = new();
    public List<Entry> Notes { get; init; } = [];
    /// <summary>The challenge chosen for a month: "2026-12" and its name.</summary>
    public Dictionary<string, string> Challenges { get; init; } = [];
    /// <summary>The three badges shown first.</summary>
    public List<string> Shelf { get; init; } = [];
    /// <summary>The books that somebody does not want to be offered again.</summary>
    public List<int> NotThese { get; init; } = [];
}

/// <summary>One file for each person in the folder of the plugin, written whole or not at all.</summary>
public class Store(IPluginStorage storage)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly ConcurrentDictionary<int, Mine> _all = new();
    private readonly Lock _lock = new();
    private string Path(int user) { var d = System.IO.Path.Combine(storage.Folder(JournalPlugin.PluginId), "people"); Directory.CreateDirectory(d); return System.IO.Path.Combine(d, $"{user}.json"); }

    public Mine Of(int user) => _all.GetOrAdd(user, u =>
    {
        try { return File.Exists(Path(u)) ? JsonSerializer.Deserialize<Mine>(File.ReadAllText(Path(u)), Json) ?? new() : new(); }
        // A file that cannot be read is put aside, not written over.
        catch (JsonException) { File.Move(Path(u), Path(u) + ".broken", true); return new(); }
    });

    public Mine Change(int user, Func<Mine, Mine> change)
    {
        lock (_lock)
        {
            var now = change(Of(user)); var path = Path(user);
            File.WriteAllText(path + ".new", JsonSerializer.Serialize(now, Json)); File.Move(path + ".new", path, true);
            return _all[user] = now;
        }
    }

    public void Erase(int user) { lock (_lock) { _all.TryRemove(user, out _); foreach (var end in new[] { "", ".broken", ".new" }) File.Delete(Path(user) + end); } }
}
