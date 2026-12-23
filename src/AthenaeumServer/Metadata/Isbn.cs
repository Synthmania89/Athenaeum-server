namespace AthenaeumServer.Metadata;

/// <summary>ISBN numbers: with or without dashes, of ten or thirteen digits, and whether they are real ones.</summary>
public static class Isbn
{
    /// <summary>The thirteen digits, or null when it is not an ISBN: file names are full of numbers that look like one.</summary>
    public static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var s = new string(text.Where(c => char.IsAsciiDigit(c) || c is 'X' or 'x').ToArray()).ToUpperInvariant();
        if (s.Length == 13 && (s.StartsWith("978") || s.StartsWith("979")) && s.All(char.IsAsciiDigit)) return Check13(s[..12]) == s[12] ? s : null;
        if (s.Length != 10 || s[..9].Contains('X')) return null;
        var sum = 0;
        for (var i = 0; i < 9; i++) sum += (10 - i) * (s[i] - '0');
        var last = (11 - sum % 11) % 11;
        if ((last == 10 ? 'X' : (char)('0' + last)) != s[9]) return null;
        var twelve = "978" + s[..9];
        return twelve + Check13(twelve);
    }

    private static char Check13(string twelve)
    {
        var sum = 0;
        for (var i = 0; i < 12; i++) sum += (twelve[i] - '0') * (i % 2 == 0 ? 1 : 3);
        return (char)('0' + (10 - sum % 10) % 10);
    }

    /// <summary>The number Audible gives to a recording: "B" and nine letters or digits, or an old ISBN of ten.</summary>
    public static bool IsAsin(string? s) => s is { Length: 10 } && s.All(char.IsAsciiLetterOrDigit) && (s[0] is 'B' or 'b' || char.IsAsciiDigit(s[0]));
}
