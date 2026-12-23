namespace AthenaeumServer.Metadata;

/// <summary>Which language a summary is written in, from its alphabet and its small words. Null when it cannot be told.</summary>
public static class TextLanguage
{
    private static readonly Dictionary<string, HashSet<string>> Small = new()
    {
        ["fr"] = [.. "le la les des une dans est qui que pour sur avec son ses sont mais aux cette elle il ils plus par ne pas du au et".Split(' ')],
        ["en"] = [.. "the and of to is in that his her with for from on as are was by has an when who their they it but into will".Split(' ')],
        ["es"] = [.. "el los las una en que por con para su del al como más pero es se lo sus cuando entre sobre y".Split(' ')],
        ["it"] = [.. "il lo gli una di che per con del della nel nella sono è più ma anche suo sua come da alla dei e".Split(' ')],
        ["pt"] = [.. "o os as uma em que por com para seu sua do da dos das não mais mas ao pela pelo é um e".Split(' ')],
        ["de"] = [.. "der die das und ist in den von mit ein eine nicht sich auf dem des im zu für als er sie auch wird seine".Split(' ')],
    };

    public static string? Guess(string? text)
    {
        if (text == null || text.Length < 40) return null;
        int kana = 0, han = 0, cyrillic = 0, arabic = 0, latin = 0;
        foreach (var c in text)
            if (c is >= '\u3040' and <= '\u30ff') kana++;
            else if (c is >= '\u4e00' and <= '\u9fff') han++;
            else if (c is >= '\u0400' and <= '\u04ff') cyrillic++;
            else if (c is >= '\u0600' and <= '\u06ff') arabic++;
            else if (char.IsLetter(c)) latin++;
        if (kana > 5) return "ja";
        if (han > latin) return "zh";
        if (cyrillic > latin) return "ru";
        if (arabic > latin) return "ar";
        var words = text.ToLowerInvariant().Split([' ', '\n', '\t', ',', '.', ';', ':', '!', '?', '\'', '’', '"', '(', ')', '«', '»', '…', '-'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 8) return null;
        var best = Small.Select(l => (l.Key, N: words.Count(l.Value.Contains))).OrderByDescending(x => x.N).Take(2).ToList();
        // A clear lead: "de", "la" and "que" are at home in several of them.
        return best[0].N >= Math.Max(3, words.Length / 14) && best[0].N > best[1].N * 1.15 ? best[0].Key : null;
    }

    /// <summary>The text is in another language than the one wanted, for certain.</summary>
    public static bool IsNot(string? text, string wanted) => Guess(text) is { } l && l != wanted.Split('-')[0].ToLowerInvariant();
}
