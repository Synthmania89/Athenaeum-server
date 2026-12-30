using System.Text.Json;
using AthenaeumServer.Data;

namespace AthenaeumServer.Api;

/// <summary>A shelf in its place, shown or not.</summary>
public sealed record ShelfOn(string Key, bool On = true);
/// <summary>The shelves of one author, artist, studio or collection, when they are not those of the library.</summary>
public sealed record MakerView(List<ShelfOn>? Parts = null, int? Rows = null, string? Name = null);

/// <summary>How a library is shown when somebody opens it. Each library has its own, whatever its kind; a person may still turn the page to the grid and back.</summary>
public sealed record LibraryView
{
    /// <summary>"shelves" or "grid".</summary>
    public string Mode { get; init; } = "shelves";
    /// <summary>"author", "artist", "studio", "series" or "collection".</summary>
    public string By { get; init; } = "author";
    /// <summary>In which order, until somebody chooses another one: one of <see cref="Sorts"/>. The shelves know the first five.</summary>
    public string Sort { get; init; } = "name";
    /// <summary>How many rows of covers a shelf has: one, two or three.</summary>
    public int Rows { get; init; } = 1;
    /// <summary>The picture of what is looked at, out of focus behind the page.</summary>
    public bool Backdrop { get; init; } = true;
    /// <summary>The shelves at the top of the page.</summary>
    public List<ShelfOn> Top { get; init; } = [];
    /// <summary>What an author has, in this order.</summary>
    public List<ShelfOn> Parts { get; init; } = [];
    /// <summary>By the key of the person ("ivystone"), or "g12" for a collection.</summary>
    public Dictionary<string, MakerView> Makers { get; init; } = [];

    public static readonly string[] Ways = ["author", "artist", "studio", "series", "collection"];
    public static readonly string[] Sorts = ["name", "added", "year", "count", "random", "updated", "released", "author", "rating"];
    private static readonly string[] Tops = ["continue", "added", "released"], AllParts = ["trilogy", "saga", "series", "alone", "added"];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    public static LibraryView Default(LibraryKind kind) => new()
    {
        // A podcast has its page of shows, with what came out last on them.
        Mode = kind == LibraryKind.Podcast ? "grid" : "shelves", By = kind is LibraryKind.Book or LibraryKind.Audiobook ? "author" : "series",
        Top = [new("continue"), new("added"), new("released", false)],
        Parts = [new("trilogy"), new("saga"), new("series"), new("alone"), new("added", false)],
    };

    public static LibraryView Of(Library lib)
    {
        if (string.IsNullOrWhiteSpace(lib.View)) return Default(lib.Kind);
        try { return JsonSerializer.Deserialize<LibraryView>(lib.View, Json) is { } v ? Tidy(v, lib.Kind) : Default(lib.Kind); }
        catch (JsonException) { return Default(lib.Kind); }
    }

    /// <summary>What to keep. Null: the usual one.</summary>
    public string? Text(LibraryKind kind)
    {
        var mine = JsonSerializer.Serialize(Tidy(this, kind), Json);
        return mine == JsonSerializer.Serialize(Default(kind), Json) ? null : mine;
    }

    /// <summary>For one author: theirs, over that of the library.</summary>
    public (List<ShelfOn> Parts, int Rows) For(string? maker) => maker != null && Makers.TryGetValue(maker, out var m) ? (m.Parts ?? Parts, m.Rows ?? Rows) : (Parts, Rows);

    private static List<ShelfOn> All(List<ShelfOn>? some, string[] keys, List<ShelfOn> usual)
    {
        var mine = (some ?? []).Where(s => s?.Key != null && keys.Contains(s.Key)).DistinctBy(s => s.Key).ToList();
        // One that is new since this was saved goes to its usual place, at the end.
        return mine.Count == 0 ? usual : [.. mine, .. usual.Where(u => mine.All(m => m.Key != u.Key))];
    }

    private static LibraryView Tidy(LibraryView v, LibraryKind kind)
    {
        var usual = Default(kind);
        return v with
        {
            Mode = v.Mode is "grid" or "shelves" ? v.Mode : usual.Mode, By = Ways.Contains(v.By) ? v.By : usual.By, Sort = Sorts.Contains(v.Sort) ? v.Sort : usual.Sort, Rows = Math.Clamp(v.Rows, 1, 3), Top = All(v.Top, Tops, usual.Top), Parts = All(v.Parts, AllParts, usual.Parts),
            Makers = (v.Makers ?? []).Where(m => m.Key.Length is > 0 and <= 120 && m.Value != null && (m.Value.Parts is { Count: > 0 } || m.Value.Rows != null)).Take(2000)
                .ToDictionary(m => m.Key, m => m.Value with { Parts = m.Value.Parts is { Count: > 0 } p ? All(p, AllParts, usual.Parts) : null, Rows = m.Value.Rows is { } r ? Math.Clamp(r, 1, 3) : null, Name = m.Value.Name is { Length: > 0 } n ? n[..Math.Min(n.Length, 200)] : null }),
        };
    }
}
