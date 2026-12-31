using System.Text.Json;
using System.Text.Json.Nodes;
using Athenaeum.Plugins;

namespace Athenaeum.Atlas;

/// <summary>
/// A place in the story: so far in that book. Whoever has not come to it does not see what it hides. Null: known from the first page. A number below zero is not
/// that of a book here but its rank in the story, -1 for the first: that is how a world travels to another library.
/// </summary>
/// <param name="Chapter">The chapter that tells it, when its author counted them: <paramref name="At"/> is then only a guess, until the chapters of the book that is here are known.</param>
/// <param name="Of">How many chapters that book has.</param>
public record Moment(int Book, double At, int? Chapter = null, int? Of = null);
/// <summary>The words of a thing in other languages: "fr" → "Port-Réal".</summary>
public class Names : Dictionary<string, string>;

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
    /// <summary>What happens there, each thing in its time.</summary>
    public List<Fact>? Told { get; init; }
    /// <summary>1 is always written, 2 when one comes nearer, 3 from close by. Null: as its kind says.</summary>
    public int? Rank { get; init; }
    /// <summary>On a map in relief: what it is built like ("north", "south", "harbour", "keep"…).</summary>
    public string? Look { get; init; }
    public Names? Names { get; init; }
    /// <summary>The note in other languages.</summary>
    public Names? Notes { get; init; }
    public Moment? When { get; init; }
}
/// <summary>On its way, a traveller is at this point at that moment.</summary>
public record Stage(int Point, Moment When);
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
    /// <summary>Where it is in between, for a long journey told over many chapters.</summary>
    public List<Stage>? Stages { get; init; }
    /// <summary>Between stars: the years it leaves and arrives in.</summary>
    public double[]? Years { get; init; }
    public Names? Names { get; init; }
    public Names? Notes { get; init; }
}
/// <param name="Texts">The text in other languages.</param>
public record Fact(string Text, Moment? When = null, Names? Texts = null);
public record Person
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public Names? Names { get; init; }
    public string? Color { get; init; }
    public double? X { get; init; }
    public double? Y { get; init; }
    /// <summary>What is learned about them, each thing in its time.</summary>
    public List<Fact> Facts { get; init; } = [];
    public Moment? When { get; init; }
}
public record Tie(string A, string B, string Name, Moment? When = null, Names? Names = null);

/// <summary>
/// A piece of a map that is drawn from its outlines: "land", "lake", "river", "road", "wall", "forest", "mountain", "swamp", "desert", "snow", "realm" (a country, with its colour).
/// x, y, x, y… from 0 to 1.
/// </summary>
/// <param name="Size">How high, how wide or how well known, 1 to 5.</param>
public record Shape(string Kind, double[] Points, string? Name = null, int? Size = null, string? Color = null, Names? Names = null);
/// <summary>Whose work a sheet is, and under which terms. It is shown under the sheet and goes with it from one server to another.</summary>
public record Credit(string By, string Licence, string? Terms = null, string? Home = null);

public record Sheet
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>"map", "stars" or "cast".</summary>
    public string Type { get; init; } = "map";
    /// <summary>For a map: "picture", "earth", "island", "dungeon", "paper", "sea", "drawn" (from <see cref="Shapes"/>). For stars: "real" (those near the Sun are there), "solar" (the Sun and its planets, in
    /// astronomical units) or "empty".</summary>
    public string Back { get; init; } = "paper";
    public string? Picture { get; init; }
    /// <summary>Width over height.</summary>
    public double Ratio { get; init; } = 1.5;
    public int Seed { get; init; }
    /// <summary>For a land in relief: how many mountains side by side it is wide or high, from 18, a small island, to 90, a world. Null: a continent.</summary>
    public double? Wide { get; init; }
    public List<Place> Places { get; init; } = [];
    public List<Line> Lines { get; init; } = [];
    public List<Person> People { get; init; } = [];
    public List<Tie> Ties { get; init; } = [];
    public List<Shape>? Shapes { get; init; }
    /// <summary>Where the north begins to be cold and where it is no longer, from 0 at the top to 1 at the bottom. Null: no winter.</summary>
    public double[]? Cold { get; init; }
    /// <summary>The colour of the ground: "green", "dry", "red", "jungle", "north".</summary>
    public string? Tone { get; init; }
    /// <summary>For a chart of stars: the planets, the belts and what was built around each star, by the number of its place. Read by the page alone.</summary>
    public JsonElement? Sky { get; init; }
    public Names? Names { get; init; }
    public Credit? Credit { get; init; }
}
/// <summary>"series" or "item". In a world that knows its books (<see cref="World.Parts"/>), which one of them it is, 1 for the first.</summary>
public record Link(string Type, int Id, int? Part = null);
/// <summary>A book of a story, whether it is in the library or not.</summary>
public record Part(string Title);

public record World
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string? Text { get; init; }
    /// <summary>The text in other languages.</summary>
    public Names? Texts { get; init; }
    public int Owner { get; init; }
    /// <summary>Only its owner sees it. Those that are not are looked after by the administrators.</summary>
    public bool Personal { get; init; }
    /// <summary>What it is the world of, in the order of the story.</summary>
    public List<Link> Links { get; init; } = [];
    public List<Sheet> Sheets { get; init; } = [];
    /// <summary>All the books of the story, for a world that came from the catalogue: a moment is then the rank of its book, and holds when the library gets the ones that it lacks.</summary>
    public List<Part>? Parts { get; init; }
    /// <summary>Its name in the catalogue.</summary>
    public string? Source { get; init; }
    /// <summary>The books that somebody took away: they are not put back.</summary>
    public List<int>? Left { get; init; }
    /// <summary>The shelf it stands on: "fantasy", "scifi", "comics", "adventure", "real". Null: that of the others.</summary>
    public string? Category { get; init; }
    public Names? Names { get; init; }
    /// <summary>Whose books it tells of, so that they are found in any library.</summary>
    public About? About { get; init; }
    /// <summary>The picture of its card.</summary>
    public string? Thumb { get; init; }

    // What only this server knows: the file beside the books that it is read from and written to, and how that was the last time.
    public string? File { get; init; }
    public string? FileMark { get; init; }
    public int FileRev { get; init; }
    /// <summary>What was known of the files when it was read: one that was read by an older Atlas may say more than was understood.</summary>
    public int FileRead { get; init; }
    public const int Reading = 1;
    /// <summary>The Atlas wrote that file itself: it goes with the world. One that somebody put there stays.</summary>
    public bool Ours { get; init; }
    /// <summary>Pictures that stay where they are, in the folder "Maps": their name here, and their path.</summary>
    public Dictionary<string, string>? Outside { get; init; }
    /// <summary>Without what is not for others to know.</summary>
    public World Shown() => this with { File = null, FileMark = null, FileRev = 0, FileRead = 0, Ours = false, Outside = null, About = null, Left = null };
    /// <summary>One more at each change: two people, or two tabs, do not write over each other without knowing.</summary>
    public int Rev { get; init; }
    public DateTime At { get; init; } = DateTime.UtcNow;
}

/// <summary>What a universe is known by: who wrote it, what its series and its books are called.</summary>
public record About
{
    public string[] Authors { get; init; } = [];
    /// <summary>The names of its series, whose numbers are those of <see cref="Books"/>. A comic or a manga of that name is of this universe too.</summary>
    public string[] Sagas { get; init; } = [];
    public List<BookOf> Books { get; init; } = [];
    /// <summary>The volumes that hold several of its books, or a part of one.</summary>
    public List<Volume>? Volumes { get; init; }
}
/// <summary>
/// One volume with the books from one number to another. <paramref name="Ends"/>: where each of them ends in it, 0 to 1; as long as each other when nobody said.
/// A translation often cuts a novel in two: it begins at <paramref name="Start"/> of the first book, and stops at <paramref name="End"/> of the last one.
/// </summary>
public record Volume(string[] Names, int From, int To, double[]? Ends = null, double? Start = null, double? End = null)
{
    public bool Holds(int books) => From > 0 && To >= From && To <= books && (To > From || Start > 0 || End < 1);
}

/// <summary>One file for each world, with its pictures beside it, in the folder of the plugin.</summary>
public class Store(IPluginStorage storage)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    private readonly Lock _lock = new(); private Dictionary<string, World>? _all;
    private string Root { get { var d = Path.Combine(storage.Folder(AtlasPlugin.PluginId), "worlds"); Directory.CreateDirectory(d); return d; } }
    public static bool Good(string id) => id.Length is > 5 and < 40 && id.All(char.IsAsciiLetterOrDigit);
    public string Folder(string id) => Good(id) ? Path.Combine(Root, id) : throw new ArgumentException("id");

    /// <summary>The file of one of the pictures of a world: here, or in the folder "Maps" when it stays there. Null: it is not one of them.</summary>
    public string? Picture(World w, string name) => w.Outside?.GetValueOrDefault(name) ?? (Directory.Exists(Folder(w.Id)) ? Directory.EnumerateFiles(Folder(w.Id)).FirstOrDefault(f => Path.GetFileName(f) == name && !name.EndsWith(".json", StringComparison.Ordinal)) : null);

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
            var used = w.Sheets.Select(s => s.Picture).Append(w.Thumb).ToHashSet();
            foreach (var f in Directory.EnumerateFiles(folder)) if (Path.GetFileName(f) is var n && n != "world.json" && !used.Contains(n) && File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddHours(-2)) File.Delete(f);
            return Load()[w.Id] = w;
        }
    }
    /// <summary>What the server notes about a world: where its file is, which picture is on its card. Its number stays, as nothing that anybody works on has changed.</summary>
    public World? Note(string id, Func<World, World> change)
    {
        lock (_lock)
        {
            if (Load().GetValueOrDefault(id) is not { } w) return null; w = change(w) with { Rev = w.Rev }; var path = Path.Combine(Folder(id), "world.json");
            File.WriteAllText(path + ".new", JsonSerializer.Serialize(w, Json)); File.Move(path + ".new", path, true); return Load()[id] = w;
        }
    }
    public World? Picturing(string id, string name)
    {
        lock (_lock)
        {
            var old = Load().GetValueOrDefault(id)?.Thumb; var w = Note(id, x => x with { Thumb = name }); if (w == null) return null; if (old != null && w.Sheets.All(s => s.Picture != old) && File.Exists(Path.Combine(Folder(id), old))) File.Delete(Path.Combine(Folder(id), old));
            return w;
        }
    }
    public void Delete(string id) { lock (_lock) { if (Load().Remove(id)) Directory.Delete(Folder(id), true); } }
    /// <summary>The world leaves with its folder, as it is.</summary>
    public void Give(string id, string to) { lock (_lock) { if (!Load().ContainsKey(id)) return; Directory.Move(Folder(id), to); Load().Remove(id); } }
    /// <summary>It is back, with its pictures. False: there is one of that number already.</summary>
    public bool Take(string id, string from)
    {
        lock (_lock)
        {
            if (Load().ContainsKey(id) || !File.Exists(Path.Combine(from, "world.json")) || JsonSerializer.Deserialize<World>(File.ReadAllText(Path.Combine(from, "world.json")), Json) is not { } w || w.Id != id) return false;
            if (Directory.Exists(Folder(id))) Directory.Delete(Folder(id), true); Directory.Move(from, Folder(id)); Load()[id] = w; return true;
        }
    }

    // ---------------------------------------------------------------- what comes in is cut to a size, and nothing is taken at its word

    private static string Cut(string? s, int n) { s = (s ?? "").Trim(); return s.Length <= n ? s : s[..n]; }
    private static string? Https(string? u) => u is { Length: < 400 } && Uri.TryCreate(u, UriKind.Absolute, out var a) && a.Scheme == "https" ? a.AbsoluteUri : null;
    private static string? Colour(string? c) => c is { Length: 7 } && c[0] == '#' && c.Skip(1).All(char.IsAsciiHexDigit) ? c : null;
    private static Moment? When(Moment? m) => m == null || m.Book is 0 or < -5000 ? null : m.Of is >= 1 and <= 2000 && m.Chapter is >= 0 && m.Chapter <= m.Of ? m with { At = Math.Clamp(double.IsFinite(m.At) && m.At > 0 ? m.At : (double)m.Chapter / m.Of.Value, 0, 1) } : new(m.Book, Math.Clamp(double.IsFinite(m.At) ? m.At : 0, 0, 1));
    private static string? Tag(string? s) => s is { Length: > 0 and < 20 } && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') ? s : null;
    internal static Names? Other(Names? all, int most = 160)
    {
        if (all is not { Count: > 0 }) return null; var n = new Names(); foreach (var (k, v) in all.Take(20)) if (k is { Length: >= 2 and <= 7 } && k.All(c => char.IsAsciiLetter(c) || c == '-') && Cut(v, most) is { Length: > 0 } said) n[k.ToLowerInvariant()] = said;
        return n.Count > 0 ? n : null;
    }
    /// <summary>What the page alone reads: numbers, words and lists of them, never more of either than a sky can hold.</summary>
    private static JsonElement? Plain(JsonElement? e)
    {
        if (e is not { ValueKind: JsonValueKind.Object } o) return null; var left = 60_000;
        JsonNode? One(JsonElement v, int deep)
        {
            if (--left < 0 || deep > 9) return null;
            switch (v.ValueKind)
            {
                case JsonValueKind.Number: return v.TryGetDouble(out var d) && double.IsFinite(d) ? Math.Round(Math.Clamp(d, -1e7, 1e7), 5) : null;
                case JsonValueKind.String: return Cut(v.GetString(), 3000);
                case JsonValueKind.True: return true;
                case JsonValueKind.Array: { var a = new JsonArray(); foreach (var x in v.EnumerateArray()) { if (left <= 0) break; a.Add(One(x, deep + 1)); } return a; }
                case JsonValueKind.Object: { var n = new JsonObject(); foreach (var p in v.EnumerateObject()) if (left > 0 && p.Name is { Length: > 0 and < 24 } && p.Name.All(char.IsAsciiLetterOrDigit) && One(p.Value, deep + 1) is { } x) n[p.Name] = x; return n; }
                default: return null;
            }
        }
        return JsonSerializer.SerializeToElement(One(o, 0));
    }
    private static double N(double v, double max = 100000) => double.IsFinite(v) ? Math.Clamp(v, -max, max) : 0;
    private static string Key(string? id) => id is { Length: > 0 and < 24 } && id.All(char.IsAsciiLetterOrDigit) ? id : New();
    public static string New() => Guid.NewGuid().ToString("n")[..12];
    /// <summary>The same sheet, with other names for the books.</summary>
    public static Sheet Rename(Sheet s, Func<int, int> book)
    {
        Moment? M(Moment? m) => m == null ? null : book(m.Book) is var b && b != 0 ? m with { Book = b } : null;
        return s with
        {
            Places = [.. s.Places.Select(x => x with { When = M(x.When), Told = x.Told?.Select(f => f with { When = M(f.When) }).ToList() })], Lines = [.. s.Lines.Select(x => x with { When = M(x.When), Until = M(x.Until), Stages = x.Stages?.Select(g => M(g.When) is { } m ? new Stage(g.Point, m) : null).OfType<Stage>().ToList() })], Ties = [.. s.Ties.Select(x => x with { When = M(x.When) })],
            People = [.. s.People.Select(x => x with { When = M(x.When), Facts = [.. x.Facts.Select(f => f with { When = M(f.When) })] })],
        };
    }

    public static Sheet Clean(Sheet s) => s with
    {
        Id = Key(s.Id), Name = Cut(s.Name, 120), Type = s.Type is "stars" or "cast" ? s.Type : "map", Back = s.Back is "picture" or "earth" or "island" or "sea" or "drawn" or "dungeon" or "real" or "solar" or "empty" ? s.Back : "paper",
        Picture = s.Picture is { Length: < 60 } p && p.All(c => char.IsAsciiLetterOrDigit(c) || c == '.') && !p.Contains("..") && p != "world.json" ? p : null, Ratio = Math.Clamp(N(s.Ratio) is var r && r > 0 ? r : 1.5, .2, 6),
        Places = [.. (s.Places ?? []).Take(3000).Select(x => x with { Id = Key(x.Id), Name = Cut(x.Name, 160), Kind = Cut(x.Kind, 20), Note = Cut(x.Note, 6000) is { Length: > 0 } n ? n : null, Color = Colour(x.Color), X = N(x.X), Y = N(x.Y), Z = N(x.Z), When = When(x.When), Rank = x.Rank is >= 1 and <= 3 ? x.Rank : null, Look = Tag(x.Look), Names = Other(x.Names), Notes = Other(x.Notes, 6000), Told = Facts(x.Told) is { Count: > 0 } t ? t : null })],
        Lines = [.. (s.Lines ?? []).Take(1000).Select(x => x with { Id = Key(x.Id), Name = Cut(x.Name, 160), Kind = Cut(x.Kind, 20), Note = Cut(x.Note, 6000) is { Length: > 0 } n ? n : null, Color = Colour(x.Color), Points = [.. (x.Points ?? []).Take(4000).Select(v => Math.Round(N(v), 5))], Stops = [.. (x.Stops ?? []).Take(400).Where(v => v is { Length: < 24 })], When = When(x.When), Until = When(x.Until), Names = Other(x.Names), Notes = Other(x.Notes, 6000), Years = x.Years is { Length: 2 } y && y.All(double.IsFinite) ? y : null, Stages = x.Stages is { Count: > 0 } g ? [.. g.Take(400).Where(v => v?.When != null && v.Point >= 0 && v.Point <= 4000 && When(v.When) != null).Select(v => new Stage(v.Point, When(v.When)!))] : null })],
        People = [.. (s.People ?? []).Take(1000).Select(x => x with { Id = Key(x.Id), Name = Cut(x.Name, 160), Names = Other(x.Names), Color = Colour(x.Color), X = x.X is { } a ? N(a) : null, Y = x.Y is { } b ? N(b) : null, When = When(x.When), Facts = Facts(x.Facts) })],
        Ties = [.. (s.Ties ?? []).Take(4000).Where(x => x.A is { Length: < 24 } && x.B is { Length: < 24 }).Select(x => x with { Name = Cut(x.Name, 120), When = When(x.When), Names = Other(x.Names) })],
        Shapes = s.Shapes is { Count: > 0 } drawn ? [.. drawn.Take(6000).Where(x => x.Points is { Length: >= 4 }).Select(x => new Shape(Cut(x.Kind, 12), [.. x.Points.Take(12000).Select(v => Math.Round(N(v, 50), 5))], Cut(x.Name, 120) is { Length: > 0 } n ? n : null, x.Size is >= 1 and <= 5 ? x.Size : null, Colour(x.Color), Other(x.Names)))] : null,
        Cold = s.Cold is { Length: 2 } cold && cold.All(double.IsFinite) ? [Math.Clamp(cold[0], -2, 3), Math.Clamp(cold[1], -2, 3)] : null, Tone = Tag(s.Tone), Wide = s.Wide is { } wide && double.IsFinite(wide) ? Math.Clamp(Math.Round(wide, 1), 18, 90) : null, Sky = s.Type == "stars" ? Plain(s.Sky) : null, Names = Other(s.Names),
        Credit = s.Credit is { } c && Cut(c.By, 160) is { Length: > 0 } by ? new(by, Cut(c.Licence, 60), Https(c.Terms), Https(c.Home)) : null,
    };
    private static List<Fact> Facts(List<Fact>? all) => [.. (all ?? []).Take(300).Select(f => new Fact(Cut(f.Text, 3000), When(f.When), Other(f.Texts, 3000))).Where(f => f.Text.Length > 0)];
}
