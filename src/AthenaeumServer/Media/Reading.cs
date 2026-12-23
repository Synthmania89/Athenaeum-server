using System.Text.RegularExpressions;
using AthenaeumServer.Data;

namespace AthenaeumServer.Media;

/// <summary>
/// Which way a series is read. A manga goes from right to left; a manhwa is one long strip read downwards; a manhua is one or the
/// other; the rest goes from left to right. Decided for each series, so that they can share a library.
/// </summary>
public static partial class Reading
{
    public const string RightToLeft = "rtl", LeftToRight = "ltr", Vertical = "vertical";

    public static bool Drawn(LibraryKind k) => k is LibraryKind.Comic or LibraryKind.Manga;
    public static string? Clean(string? mode) => mode is RightToLeft or LeftToRight or Vertical ? mode : null;

    /// <summary>What sources call a type ("Manhwa", "manhua", "Manga") as a country.</summary>
    public static string? Country(string? type) => type?.Trim().ToLowerInvariant() switch
    {
        "manga" or "doujinshi" or "one_shot" or "one-shot" or "oneshot" => "JP", "manhwa" => "KR", "manhua" => "CN", _ => null,
    };

    /// <summary>"manga", "manhwa", "manhua", or null when it is not known (or a comic).</summary>
    public static string? Type(string? origin) => origin switch { "jp" => "manga", "kr" => "manhwa", "cn" or "tw" or "hk" => "manhua", _ => null };

    /// <summary>The way it is read when nobody chose: the administrator for the series, then for the library, then what it is.</summary>
    public static string ModeOf(LibraryKind kind, string? origin, bool? longStrip, string? series, string? library) =>
        Clean(series) ?? Clean(library) ?? (longStrip == true ? Vertical : Type(origin) switch
        {
            "manga" => RightToLeft,
            "manhwa" => Vertical,
            "manhua" => LeftToRight,
            // Of a country that reads the other way (a comic drawn in France, in the manga library), or not known.
            _ => kind == LibraryKind.Manga && string.IsNullOrEmpty(origin) ? RightToLeft : LeftToRight,
        });

    [GeneratedRegex(@"\b(?:manhwas?|korean|cor[ée]en(?:ne)?s?)\b", RegexOptions.IgnoreCase)] private static partial Regex Korean();
    [GeneratedRegex(@"\b(?:manhuas?|donghua|chinese|chinois(?:e|es)?)\b", RegexOptions.IgnoreCase)] private static partial Regex Chinese();
    [GeneratedRegex(@"\b(?:web-?toons?|long[ _-]?strip)\b", RegexOptions.IgnoreCase)] private static partial Regex Strip();

    /// <summary>What its own words say of a series: genres, tags, then the names of its folders and of its library.</summary>
    public static (string? Origin, bool? LongStrip) Guess(Series s, Library lib)
    {
        foreach (var words in new[] { $"{s.Genres}, {s.Tags}", s.FolderPath.Replace('_', ' '), lib.Name })
        {
            var strip = Strip().IsMatch(words);
            // "Manga, Manhwa, Webtoon": the name of a library that holds everything says nothing.
            var both = Korean().IsMatch(words) && (Chinese().IsMatch(words) || Regex.IsMatch(words, @"\bmangas?\b", RegexOptions.IgnoreCase));
            if (Korean().IsMatch(words) && !both) return ("kr", strip ? true : null);
            if (Chinese().IsMatch(words) && !both) return ("cn", strip ? true : null);
            if (strip && !both && !Regex.IsMatch(words, @"\bmangas?\b", RegexOptions.IgnoreCase)) return (null, true);
        }
        return (null, null);
    }
}
