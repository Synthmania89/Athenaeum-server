using System.Globalization;
using System.Text.RegularExpressions;
using AthenaeumServer.Metadata;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Data;

/// <summary>
/// How a book is called: "The Farseer Trilogy Volume.1 Assassin's Apprentice". The series of books it belongs to, its place there and its own title,
/// in the order an administrator chose. The web page does the same thing (web/src/titles.ts); this is for other apps, and for the alphabet.
/// </summary>
public static partial class Titles
{
    public const string Setting = "titles.order";
    public const string Default = "saga,volume,title";

    /// <summary>What it is made of. Any part may be missing.</summary>
    public sealed record Parts(string? Saga, string? Number, NumberKind Kind, string? Title);

    /// <summary>The three parts, each once; anything else is the usual order.</summary>
    public static string[] Order(string? setting)
    {
        var parts = (setting ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 3 && parts.ToHashSet().SetEquals(Default.Split(',')) ? parts : Default.Split(',');
    }

    public static Parts Of(Item i, Series s, LibraryKind kind)
    {
        var alone = s.ItemCount == 1;
        if (kind == LibraryKind.Podcast) return new(s.Name, null, NumberKind.None, i.Title ?? Path.GetFileNameWithoutExtension(i.FileName));
        if (Scanning.Issues.Said(i.PublishedAt) is { } day && i.Format != ItemFormat.Audio) return new(s.Name, i.Number is { } issue ? Digits(issue) : null, NumberKind.Issue, Said(i.Title) is { } name ? $"{day} · {name}" : day);
        var saga = Said(i.Saga);
        var number = saga != null && i.SagaNumber is { } n ? Digits(n) : i.NumberLabel ?? (i.Number is { } m ? Digits(m) : null);
        var type = saga != null && i.SagaNumber != null ? NumberKind.Volume : i.NumberKind;
        // A series of comics is its own saga; a folder of books is one when its books are numbered.
        if (saga == null && (kind is LibraryKind.Comic or LibraryKind.Manga || (number != null && !alone))) saga = kind is LibraryKind.Comic or LibraryKind.Manga ? s.Name : Shelf(s.Name);
        // A comic that is alone in its folder is called after it: its file is "Vol. 1", or the title of a chapter.
        var title = Own(alone && saga != null && kind is LibraryKind.Comic or LibraryKind.Manga ? s.Name : i.Title, saga, number);
        if (title == null && saga == null) title = alone ? s.Name : null;
        if (title == null && number == null && saga == null) title = Path.GetFileNameWithoutExtension(i.FileName);
        // Several books of one series, without a number nor a title: the name of the file tells them apart.
        else if (title == null && number == null && !alone) title = Path.GetFileNameWithoutExtension(i.FileName);
        return new(saga, number, type, title);
    }

    public static string Text(Parts p, string[] order)
    {
        var text = ""; string? last = null;
        foreach (var part in order)
        {
            var value = part switch { "saga" => p.Saga, "volume" => Volume(p), _ => p.Title };
            if (string.IsNullOrWhiteSpace(value)) continue;
            // "Farseer Volume.1 Assassin's Apprentice" reads by itself; two names side by side do not, nor does anything after a title.
            text += last == null ? value : (last == "title" || (last == "saga" && part == "title") ? " · " : " ") + value;
            last = part;
        }
        return text;
    }

    private static string? Volume(Parts p) => p.Number == null ? null : p.Kind switch { NumberKind.Issue => "#" + p.Number, NumberKind.Chapter => "Chapter." + p.Number, NumberKind.Episode => "Episode " + p.Number, _ => "Volume." + p.Number };

    /// <summary>
    /// Where a book that is alone in its folder goes in the alphabet: with the others of its trilogy, in their order, when that is what is read first.
    /// </summary>
    public static string Sort(Series s, Item? only, LibraryKind kind, string[] order)
    {
        if (only == null || kind == LibraryKind.Podcast || Said(only.Saga) == null) return NameParser.SortName(s.Name);
        var p = Of(only, s, kind);
        var place = only.SagaNumber ?? only.Number;
        return NameParser.SortName(string.Join(' ', order.Select(part => part switch { "saga" => p.Saga, "volume" => place is { } n and >= 0 ? ((long)Math.Round(n * 100)).ToString("0000000", CultureInfo.InvariantCulture) : null, _ => p.Title }).Where(x => !string.IsNullOrWhiteSpace(x))));
    }

    /// <summary>The books that are alone in their series take their place in the alphabet again: one series, or all of them when the order changed.</summary>
    public static async Task SortAsync(AppDb db, string[] order, int? series, CancellationToken ct)
    {
        var rows = await db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library)
            .Where(i => i.Series!.ItemCount == 1 && (series == null || i.SeriesId == series) && i.Series.Library!.Kind != LibraryKind.Podcast).ToListAsync(ct);
        foreach (var i in rows)
            if (Sort(i.Series!, i, i.Series!.Library!.Kind, order) is var name && name != i.Series.SortName)
                await db.Series.Where(s => s.Id == i.SeriesId).ExecuteUpdateAsync(u => u.SetProperty(s => s.SortName, name), ct);
    }

    /// <summary>The name of a folder of books, without what stands in brackets at its end: "The Farseer Trilogy (Robin Hobb)".</summary>
    internal static string Shelf(string name) => Brackets().Replace(name, "").Trim() is { Length: > 1 } bare ? bare : name;

    private static string? Said(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    internal static string Digits(double n) => n.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>The title without what stands before it already: "The Farseer Trilogy: Assassin's Apprentice", "Berserk, Vol. 1", "Royal Assassin (The Farseer Trilogy, Book 2)".</summary>
    internal static string? Own(string? title, string? saga, string? number)
    {
        if (Said(title) is not { } text) return null;
        if (saga != null && MetadataService.SagaKey(saga) is { Length: > 1 } key)
        {
            // What is in brackets at the end, when it is that series.
            if (Brackets().Match(text) is { Success: true } b && Names(b.Groups[1].Value, key)) text = text[..b.Index].TrimEnd();
            foreach (Match cut in Cut().Matches(text))
                if (cut.Index > 0 && (Same(text[..cut.Index], saga, key) || (Counted().Match(text[..cut.Index]) is { Success: true, Index: > 0 } c && Same(text[..c.Index], saga, key)))) { text = text[(cut.Index + cut.Length)..].Trim(); break; }
            // "Royal Assassin: Book Two of the Farseer Trilogy"
            if (text.IndexOf(": ", StringComparison.Ordinal) is > 1 and var at && Only(text[(at + 2)..], key) && !Bare(text[(at + 2)..], key) && !text[..at].All(char.IsAsciiDigit)) text = text[..at].TrimEnd();
            if (NameParser.Normalize(text) == NameParser.Normalize(saga)) return null;
            // "Farseer 2", when it is the second.
            if (number != null && Counted().Match(text) is { Success: true, Index: > 0 } last && last.Groups[1].Value.TrimStart('0') == number.TrimStart('0') && NameParser.Normalize(text[..last.Index]) == NameParser.Normalize(saga)) return null;
            if (number != null && StartsWith(text, saga) is { } rest) text = rest;
        }
        if (number != null && Numbered().Match(text) is { Success: true } v && v.Groups[1].Value.TrimStart('0') == number.TrimStart('0'))
            text = text[v.Length..].TrimStart(' ', ':', ',', '.', '-', '–', '—', '·');
        return Said(text);
    }

    /// <summary>
    /// A trilogy that is written in the title goes to its own place: when the book is known to belong to it, or when it says what it is
    /// ("The Farseer Trilogy: Royal Assassin"). For what a file or a source says; what somebody wrote is not touched.
    /// </summary>
    public static void Tidy(Item i)
    {
        var locked = ByHand.Locks(i.LockedFields);
        if (i.Custom || locked.Contains("title") || Said(i.Title) is not { } title) return;
        if (Said(i.Saga) is { } saga) { if (Own(title, saga, null) is { } own) i.Title = own; return; }
        if (locked.Contains("saga") || title.IndexOf(": ", StringComparison.Ordinal) is not (> 2 and var at) || at + 3 >= title.Length || !Upgrades.EndsAsSaga().IsMatch(title[..at])) return;
        (i.Saga, i.Title, i.SagaNumber) = (title[..at].Trim(), title[(at + 2)..].Trim(), i.SagaNumber ?? i.Number);
    }

    private static readonly HashSet<string> Around = ["the", "of", "in", "a", "an", "series", "serie", "saga", "cycle", "chronicles", "trilogy", "trilogie", "novels", "novel", "le", "la", "les", "de", "du", "des", "book", "books", "volume", "vol", "tome", "livre", "part", "no",
        "one", "two", "three", "four", "five", "six", "seven", "first", "second", "third", "fourth", "fifth"];

    /// <summary>Nothing but the name of the series, and which one it is.</summary>
    private static bool Only(string text, string key)
    {
        var words = $" {NameParser.Normalize(text)} ";
        return words.Contains($" {key} ") && words.Replace($" {key} ", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => Around.Contains(w) || w.All(char.IsAsciiDigit));
    }

    /// <summary>"Chapterhouse: Dune" is a whole title: one word, and nothing that says it is a series.</summary>
    private static bool Bare(string text, string key) => !key.Contains(' ') && NameParser.Normalize(text) == key;

    private static bool Same(string name, string saga, string key) => MetadataService.SagaKey(name) == key || NameParser.Normalize(name) == NameParser.Normalize(saga);
    private static bool Names(string inside, string key) => $" {NameParser.Normalize(inside)} ".Contains($" {key} ");

    /// <summary>"Berserk Vol. 1" begins with the series, and a number follows.</summary>
    private static string? StartsWith(string text, string saga) =>
        text.Length > saga.Length && text.StartsWith(saga, StringComparison.OrdinalIgnoreCase) && text[saga.Length..].TrimStart(' ', ',', ':', '-', '–', '—') is var rest && Numbered().IsMatch(rest) ? rest : null;

    [GeneratedRegex(@"\s*[\(\[]([^\)\]]+)[\)\]]\s*$")] private static partial Regex Brackets();
    /// <summary>"Tawny Man Trilogy 01" or "Dune Chronicles [07]", before its " - ".</summary>
    [GeneratedRegex(@"[\s,\-–—]+[\[\(]?#?0*(\d{1,3}(?:\.\d+)?)[\]\)]?\s*$")] private static partial Regex Counted();
    [GeneratedRegex(@"\s*(?::|\s[-–—]\s|,(?=\s*(?:book|vol|tome|t\.|#|part|livre|band)))\s*", RegexOptions.IgnoreCase)] private static partial Regex Cut();
    [GeneratedRegex(@"^(?:vol(?:ume|umen|\.)?|tome|t|book|livre|libro|band|part|#|n°)[\s.]*0*(\d+(?:\.\d+)?)(?![\d\p{L}])", RegexOptions.IgnoreCase)] private static partial Regex Numbered();
}
