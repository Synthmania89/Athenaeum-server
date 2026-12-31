using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using AthenaeumServer.Media;

namespace AthenaeumServer.Metadata;

/// <summary>
/// Which language a text is in, by its alphabet, and by the small words that nobody writes three lines without. What a file says of itself is often what the program
/// that made it says of all of them ("en"); the words do not lie.
/// </summary>
internal static partial class Tongue
{
    private static readonly Dictionary<string, HashSet<string>> Small = new()
    {
        ["en"] = Set("the and of to was he that in it his had with she you her for not but they said have were from him this are would which their what there been when who will more one all out them could into only then a an has is about if so no my me we do your said would had"),
        ["fr"] = Set("le la les de des et un une que qui dans il elle pas pour sur ce est avec se ne au du plus son sa ses mais vous nous je était avait comme tout lui cette sont où même leur elles ils aux d'un c'était"),
        ["es"] = Set("el la los las de que y en un una no se por con su para como más pero al del lo le sus había era ella esta cuando muy sin sobre también hasta donde quien desde todo nos ya ha porque estaba"),
        ["it"] = Set("il la di che e un una non per si in con del della le da sono come era lo gli ma più al alla suo sua anche nel aveva questo quando dei delle ha ho perché tutto lui lei mi ti ci essere stato"),
        ["pt"] = Set("o a de que e do da em um uma não para com se os as por mais no na dos como mas ao ele das foi seu sua ou quando muito nos já eu também só pelo pela até isso ela entre era depois sem mesmo aos estava você"),
        ["de"] = Set("der die und das in den von zu mit sich ist nicht ein eine des dem auf für war er sie es im an als auch aus hatte ich wie bei nach noch nur aber einen einer wurde so wenn über ihr sein seine vor zum doch"),
        ["nl"] = Set("de het een en van ik je dat in is niet te op zijn voor met die hij was er aan ze maar als om dan zou haar naar bij uit ook nog heeft had hem kan geen wel werd deze door over"),
        ["sv"] = Set("och att det i en jag hon som han på den med var sig för så till är men ett om hade de av icke mig du henne då sin nu har inte hans honom skulle hennes där min man ej vid kunde något från ut när"),
        ["da"] = Set("og i jeg det at en den til er som på de med han af for ikke der var mig sig men et har om vi min havde ham hun nu over da fra du ud sin dem os op man hans hvor eller hvad skal selv her alle vil blev kunne"),
        ["no"] = Set("og i jeg det at en et den til er som på de med han av ikke ikkje der så var meg seg men ett har om vi min mitt ha hadde hun nå over da ved fra du ut sin dem oss opp man kan hans hvor eller hva skal selv her alle vil bli ble"),
        ["fi"] = Set("ja on ei että se hän oli mutta kun niin joka en ovat mitä kuin sen hänen vain jos nyt minä sinä tämä olen olisi ollut minun sitten vielä kaikki mukaan hänet"),
        ["pl"] = Set("i w nie na się że to z do jest jak o co po ale za tak od go już jego czy był dla było ma jej przez mnie tylko być są ich miał kiedy gdy byli może jeszcze tym ten"),
        ["cs"] = Set("a se v na je že to s z do i o k ve pro ale si by jako za po byl jsem tak co jeho nebo jen když který od už bylo podle jak ještě byla ho ji až není"),
        ["hu"] = Set("a az és hogy nem is egy ez volt de meg csak el már mint ha még azt van ki mi le vagy én ő kell majd minden lett neki volna aki"),
        ["ro"] = Set("și în de la nu un o pe cu că se din mai a fost ce care am era pentru dar sau după fi au el ea sunt lui avea când foarte prin fără"),
        ["tr"] = Set("ve bir bu da de için ne ile o çok gibi daha ama ben var mi ki sen onun kadar değil olarak olan diye sonra her şey vardı dedi beni"),
        ["ca"] = Set("de la el i que a en no un per amb va una els és les del al com ho seu però més si era li jo quan havia molt tot aquest són també"),
        ["la"] = Set("et in est non ad ut cum sed quod qui ex per si quae ac aut esse nec enim eius hoc sunt atque autem etiam"),
    };
    private static HashSet<string> Set(string words) => [.. words.Split(' ')];
    [GeneratedRegex(@"[\p{L}'’]+")] private static partial Regex Word();

    /// <summary>"fr", "en"… or null when it is too short, or in too many at once. <paramref name="said"/>: what the file says of itself, which decides between two neighbours.</summary>
    internal static string? Of(string? text, string? said = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return null; if (text.Length > 20_000) text = text[..20_000];
        // Another alphabet says it at once, or nearly.
        int letters = 0, cyrillic = 0, kana = 0, han = 0, hangul = 0, arabic = 0, hebrew = 0, greek = 0, thai = 0, ukrainian = 0, persian = 0;
        foreach (var c in text)
        {
            if (!char.IsLetter(c)) continue; letters++;
            if (c is >= 'Ѐ' and <= 'ӿ') { cyrillic++; if (c is 'і' or 'ї' or 'є' or 'ґ') ukrainian++; }
            else if (c is >= '぀' and <= 'ヿ') kana++; else if (c is >= '一' and <= '鿿') han++; else if (c is >= '가' and <= '힣') hangul++;
            else if (c is >= '؀' and <= 'ۿ') { arabic++; if (c is 'پ' or 'چ' or 'ژ' or 'گ') persian++; } else if (c is >= 'א' and <= 'ת') hebrew++; else if (c is >= 'Ͱ' and <= 'Ͽ') greek++; else if (c is >= 'ก' and <= '๙') thai++;
        }
        if (letters < 120) return null;
        if (kana * 20 > letters) return "ja"; if (hangul * 3 > letters) return "ko"; if (han * 2 > letters) return "zh"; if (cyrillic * 2 > letters) return ukrainian * 100 > letters ? "uk" : "ru";
        if (arabic * 2 > letters) return persian * 100 > letters ? "fa" : "ar"; if (hebrew * 2 > letters) return "he"; if (greek * 2 > letters) return "el"; if (thai * 2 > letters) return "th";

        var words = Word().Matches(text).Select(m => m.Value.ToLowerInvariant().Replace('’', '\'')).ToList(); if (words.Count < 40) return null;
        // "l'homme", "d'un": the small word is before the apostrophe.
        var cut = words.SelectMany(w => w.IndexOf('\'') is > 0 and <= 2 and var i ? new[] { w[..(i + 1)], w[(i + 1)..] } : [w]).ToList(); var elided = cut.Count(w => w is "l'" or "d'" or "qu'" or "n'" or "s'" or "j'" or "c'" or "m'");
        // A letter that is a word in ten languages ("a", "i", "o") must not decide by itself: each word counts for a part at most, and several are needed.
        var often = cut.GroupBy(w => w).ToDictionary(g => g.Key, g => (double)g.Count()); double most = Math.Max(2, cut.Count * .07);
        double Weigh(string w) => often.TryGetValue(w, out var n) ? Math.Min(n, w.Length == 1 ? most * .5 : most) : 0;
        var score = Small.Select(l => (l.Key, N: (l.Value.Sum(Weigh) + (l.Key == "fr" ? elided : 0)) / cut.Count, Kinds: l.Value.Count(w => w.Length > 1 && often.ContainsKey(w)))).OrderByDescending(x => x.N).ToList();
        // Danish and Norwegian, or Spanish and Catalan, share half of their small words: a short lead between two neighbours is enough, more is asked of the others.
        return score[0].N >= .18 && score[0].Kinds >= 6 && score[0].N >= score[1].N * 1.06 && score[0].N - score[1].N >= .015 ? score[0].Key : Close(score, said);
    }

    /// <summary>Two languages are as likely as one another: that which the file says is one of them.</summary>
    private static string? Close(List<(string Key, double N, int Kinds)> score, string? said) => said != null && score.FirstOrDefault(x => x.Key == said) is { Kinds: >= 4 } own && own.N >= score[0].N * .85 ? own.Key : null;

    [GeneratedRegex(@"<(script|style|head)\b.*?</\1>|<[^>]+>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex Marks();
    /// <summary>A few passages from the middle of a book: the first pages are in the language of the publisher, or in none.</summary>
    internal static string? Passage(string path)
    {
        try
        {
            using var zip = ZipFile.OpenRead(OtherBooks.Real(path));
            var pages = zip.Entries.Where(e => Path.GetExtension(e.Name).ToLowerInvariant() is ".xhtml" or ".html" or ".htm" or ".xml" && e.Length is > 1500 and < 6_000_000 && !e.FullName.StartsWith("META-INF", StringComparison.OrdinalIgnoreCase)).ToList(); if (pages.Count == 0) return null;
            var b = new StringBuilder();
            foreach (var e in pages.OrderByDescending(e => e.Length).Take(Math.Max(3, pages.Count / 2)).OrderBy(e => pages.IndexOf(e)).ToList() is var big ? new[] { big[big.Count / 4], big[big.Count / 2], big[big.Count * 3 / 4] }.Distinct() : [])
            {
                using var s = e.Open(); var raw = new byte[Math.Min(e.Length, 90_000)]; var n = s.ReadAtLeast(raw, raw.Length, false); var t = WebUtility.HtmlDecode(Marks().Replace(OtherBooks.Decode(raw[..n]), " "));
                b.Append(t.AsSpan(t.Length / 3, Math.Min(6000, t.Length - t.Length / 3))).Append('\n');
            }
            return b.ToString();
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException) { return null; }
    }
}
