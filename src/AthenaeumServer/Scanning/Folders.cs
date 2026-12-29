using System.Text.RegularExpressions;
using AthenaeumServer.Data;
using AthenaeumServer.Metadata;

namespace AthenaeumServer.Scanning;

/// <summary>A book as it lies on the disk, before anybody says what it belongs to. Folder: the one it lies in, out of a folder of its own ("Tome 01").</summary>
public sealed record Found(string Root, string Path, ItemFormat Format, string Folder, string Signature, long Size, List<string> AudioFiles)
{
    public bool IsFile => Format != ItemFormat.ImageFolder && (Format != ItemFormat.Audio || AudioFiles is [var only] && only == Path);
    public string Stem => IsFile ? System.IO.Path.GetFileNameWithoutExtension(Path) : System.IO.Path.GetFileName(Path);
}

/// <summary>What is known of a book already: what its file or a source said, and what somebody wrote.</summary>
public sealed record Known(string? Authors, string? Artists, string? Studios, string? Saga);

/// <summary>A folder above the books. Role is settled by <see cref="Folders"/>; Sure goes from 0 to 1, and Why says in one word where it comes from.</summary>
public sealed class FolderNode(string path, string rel, FolderNode? above)
{
    public string Path { get; } = path;
    /// <summary>Inside the library, with "/". Two roots that have the same folder have it once.</summary>
    public string Rel { get; } = rel;
    public string Folder => System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(Path));
    public FolderNode? Above { get; } = above;
    public List<FolderNode> Inside { get; } = [];
    public List<Found> Books { get; } = [];
    public FolderRole Role { get; set; } = FolderRole.Auto;
    public double Sure { get; set; } = 1;
    /// <summary>"hand", "name", "books", "level", "last", "looks".</summary>
    public string Why { get; set; } = "level";
    /// <summary>What it is called: the person as the books write them, or the name of the folder without its technical words.</summary>
    public string Name { get; set; } = "";
    /// <summary>Books that lie in it and are a series by themselves, in a collection that has others: "Batman 01.cbz", "Batman 02.cbz" next to "Annuals/".</summary>
    public bool Own { get; set; }

    public IEnumerable<Found> All() => Books.Concat(Inside.SelectMany(n => n.All()));
    public IEnumerable<FolderNode> Nodes() => Inside.SelectMany(n => n.Nodes()).Prepend(this);
    /// <summary>The nearest one above that holds series: a collection, an author.</summary>
    public FolderNode? Holder { get { var n = Above; while (n != null && !Layout.Holds(n.Role)) n = n.Above; return n; } }
}

/// <summary>Where every book of a library belongs, and the folders that hold several series.</summary>
public sealed record FolderPlan(List<Candidate> Books, List<FolderNode> Holders, List<FolderNode> Series)
{
    public Dictionary<string, Candidate> At { get; } = Books.GroupBy(b => b.Path, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Reads what the folders of a library mean. Three floors are a collection (or an author, a studio), a series, and its books; two are a series and its
/// books; one is a book alone. A floor counts the books: a file, or the folder of an audiobook. The roles come from the layout of the library, what
/// somebody said of one folder comes before it, and what the books say corrects it.
/// </summary>
public static partial class Folders
{
    // "Specials", "Tome 01": a folder of the series, not a series. For what is drawn, "Chapters" and "Volumes" too.
    [GeneratedRegex(@"^(specials?|extras?|bonus|one[- ]?shots?|omake|hors[- ]?s[ée]ries?|(tomes?|vol(ume)?s?|book|livre|t|v)\s*\.?\s*\d+(\s.*)?)$", RegexOptions.IgnoreCase)]
    public static partial Regex Technical();
    [GeneratedRegex(@"^(chapters?|chapitres?|volumes?|tomes?|chaps?|issues?|num[ée]ros?)$", RegexOptions.IgnoreCase)] private static partial Regex Parts();
    [GeneratedRegex(@"(^|\s)(collection|univers|universe|anthology|anthologie|int[ée]grales?)(\s|$)", RegexOptions.IgnoreCase)] private static partial Regex CollectionWord();
    [GeneratedRegex(@"(^|\s)studios?(\s|$)", RegexOptions.IgnoreCase)] private static partial Regex StudioWord();
    [GeneratedRegex(@"\b(saga|trilog(y|ie)|cycle|chroni(cles|ques)|series?|s[ée]ries?|tomes?|volumes?|vol|book|livres?|novels?|romans?|collection|univers(e)?|legends?|l[ée]gendes?|tales|contes|the|le|la|les|l|of|and|et|du|des|un|une|a|an)\b", RegexOptions.IgnoreCase)] private static partial Regex Storied();
    [GeneratedRegex(@"^\p{Lu}[\p{L}'’\-]*\.?(\s+(\p{Lu}\.?|\p{Lu}[\p{L}'’\-]+|de|van|von|der|da|di|du|le|la)){1,3}$")] private static partial Regex LooksLikeSomebody();

    /// <summary>A folder that is only a shelf of the one above, for this kind of library.</summary>
    public static bool IsPart(string folder, LibraryKind kind) => Technical().IsMatch(folder) || (kind is LibraryKind.Comic or LibraryKind.Manga && Parts().IsMatch(folder));

    /// <param name="known">What is known of the books, by path. Nothing at the first scan.</param>
    /// <param name="somebody">The people the server knows, by <see cref="Names.KeyOf"/>.</param>
    public static FolderPlan Plan(IEnumerable<Found> found, LibraryKind kind, Layout layout, IReadOnlyDictionary<string, Known>? known = null, IReadOnlySet<string>? somebody = null)
    {
        var top = new FolderNode("", "", null) { Role = FolderRole.Pass };
        var nodes = new Dictionary<string, FolderNode>(StringComparer.Ordinal) { [""] = top };
        FolderNode NodeOf(string root, string folder)
        {
            var rel = Rel(root, folder);
            if (rel is "." or "") return top;
            if (nodes.TryGetValue(rel, out var there)) return there;
            var above = NodeOf(root, Path.GetDirectoryName(folder)!);
            var made = new FolderNode(folder, rel, above);
            above.Inside.Add(made);
            return nodes[rel] = made;
        }
        foreach (var f in found) NodeOf(f.Root, f.Folder).Books.Add(f);

        var reader = new Reader(kind, layout, known ?? new Dictionary<string, Known>(), somebody ?? new HashSet<string>());
        foreach (var n in top.Inside.OrderBy(n => n.Rel, StringComparer.Ordinal)) reader.Settle(n, 0, false);

        var books = new List<Candidate>();
        foreach (var n in top.Nodes()) foreach (var b in n.Books) books.Add(Place(b, n, kind, layout));
        var all = top.Nodes().Where(n => n != top).ToList();
        return new(books, all.Where(n => Layout.Holds(n.Role) && n.All().Any()).ToList(), all.Where(n => n.Role == FolderRole.Series).ToList());
    }

    // ------------------------------------------------------------------ the role of each folder

    private sealed class Reader(LibraryKind kind, Layout layout, IReadOnlyDictionary<string, Known> known, IReadOnlySet<string> somebody)
    {
        /// <summary>"* Collection": the stars stand for anything, and accents and capitals do not count.</summary>
        private readonly List<(Regex Name, FolderRole Role)> _names = layout.Names.Select(n => (new Regex($"^{string.Join(".*", n.Key.Split('*').Select(p => Regex.Escape(NameParser.Normalize(p))))}$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200)), n.Value)).ToList();

        /// <param name="level">How many folders above hold series.</param>
        /// <param name="within">A folder above was said to be one series: this one is a part of it.</param>
        public void Settle(FolderNode n, int level, bool within)
        {
            n.Name = NameParser.CleanSeriesName(n.Folder) is { Length: > 0 } clean ? clean : n.Folder;
            (n.Role, n.Sure, n.Why) = Role(n, level, within);
            // Kept as they are, but nothing is made of them.
            if ((n.Role == FolderRole.Collection && !layout.Collections) || (Layout.Person(n.Role) && !layout.People))
                (n.Role, n.Why) = n.Inside.Count == 0 && n.Role == FolderRole.Collection ? (FolderRole.Series, "last") : (FolderRole.Pass, "level");
            if (Layout.Person(n.Role)) n.Name = Called(n) ?? (Names.Split(n.Name, true).FirstOrDefault() ?? n.Name);
            if (n.Role == FolderRole.Collection) n.Own = n.Books.Count > 1 && n.Inside.Count > 0 && Numbered(n);
            if (Layout.Person(n.Role) && layout.Loose == "series") n.Own = n.Books.Count > 1;
            if (n.Role == FolderRole.Collection && layout.Loose == "series") n.Own = n.Books.Count > 0;
            foreach (var x in n.Inside.OrderBy(x => x.Rel, StringComparer.Ordinal)) Settle(x, level + (Layout.Holds(n.Role) ? 1 : 0), within || (n.Role == FolderRole.Series && !layout.Classic));
        }

        private (FolderRole, double, string) Role(FolderNode n, int level, bool within)
        {
            if (layout.Folders.TryGetValue(n.Rel, out var said) && said != FolderRole.Auto) return (said, 1, "hand");
            var plain = NameParser.Normalize(n.Folder);
            foreach (var (name, role) in _names) if (role != FolderRole.Auto && name.IsMatch(plain)) return (role, .95, "name");
            if (within) return (FolderRole.Pass, .9, "level");
            if (layout.Classic) return n.Books.Count > 0 ? (FolderRole.Series, 1, "level") : (FolderRole.Pass, 1, "level");
            if (Depth(n) > layout.Depth) return (FolderRole.Pass, 1, "level");
            // "Series only": no folder stands for anything but the series in it.
            if (layout is { Smart: true, Levels: [FolderRole.Series] }) return n.Inside.Count == 0 ? (FolderRole.Series, .95, "last") : (FolderRole.Pass, .95, "level");

            var plan = layout.Levels.ElementAtOrDefault(level) is var p && level < layout.Levels.Count ? p : FolderRole.Series;
            var who = layout.Smart ? Somebody(n) : null;
            if (n.Inside.Count == 0)
            {
                // The last folder: a series, unless it is that of somebody whose books lie in it side by side.
                if (who is { } person && (level == 0 || Layout.Person(plan) || plan == FolderRole.Auto)) return (person.Role, person.Sure, "books");
                if (!layout.Smart) return Layout.Person(plan) ? (plan, 1, "level") : (FolderRole.Series, 1, "last");
                if (plan == FolderRole.Collection && CollectionWord().IsMatch(n.Name) && !Numbered(n)) return (FolderRole.Collection, .8, "name");
                if ((plan is FolderRole.Studio or FolderRole.Auto) && StudioWord().IsMatch(n.Name)) return (FolderRole.Studio, .8, "name");
                if (Layout.Person(plan) && !Told(n))
                {
                    if (!Numbered(n) && !Carried(n) && Looks(n)) return (plan, .55, "looks");
                    return (FolderRole.Series, .6, "last");
                }
                return (FolderRole.Series, .9, "last");
            }
            // Folders with books in this one: it holds several series.
            if (who is { } maker && (level == 0 || Layout.Person(plan) || plan == FolderRole.Auto)) return (maker.Role, maker.Sure, "books");
            if (StudioWord().IsMatch(n.Name) && (plan is FolderRole.Studio or FolderRole.Auto || kind == LibraryKind.Manga)) return (FolderRole.Studio, .8, "name");
            if (plan == FolderRole.Auto) return !Told(n) && Looks(n) ? (FolderRole.Author, .5, "looks") : (FolderRole.Collection, .7, "level");
            // "Star Wars" where an author is expected: its books are by others.
            if (Layout.Person(plan) && layout.Smart) return Told(n) ? (FolderRole.Collection, .75, "books") : (plan, Looks(n) ? .65 : .5, "level");
            if (plan == FolderRole.Series) return layout.Smart ? (FolderRole.Collection, .6, "level") : (FolderRole.Series, 1, "level");
            return (plan, .9, "level");
        }

        private static int Depth(FolderNode n) => n.Rel.Count(c => c == '/') + 1;

        private IEnumerable<Known> Of(FolderNode n) => n.All().Select(b => known.GetValueOrDefault(b.Path)).OfType<Known>();
        private bool Told(FolderNode n) => Of(n).Any(k => !string.IsNullOrWhiteSpace(k.Authors ?? k.Artists));

        /// <summary>Is this folder named after who made the books that are in it?</summary>
        private (FolderRole Role, double Sure)? Somebody(FolderNode n)
        {
            int told = 0, authors = 0, artists = 0, studios = 0;
            foreach (var k in Of(n))
            {
                if (string.IsNullOrWhiteSpace(k.Authors ?? k.Artists ?? k.Studios)) continue;
                told++;
                if (Names.Split(k.Authors, false).Concat(Names.Split(k.Authors, true)).Any(a => Same(n.Folder, a))) authors++;
                else if (Names.Split(k.Artists, false).Any(a => Same(n.Folder, a))) artists++;
                else if (Names.Split(k.Studios, false).Any(a => Same(n.Folder, a))) studios++;
            }
            if (told > 0)
            {
                var (role, most) = new[] { (FolderRole.Author, authors), (FolderRole.Artist, artists), (FolderRole.Studio, studios) }.MaxBy(x => x.Item2);
                return most > 0 && most * 5 >= told * 2 ? (role, Math.Min(.99, .6 + .4 * most / told)) : null;
            }
            // Nothing is known of these books yet, but the server knows somebody of that name.
            return somebody.Contains(Names.KeyOf(NameParser.CleanSeriesName(n.Folder))) && !Numbered(n) ? (FolderRole.Author, .7) : null;
        }

        /// <summary>The name as the books write it, when they agree on who the folder is.</summary>
        private string? Called(FolderNode n) => Of(n).SelectMany(k => Names.Split(k.Authors, false).Concat(Names.Split(k.Artists, false)).Concat(Names.Split(k.Studios, false))).Where(a => Same(n.Folder, a)).GroupBy(a => a).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key.Length).FirstOrDefault()?.Key;

        /// <summary>Most of its books have a place of their own: they are the volumes of something.</summary>
        private bool Numbered(FolderNode n)
        {
            if (n.Books.Count == 0) return false;
            var places = n.Books.Select(b => NameParser.ParseItem(b.Stem, n.Name, kind).Number).OfType<double>().Distinct().Count();
            return places >= Math.Max(kind is LibraryKind.Comic or LibraryKind.Manga ? 1 : 2, (n.Books.Count + 1) / 2);
        }

        /// <summary>The files are named after the folder: "Harry Potter/Harry Potter and the…".</summary>
        private static bool Carried(FolderNode n) => NameParser.Normalize(n.Name) is { Length: > 2 } name && n.Books.Count(b => $" {NameParser.Normalize(b.Stem)} ".Contains($" {name} ")) * 2 > n.Books.Count;

        private static bool Looks(FolderNode n) => LooksLikeSomebody().IsMatch(n.Name) && !Storied().IsMatch(n.Name) && !n.Name.Any(char.IsDigit);
    }

    /// <summary>"Hobb, Robin", "Robin HOBB" and "Hobb" are Robin Hobb; "Frank" is not Frank Herbert.</summary>
    public static bool Same(string folder, string person)
    {
        var name = NameParser.CleanSeriesName(folder); var key = Names.KeyOf(name); var other = Names.KeyOf(person);
        if (key.Length < 2 || other.Length < 2) return false;
        if (key == other || Names.Turned(person).Contains(key) || Names.Split(name, true).Any(n => Names.KeyOf(n) == other)) return true;
        var a = NameParser.Normalize(name).Split(' ').Where(w => w.Length > 1).ToHashSet(); var b = NameParser.Normalize(person).Split(' ').Where(w => w.Length > 1).ToArray();
        if (a.Count == 0 || b.Length < 2) return false;
        // The family name alone, or all of the name with something around it.
        return a.Count == 1 ? a.Contains(b[^1]) && b[^1].Length > 3 : a.Count <= b.Length + 1 && (b.All(a.Contains) || a.All(b.Contains));
    }

    // ------------------------------------------------------------------ where a book goes

    private static Candidate Place(Found b, FolderNode n, LibraryKind kind, Layout layout)
    {
        var at = n;
        while (at.Role == FolderRole.Pass && at.Above != null) at = at.Above;
        var holder = Layout.Holds(at.Role) ? at : at.Holder;
        Candidate Make(string key, string name, string folder, ParsedName? parsed) => new(b.Path, b.Format, key, name, folder, b.Signature, b.Size, b.AudioFiles, parsed) { Within = holder?.Rel };

        if (at.Role == FolderRole.Series || at.Own) return Make("dir:" + at.Rel, NameParser.CleanSeriesName(at.Folder), at.Path, null);
        // Loose at the top of the library, or in the folder of a collection or of an author: by itself, or with those that have the same name and another number.
        var above = at.Above == null ? b.Root : at.Path;
        var parsed = NameParser.ParseRootName(b.Stem, kind);
        if (parsed?.Series != null && !(Layout.Person(at.Role) && (Same(at.Folder, parsed.Series) || Same(parsed.Series, at.Name))))
            return Make("name:" + (at.Above == null ? "" : at.Rel + "/") + NameParser.Normalize(parsed.Series), parsed.Series, b.IsFile ? above : b.Path, parsed);
        return Make((b.IsFile ? "file:" : "dir:") + Rel(b.Root, b.Path), NameParser.CleanSeriesName(b.Stem) is { Length: > 0 } name ? name : b.Stem, b.IsFile ? above : b.Path, null);
    }

    public static string Rel(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
}
