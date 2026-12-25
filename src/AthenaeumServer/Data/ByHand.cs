namespace AthenaeumServer.Data;

/// <summary>What somebody wrote, or emptied, by hand: it is locked, and nothing else stands in its place.</summary>
public static class ByHand
{
    /// <summary>What an administrator is doing: nothing (a scan, a source, the server itself), asking the sources about something, or writing it.</summary>
    public enum Hand { Nobody, Asks, Writes }
    /// <summary>...and on what: this very book, or this very series.</summary>
    public sealed record Touch(Hand Hand, bool Item, int Id);
    private static readonly AsyncLocal<Touch?> Current = new();
    /// <summary>Set for the time of a request, and carried along by what goes on after it.</summary>
    public static Touch? Now { get => Current.Value; set => Current.Value = value; }

    /// <summary>What a request to this address is: "/api/admin/items/12/metadata/refresh" asks about book 12, "/api/admin/items/12" writes it.</summary>
    public static Touch? Of(string method, string path)
    {
        if (method is "GET" or "HEAD" or "OPTIONS") return null;
        var p = path.Trim('/').Split('/');
        if (p.Length < 4 || p[0] != "api" || p[1] != "admin" || p[2] is not ("series" or "items") || !int.TryParse(p[3], out var id)) return null;
        // Choosing which book it is, is a change by hand; asking for it to be looked at again, or to forget everything, is not.
        return new(p.Length > 4 && (p[4] == "identify" || (p[4] == "metadata" && p.ElementAtOrDefault(5) != "apply")) ? Hand.Asks : Hand.Writes, p[2] == "items", id);
    }

    /// <summary>Customized, and nobody is asking about this very one: its entry at the sources stays the one it has, and only blanks are filled.</summary>
    public static bool Stays(Item i) => i.Custom && !(Now is { } now && (now.Item ? now.Id == i.Id : now.Id == i.SeriesId && i.Series?.ItemCount == 1));
    public static bool Stays(Series s, Item? only = null) => s.Custom && !(Now is { } now && (now.Item ? only != null && now.Id == only.Id : now.Id == s.Id));

    public static HashSet<string> Locks(string fields) =>
        fields.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The text of a book: its own, or that of its series when it has none. None at all when somebody emptied it.</summary>
    public static string? Summary(Item i, Series s) => i.Summary ?? (Locks(i.LockedFields).Contains("summary") ? null : s.Summary);

    /// <summary>The text of a series: its own, or that of this book of it.</summary>
    public static string? Summary(Series s, Item i) => s.Summary ?? (Locks(s.LockedFields).Contains("summary") ? null : i.Summary);

    /// <summary>What a page says, field by field, to know afterwards what was changed.</summary>
    public sealed record Page(string? Title, string? Summary, string? Genres, string? Tags, string? Publisher, string? Language, int? Year, double? Rating, string? AgeRating, HashSet<string> Locked)
    {
        public object?[] Fields => [Summary, Genres, Tags, Publisher, Language, Year, Rating, AgeRating];
    }
    private static readonly string[] Shared = ["summary", "genres", "tags", "publisher", "language", "year", "rating", "ageRating"];

    public static Page Of(Series s) => new(s.Name, s.Summary, s.Genres, s.Tags, s.Publisher, s.Language, s.Year, s.Rating, s.AgeRating, Locks(s.LockedFields));
    public static Page Of(Item i) => new(i.Title, i.Summary, i.Genres, i.Tags, i.Publisher, i.Language, i.Year, i.Rating, i.AgeRating, Locks(i.LockedFields));

    /// <summary>
    /// A book alone in its series has two pages that say the same thing: what was written on one goes on the other, and so does the padlock.
    /// <paramref name="before"/> is the page that was edited, as it was. <paramref name="always"/>: false for a volume of a comic, which may have a text of its own.
    /// </summary>
    public static void Share(Series s, Item i, Page before, bool toSeries, bool always)
    {
        var (now, there) = toSeries ? (Of(i), Of(s)) : (Of(s), Of(i));
        var locks = there.Locked;
        for (var n = 0; n < Shared.Length; n++)
        {
            var (field, was, value, other) = (Shared[n], before.Fields[n], now.Fields[n], there.Fields[n]);
            var written = !Equals(was, value);
            if (!written && now.Locked.Contains(field) == before.Locked.Contains(field)) continue;
            if (!always && other != null && !Equals(other, was)) continue;
            if (written)
                switch (field)
                {
                    case "summary": if (toSeries) s.Summary = now.Summary; else i.Summary = now.Summary; break;
                    case "genres": if (toSeries) s.Genres = now.Genres; else i.Genres = now.Genres; break;
                    case "tags": if (toSeries) s.Tags = now.Tags; else i.Tags = now.Tags; break;
                    case "publisher": if (toSeries) s.Publisher = now.Publisher; else i.Publisher = now.Publisher; break;
                    case "language": if (toSeries) s.Language = now.Language; else i.Language = now.Language; break;
                    case "year": if (toSeries) s.Year = now.Year; else i.Year = now.Year; break;
                    case "rating": if (toSeries) s.Rating = now.Rating; else i.Rating = now.Rating; break;
                    case "ageRating": if (toSeries) s.AgeRating = now.AgeRating; else i.AgeRating = now.AgeRating; break;
                }
            if (now.Locked.Contains(field)) locks.Add(field); else locks.Remove(field);
        }
        // Its name, when both had the same one: a folder is often called "Author - Title". The title of a book is always that of its page.
        if (now.Title is { Length: > 0 } title && title != before.Title && ((toSeries && always) || string.Equals(before.Title, there.Title, StringComparison.OrdinalIgnoreCase)))
        {
            if (toSeries) (s.Name, s.SortName) = (title, Scanning.NameParser.SortName(title)); else i.Title = title;
            locks.Add(toSeries ? "name" : "title");
        }
        if (toSeries) s.LockedFields = string.Join(',', locks); else i.LockedFields = string.Join(',', locks);
    }
}
