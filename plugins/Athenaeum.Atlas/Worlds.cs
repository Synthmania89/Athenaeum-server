using System.Text.Json;
using Athenaeum.Plugins;

namespace Athenaeum.Atlas;

/// <summary>
/// A place in the story: so far in that book. Whoever has not come to it does not see what it hides. Null: known from the first page. A number below zero is not
/// that of a book here but its rank in the story, -1 for the first: that is how a world travels to another library.
/// </summary>
public record Moment(int Book, double At);

/// <summary>What stands on a map or in the sky. X and Y from 0 to 1 on a map; on a chart of stars, light-years on three axes.</summary>
public record Place
{
    public string Id { get; init; } = "";
    public double X { get; init; }
    public double Y { get; init; }
    public double Z { get; init; }
    public string Name { get; init; } = "";
    /// <summary>"city", "castle", "mountain", "battle"…: the drawing, and the layer it is on.</summary>
    public string Kind { get; init; } = "city";
    public string? Note { get; init; }
    public string? Color { get; init; }
    public Moment? When { get; init; }
}
/// <summary>A way from place to place, or a region: a line of points, closed for a region.</summary>
public record Line
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>"journey", "road", "sea", "area".</summary>
    public string Kind { get; init; } = "journey";
    /// <summary>x, y, x, y…; between stars, their ids are in <see cref="Stops"/>.</summary>
    public double[] Points { get; init; } = [];
    public string[] Stops { get; init; } = [];
    public string? Note { get; init; }
    public string? Color { get; init; }
    /// <summary>From when it is drawn, and when its end is reached: between the two, it goes on as the reader does.</summary>
    public Moment? When { get; init; }
    public Moment? Until { get; init; }
}
public record Fact(string Text, Moment? When = null);
public record Person
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string? Color { get; init; }
    public double? X { get; init; }
    public double? Y { get; init; }
    /// <summary>What is learned about them, each thing in its time.</summary>
    public List<Fact> Facts { get; init; } = [];
    public Moment? When { get; init; }
}
public record Tie(string A, string B, string Name, Moment? When = null);

public record Sheet
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>"map", "stars" or "cast".</summary>
    public string Type { get; init; } = "map";
    /// <summary>For a map: "picture", "earth", "island", "paper", "sea". For stars: "real" (those near the Sun are there) or "empty".</summary>
    public string Back { get; init; } = "paper";
    public string? Picture { get; init; }
    /// <summary>Width over height.</summary>
    public double Ratio { get; init; } = 1.5;
    public int Seed { get; init; }
    public List<Place> Places { get; init; } = [];
    public List<Line> Lines { get; init; } = [];
    public List<Person> People { get; init; } = [];
    public List<Tie> Ties { get; init; } = [];
}
/// <summary>"series" or "item".</summary>
public record Link(string Type, int Id);

public record World
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string? Text { get; init; }
    public int Owner { get; init; }
    /// <summary>Only its owner sees it. Those that are not are looked after by the administrators.</summary>
    public bool Personal { get; init; }
    /// <summary>What it is the world of, in the order of the story.</summary>
    public List<Link> Links { get; init; } = [];
    public List<Sheet> Sheets { get; init; } = [];
    /// <summary>One more at each change: two people, or two tabs, do not write over each other without knowing.</summary>
    public int Rev { get; init; }
    public DateTime At { get; init; } = DateTime.UtcNow;
}

/// <summary>One file for each world, with its pictures beside it, in the folder of the plugin.</summary>
public class Store(IPluginStorage storage)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    private readonly Lock _lock = new(); private Dictionary<string, World>? _all;
    private string Root { get { var d = Path.Combine(storage.Folder(AtlasPlugin.PluginId), "worlds"); Directory.CreateDirectory(d); return d; } }
    public static bool Good(string id) => id.Length is > 5 and < 40 && id.All(char.IsAsciiLetterOrDigit);
    public string Folder(string id) => Good(id) ? Path.Combine(Root, id) : throw new ArgumentException("id");

    private Dictionary<string, World> Load()
    {
        if (_all != null) return _all;
        var all = new Dictionary<string, World>();
        foreach (var d in Directory.EnumerateDirectories(Root))
            try { if (File.Exists(Path.Combine(d, "world.json")) && JsonSerializer.Deserialize<World>(File.ReadAllText(Path.Combine(d, "world.json")), Json) is { } w && w.Id == Path.GetFileName(d)) all[w.Id] = w; } catch (JsonException) { }
        return _all = all;
    }
    public List<World> All { get { lock (_lock) return [.. Load().Values.OrderBy(w => w.Name, StringComparer.CurrentCultureIgnoreCase)]; } }
    public World? Find(string id) { lock (_lock) return Load().GetValueOrDefault(id); }

    /// <summary>Null: somebody changed it since.</summary>
    public World? Save(World w, int? rev)
    {
        lock (_lock)
        {
            var had = Load().GetValueOrDefault(w.Id); if (rev is { } r && had != null && had.Rev != r) return null;
            w = w with { Rev = (had?.Rev ?? 0) + 1, At = DateTime.UtcNow }; var folder = Folder(w.Id); Directory.CreateDirectory(folder); var path = Path.Combine(folder, "world.json");
            File.WriteAllText(path + ".new", JsonSerializer.Serialize(w, Json)); File.Move(path + ".new", path, true);
            // Pictures that no sheet shows any more go, except one that has just been sent.
            var used = w.Sheets.Select(s => s.Picture).ToHashSet();
            foreach (var f in Directory.EnumerateFiles(folder)) if (Path.GetFileName(f) is var n && n != "world.json" && !used.Contains(n) && File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddHours(-2)) File.Delete(f);
            return Load()[w.Id] = w;
        }
    }
    public void Delete(string id) { lock (_lock) { if (Load().Remove(id)) Directory.Delete(Folder(id), true); } }

    // ---------------------------------------------------------------- what comes in is cut to a size, and nothing is taken at its word

    private static string Cut(string? s, int n) { s = (s ?? "").Trim(); return s.Length <= n ? s : s[..n]; }
    private static string? Colour(string? c) => c is { Length: 7 } && c[0] == '#' && c.Skip(1).All(char.IsAsciiHexDigit) ? c : null;
    private static Moment? When(Moment? m) => m == null || m.Book is 0 or < -5000 ? null : m with { At = Math.Clamp(double.IsFinite(m.At) ? m.At : 0, 0, 1) };
    private static double N(double v, double max = 100000) => double.IsFinite(v) ? Math.Clamp(v, -max, max) : 0;
    private static string Key(string? id) => id is { Length: > 0 and < 24 } && id.All(char.IsAsciiLetterOrDigit) ? id : New();
    public static string New() => Guid.NewGuid().ToString("n")[..12];
    /// <summary>The same sheet, with other names for the books.</summary>
    public static Sheet Rename(Sheet s, Func<int, int> book)
    {
        Moment? M(Moment? m) => m == null ? null : book(m.Book) is var b && b != 0 ? m with { Book = b } : null;
        return s with
        {
            Places = [.. s.Places.Select(x => x with { When = M(x.When) })], Lines = [.. s.Lines.Select(x => x with { When = M(x.When), Until = M(x.Until) })], Ties = [.. s.Ties.Select(x => x with { When = M(x.When) })],
            People = [.. s.People.Select(x => x with { When = M(x.When), Facts = [.. x.Facts.Select(f => f with { When = M(f.When) })] })],
        };
    }

    public static Sheet Clean(Sheet s) => s with
    {
        Id = Key(s.Id), Name = Cut(s.Name, 120), Type = s.Type is "stars" or "cast" ? s.Type : "map", Back = s.Back is "picture" or "earth" or "island" or "sea" or "real" or "empty" ? s.Back : "paper",
        Picture = s.Picture is { Length: < 60 } p && p.All(c => char.IsAsciiLetterOrDigit(c) || c == '.') && !p.Contains("..") && p != "world.json" ? p : null, Ratio = Math.Clamp(N(s.Ratio) is var r && r > 0 ? r : 1.5, .2, 6),
        Places = [.. (s.Places ?? []).Take(3000).Select(x => x with { Id = Key(x.Id), Name = Cut(x.Name, 160), Kind = Cut(x.Kind, 20), Note = Cut(x.Note, 6000) is { Length: > 0 } n ? n : null, Color = Colour(x.Color), X = N(x.X), Y = N(x.Y), Z = N(x.Z), When = When(x.When) })],
        Lines = [.. (s.Lines ?? []).Take(1000).Select(x => x with { Id = Key(x.Id), Name = Cut(x.Name, 160), Kind = Cut(x.Kind, 20), Note = Cut(x.Note, 6000) is { Length: > 0 } n ? n : null, Color = Colour(x.Color), Points = [.. (x.Points ?? []).Take(4000).Select(v => Math.Round(N(v), 5))], Stops = [.. (x.Stops ?? []).Take(400).Where(v => v is { Length: < 24 })], When = When(x.When), Until = When(x.Until) })],
        People = [.. (s.People ?? []).Take(1000).Select(x => x with { Id = Key(x.Id), Name = Cut(x.Name, 160), Color = Colour(x.Color), X = x.X is { } a ? N(a) : null, Y = x.Y is { } b ? N(b) : null, When = When(x.When), Facts = [.. (x.Facts ?? []).Take(300).Select(f => new Fact(Cut(f.Text, 3000), When(f.When))).Where(f => f.Text.Length > 0)] })],
        Ties = [.. (s.Ties ?? []).Take(4000).Where(x => x.A is { Length: < 24 } && x.B is { Length: < 24 }).Select(x => x with { Name = Cut(x.Name, 120), When = When(x.When) })],
    };
}
