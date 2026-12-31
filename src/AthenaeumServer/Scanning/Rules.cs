using System.Text.Json;
using System.Text.RegularExpressions;
using AthenaeumServer.Data;
using AthenaeumServer.Media;

namespace AthenaeumServer.Scanning;

/// <summary>What one library does differently: its picture in the menus, the files it takes, when it is read again, and from where to where a book is "being read".</summary>
public sealed record Rules
{
    /// <summary>The name of the drawing beside it in the menus; null: the one of its kind.</summary>
    public string? Icon { get; init; }
    /// <summary>The endings it takes ("epub", "cbz"). None: all those the server can open.</summary>
    public string[] Formats { get; init; } = [];
    /// <summary>Names or paths that are left alone; "*" stands for anything ("*.sample.*", "Raw/*").</summary>
    public string[] Ignore { get; init; } = [];
    /// <summary>"": like the server, every few hours. "off": only when asked. "03:30": once a day, at that hour.</summary>
    public string Scan { get; init; } = "";
    /// <summary>From how many percent a book is one that somebody reads, and from how many it is read.</summary>
    public double Started { get; init; }
    public double Finished { get; init; } = Usual;
    public const double Usual = 98.5;

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    private static readonly Rules None = new();
    public static Rules Of(Library lib) => Read(lib.Rules);
    public static Rules Read(string? json)
    {
        if (string.IsNullOrEmpty(json)) return None;
        try { return JsonSerializer.Deserialize<Rules>(json, Web)?.Clean() ?? None; } catch (JsonException) { return None; }
    }
    /// <summary>As it is kept; null when nothing is out of the ordinary.</summary>
    public string? Write() { var x = Clean(); return x.Icon == null && x.Formats.Length == 0 && x.Ignore.Length == 0 && x.Scan == "" && x.Started == 0 && x.Finished == Usual ? null : JsonSerializer.Serialize(x, Web); }

    private Rules Clean() => this with
    {
        Icon = Icon is { Length: > 0 and < 40 } && Icon.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') ? Icon : null,
        Formats = [.. (Formats ?? []).Select(f => (f ?? "").Trim().TrimStart('.').ToLowerInvariant()).Where(f => f.Length is > 0 and < 8).Distinct().Take(40)],
        Ignore = [.. (Ignore ?? []).Select(f => (f ?? "").Trim().Replace('\\', '/')).Where(f => f.Length is > 0 and < 200 && f.Trim('*', '/', '?').Length > 0).Distinct().Take(60)],
        Scan = Scan == "off" ? "off" : TimeOnly.TryParseExact(Scan, "HH:mm", out _) ? Scan : "",
        Started = Math.Clamp(Math.Round(Started, 1), 0, 50), Finished = Math.Clamp(Math.Round(Finished <= 0 ? Usual : Finished, 1), 60, 100),
    };

    // ---------------------------------------------------------------- files

    /// <summary>Whether a file belongs to the library. The folders above it count too: "Raw/*" leaves out all there is in "Raw".</summary>
    public Func<string, bool> Takes(string root)
    {
        if (Formats.Length == 0 && Ignore.Length == 0) return _ => true;
        var kinds = Formats.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = Ignore.Where(p => !p.Contains('/')).Select(Pattern).ToArray();
        var paths = Ignore.Where(p => p.Contains('/')).Select(p => Pattern(p.Trim('/'))).ToArray();
        return file =>
        {
            if (kinds.Count > 0 && Path.GetExtension(file) is { Length: > 1 } e && !kinds.Contains(e[1..])) return false;
            if (names.Length == 0 && paths.Length == 0) return true;
            var rel = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (names.Length > 0 && rel.Split('/').Any(part => names.Any(n => n.IsMatch(part)))) return false;
            return !paths.Any(p => p.IsMatch(rel));
        };
    }
    /// <summary>No pattern can take long, whatever was typed: "*" and "?" are all there is.</summary>
    private static Regex Pattern(string p) => new($"^{Regex.Escape(p).Replace("\\*", ".*").Replace("\\?", ".")}$", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);

    /// <summary>What these rules would leave out, before they are kept: how many files of how many, and the first of them.</summary>
    public (int Files, int Out, List<string> Some, bool Whole) Try(IEnumerable<string> roots, LibraryKind kind)
    {
        int files = 0, left = 0; var some = new List<string>(); var watch = System.Diagnostics.Stopwatch.StartNew();
        var known = kind is LibraryKind.Audiobook or LibraryKind.Podcast ? AudioProbe.AudioExtensions : LibraryScanner.BookExtensions;
        foreach (var root in roots)
        {
            if (!SafePath.FolderExists(root)) continue;
            var takes = Takes(root);
            foreach (var f in Directory.EnumerateFiles(root, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
            {
                if (watch.Elapsed.TotalSeconds > 8) return (files, left, some, false);
                if (!known.Contains(Path.GetExtension(f))) continue;
                files++;
                if (takes(f)) continue;
                left++; if (some.Count < 6) some.Add(Path.GetRelativePath(root, f).Replace('\\', '/'));
            }
        }
        return (files, left, some, true);
    }

    // ---------------------------------------------------------------- when

    /// <summary>Whether it is time to read the library again. An hour of the day is one of the clock of the server.</summary>
    public bool Due(DateTime? last, TimeSpan every, DateTime now)
    {
        if (last == null) return true;
        if (Scan == "off") return false;
        if (Scan == "") return now - last > every;
        var local = now.ToLocalTime(); var at = local.Date + TimeOnly.ParseExact(Scan, "HH:mm").ToTimeSpan();
        if (at > local) at = at.AddDays(-1);
        return last.Value < at.ToUniversalTime();
    }

    /// <summary>Whether a book whose place is known is one that somebody is reading, or has read.</summary>
    public bool Begun(double percent) => Started <= 0 || percent * 100 >= Started;
    public bool Done(double percent) => percent * 100 >= Finished;
}
