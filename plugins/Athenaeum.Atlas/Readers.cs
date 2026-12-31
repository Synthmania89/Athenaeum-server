using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Athenaeum.Atlas;

/// <summary>
/// From the files of somebody else to the sheets of the Atlas. Each one is read as its author wrote it, and says when a thing is known: at the end of the chapter that
/// tells it, never before.
/// </summary>
internal static class Readers
{
    /// <summary>A short name for a thing, the same each time.</summary>
    private static string Key(string name) { var a = new string([.. name.Normalize(NormalizationForm.FormD).Where(char.IsAsciiLetterOrDigit)]).ToLowerInvariant(); return a.Length is > 1 and < 14 && a.Length >= name.Length - 3 ? a : (a.Length > 10 ? a[..10] : a) + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..8]; }
    private static Moment? When(double[]? w) => w is { Length: 2 } ? new Moment(-(int)w[0], w[1]) : null;
    private static double Round(double v) => Math.Round(v, 4);
    /// <summary>Where a star stands, in light-years around the Sun: from its hours, its degrees and how far it is.</summary>
    private static (double x, double y, double z) Sky(double hours, double dec, double far) { double a = hours * Math.PI / 12, b = dec * Math.PI / 180; return (Round(far * Math.Cos(b) * Math.Cos(a)), Round(far * Math.Cos(b) * Math.Sin(a)), Round(far * Math.Sin(b))); }
    private static readonly string[] Inks = ["#ffd98a", "#8fc7ff", "#ff9d7a", "#7fe0c3", "#c8a2f5", "#f08fb8", "#c8e07a", "#ffb35c", "#9bb0ff", "#7fd6a2"];

    public static List<Sheet> Read(Recipe r, Dictionary<string, string> files, string lang) => [.. (r.Reader switch
    {
        "bobiverse" => Bobiverse(r, files, lang),
        "dune" => Dune(r, files, lang),
        "expanse" => Expanse(r, files, lang),
        "geojson" => [Drawn(r, files, lang)],
        "stars" => [Stars(files.Values.First(), Catalogue.Say(r.Name, lang)) with { Credit = r.Credit }],
        _ => new List<Sheet>(),
    }).Select(s => Store.Clean(s with { Id = Store.New(), Credit = r.Credit }))];

    /// <summary>A picture, and what we put on it.</summary>
    public static Sheet Picture(Recipe r, string lang) => Store.Clean(new Sheet
    {
        Id = Store.New(), Name = Catalogue.Say(r.Name, lang), Type = "map", Back = "picture", Ratio = r.Ratio, Credit = r.Credit,
        Places = [.. r.Places.Select(p => new Place { Id = Store.New(), Name = Catalogue.Say(p.Name, lang), Kind = p.Kind, X = p.X, Y = p.Y, Note = Catalogue.Say(p.Note, lang), When = When(p.When), Rank = p.Rank })],
        Lines = [.. r.Lines.Select(l => new Line { Id = Store.New(), Name = Catalogue.Say(l.Name, lang), Kind = l.Kind, Points = l.Points, When = When(l.When), Until = When(l.Until), Color = l.Color, Note = Catalogue.Say(l.Note, lang) })],
    });

    // ---------------------------------------------------------------- the Bobs: tables of systems, of people, of trips and of what happens, each line with its chapter

    private static List<Sheet> Bobiverse(Recipe r, Dictionary<string, string> f, string lang)
    {
        var at = new Dictionary<(int, string), Moment>(); var last = 0;
        foreach (var b in Loose.Table(f["chapters.csv"]).GroupBy(c => (int)Loose.Number(c["book"])).Where(b => b.Key > 0))
        {
            // What a chapter tells is known when it ends.
            var list = b.Select(c => c["chapter"]).ToList(); last = Math.Max(last, b.Key);
            for (var i = 0; i < list.Count; i++) at.TryAdd((b.Key, list[i]), new(-b.Key, Round((i + 1.0) / list.Count), i + 1, list.Count));
        }
        Moment M(string book, string chapter) => at.GetValueOrDefault(((int)Loose.Number(book), chapter)) ?? new(Loose.Number(book) is > 0 and var n ? -(int)n : -last, 1);
        double T(Moment m) => -m.Book + m.At; Moment Later(Moment a, Moment b) => T(a) > T(b) ? a : b;

        var systems = Loose.Table(f["systems.csv"]).ToDictionary(s => s["name"], s => (id: Key(s["name"]), when: M(s["first_book"], s["first_chapter"]), row: s));
        var events = Loose.Table(f["events.csv"]).Where(e => e["text"].Length > 0).Select(e => (who: e["who"], where: e["location"], text: e["text"], when: M(e["book"], e["chapter"]))).ToList();
        string? System(string where) => (where.Split([" (", " · "], StringSplitOptions.None)[0] is "Earth" ? "Sol" : where.Split([" (", " · "], StringSplitOptions.None)[0]) is var n && systems.ContainsKey(n) ? n : null;
        var bobs = Loose.Table(f["bobs.csv"]).GroupBy(b => b["name"]).Select(g => g.First()).ToList(); var bob = bobs.ToDictionary(b => b["name"], b => (id: Key("bob " + b["name"]), when: M(b["first_book"], b["first_chapter"])));

        var stars = new Sheet
        {
            Name = Catalogue.Say(r.Words.GetValueOrDefault("stars")?.Name, lang), Type = "stars", Back = "real",
            Places = [.. systems.Select(s => { var (x, y, z) = Sky(Loose.Number(s.Value.row["ra_hours"]), Loose.Number(s.Value.row["dec_degrees"]), Loose.Number(s.Value.row["distance_ly"])); return new Place { Id = s.Value.id, Name = s.Key, Kind = "star", X = x, Y = y, Z = z, Color = s.Value.row["color"], When = s.Key == "Sol" ? null : s.Value.when, Told = [.. events.Where(e => System(e.where) == s.Key).Select(e => new Fact($"{e.who} : {e.text}".Replace(" : ", lang == "fr" ? " : " : ": "), e.when))] }; })],
            Lines = [.. Loose.Table(f["trips.csv"]).Where(t => systems.ContainsKey(t["from"]) && systems.ContainsKey(t["to"])).Select(t =>
            {
                var there = M(t["reveal_book"], t["reveal_chapter"]); if (t["reveal_book"].Length == 0) there = Later(there, systems[t["to"]].when);
                var leaves = t["departure_reveal_book"].Length > 0 ? M(t["departure_reveal_book"], t["departure_reveal_chapter"]) : there;
                string Year(string y) => Loose.Number(y) is > 0 and var v ? ((int)v).ToString() : "?";
                return new Line { Id = Store.New(), Kind = "journey", Name = $"{t["bob"]}, {Year(t["depart_year"])}–{Year(t["arrive_year"])}", Stops = [systems[t["from"]].id, systems[t["to"]].id], Color = Inks[Math.Abs(Key(t["bob"]).Sum(c => c)) % Inks.Length], When = T(leaves) > T(there) ? there : leaves, Until = there };
            })],
        };
        var word = Catalogue.Say(r.Words.GetValueOrDefault("tie")?.Name, lang);
        var cast = new Sheet
        {
            Name = Catalogue.Say(r.Words.GetValueOrDefault("cast")?.Name, lang), Type = "cast",
            People = [.. bobs.Select(b => new Person { Id = bob[b["name"]].id, Name = b["name"], Color = Inks[(int)Math.Max(0, Loose.Number(b["generation"], 1) - 1) % Inks.Length], When = b["name"] == "Bob" ? null : bob[b["name"]].when, Facts = [.. events.Where(e => e.who.Split([", ", " & ", " and ", "; "], StringSplitOptions.None).Contains(b["name"])).Select(e => new Fact(e.where.Length > 0 && e.where != e.text ? $"{e.where}. {e.text}" : e.text, e.when))] })],
            Ties = [.. bobs.Where(b => bob.ContainsKey(b["parent"])).Select(b => new Tie(bob[b["parent"]].id, bob[b["name"]].id, word, bob[b["name"]].when))],
        };
        return [stars, cast];
    }

    // ---------------------------------------------------------------- the systems of the Imperium: a list in the script of a page

    private static List<Sheet> Dune(Recipe r, Dictionary<string, string> f, string lang)
    {
        var page = f.Values.First(); var places = new List<Place>(); var ids = new Dictionary<string, string>();
        foreach (var s in Loose.Named(page, "CORE_STAR_SYSTEMS") as JsonArray ?? [])
        {
            if (s.Text("category") != "DUNE" || s.Text("id") is not { Length: > 0 } id || s.Value("distanceLy") is not { } far) continue;
            var said = r.Words.GetValueOrDefault(id); var (x, y, z) = Sky((s.Value("raDeg") ?? 0) / 15, s.Value("decDeg") ?? 0, far);
            var name = Catalogue.Say(said?.Name, lang) is { Length: > 0 } n ? n : s.Text("planet") ?? id;
            // Its words are in Italian: ours are said instead, and the star that it turns around, which is the same in every language.
            ids[id] = Key("dune " + id); places.Add(new Place { Id = ids[id], Name = name, Kind = "world", X = x, Y = y, Z = z, When = When(said?.When), Color = said?.Color, Note = string.Join("\n", new[] { Catalogue.Say(said?.Note, lang), far > 0 ? $"★ {s.Text("star")}, {s.Text("spectral")}" : "" }.Where(t => t.Length > 0)) });
        }
        if (places.Count == 0) throw new AtlasException("Les données de cette carte ont changé : l'Atlas ne les reconnaît plus.");
        var route = Catalogue.Say(r.Words.GetValueOrDefault("route")?.Name, lang);
        return [new Sheet
        {
            Name = Catalogue.Say(r.Name, lang), Type = "stars", Back = "real", Places = places,
            Lines = [.. (Loose.Named(page, "guildRoutes") as JsonArray ?? []).OfType<JsonArray>().Select(a => a.OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var s) ? ids.GetValueOrDefault(s) : null).ToArray()).Where(a => a.Length == 2 && a[0] != null && a[1] != null).Select(a => new Line { Id = Store.New(), Kind = "road", Name = route, Stops = a!, Color = "#c9a35a" })],
        }];
    }

    // ---------------------------------------------------------------- the Sun and its worlds as the Expanse has them: bodies, ships, what happens and to whom

    /// <summary>Those that the chart of the planets has already, under the same names in base.js: only what is said of them is taken.</summary>
    private static readonly HashSet<string> Worlds = ["sun", "mercury", "venus", "earth", "luna", "mars", "phobos", "deimos", "ceres", "vesta", "pallas", "eros", "jupiter", "io", "europa", "ganymede", "callisto", "saturn", "titan", "enceladus", "phoebe", "uranus", "titania", "neptune", "triton", "pluto"];
    private static List<Sheet> Expanse(Recipe r, Dictionary<string, string> f, string lang)
    {
        var page = f.Values.First(); var bodies = Loose.Named(page, "BODIES") as JsonArray ?? []; var orbits = Loose.Named(page, "ORBIT"); var end = new Moment(-Math.Max(1, r.Words.GetValueOrDefault("end")?.When is { } w ? (int)w[0] : 3), 1);
        if (bodies.Count == 0) throw new AtlasException("Les données de cette carte ont changé : l'Atlas ne les reconnaît plus.");
        // Its time goes from 0 to 1 over all the books: each book has the stretch that its own events are in. What it tells comes a little after rather than before.
        var events = (Loose.Named(page, "EVENTS") as JsonArray ?? []).Where(e => e.Value("t") != null && e.Text("title") != null).Select(e => (t: e.Value("t")!.Value, book: Book(e.Text("book")), e)).Where(e => e.book > 0).ToList();
        static int Book(string? s) => s?.FirstOrDefault(char.IsAsciiDigit) is { } c and not '\0' ? c - '0' : 0;
        var span = events.GroupBy(e => e.book).ToDictionary(g => g.Key, g => (a: g.Min(e => e.t), b: g.Max(e => e.t)));
        Moment At(double t, int book) => span.TryGetValue(book, out var s) && s.b > s.a ? new(-book, Round(Math.Clamp(.14 + .92 * (t - s.a) / (s.b - s.a), .05, 1))) : new(-Math.Max(1, book), 1);
        Moment? Known(string key) => r.Words.TryGetValue(key, out var s) && s.When != null ? When(s.When) : null;
        string Id(string id) => "au" + new string([.. id.Where(char.IsAsciiLetterOrDigit)]);

        var places = new List<Place>();
        foreach (var b in bodies)
        {
            if (b.Text("id") is not { Length: > 0 } id || b.Text("name") is not { } name) continue;
            double x = 0, y = 0;
            if (!Worlds.Contains(id)) { var o = (orbits as JsonObject)?[id]; var turn = ((o.Value("node") ?? 0) + (o.Value("peri") ?? 0) + (o.Value("M0") ?? b.Value("a") ?? 0)) * Math.PI / 180; var far = o.Value("a") ?? b.Value("au") ?? 1; (x, y) = (Round(far * Math.Cos(turn)), Round(far * Math.Sin(turn))); }
            var said = r.Words.GetValueOrDefault(id); var people = b.Text("pop") is { } p && p.Any(char.IsAsciiDigit) ? p + ". " : ""; var env = b is JsonObject { } bo && bo["d"].Text("env") is { } v ? v : "";
            places.Add(new Place
            {
                Id = Id(id), Name = Catalogue.Say(said?.Name, lang) is { Length: > 0 } n ? n : Worlds.Contains(id) && !name.Contains("Station") ? "" : name, Kind = Worlds.Contains(id) ? "body" : "station", X = x, Y = y, When = Known(id),
                Note = Catalogue.Say(said?.Note, lang) is { Length: > 0 } own ? own : people + env, Told = [.. events.Where(e => e.e.Text("focus") == id).Select(e => new Fact($"{e.e.Text("title")}. {e.e.Text("desc")}", Known(e.e.Text("title")!) ?? At(e.t, e.book)))],
            });
        }
        var here = places.Select(p => p.Id).ToHashSet();
        var ships = (Loose.Named(page, "SHIPROUTES") as JsonArray ?? []).Select((s, i) => (s, i)).Where(s => s.s.Text("name") != null).Select(x =>
        {
            var book = Book(x.s.Text("book")); var until = At(x.s.Value("t1") ?? 1, book); var when = At(x.s.Value("t0") ?? 0, book);
            return new Line { Id = Store.New(), Kind = "journey", Name = System.Text.RegularExpressions.Regex.Replace(x.s.Text("name")!, @"\s*(\(Bk\d\)|— Book \d)", ""), Note = x.s.Text("note"), Color = x.s.Text("color"), Stops = [.. x.s.List("path").OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var t) ? Id(t) : "").Where(here.Contains)], When = Known(x.s.Text("name")!) ?? when, Until = until };
        }).Where(l => l.Stops.Length > 1).ToList();

        var colours = Loose.Named(page, "FAC"); var people0 = (Loose.Named(page, "PEOPLE") as JsonArray ?? []).Where(p => p.Text("name") != null).ToList();
        var folk = people0.Select(p => { var name = p.Text("name")!; return new Person { Id = Key("p " + name), Name = name, Color = p.Text("fac") is { } fac ? (colours as JsonObject)?[fac].Text("color") : null, When = Known(name), Facts = [new Fact(p.Text("role") ?? "", Known(name)), new Fact(p.Text("note") ?? "", end)] }; }).ToList();
        // Those who serve on one ship know each other: whoever commands it is the middle.
        var ties = new List<Tie>();
        foreach (var s in Loose.Named(page, "SHIPS") as JsonArray ?? [])
        {
            var crew = s.List("crew").OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var t) ? t : "").Select(t => people0.FindIndex(p => t.Contains(p.Text("name")!.Split(' ')[^1]) && t.Contains(p.Text("name")!.Split(' ')[0]))).Where(i => i >= 0).Distinct().ToList();
            foreach (var i in crew.Skip(1)) if (!ties.Any(t => t.A == folk[crew[0]].Id && t.B == folk[i].Id)) ties.Add(new(folk[crew[0]].Id, folk[i].Id, s.Text("name") ?? "", folk[i].When ?? folk[crew[0]].When));
        }
        return [new Sheet { Name = Catalogue.Say(r.Name, lang), Type = "stars", Back = "solar", Places = places, Lines = ships }, new Sheet { Name = Catalogue.Say(r.Words.GetValueOrDefault("cast")?.Name, lang), Type = "cast", People = folk, Ties = ties }];
    }

    // ---------------------------------------------------------------- outlines: GeoJSON, which map programs write

    private static IEnumerable<JsonObject> Features(string text)
    {
        JsonNode? all; try { all = JsonNode.Parse(text); } catch (JsonException) { throw new AtlasException("Ce fichier n'est pas une carte que l'Atlas sait lire."); }
        return (all.Text("type") == "Feature" ? [all] : all.List("features").AsEnumerable()).OfType<JsonObject>();
    }
    /// <summary>The lines of a shape: x, y, x, y… A hole in a land is not kept.</summary>
    private static IEnumerable<(string kind, double[] points)> Lines(JsonObject feature)
    {
        var g = feature["geometry"]; var c = g.List("coordinates");
        static double[] Flat(JsonNode? a) => a is JsonArray l ? [.. l.OfType<JsonArray>().Where(p => p.Count > 1).SelectMany(p => new[] { Num(p[0]), Num(p[1]) })] : [];
        static double Num(JsonNode? n) => n is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : 0;
        switch (g.Text("type"))
        {
            case "Point": if (c.Count > 1) yield return ("point", [Num(c[0]), Num(c[1])]); break;
            case "MultiPoint": foreach (var p in c.OfType<JsonArray>().Where(p => p.Count > 1)) yield return ("point", [Num(p[0]), Num(p[1])]); break;
            case "LineString": yield return ("line", Flat(c)); break;
            case "MultiLineString": foreach (var l in c) yield return ("line", Flat(l)); break;
            case "Polygon": if (c.Count > 0) yield return ("area", Flat(c[0])); break;
            case "MultiPolygon": foreach (var p in c.OfType<JsonArray>().Where(p => p.Count > 0)) yield return ("area", Flat(p[0])); break;
        }
    }
    /// <summary>The same outline with fewer points: those that the eye would not miss go.</summary>
    private static double[] Thin(double[] p, double least)
    {
        var n = p.Length / 2; if (n < 5) return p; var keep = new bool[n]; keep[0] = keep[n - 1] = true; var todo = new Stack<(int, int)>();
        // A closed one has its first and its last point at the same place: it is cut in two at the point that is farthest.
        var far = 0; double most = -1; for (var i = 1; i < n - 1; i++) { var d = Math.Pow(p[i * 2] - p[0], 2) + Math.Pow(p[i * 2 + 1] - p[1], 2); if (d > most) (most, far) = (d, i); }
        keep[far] = true; todo.Push((0, far)); todo.Push((far, n - 1));
        while (todo.TryPop(out var s))
        {
            var (a, b) = s; double ax = p[a * 2], ay = p[a * 2 + 1], dx = p[b * 2] - ax, dy = p[b * 2 + 1] - ay, len = Math.Sqrt(dx * dx + dy * dy); most = 0; far = 0;
            for (var i = a + 1; i < b; i++) { double x = p[i * 2] - ax, y = p[i * 2 + 1] - ay, d = len < 1e-12 ? Math.Sqrt(x * x + y * y) : Math.Abs(x * dy - y * dx) / len; if (d > most) (most, far) = (d, i); }
            if (most > least) { keep[far] = true; todo.Push((a, far)); todo.Push((far, b)); }
        }
        return [.. Enumerable.Range(0, n).Where(i => keep[i]).SelectMany(i => new[] { p[i * 2], p[i * 2 + 1] })];
    }
    /// <summary>How large what an outline goes around is: of a country in pieces, the largest one bears its name.</summary>
    private static double Wide(double[] p) { double a = 0; for (var i = 0; i + 1 < p.Length; i += 2) { var j = (i + 2) % p.Length; a += p[i] * p[j + 1] - p[j] * p[i + 1]; } return Math.Abs(a); }
    private static readonly string[] Lands = ["#b5533c", "#c27a1c", "#8a7a2c", "#4a7a4a", "#2f7a78", "#3c6a9a", "#6a5a9a", "#9a4a7a", "#7a5a3a", "#5a7a8a", "#a5602f", "#54705a"];

    /// <summary>The point where a name is written: that of a town, the middle of a region.</summary>
    private static double[] Middle(double[] p) { if (p.Length < 6) return p; double x = 0, y = 0; for (var i = 0; i + 1 < p.Length; i += 2) { x += p[i]; y += p[i + 1]; } return [x * 2 / p.Length, y * 2 / p.Length]; }
    private static Sheet Drawn(Recipe r, Dictionary<string, string> files, string lang)
    {
        var shapes = new List<Shape>(); var places = new List<Place>(); var lines = new List<Line>();
        var read = r.Layers.Where(l => files.ContainsKey(l.File)).Select(l => (l, all: Features(files[l.File]).ToList())).ToList();
        var box = r.Box is { Length: 4 } b0 ? b0 : Around(read.Where(x => x.l.As is not ("label" or "place")).SelectMany(x => x.all).SelectMany(Lines).Select(x => x.points)); double w = box[2] - box[0], h = box[3] - box[1];
        if (!(w > 0) || !(h > 0)) throw new AtlasException("Ce fichier n'est pas une carte que l'Atlas sait lire.");
        double[] Put(double[] p) => [.. p.Select((v, i) => Math.Round(i % 2 == 0 ? (v - box[0]) / w : (box[3] - v) / h, 5))];
        bool In(double[] p) { double a = 9, b = -9, c = 9, d = -9; for (var i = 0; i + 1 < p.Length; i += 2) { a = Math.Min(a, p[i]); b = Math.Max(b, p[i]); c = Math.Min(c, p[i + 1]); d = Math.Max(d, p[i + 1]); } return b > 0 && a < 1 && d > 0 && c < 1; }
        var ink = 0;
        foreach (var (l, all) in read)
            foreach (var one in all)
            {
                var props = one["properties"] as JsonObject; var name = l.Name != null ? props.Text(l.Name) ?? "" : ""; if (r.Words.TryGetValue(name, out var said) && Catalogue.Say(said.Name, lang) is { Length: > 0 } other) name = other;
                if (l.As is "place" or "label")
                {
                    if (name.Length == 0) continue; var kind = (l.Kind != null && props.Text(l.Kind) is { } k ? l.Kinds?.GetValueOrDefault(k) : null) ?? (l.As == "label" ? "region" : "place"); int? rank = l.Rank != null && props.Value(l.Rank) is { } n ? l.Ranks?.GetValueOrDefault(((int)n).ToString()) is > 0 and var v ? v : 3 : null;
                    foreach (var (_, p) in Lines(one).Select(x => (x.kind, p: Middle(x.points)))) if (Put(p) is var q && In(q)) places.Add(new Place { Id = Store.New(), Name = name, Names = Catalogue.All(said?.Name), Look = said?.Look, Kind = kind, X = q[0], Y = q[1], Rank = rank, Note = Catalogue.Say(said?.Note, lang), When = When(said?.When) });
                    continue;
                }
                // Of a region in many pieces, the largest one bears its name.
                var sort = l.As == "by" ? l.Kind != null && props.Text(l.Kind) is { } by ? l.Kinds?.GetValueOrDefault(by) : null : l.As; if (sort == null) continue; int? size = l.As == "by" || l.As is "river" or "road" ? l.Rank != null && props.Value(l.Rank) is { } big ? l.Ranks?.GetValueOrDefault(((int)big).ToString()) ?? (int)big : null : null;
                var parts = Lines(one).Select(x => Put(Thin(x.points, Math.Max(w, h) / 1800))).Where(p => p.Length >= (sort is "river" or "road" or "wall" ? 4 : 6) && In(p)).ToList();
                if (sort == "area") { if (parts.MaxBy(p => p.Length) is { } most && name.Length > 0) lines.Add(new Line { Id = Store.New(), Name = name, Kind = "area", Points = most, Color = said?.Color ?? Lands[ink++ % Lands.Length], Note = Catalogue.Say(said?.Note, lang), When = When(said?.When) }); }
                else { var large = parts.MaxBy(Wide); shapes.AddRange(parts.Select(p => new Shape(sort, p, name.Length > 0 && p == large ? name : null, size, said?.Color, p == large ? Catalogue.All(said?.Name) : null))); }
            }
        return new Sheet { Name = Catalogue.Say(r.Name, lang), Type = "map", Back = "drawn", Ratio = Math.Round(w / h, 4), Tone = r.Tone, Cold = r.Cold, Wide = r.Wide, Shapes = shapes, Places = places, Lines = lines };
    }
    private static double[] Around(IEnumerable<double[]> all)
    {
        double a = double.MaxValue, b = double.MaxValue, c = double.MinValue, d = double.MinValue;
        foreach (var p in all) for (var i = 0; i + 1 < p.Length; i += 2) { a = Math.Min(a, p[i]); c = Math.Max(c, p[i]); b = Math.Min(b, p[i + 1]); d = Math.Max(d, p[i + 1]); }
        if (c <= a || d <= b) return [0, 0, 0, 0]; double m = Math.Max(c - a, d - b) * .04; return [a - m, b - m, c + m, d + m];
    }

    // ---------------------------------------------------------------- a file that somebody has

    /// <summary>What a program for maps says of a thing, in whichever of its names for it: enough to know a river from a road.</summary>
    private static string Sort(JsonObject? props, string kind)
    {
        var said = string.Join(' ', (props ?? []).Where(p => p.Key.ToLowerInvariant() is "type" or "kind" or "class" or "layer" or "category" or "group" or "natural" or "waterway" or "highway" or "place" or "feature" or "featurecla" or "fclass" or "landuse" or "icon").Select(p => Catalogue.Say(p.Value, "").ToLowerInvariant()));
        bool Is(params string[] w) => w.Any(said.Contains);
        if (kind == "point") return Is("capital", "city", "burg", "metropol") ? "city" : Is("castle", "fort", "citadel", "keep") ? "castle" : Is("port", "harbo") ? "port" : Is("town", "village", "hamlet") ? "village" : Is("ruin") ? "ruin" : Is("tower", "lighthouse") ? "tower" : Is("temple", "church", "shrine", "sacred", "monast") ? "temple" : Is("mount", "peak", "volcan") ? "mountain" : Is("battle") ? "battle" : Is("cave", "mine", "dungeon") ? "cave" : Is("forest", "wood") ? "forest" : Is("camp", "inn") ? "camp" : Is("lake", "sea", "ocean", "bay") ? "water" : "place";
        if (kind == "line") return Is("river", "stream", "water", "canal") ? "river" : Is("wall") ? "wall" : Is("coast") ? "coast" : "road";
        return Is("lake", "water") ? "lake" : Is("forest", "wood", "jungle") ? "forest" : Is("mount", "hill") ? "mountain" : Is("region", "state", "province", "country", "kingdom", "biome", "culture", "religion") ? "area" : Is("ocean", "sea") ? "sea" : "land";
    }
    public static Sheet Outlines(string text, string name)
    {
        var all = Features(text).Take(60_000).ToList(); if (all.Count == 0) throw new AtlasException("Ce fichier n'est pas une carte que l'Atlas sait lire.");
        // A map made of cells, each with its height: the land is all of them that stand out of the water, and its coast is every side that no other one has.
        var cells = all.Count > 50 && all.Take(20).All(f => f["properties"] is JsonObject p && p.ContainsKey("height") && p.ContainsKey("biome"));
        var pieces = cells ? Coast(all.Where(f => f["properties"].Value("height") > 0 && f["properties"].Text("type") is not ("ocean" or "lake")).SelectMany(Lines).Select(x => x.points)).Select(p => ("land", p, "", (JsonObject?)null)).ToList()
            : [.. all.SelectMany(f => { var props = f["properties"] as JsonObject; var called = new[] { "name", "Name", "NAME", "label", "title", "fullName" }.Select(k => props.Text(k)).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? ""; return Lines(f).Select(x => (Sort(props, x.kind), x.points, called, x.kind == "point" ? props : null)); })];
        var box = Around(pieces.Select(p => p.Item2)); double w = box[2] - box[0], h = box[3] - box[1]; if (!(w > 0) || !(h > 0)) throw new AtlasException("Ce fichier n'est pas une carte que l'Atlas sait lire.");
        double[] Put(double[] p) => [.. p.Select((v, i) => Math.Round(i % 2 == 0 ? (v - box[0]) / w : (box[3] - v) / h, 5))];
        var shapes = new List<Shape>(); var places = new List<Place>(); var lines = new List<Line>(); var ink = 0;
        foreach (var (kind, points, called, props) in pieces)
        {
            if (points.Length == 2) { var q = Put(points); places.Add(new Place { Id = Store.New(), Name = called, Kind = kind, X = q[0], Y = q[1], Note = new[] { "note", "notes", "description", "desc", "legend" }.Select(k => props.Text(k)).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) }); continue; }
            var p = Put(Thin(points, Math.Max(w, h) / 1800)); if (p.Length < 4 || kind == "sea") continue;
            if (kind == "area" && called.Length > 0) lines.Add(new Line { Id = Store.New(), Name = called, Kind = "area", Points = p, Color = Lands[ink++ % Lands.Length] });
            else shapes.Add(new Shape(kind == "area" ? "land" : kind, p, called.Length > 0 ? called : null));
        }
        return Store.Clean(new Sheet { Id = Store.New(), Name = name, Type = "map", Back = "drawn", Ratio = Math.Round(w / h, 4), Shapes = [.. shapes.OrderBy(s => s.Kind == "land" ? 0 : 1)], Places = places, Lines = lines });
    }
    /// <summary>The outline of cells that touch: a side that two of them have is inside.</summary>
    private static List<double[]> Coast(IEnumerable<double[]> cells)
    {
        static (long, long) Spot(double x, double y) => ((long)Math.Round(x * 1e6), (long)Math.Round(y * 1e6));
        var sides = new Dictionary<((long, long), (long, long)), (double, double)>();
        foreach (var c in cells)
            for (var i = 0; i + 3 < c.Length; i += 2) { var a = Spot(c[i], c[i + 1]); var b = Spot(c[i + 2], c[i + 3]); if (a == b) continue; if (!sides.Remove((b, a)) && !sides.Remove((a, b))) sides[(a, b)] = (c[i], c[i + 1]); }
        var from = sides.GroupBy(s => s.Key.Item1).ToDictionary(g => g.Key, g => new Queue<((long, long) to, double x, double y)>(g.Select(s => (s.Key.Item2, s.Value.Item1, s.Value.Item2)))); var rings = new List<double[]>();
        foreach (var start in from.Keys.ToList())
            while (from[start].Count > 0) { var ring = new List<double>(); var at = start; while (from.TryGetValue(at, out var next) && next.TryDequeue(out var s)) { ring.Add(s.x); ring.Add(s.y); at = s.to; if (at == start) break; } if (ring.Count >= 6) rings.Add([.. ring, ring[0], ring[1]]); }
        return rings;
    }

    /// <summary>A table of stars: a name, then x, y and z in light-years, or the hours (or degrees), the declination and the distance.</summary>
    public static Sheet Stars(string text, string name)
    {
        var rows = Loose.Table(text, 3000); if (rows.Count == 0) throw new AtlasException("Ce fichier n'est pas une carte que l'Atlas sait lire.");
        string? Column(params string[] names) => names.FirstOrDefault(rows[0].ContainsKey); string? n = Column("name", "nom", "proper", "star", "system", "id"), x = Column("x"), y = Column("y"), z = Column("z"), dec = Column("dec_degrees", "dec_deg", "dec", "declination"), hours = Column("ra_hours", "ra"), degrees = Column("ra_degrees", "ra_deg"), far = Column("distance_ly", "dist_ly", "distance", "dist", "ly"), note = Column("note", "notes", "description", "text"), colour = Column("color", "colour"), kind = Column("spectral", "spect", "class", "kind", "type");
        var flat = x != null && y != null; if (n == null || !flat && (dec == null || far == null || hours == null && degrees == null)) throw new AtlasException("Il faut une colonne « name », puis x, y et z, ou bien ra_hours, dec_degrees et distance_ly.");
        return Store.Clean(new Sheet
        {
            Id = Store.New(), Name = name, Type = "stars", Back = flat ? "empty" : "real",
            Places = [.. rows.Where(r => r[n].Length > 0).Select(r => { var (a, b, c) = flat ? (Loose.Number(r[x!]), Loose.Number(r[y!]), z == null ? 0 : Loose.Number(r[z])) : Sky(hours != null ? Loose.Number(r[hours]) : Loose.Number(r[degrees!]) / 15, Loose.Number(r[dec!]), Loose.Number(r[far!])); return new Place { Id = Store.New(), Name = r[n], Kind = kind != null && r[kind] is { Length: > 0 } k ? (char.IsAsciiLetterUpper(k[0]) ? k[..1] : k) : "star", X = a, Y = b, Z = c, Note = note == null ? null : r[note], Color = colour == null ? null : r[colour] }; })],
        });
    }
}
