using System.Text.RegularExpressions;

namespace AthenaeumServer.Data;

/// <summary>What several books of one story are called: a series, a saga or a trilogy. It is one system: a page made from a folder and one that somebody made are the same thing.</summary>
public static partial class Forms
{
    public const string Series = "series", Saga = "saga", Trilogy = "trilogy";

    [GeneratedRegex(@"\btr[iy]log|トリロジー|三部作|трилоги|ثلاثية", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Three();
    [GeneratedRegex(@"\b(sagas?|cycles?|chroni(cles|ques)|cr[oó]nicas|cronache|chroniken?|zyklus|ciclo)\b|サーガ|сага|хроники|ملحمة", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Long();

    /// <summary>Null: that is not one of the three.</summary>
    public static string? Clean(string? form) => form?.Trim().ToLowerInvariant() is Series or Saga or Trilogy ? form.Trim().ToLowerInvariant() : null;

    /// <summary>What somebody said, else what its name says.</summary>
    public static string Of(string? said, string name) => Clean(said) ?? (Three().IsMatch(name) ? Trilogy : Long().IsMatch(name) ? Saga : Series);
    public static string Of(Data.Series s) => Of(s.Form, s.Name);

    /// <summary>
    /// One book that belongs to nothing: opening it opens the book. The first volume of a manga that has a folder of its own is a series that begins; a
    /// novel is a novel, whatever its folder.
    /// </summary>
    public static bool Alone(Data.Series s, IReadOnlyList<Item> books, LibraryKind kind)
    {
        if (books.Count != 1 || kind == LibraryKind.Podcast || Clean(s.Form) != null) return false;
        if (kind is LibraryKind.Book or LibraryKind.Audiobook) return true;
        return !s.GroupKey.StartsWith("dir:", StringComparison.Ordinal) || (books[0].Number == null && books[0].NumberLabel == null) || books[0].Format == ItemFormat.ImageFolder;
    }
}
