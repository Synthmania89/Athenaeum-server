using System.Text.Json;
using System.Text.Json.Serialization;
using AthenaeumServer.Data;

namespace AthenaeumServer.Scanning;

/// <summary>What a folder of a library stands for.</summary>
public enum FolderRole
{
    /// <summary>An author, an artist, a studio or a collection: the books in it say which.</summary>
    Auto = 0,
    Collection = 1, Author = 2, Studio = 3, Artist = 4,
    /// <summary>A series, a saga, a trilogy: the books lie in it.</summary>
    Series = 5,
    /// <summary>Nothing by itself: what is in it belongs to the folder above.</summary>
    Pass = 6,
}

/// <summary>
/// How the folders of one library are read, from the top down to the books. Without a choice of the administrator, that of its kind: a collection, then a
/// series, for comics; an author, a collection, then a series, for books and audiobooks.
/// </summary>
public sealed record Layout
{
    /// <summary>One role for each floor. A chain of folders that is shorter keeps the last ones: with one folder above the books, it is a series.</summary>
    public List<FolderRole> Levels { get; init; } = [];
    /// <summary>What the books say has a word too: a folder that is not named after the author of any of its books is not that of an author.</summary>
    public bool Smart { get; init; } = true;
    /// <summary>Folders deeper than this belong to the one above.</summary>
    public int Depth { get; init; } = 6;
    /// <summary>Folders of collections, and those of authors, artists and studios, are kept as such.</summary>
    public bool Collections { get; init; } = true;
    public bool People { get; init; } = true;
    /// <summary>A book that lies directly in the folder of a collection or of an author: "alone" there, or in a "series" with the others that do.</summary>
    public string Loose { get; init; } = "alone";
    /// <summary>For audiobooks: a folder is a book ("folder"), each file is one ("file"), or their names and sizes say it ("auto").</summary>
    public string Audio { get; init; } = "auto";
    /// <summary>Names that say it all, "*" for anything: "* Collection" is a collection, "_old" is skipped.</summary>
    public Dictionary<string, FolderRole> Names { get; init; } = [];
    /// <summary>What an administrator said of one folder. The path is that inside the library, with "/".</summary>
    public Dictionary<string, FolderRole> Folders { get; init; } = [];
    /// <summary>As before 3.0: every folder that holds books is a series, and nothing stands above it.</summary>
    public bool Classic { get; init; }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static Layout Default(LibraryKind kind) => new()
    {
        Levels = kind switch
        {
            LibraryKind.Comic => [FolderRole.Collection, FolderRole.Series],
            LibraryKind.Manga => [FolderRole.Auto, FolderRole.Series],
            LibraryKind.Podcast => [FolderRole.Series],
            _ => [FolderRole.Author, FolderRole.Collection, FolderRole.Series],
        },
    };

    /// <summary>That of a library. What cannot be read is taken for no choice at all.</summary>
    public static Layout Of(Library lib)
    {
        if (string.IsNullOrWhiteSpace(lib.Layout) || lib.Kind == LibraryKind.Podcast) return Default(lib.Kind);
        try { return JsonSerializer.Deserialize<Layout>(lib.Layout, Json) is { } l ? Tidy(l, lib.Kind) : Default(lib.Kind); }
        catch (JsonException) { return Default(lib.Kind); }
    }

    /// <summary>What to keep in the table. Null: the usual one of the kind.</summary>
    public string? Text(LibraryKind kind)
    {
        var mine = JsonSerializer.Serialize(Tidy(this, kind), Json);
        return mine == JsonSerializer.Serialize(Tidy(Default(kind), kind), Json) ? null : mine;
    }

    private static Layout Tidy(Layout l, LibraryKind kind)
    {
        static string Rel(string path) => string.Join('/', path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(p => p is not ("." or "..")));
        // The books are under the series: nothing comes after it.
        var levels = (l.Levels ?? []).Where(r => r != FolderRole.Pass && Enum.IsDefined(r)).TakeWhile(r => r != FolderRole.Series).Take(5).ToList();
        if (levels.Count > 0 || (l.Levels?.Contains(FolderRole.Series) ?? false)) levels.Add(FolderRole.Series); else levels = Default(kind).Levels;
        return l with
        {
            Levels = levels, Depth = Math.Clamp(l.Depth, 1, 12), Loose = l.Loose == "series" ? "series" : "alone", Audio = l.Audio is "folder" or "file" ? l.Audio : "auto",
            Names = (l.Names ?? []).Where(n => n.Key.Trim(' ', '*').Length > 0 && n.Key.Length <= 120).Take(60).DistinctBy(n => n.Key.Trim().ToLowerInvariant()).ToDictionary(n => n.Key.Trim(), n => n.Value),
            Folders = (l.Folders ?? []).Select(f => (Key: Rel(f.Key), f.Value)).Where(f => f.Key.Length > 0).DistinctBy(f => f.Key).OrderBy(f => f.Key, StringComparer.Ordinal).ToDictionary(f => f.Key, f => f.Value),
        };
    }

    public static bool Person(FolderRole r) => r is FolderRole.Author or FolderRole.Studio or FolderRole.Artist;
    public static bool Holds(FolderRole r) => r == FolderRole.Collection || Person(r);
}
