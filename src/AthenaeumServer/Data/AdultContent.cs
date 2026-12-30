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

    [GeneratedRegex(@"(\d{1,2})\s*(?:\+|ans|and up|years|jahre|años|anni)|(?:^|[^\d])(\d{1,2})$", RegexOptions.IgnoreCase)] private static partial Regex Years();
    [GeneratedRegex(@"(^|,)\s*(children'?s?( books| fiction| literature)?|kids|jeunesse|enfants|picture books|juvenile( fiction| literature)?|middle grade)\s*(,|$)", RegexOptions.IgnoreCase)] private static partial Regex Young();

    /// <summary>For whom it is, in years, from what sources and files write: "Teen", "PG-13", "12+", "Mature 17+". Null: nobody says.</summary>
    public static int? AgeOf(string? rating, string? genres, bool adult)
    {
        if (adult) return rating != null && Years().Match(rating) is { Success: true } m && int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value) is >= 16 and <= 21 and var y ? y : 18;
        var r = rating?.Trim().ToLowerInvariant() ?? "";
        if (r.Length > 0)
        {
            if (Years().Match(r) is { Success: true } n && int.Parse(n.Groups[1].Success ? n.Groups[1].Value : n.Groups[2].Value) is <= 21 and var years) return years;
            if (r.StartsWith("teen") || r is "t" or "ado" or "adolescent") return 13;
            if (r.Contains("suggestive") || r is "r" or "t+") return 15;
            if (r.StartsWith("everyone") || r.StartsWith("all") || r is "g" or "e" or "tout public" or "tous publics" or "early childhood" or "kids" || r.Contains("kids to")) return 0;
            if (r is "pg" or "parental guidance") return 10;
        }
        return genres != null && Young().IsMatch(genres) ? 6 : null;
    }

    /// <summary>Only what this person may see. An adult library opened to someone is shown whole: that choice was made for the library.</summary>
    public static IQueryable<Series> For(this IQueryable<Series> all, Sight eyes)
    {
        if (!eyes.Adult) all = all.Where(s => s.Adult != true || s.Library!.Adult);
        if (eyes.MaxAge is { } max) { var free = eyes.Unrated; all = all.Where(s => s.Age == null ? free : s.Age <= max); }
        foreach (var g in eyes.Genres) { var like = $"%, {g.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}, %"; all = all.Where(s => !EF.Functions.Like(", " + (s.Genres ?? "") + ", ", like, "\\") && !EF.Functions.Like(", " + (s.Tags ?? "") + ", ", like, "\\")); }
        return all;
    }
    public static IQueryable<Item> For(this IQueryable<Item> all, Sight eyes)
    {
        if (!eyes.Adult) all = all.Where(i => i.Series!.Adult != true || i.Series.Library!.Adult);
        if (eyes.MaxAge is { } max) { var free = eyes.Unrated; all = all.Where(i => i.Series!.Age == null ? free : i.Series.Age <= max); }
        foreach (var g in eyes.Genres) { var like = $"%, {g.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}, %"; all = all.Where(i => !EF.Functions.Like(", " + (i.Genres ?? i.Series!.Genres ?? "") + ", ", like, "\\") && !EF.Functions.Like(", " + (i.Tags ?? i.Series!.Tags ?? "") + ", ", like, "\\")); }
        return all;
    }
}

/// <summary>What somebody may see: 18+ or not, up to what age, and without which genres.</summary>
public readonly record struct Sight(bool Adult, int? MaxAge = null, bool Unrated = true, string? Without = null)
{
    public string[] Genres => string.IsNullOrWhiteSpace(Without) ? [] : Without.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    /// <summary>There is more to look at than 18+: then what is asked for by its number is looked at too (<see cref="Auth.SightGuard"/>).</summary>
    public bool Limited => MaxAge != null || !string.IsNullOrWhiteSpace(Without);
    public static implicit operator Sight(bool adult) => new(adult);
    public static implicit operator bool(Sight s) => s.Adult;
}
