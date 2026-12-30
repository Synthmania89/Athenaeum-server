using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AthenaeumServer.Data;

namespace AthenaeumServer.Care;

/// <summary>What a name is made of.</summary>
public record Parts(string? Title, string? Author = null, string? Series = null, double? Number = null, int? Year = null, string? Narrator = null, string? Publisher = null, string? Language = null);

/// <summary>
/// The names of folders and files, from a model: "{author}/&lt;{series}/&gt;&lt;{number} - &gt;{title}". What is between &lt; and &gt; goes away when a word in it is not known.
/// The result is safe on Windows, on Linux and on a share.
/// </summary>
public static partial class Names
{
    public static readonly string[] Words = ["author", "authors", "series", "number", "title", "year", "narrator", "publisher", "language"];
    public static string Default(LibraryKind kind) => kind switch
    {
        LibraryKind.Comic or LibraryKind.Manga => "{series}/{series}< {number}>< ({year})>",
        LibraryKind.Podcast => "{series}/<{number} - >{title}",
        _ => "{author}/<{series}/><{number} - >{title}/<{number} - >{title}",
    };
    public static string Setting(LibraryKind kind) => "names.pattern." + kind.ToString().ToLowerInvariant();
    public static string Of(LibraryKind kind, SettingsService settings) => settings.Get(Setting(kind)) is { Length: > 0 } p && Wrong(p) == null ? p : Default(kind);

    [GeneratedRegex(@"\{([a-z]+)\}")] private static partial Regex Word();
    [GeneratedRegex(@"<([^<>]*)>")] private static partial Regex Group();
    [GeneratedRegex(@"[<>:""/\\|?*\x00-\x1f]")] private static partial Regex Bad();
    [GeneratedRegex(@"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)", RegexOptions.IgnoreCase)] private static partial Regex Kept();

    /// <summary>Null: the model can be used.</summary>
    public static string? Wrong(string? model)
    {
        if (string.IsNullOrWhiteSpace(model) || model.Length > 300) return "Écrivez un modèle.";
        if (Word().Matches(model).FirstOrDefault(m => !Words.Contains(m.Groups[1].Value)) is { } w) return $"Mot inconnu : {w.Value}";
        if (!model.Contains("{title}") && !model.Contains("{series}")) return "Il faut au moins {title} ou {series}.";
        if (model.Count(c => c == '<') != model.Count(c => c == '>') || model.Replace('\\', '/').Split('/').Any(p => p.Trim() is "." or "..") || Regex.IsMatch(Group().Replace(model, "$1").Replace("{", "").Replace("}", ""), @"[<>:""|?*]")) return "Un signe du modèle ne va pas dans un nom de fichier.";
        return null;
    }

    /// <summary>One piece of a path.</summary>
    public static string Safe(string? s)
    {
        s = (s ?? "").Normalize(NormalizationForm.FormC).Replace(": ", " - ").Replace('"', '\'');
        s = Regex.Replace(Bad().Replace(s, " "), @"\s{2,}", " ").Trim().TrimEnd('.', ' ');
        if (s.Length > 120) s = s[..120].TrimEnd('.', ' ');
        return Kept().IsMatch(s) ? "_" + s : s;
    }

    /// <summary>The path from the folder of the library, without the extension. Empty when nothing is known.</summary>
    public static string Build(string model, Parts p, int digits = 2)
    {
        string Say(string word) => word switch
        {
            "author" => p.Author?.Split(',')[0].Trim(), "authors" => p.Author, "series" => p.Series, "title" => p.Title, "narrator" => p.Narrator?.Split(',')[0].Trim(), "publisher" => p.Publisher, "language" => p.Language,
            "number" => p.Number is { } n ? n == Math.Floor(n) ? ((long)n).ToString("D" + digits, CultureInfo.InvariantCulture) : n.ToString(new string('0', digits) + ".##", CultureInfo.InvariantCulture) : null,
            "year" => p.Year?.ToString(CultureInfo.InvariantCulture), _ => null,
        } ?? "";
        // A "/" inside a title is not another folder.
        string Fill(string s) => Word().Replace(s, m => Safe(Say(m.Groups[1].Value)));
        var text = Group().Replace(model, m => Word().Matches(m.Value).Any(w => Safe(Say(w.Groups[1].Value)).Length == 0) ? "" : Fill(m.Groups[1].Value));
        var parts = Fill(text).Replace('\\', '/').Split('/').Select(x => Safe(x.Trim(' ', '-'))).Where(x => x.Length > 0).ToList();
        return string.Join('/', parts);
    }

    /// <summary>Inside its folder, whatever is written: null when it would lead out.</summary>
    public static string? Under(string root, string relative)
    {
        var full = Path.GetFullPath(Path.Combine(root, string.Join(Path.DirectorySeparatorChar, relative.Replace('\\', '/').Split('/').Select(Safe).Where(p => p.Length > 0 && p is not (".." or ".")))));
        var top = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return full.StartsWith(top, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) && full.Length > top.Length ? full : null;
    }

    public static Parts Of(Item i) => new(i.Title ?? Path.GetFileNameWithoutExtension(i.FileName), i.Authors ?? i.Series?.Authors ?? i.Artists ?? i.Series?.Artists, i.Saga ?? (i.Series is { ItemCount: > 1 } or { Library.Kind: LibraryKind.Comic or LibraryKind.Manga } ? i.Series.Name : null), i.SagaNumber ?? i.Number, i.Year ?? i.Series?.Year, i.Narrators ?? i.Series?.Narrators, i.Publisher ?? i.Series?.Publisher, i.Language ?? i.Series?.Language);
}
