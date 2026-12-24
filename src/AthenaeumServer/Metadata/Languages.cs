namespace AthenaeumServer.Metadata;

/// <summary>The names of a language: "fr", "fre", "French".</summary>
internal static class Languages
{
    /// <summary>"eng", "English" and "en" are "en".</summary>
    internal static string? Two(string? l) => l?.Trim().ToLowerInvariant() switch
    {
        null or "" or "und" or "mul" => null,
        "eng" or "english" => "en", "fre" or "fra" or "french" or "français" => "fr", "spa" or "spanish" => "es", "ita" or "italian" => "it", "por" or "portuguese" => "pt", "ger" or "deu" or "german" => "de", "rus" or "russian" => "ru",
        "jpn" or "japanese" => "ja", "ara" or "arabic" => "ar", "chi" or "zho" or "chinese" => "zh", "dut" or "nld" or "dutch" => "nl", "pol" or "polish" => "pl", "kor" or "korean" => "ko", "swe" or "swedish" => "sv",
        var x => x.Split('-', '_')[0] is { Length: <= 12 } s ? s : null,
    };

    internal static string Marc(string two) => two switch { "en" => "eng", "fr" => "fre", "es" => "spa", "it" => "ita", "pt" => "por", "de" => "ger", "ru" => "rus", "ja" => "jpn", "ar" => "ara", _ => two };
    internal static string English(string two) => two switch { "en" => "English", "fr" => "French", "es" => "Spanish", "it" => "Italian", "pt" => "Portuguese", "de" => "German", "ru" => "Russian", "ja" => "Japanese", "ar" => "Arabic", _ => two };

    /// <summary>What somebody may choose: a language of the server, or null.</summary>
    internal static string? Chosen(string? l) => Two(l) is { } two and ("en" or "fr" or "es" or "it" or "pt" or "de" or "ru" or "ja" or "ar") ? two : null;
}
