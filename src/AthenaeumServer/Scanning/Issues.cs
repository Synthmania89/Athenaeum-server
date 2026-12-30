using System.Globalization;
using System.Text.RegularExpressions;
using AthenaeumServer.Data;

namespace AthenaeumServer.Scanning;

/// <summary>
/// The issues of a magazine or of a newspaper: "Science &amp; Vie N° 1281 - Juin 2024", "The Economist 2024-06-15", "Wired June 2024". Their day (or their month) is
/// what puts them in order, and what they are called by.
/// </summary>
public static partial class Issues
{
    public const string Category = "magazine";
    /// <summary>Only the month is known: noon of its first day says so, as no issue comes out at noon.</summary>
    public static string? Said(DateTime? at) => at is not { } d ? null : d.Hour == 12 ? d.ToString("yyyy-MM", CultureInfo.InvariantCulture) : d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // January to December, as six languages write and shorten them. "Mar" is March in all of them.
    private static readonly string[] Months =
    [
        "january|janvier|enero|gennaio|januar|jänner|janeiro|jan|janv|ene|genn?", "february|février|fevrier|febrero|febbraio|februar|fevereiro|feb|févr?|fevr?", "march|mars|marzo|märz|maerz|março|marco|mar", "april|avril|abril|aprile|apr|avr|abr", "may|mai|mayo|maggio|maio|mag",
        "june|juin|junio|giugno|juni|junho|jun|giu", "july|juillet|julio|luglio|juli|julho|jul|juil|lug", "august|août|aout|agosto|aug|ago", "september|septembre|septiembre|settembre|setembro|sept?|set", "october|octobre|octubre|ottobre|oktober|outubro|oct|okt|ott|out", "november|novembre|noviembre|novembro|nov", "december|décembre|decembre|diciembre|dicembre|dezember|dezembro|dec|déc|dic|dez",
    ];
    private static readonly Regex Named = new($@"(?<![\p{{L}}\d])(?:(?<d>\d{{1,2}})(?:er|st|nd|rd|th|\.)?[\s\-_]+(?:de\s+)?)?(?:{string.Join('|', Months.Select((m, i) => $"(?<m{i + 1}>{m})"))})\.?(?:[\s\-_/]+(?<also>{string.Join('|', Months)})\.?)?(?:[\s\-_]+(?<d2>\d{{1,2}})(?:st|nd|rd|th)?,?)?[\s\-_,]*(?:de\s+)?(?<y>(?:19|20)\d{{2}})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    [GeneratedRegex(@"(?<!\d)(?<y>(?:19|20)\d{2})[-_. ](?<m>0[1-9]|1[0-2])(?:[-_. ](?<d>0[1-9]|[12]\d|3[01]))?(?!\d)|(?<!\d)(?<d>0[1-9]|[12]\d|3[01])[-_.](?<m>0[1-9]|1[0-2])[-_.](?<y>(?:19|20)\d{2})(?!\d)|(?<!\d)(?<y>(?:19|20)\d{2})(?<m>0[1-9]|1[0-2])(?<d>0[1-9]|[12]\d|3[01])(?!\d)")] private static partial Regex Digits();
    [GeneratedRegex(@"(?<![\p{L}\d])(?:n[°ºo]\.?|no\.?|num[ée]ro|issue|ausgabe|número|#|hs|hors[- ]s[ée]rie)\s*(?<n>\d{1,5})(?!\d)", RegexOptions.IgnoreCase)] private static partial Regex Numbered();
    [GeneratedRegex(@"\[[^\]]*\]|\((?!\s*\d+\s*\))[^)]*\)|\s{2,}")] private static partial Regex Noise();

    public static (DateTime? At, double? Number, bool Special, string? Title) Read(string stem, string? series)
    {
        var s = stem.Replace('_', ' '); DateTime? at = null;
        if (Named.Match(s) is { Success: true } n)
        {
            var month = Enumerable.Range(1, 12).First(i => n.Groups["m" + i].Success); var y = int.Parse(n.Groups["y"].Value); var day = n.Groups["d"].Success ? int.Parse(n.Groups["d"].Value) : n.Groups["d2"].Success ? int.Parse(n.Groups["d2"].Value) : 0;
            at = day is >= 1 and <= 28 || day > 28 && day <= DateTime.DaysInMonth(y, month) ? new(y, month, day, 0, 0, 0, DateTimeKind.Utc) : new(y, month, 1, 12, 0, 0, DateTimeKind.Utc); s = s.Remove(n.Index, n.Length);
        }
        else if (Digits().Match(s) is { Success: true } m)
        {
            int y = int.Parse(m.Groups["y"].Value), mo = int.Parse(m.Groups["m"].Value), d = m.Groups["d"].Success ? int.Parse(m.Groups["d"].Value) : 0;
            at = d > 0 && d <= DateTime.DaysInMonth(y, mo) ? new(y, mo, d, 0, 0, 0, DateTimeKind.Utc) : new(y, mo, 1, 12, 0, 0, DateTimeKind.Utc); s = s.Remove(m.Index, m.Length);
        }
        double? number = null; if (Numbered().Match(s) is { Success: true } k) { number = double.Parse(k.Groups["n"].Value, CultureInfo.InvariantCulture); s = s.Remove(k.Index, k.Length); }
        s = Noise().Replace(s, " "); if (series is { Length: > 0 } && s.Contains(series, StringComparison.OrdinalIgnoreCase)) s = s.Replace(series, " ", StringComparison.OrdinalIgnoreCase);
        s = Regex.Replace(s, @"\s{2,}", " ").Trim(' ', '-', '–', '_', '.', ',', '·');
        // "Wired 312": what is left is a number when nothing else said one.
        if (number == null && Regex.IsMatch(s, @"^\d{1,5}$") && !(s.Length == 4 && at == null && s[0] is '1' or '2')) { number = double.Parse(s, CultureInfo.InvariantCulture); s = ""; }
        return (at, number, stem.Contains("hors", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(stem, @"hors[- _]?s[ée]rie", RegexOptions.IgnoreCase) || Regex.IsMatch(stem, @"(?<!\p{L})(special|spécial)(?!\p{L})", RegexOptions.IgnoreCase), s.Length > 1 ? s : null);
    }
}
