using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Data;

/// <summary>What counts as 18+, and the filter that keeps it from people who may not see it.</summary>
public static partial class AdultContent
{
    // Ratings as the sources and ComicInfo.xml write them: "18+", "R18+", "Adults Only 18+", "Mature 17+", "X18+", "erotica".
    // A podcast marked "explicit" only swears: not counted.
    [GeneratedRegex(@"adult|mature|erotic|porn|hentai|\bx\s*18|\br-?\s*18|18\s*\+|^x$|^18$", RegexOptions.IgnoreCase)]
    private static partial Regex Rating();
    // "Mature" as a genre says little; these do not.
    [GeneratedRegex(@"(^|,)\s*(hentai|erotica|erotic|érotique|erotique|pornographic|pornography|adult|adults only|smut|r18|18\+)\s*(,|$)", RegexOptions.IgnoreCase)]
    private static partial Regex Label();

    // "Hentai", "Collection adulte", "BD 18+"... but not "Young adult" or "Jeunes adultes".
    [GeneratedRegex(@"hentai|porn|\bxxx\b|erotic|érotique|erotique|(?<!young[\s_-]*)\badults?\b|(?<!jeunes?[\s_-]*)\badultes?\b|18\s*\+", RegexOptions.IgnoreCase)]
    private static partial Regex Name();
    /// <summary>A library named so is for adults unless an administrator says otherwise.</summary>
    public static bool Named(string? name) => name != null && Name().IsMatch(name);

    public static bool Is(string? ageRating, string? genres, string? tags) =>
        ageRating != null && Rating().IsMatch(ageRating) || genres != null && Label().IsMatch(genres) || tags != null && Label().IsMatch(tags);

    /// <summary>Only what this person may see. An adult library opened to someone is shown whole: that choice was made for the library.</summary>
    public static IQueryable<Series> For(this IQueryable<Series> all, bool adult) => adult ? all : all.Where(s => s.Adult != true || s.Library!.Adult);
    public static IQueryable<Item> For(this IQueryable<Item> all, bool adult) => adult ? all : all.Where(i => i.Series!.Adult != true || i.Series.Library!.Adult);

}
