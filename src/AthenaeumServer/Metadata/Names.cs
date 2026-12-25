using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AthenaeumServer.Metadata;

/// <summary>The people in "Terry Pratchett &amp; Neil Gaiman", "Herbert, Frank" or "Jules Verne, Full Cast".</summary>
public static partial class Names
{
    [GeneratedRegex(@"\s*[;/]\s*|\s+&\s+|\s*,\s*|\s+(?:and|et|und|y|e)\s+(?=\p{Lu}\S*\s+\p{Lu})")] private static partial Regex Between();
    [GeneratedRegex(@"\s*[\(\[].*?[\)\]]|\s+(?:Jr|Sr|PhD|Ph\.D|MD|M\.D)\.?$", RegexOptions.IgnoreCase)] private static partial Regex Extra();
    // "Jean Dupont - traducteur", "foreword by": they helped, but they are not who one looks for.
    [GeneratedRegex(@"\s[-–]\s.*(transl|tradu|überset|foreword|préface|prefac|intro|editor|afterword|contribut|illustrat)|^(foreword|introduction|preface|translated|adapted)\b", RegexOptions.IgnoreCase)] private static partial Regex Helper();
    [GeneratedRegex(@"^(various( authors| artists)?|unknown( author)?|full cast|anonymous|anonyme|divers|inconnu|auteurs? divers|aa\.? ?vv\.?|n/?a|none|collectif|varios|vari|author|narrator|multiple narrators|a full cast|virtual voice)$", RegexOptions.IgnoreCase)] private static partial Regex Nobody();

    /// <summary>With <paramref name="reversed"/>, "Herbert, Frank" is one person: book files are often written that way, comics and manga never.</summary>
    public static List<string> Split(string? people, bool reversed)
    {
        if (string.IsNullOrWhiteSpace(people)) return [];
        var s = Extra().Replace(people, "").Trim();
        var commas = s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (reversed && commas.Length == 2 && !commas[0].Contains(' ') && !commas[1].Contains('&') && commas[1].Split(' ').Length <= 3) return Keep([$"{commas[1]} {commas[0]}"]);
        return Keep(Between().Split(s));
    }

    private static List<string> Keep(IEnumerable<string> names) => names.Select(n => n.Trim(' ', '.', '-', '–', '"', '\'')).Where(n => n.Length is > 1 and < 80 && n.Any(char.IsLetter) && !Nobody().IsMatch(n) && !Helper().IsMatch(n))
        .DistinctBy(KeyOf).Where(n => KeyOf(n).Length > 1).Take(12).ToList();

    /// <summary>Letters and digits only, without accents: "J. K. Rowling", "J.K. Rowling" and "JK Rowling" are one key.</summary>
    public static string KeyOf(string name)
    {
        var b = new StringBuilder();
        foreach (var c in Scanning.NameParser.Whole(name).Normalize(NormalizationForm.FormD))
            if (char.IsLetterOrDigit(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(char.ToLowerInvariant(c));
        return b.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>The keys of the same name written the other way round: "Hobb Robin" and "Robin Hobb".</summary>
    public static List<string> Turned(string name)
    {
        var w = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return w.Length is < 2 or > 4 ? [] : new[] { KeyOf(string.Concat(w[1..]) + w[0]), KeyOf(w[^1] + string.Concat(w[..^1])) }.Distinct().Where(k => k != KeyOf(name)).ToList();
    }

    /// <summary>Under its last word: "verne jules". Names in an alphabet of their own stay as they are.</summary>
    public static string SortOf(string name)
    {
        var words = Scanning.NameParser.Normalize(name).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length < 2 || words[0].Any(c => c > 0x24f) ? string.Join(' ', words) : $"{words[^1]} {string.Join(' ', words[..^1])}";
    }
}
