namespace AthenaeumServer.Scanning;

/// <summary>The music of a page: a file called "theme" in the folder of a series or of a book. It is not a chapter, nor an episode.</summary>
public static class Themes
{
    public static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".mp3"] = "audio/mpeg", [".ogg"] = "audio/ogg", [".oga"] = "audio/ogg", [".opus"] = "audio/ogg", [".wav"] = "audio/wav", [".flac"] = "audio/flac", [".m4a"] = "audio/mp4", [".aac"] = "audio/aac",
    };
    private const string Own = "own:";
    public static bool Is(string file) => Path.GetFileNameWithoutExtension(file).Equals("theme", StringComparison.OrdinalIgnoreCase) && Types.ContainsKey(Path.GetExtension(file));

    /// <summary>Sent by an administrator: the scanner leaves it alone.</summary>
    public static bool Sent(string? theme) => theme?.StartsWith(Own) == true;
    public static string Name(string file) => Own + file;
    /// <summary>Where the file is.</summary>
    public static string? PathOf(string? theme, string folder) => string.IsNullOrEmpty(theme) ? null : Sent(theme) ? Path.Combine(folder, Path.GetFileName(theme[Own.Length..])) : theme;

    /// <summary>What the first bytes say it is, whatever the name of the file: ".mp3", ".ogg", … or null.</summary>
    public static string? Extension(ReadOnlySpan<byte> b)
    {
        if (b.Length < 12) return null;
        if (b.StartsWith("ID3"u8)) return ".mp3";
        if (b.StartsWith("OggS"u8)) return ".ogg";
        if (b.StartsWith("fLaC"u8)) return ".flac";
        if (b.StartsWith("RIFF"u8) && b[8..].StartsWith("WAVE"u8)) return ".wav";
        if (b[4..].StartsWith("ftyp"u8)) return ".m4a";
        // Frames without a tag in front: AAC has no layer, MP3 has layer III.
        if (b[0] == 0xFF && (b[1] & 0xF6) == 0xF0) return ".aac";
        return b[0] == 0xFF && (b[1] & 0xE6) == 0xE2 ? ".mp3" : null;
    }

    /// <summary>Looks once in each folder. The root of a library belongs to nobody: a "theme.mp3" there is not the music of every loose file.</summary>
    public sealed class Finder(IEnumerable<string> roots)
    {
        private static readonly EnumerationOptions Any = new() { MatchCasing = MatchCasing.CaseInsensitive, IgnoreInaccessible = true };
        private readonly Dictionary<string, string?> _known = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _roots = roots.Select(Path.TrimEndingDirectorySeparator).ToHashSet(StringComparer.OrdinalIgnoreCase);
        public string? In(string folder)
        {
            folder = Path.TrimEndingDirectorySeparator(folder);
            if (_known.TryGetValue(folder, out var found)) return found;
            if (_roots.Contains(folder)) return _known[folder] = null;
            try { found = Directory.EnumerateFiles(folder, "theme.*", Any).Where(Is).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { found = null; }
            return _known[folder] = found;
        }
    }
}
