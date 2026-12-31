using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AthenaeumServer.Data;

namespace AthenaeumServer.Scanning;

public record ParsedName
{
    public string? Series { get; init; }
    public double? Number { get; init; }
    public string? NumberLabel { get; init; }
    public NumberKind NumberKind { get; init; }
    public string? Title { get; init; }
    public int? Year { get; init; }
    public bool IsSpecial { get; init; }
    public string? Narrator { get; init; }
    public string? Author { get; init; }
    public string? Language { get; init; }
}

/// <summary>
/// Turns file and folder names into series / number / title. Written against names as people have them
/// ("Bob Morane - T13 - La Couronne De Golconde", "Tower of God Chapter 113",
/// "Berserk v16 (2007) (Digital)", "017 - Nains T04 ...", "1990 - Nightfall (Weideman) 64k ...").
/// </summary>
public static partial class NameParser
{
    [GeneratedRegex(@"\[[^\]]*\]")] private static partial Regex Brackets();
    [GeneratedRegex(@"\][^\[\]]*\]")] private static partial Regex StrayBrackets();
    [GeneratedRegex(@"\{[^}]*\}")] private static partial Regex Braces();
    [GeneratedRegex(@"\(([^()]*)\)")] private static partial Regex Parens();
    [GeneratedRegex(@"^(?<y>(?:1[5-9]|20)\d{2})\s*[-–]\s*")] private static partial Regex LeadingYear();
    [GeneratedRegex(@"^(?<y>(?:19|20)\d{2})(?<s>[-_. ]?)(?<m>0[1-9]|1[0-2])\k<s>(?<d>0[1-9]|[12]\d|3[01])(?!\d)[\s\-–_.]*")] private static partial Regex LeadingDate();
    [GeneratedRegex(@"^(?<n>\d{1,4}(?:[.,]\d+)?)\s*[-–_]\s+|^(?<n>\d{1,4}(?:[.,]\d+)?)\s*[-–]\s*(?=\p{L})")] private static partial Regex LeadingOrder();
    [GeneratedRegex(@"^(?<n>\d{1,3})\s+(?=\p{L})")] private static partial Regex LeadingBareNumber();
    // "T01-03" and "T1 - 3" are several volumes; in "T17 - 24 heures pour survivre" the 24 begins the title.
    [GeneratedRegex(@"(?<![\p{L}\d])(?<m>tomes?|vol(?:ume)?s?\.?|livres?|book|int(?:[ée]grale)?|t|v)\s*\.?\s*#?\s*(?<n>\d{1,4}(?:[.,]\d+)?)(?:\s*-\s*(?<n2>\d{1,4})(?<!\s\d{1,4}(?=\s+\p{L})))?(?![\p{L}\d])", RegexOptions.IgnoreCase)] private static partial Regex VolumeMarker();
    [GeneratedRegex(@"(?<![\p{L}\d])(?<m>chapters?|chapitres?|chap|ch|c|episode|ep|[ée]pisode)\s*\.?\s*#?\s*(?<n>\d{1,4}(?:[.,]\d+)?)(?:\s*-\s*(?<n2>\d{1,4})(?<!\s\d{1,4}(?=\s+\p{L})))?(?![\p{L}\d])", RegexOptions.IgnoreCase)] private static partial Regex ChapterMarker();
    [GeneratedRegex(@"(?<![\p{L}\d])#\s*(?<n>\d{1,4}(?:[.,]\d+)?)(?![\p{L}\d])")] private static partial Regex IssueMarker();
    [GeneratedRegex(@"\s[-–]\s(?<n>\d{1,4}(?:[.,]\d+)?)(?:\s[-–]\s|$)")] private static partial Regex DashNumberDash();
    [GeneratedRegex(@"(?<![\p{L}\d.])(?<n>\d{1,4}(?:[.,]\d+)?)(?![\p{L}\d])")] private static partial Regex BareNumber();
    [GeneratedRegex(@"(?<![\p{L}])(sp|specials?|sp[ée]cial|hors[- ]?s[ée]rie|hs|one[- ]?shot|artbook|omake|extras?|bonus)(?![\p{L}])", RegexOptions.IgnoreCase)] private static partial Regex SpecialMarker();
    [GeneratedRegex(@"\b\d{2,3}k\b|\b\d{1,2}\.\d{2}\.\d{2}\b", RegexOptions.IgnoreCase)] private static partial Regex AudioNoise();
    // "en" is a word in "Tintin en Amérique" and a language in "Thu'Ul_en" or "Tintin EN".
    [GeneratedRegex(@"\b(digital-\d+|webrip|c2c|cbz|cbr|v\d|(?-i:FR|VF|VO|EN|ENG|HD|HQ))\b|(?<=\S)[\s_](digital|scan|hd|hq|fr|vf|vo|en|eng|pdf|epub)(?=(?:[\s_](?:digital|scan|hd|hq|fr|vf|vo|en|eng|pdf|epub))*\s*$)", RegexOptions.IgnoreCase)] private static partial Regex NoiseWords();
    [GeneratedRegex(@"\s(?<l>FR|EN|ENG|VF|VO|ES|DE|IT|JP)\s*$")] private static partial Regex TrailingLanguage();
    // "(FR)", "[EN]", "(French)", "(vf)", alone between its brackets. "(It)" is a book by Stephen King: two letters are written in capitals.
    [GeneratedRegex(@"[\(\[]\s*(?:(?<l>(?-i:FR|EN|ES|IT|PT|DE|RU|JA|JP|AR|NL|PL|KO|ZH))|(?<l>vf|vff|vfq|vostfr|eng|fran[çc]ais|french|english|anglais|espa[ñn]ol|spanish|italiano|italian|portugu[êe]s|portuguese|deutsch|german|japanese|русский|russian|日本語|العربية|arabic))\s*[\)\]]", RegexOptions.IgnoreCase)] private static partial Regex LanguageMark();
    // "HS02 - 25 ans d'illustrations", "Hors-série 3": a special with its own number, whatever other number its title has.
    [GeneratedRegex(@"^\s*(?:sp|specials?|sp[ée]cial|hors[- ]?s[ée]rie|hs|artbook|omake|extra|bonus)\s*(?:n\s*[°º]|no\.?|\#)?\s*[.\-–]?\s*(?<n>\d{1,3})(?!\d|[.,]\d)(?=\s*(?:[-–:.]|$|\s))", RegexOptions.IgnoreCase)] private static partial Regex SpecialNumber();
    [GeneratedRegex(@"\s{2,}")] private static partial Regex MultiSpace();
    [GeneratedRegex(@"\s(?<n>\d{1,4}(?:[.,]\d+)?)$")] private static partial Regex TrailingNumber();
    [GeneratedRegex(@"\(\s*(\d{1,6}|digital[^)]*|scan[^)]*|webrip|c2c|hd|hq|fr|vf|vff|vfq|vostfr|vo|en|eng|es|it|pt|de|ru|ja|jp|ar|french|english|fran[çc]ais|anglais|spanish|italian|german|portuguese|russian|japanese|arabic)\s*\)", RegexOptions.IgnoreCase)] private static partial Regex NoiseParens();
    [GeneratedRegex(@"^[\s\-–_.,:;]+|[\s\-–_.,:;]+$")] private static partial Regex EdgePunct();
    [GeneratedRegex(@"[^\p{L}\p{N}]+")] private static partial Regex NonAlnum();
    [GeneratedRegex(@"^(the|a|an|le|la|les|l'|un|une|des|der|die|das)\s+", RegexOptions.IgnoreCase)] private static partial Regex LeadingArticle();
    [GeneratedRegex(@"^l'", RegexOptions.IgnoreCase)] private static partial Regex LeadingElision();
    [GeneratedRegex(@"(?<=\p{L})\.(?=\p{L})|(?<=\p{L})\.(?=\d)|(?<=\d)\.(?=\p{L})|\.(?=\()|(?<=\))\.")] private static partial Regex SceneDots();

    /// <summary>"2026-06-04 - Maps That Lie" or "20260604 Maps That Lie", as podcast programs name their files: the day, and the rest.</summary>
    public static (DateTime? Day, string Name) SplitDate(string name)
    {
        var m = LeadingDate().Match(name);
        return m.Success && DateTime.TryParseExact(m.Groups["y"].Value + m.Groups["m"].Value + m.Groups["d"].Value, "yyyyMMdd", null, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var day)
            ? (day, name[m.Length..]) : (null, name);
    }

    /// <summary>
    /// Parses one item (a file stem or a book folder name).
    /// </summary>
    /// <param name="name">File name without extension, or folder name.</param>
    /// <param name="seriesName">The series it belongs to, removed from the start of the name before looking for numbers.</param>
    /// <param name="kind">Library kind, used to pick a default meaning for bare numbers.</param>
    public static ParsedName ParseItem(string name, string? seriesName, LibraryKind kind)
    {
        // The language is written for the reader, and is no part of the title, nor the name of a narrator.
        var language = LanguageOf(name);
        var s = MultiSpace().Replace(LanguageMark().Replace(Prepare(name), " "), " ").Trim();
        int? year = null;
        string? narrator = null;

        // Audiobook folders such as "1990 - Nightfall (Weideman) 64k 11.56.39 {331mb}"
        if (kind is LibraryKind.Audiobook or LibraryKind.Podcast)
        {
            s = Braces().Replace(s, " ");
            s = AudioNoise().Replace(s, " ");
            var ly = LeadingYear().Match(s);
            if (ly.Success)
            {
                year = int.Parse(ly.Groups["y"].Value);
                var rest = s[ly.Length..];
                var p = Parens().Matches(rest);
                if (p.Count > 0)
                {
                    var last = p[^1].Groups[1].Value.Trim();
                    if (last.Length > 1 && !IsYear(last)) narrator = last;
                }
                var audioTitle = Clean(Parens().Replace(rest, " "));
                return new ParsedName { Title = NullIfEmpty(audioTitle), Year = year, Narrator = narrator, NumberKind = NumberKind.None, Language = language };
            }
        }

        // Pull years and language out of parentheses, then drop the parentheses but keep them for a title fallback.
        var parenGroups = new List<string>();
        foreach (Match m in Parens().Matches(s))
        {
            var inner = m.Groups[1].Value.Trim();
            if (IsYear(inner)) year ??= int.Parse(inner);
            else if (inner.Length > 0) parenGroups.Add(inner);
        }
        s = MultiSpace().Replace(Parens().Replace(s, " "), " ").Trim();

        var tl = TrailingLanguage().Match(s);
        if (tl.Success) { language ??= Spoken(tl.Groups["l"].Value); s = s[..tl.Index].Trim(); }

        // Remove the series name prefix so "Mob Psycho 100 v06" does not read as number 100.
        var work = StripPrefix(s, seriesName);

        var isSpecial = SpecialMarker().IsMatch(work);
        double? number = null; string? label = null; var nk = NumberKind.None;
        string titleSource = work;

        var lo = LeadingOrder().Match(work);
        var sn = isSpecial ? SpecialNumber().Match(work) : Match.Empty;
        if (sn.Success)
        {
            number = ToNumber(sn.Groups["n"].Value);
            nk = DefaultKind(kind);
            titleSource = work[sn.Length..];
        }
        else if (lo.Success && !IsYear(lo.Groups["n"].Value))
        {
            number = ToNumber(lo.Groups["n"].Value);
            nk = DefaultKind(kind);
            titleSource = work[lo.Length..];
        }
        else
        {
            var vm = VolumeMarker().Match(work);
            var cm = ChapterMarker().Match(work);
            var im = IssueMarker().Match(work);
            var dd = DashNumberDash().Match(work);
            Match? hit = null;
            if (vm.Success) { hit = vm; nk = NumberKind.Volume; }
            else if (cm.Success) { hit = cm; nk = NumberKind.Chapter; }
            else if (im.Success) { hit = im; nk = NumberKind.Issue; }
            else if (dd.Success && !IsYear(dd.Groups["n"].Value)) { hit = dd; nk = DefaultKind(kind); }
            else
            {
                var lb = LeadingBareNumber().Match(work);
                if (lb.Success) { hit = lb; nk = DefaultKind(kind); }
                else
                {
                    foreach (Match bm in BareNumber().Matches(work))
                    {
                        var v = bm.Groups["n"].Value;
                        if (IsYear(v)) { year ??= int.Parse(v); continue; }
                        hit = bm; nk = DefaultKind(kind);
                    }
                }
            }

            if (hit != null)
            {
                number = ToNumber(hit.Groups["n"].Value);
                if (hit.Groups["n2"] is { Success: true } n2) label = $"{hit.Groups["n"].Value}-{n2.Value}";
                // Title: what follows the number; if nothing follows, what precedes it minus the series.
                var after = work[(hit.Index + hit.Length)..];
                var before = work[..hit.Index];
                titleSource = Clean(after).Length > 0 ? after : before;
                if (titleSource == before && !string.IsNullOrEmpty(seriesName) && Normalize(Clean(before)).EndsWith(Normalize(seriesName))) titleSource = "";
            }
        }

        var title = Clean(NoiseWords().Replace(titleSource, " "));
        if (title.Length == 0 && parenGroups.Count > 0)
        {
            var candidate = parenGroups.FirstOrDefault(g => g.Contains(' ') && !NoiseWords().IsMatch(g));
            if (candidate != null) title = Clean(candidate);
        }
        if (!string.IsNullOrEmpty(seriesName) && Normalize(title) == Normalize(seriesName)) title = "";

        if (number == null && !isSpecial && year == null && kind is not (LibraryKind.Audiobook or LibraryKind.Podcast)) nk = NumberKind.None;
        return new ParsedName
        {
            Number = number, NumberLabel = label, NumberKind = number == null ? NumberKind.None : kind == LibraryKind.Podcast ? NumberKind.Episode : nk,
            Title = NullIfEmpty(title), Year = year, IsSpecial = isSpecial, Language = language, Narrator = narrator,
        };
    }

    /// <summary>
    /// "Fahrenheit 451", "20,000 Leagues Under the Sea": the number that was read is a part of the title, not the place of the book. For a name that is the
    /// title and nothing else; "Dune 2" and "Volume 2" are still the second.
    /// </summary>
    public static bool IsInTitle(double? number, string name, string? title)
    {
        if (number == null || string.IsNullOrWhiteSpace(title) || Normalize(name) != Normalize(title)) return false;
        if (LeadingOrder().IsMatch(title) || VolumeMarker().IsMatch(title) || ChapterMarker().IsMatch(title) || IssueMarker().IsMatch(title)) return false;
        return char.IsAsciiDigit(title.TrimStart()[0]) || number > 20;
    }

    /// <summary>
    /// For items sitting directly in a library root: guess the series name from the item's own
    /// name ("Le Bureau des Affaires Occultes T02 Eric Fouassier 2022 FR" groups with T01..T05).
    /// Returns null when the name has no number marker (the item is its own series).
    /// </summary>
    public static ParsedName? ParseRootName(string name, LibraryKind kind)
    {
        var s = Prepare(name);
        s = Braces().Replace(s, " ");
        int? year = null;
        foreach (Match m in Parens().Matches(s)) if (IsYear(m.Groups[1].Value.Trim())) year ??= int.Parse(m.Groups[1].Value.Trim());
        s = MultiSpace().Replace(Parens().Replace(s, " "), " ").Trim();
        string? lang = null;
        var tl = TrailingLanguage().Match(s);
        if (tl.Success) { lang = Spoken(tl.Groups["l"].Value); s = s[..tl.Index].Trim(); }
        lang = LanguageOf(name) ?? lang;

        var vm = VolumeMarker().Match(s);
        var cm = ChapterMarker().Match(s);
        var im = IssueMarker().Match(s);
        var dd = DashNumberDash().Match(s);
        var tn = kind == LibraryKind.Manga ? TrailingNumber().Match(s) : Match.Empty;
        var hit = vm.Success ? vm : cm.Success ? cm : im.Success ? im
            : dd.Success && !IsYear(dd.Groups["n"].Value) ? dd
            : tn.Success && !IsYear(tn.Groups["n"].Value) ? tn : null;
        if (hit == null || hit.Index < 2) return null;

        var series = Clean(s[..hit.Index]);
        if (series.Length < 2) return null;
        var after = Clean(s[(hit.Index + hit.Length)..]);
        string? author = null;
        foreach (Match bm in BareNumber().Matches(after))
            if (IsYear(bm.Groups["n"].Value)) { year ??= int.Parse(bm.Groups["n"].Value); after = after.Replace(bm.Value, " "); }
        after = Clean(after);
        // "Eric Fouassier" style trailer: two or three capitalised words.
        if (Regex.IsMatch(after, @"^\p{Lu}[\p{L}'-]+(\s\p{Lu}[\p{L}'-]+){1,2}$")) author = after;

        return new ParsedName
        {
            Series = series, Number = ToNumber(hit.Groups["n"].Value),
            NumberKind = hit == vm ? NumberKind.Volume : hit == cm ? NumberKind.Chapter : hit == im ? NumberKind.Issue : DefaultKind(kind),
            Year = year, Author = author, Language = lang, Title = author == null && after.Length > 0 ? after : null,
        };
    }

    /// <summary>The language that somebody wrote in a name, between brackets: "The Expanse (FR)", "One Piece [EN] 12". Null: nothing is written.</summary>
    public static string? LanguageOf(string name) => LanguageMark().Matches(name.Replace('_', ' ')).LastOrDefault() is { } m ? Spoken(m.Groups["l"].Value) : null;

    /// <summary>The same for a book in its folders, up to that of the library: its own name first, then the nearest folder.</summary>
    public static string? LanguageOf(string path, IEnumerable<string> roots)
    {
        var top = roots.Where(r => path.StartsWith(r, StringComparison.OrdinalIgnoreCase)).Select(r => r.TrimEnd('/', '\\').Length).DefaultIfEmpty(0).Max();
        for (string? p = path; p != null && p.TrimEnd('/', '\\').Length > top; p = Path.GetDirectoryName(p))
            if (LanguageOf(Path.GetFileName(p)) is { } found) return found;
        return null;
    }
    /// <summary>"VO" says that it is the original, not which language that is.</summary>
    private static string? Spoken(string mark) => mark.ToLowerInvariant() switch
    {
        "vo" => null, "vf" or "vff" or "vfq" or "vostfr" or "francais" => "fr", "anglais" => "en", "jp" => "ja", "español" or "espanol" => "es", "italiano" => "it", "português" or "portugues" => "pt", "deutsch" => "de", "русский" => "ru", "日本語" => "ja", "العربية" => "ar",
        var l => Metadata.Languages.Two(l),
    };

    /// <summary>Cleans a folder name into a display series name.</summary>
    public static string CleanSeriesName(string folderName)
    {
        var s = Prepare(folderName);
        s = Braces().Replace(s, " ");
        s = NoiseParens().Replace(s, " ");
        return Clean(s);
    }

    /// <summary>
    /// True when a folder holds one book and is named after it ("08.5 - Amongst the Fallen/08.5 - Amongst the Fallen.epub"),
    /// so the series is the folder above. "Hunter x Hunter/Hunter x Hunter 399.cbz" is a real series folder.
    /// </summary>
    public static bool IsBookFolder(string folderName, string fileStem)
    {
        var nf = Normalize(CleanSeriesName(folderName));
        var ns = Normalize(CleanSeriesName(fileStem));
        if (nf.Length == 0) return false;
        if (nf == ns) return true;
        if (!LeadingOrder().IsMatch(Prepare(folderName))) return false;
        // Same leading number and the file name starts with the folder name ("09 - Reckoning" / "09 - Reckoning (v2)"), or the number is on the folder only ("09 - Reckoning" / "Reckoning").
        return ns.StartsWith(nf) || Normalize(CleanSeriesName(LeadingOrder().Replace(Prepare(folderName), ""))) is { Length: > 2 } bare && bare == ns;
    }

    /// <summary>Without the halves of characters: a tag that was cut in the middle of a picture (🚨) leaves one, and nothing can be done with it.</summary>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(s))]
    public static string? Whole(string? s)
    {
        if (s == null || !s.Any(char.IsSurrogate)) return s;
        var sb = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
            if (!char.IsSurrogate(s[i])) sb.Append(s[i]);
            else if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) sb.Append(s[i]).Append(s[++i]);
        return sb.ToString();
    }

    /// <summary>Lowercase, accents removed, punctuation collapsed. Used for keys and search.</summary>
    public static string Normalize(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var d = Whole(s).Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var ch in d)
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(ch));
        return NonAlnum().Replace(sb.ToString(), " ").Trim();
    }

    /// <summary>Sort name: normalized, leading article removed ("The Expanse" sorts under E).</summary>
    public static string SortName(string name)
    {
        var s = LeadingElision().Replace(name.Trim(), "");
        s = LeadingArticle().Replace(s, "");
        return Normalize(s);
    }

    public static bool IsYear(string v) => v.Length == 4 && int.TryParse(v, out var y) && y is >= 1900 and <= 2100;

    private static NumberKind DefaultKind(LibraryKind kind) => kind switch
    {
        LibraryKind.Manga => NumberKind.Chapter, LibraryKind.Podcast => NumberKind.Episode, _ => NumberKind.Volume,
    };

    private static string Prepare(string name)
    {
        var s = name.Replace('_', ' ');
        // Scene names: "The.Walking.Dead.T01.(Passe.decompose)" -> spaces, but keep "08.5".
        if (s.Count(c => c == '.') >= 3 && s.Count(c => c == ' ') <= 1) s = SceneDots().Replace(s, " ");
        s = StrayBrackets().Replace(s, " ");
        s = Brackets().Replace(s, " ");
        return MultiSpace().Replace(s, " ").Trim();
    }

    private static string StripPrefix(string s, string? prefix)
    {
        if (string.IsNullOrWhiteSpace(prefix)) return s;
        var np = Normalize(prefix);
        if (np.Length == 0) return s;
        // Walk the string until its normalized form covers the prefix.
        for (var i = 1; i <= s.Length; i++)
        {
            var head = Normalize(s[..i]);
            if (head == np && (i == s.Length || !char.IsLetterOrDigit(s[i]))) return s[i..].TrimStart();
            if (head.Length > np.Length) break;
        }
        return s;
    }

    private static double ToNumber(string v) => double.Parse(v.Replace(',', '.'), CultureInfo.InvariantCulture);

    private static string Clean(string s)
    {
        s = MultiSpace().Replace(s, " ");
        s = EdgePunct().Replace(s, "");
        return s.Trim();
    }

    private static string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
