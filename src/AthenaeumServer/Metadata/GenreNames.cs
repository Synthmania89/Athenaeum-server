using AthenaeumServer.Scanning;

namespace AthenaeumServer.Metadata;

/// <summary>Sorts the genres out of what the sources send.</summary>
public static class GenreNames
{
    /// <summary>Shelf names that say nothing about a book. Kept only when there is nothing else.</summary>
    private static readonly HashSet<string> Empty = new(StringComparer.OrdinalIgnoreCase)
    {
        "Books", "Book", "eBooks", "General", "Fiction", "Nonfiction", "Non-fiction", "Fiction & Literature", "Literature & Fiction", "Livres", "Libros", "Libri", "Livros", "Bücher", "Книги", "ブック", "الكتب", "Audiobooks", "Podcasts",
        "Romans et littérature", "Fiction et littérature", "Ficción y literatura", "Narrativa e letteratura", "Romane und Literatur", "Ficção e literatura",
    };

    public static List<string> Clean(IEnumerable<string> genres)
    {
        var all = genres.Select(g => g.Trim()).Where(g => g.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var real = all.Where(g => !Empty.Contains(g)).ToList();
        return real.Count > 0 ? real : all.Take(1).ToList();
    }

    /// <summary>"hard-science-fiction" and "space-opera" as names; what is not known keeps its words.</summary>
    public static List<string> FromSlugs(IEnumerable<string> slugs)
    {
        var all = slugs.Where(s => s.Length > 1).ToList();
        var known = FromSubjects(all.Select(s => s.Replace('-', ' ')));
        return known.Count > 0 ? known : all.Take(4).Select(s => System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s.Replace('-', ' '))).ToList();
    }

    /// <summary>The genres that can be recognised in a list of library subjects, with the name they take.</summary>
    private static readonly (string Word, string Genre)[] Known =
    [
        ("science fiction", "Science Fiction"), ("fantasy", "Fantasy"), ("horror", "Horror"), ("ghost stories", "Horror"), ("mystery", "Mystery"), ("detective", "Mystery"), ("thriller", "Thriller"), ("suspense", "Thriller"),
        ("spy", "Thriller"), ("romance", "Romance"), ("love stories", "Romance"), ("historical fiction", "Historical Fiction"), ("adventure", "Adventure"), ("western", "Western"), ("war stories", "War"), ("dystopia", "Dystopian"),
        ("humor", "Humor"), ("humour", "Humor"), ("satire", "Satire"), ("poetry", "Poetry"), ("drama", "Drama"), ("plays", "Drama"), ("fairy tales", "Fairy Tales"), ("short stories", "Short Stories"), ("classic", "Classics"),
        ("comic books", "Comics"), ("graphic novels", "Graphic Novels"), ("juvenile", "Children"), ("children's", "Children"), ("young adult", "Young Adult"), ("biography", "Biography"), ("autobiography", "Biography"), ("memoir", "Memoir"),
        ("true crime", "True Crime"), ("philosophy", "Philosophy"), ("psychology", "Psychology"), ("self-help", "Self-Help"), ("religion", "Religion"), ("spiritual", "Spirituality"), ("cooking", "Cooking"), ("cookbook", "Cooking"),
        ("travel", "Travel"), ("history", "History"), ("politics", "Politics"), ("political science", "Politics"), ("economics", "Economics"), ("business", "Business"), ("science", "Science"), ("mathematics", "Science"), ("computers", "Computers"),
        ("art", "Art"), ("music", "Music"), ("sports", "Sports"), ("health", "Health"), ("gardening", "Gardening"), ("essays", "Essays"), ("manga", "Manga"),
    ];

    /// <summary>
    /// Open Library files a novel under "Dune (Imaginary place)", "Translations into Russian" and "New York Times reviewed" as well as under
    /// "Science fiction". Only the last kind is a genre, and the ones named most often come first.
    /// </summary>
    public static List<string> FromSubjects(IEnumerable<string> subjects)
    {
        var found = new Dictionary<string, int>();
        foreach (var s in subjects.Take(80))
        {
            var words = NameParser.Normalize(s);
            // "Science" is in "science fiction", "history" in "social life and customs, history": the longest name that fits is the one.
            foreach (var (word, genre) in Known.OrderByDescending(k => k.Word.Length))
            {
                var w = NameParser.Normalize(word);
                if (!$" {words} ".Contains($" {w} ") && !(w.Length > 5 && words.StartsWith(w))) continue;
                if (genre is "History" or "Art" or "Science" or "Travel" or "Music" or "Religion" or "Drama" && words.Split(' ').Length > 2) break;
                found[genre] = found.GetValueOrDefault(genre) + 1;
                break;
            }
        }
        // One cataloguer among many filed "The Martian" under children's fiction: what is named once, next to what is named three times, is noise.
        var top = found.Count == 0 ? 0 : found.Values.Max();
        var kept = found.Where(f => top < 3 || f.Value >= 2).ToDictionary();
        if (kept.TryGetValue("Children", out var young) && young < top && kept.Keys.Any(g => g is "Horror" or "Thriller" or "True Crime" or "Psychology")) kept.Remove("Children");
        return kept.OrderByDescending(f => f.Value).Take(5).Select(f => f.Key).ToList();
    }
}
