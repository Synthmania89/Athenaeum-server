using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;

namespace Athenaeum.Atlas;

/// <summary>
/// A map that counts in chapters, and a reader who counts in parts of a book: where each chapter ends, 0 to 1, in the very book that is here. The recording and the
/// text of one novel do not end their chapters at the same place, so each has its own.
/// </summary>
internal static partial class Chapters
{
    private static readonly ConcurrentDictionary<(int Item, int Of), double[]?> Known = new();
    [GeneratedRegex(@"^(\p{L}+\s+)?\d+\b", RegexOptions.None, 1000)] private static partial Regex Numbered();
    [GeneratedRegex(@"^\s*(cover|couverture|title|copyright|contents|table|dedication|dédicace|also by|du même|about the|à propos|acknowledg|remerciement|appendix|appendice|glossary|glossaire|notes?|credits?|générique|opening|end credits|map|carte|epigraph|épigraphe|preview|extrait|newsletter|bibliograph)", RegexOptions.IgnoreCase, 1000)] private static partial Regex Around();

    /// <summary>The book → where its chapters end, for each step that the map has a number of chapters for.</summary>
    public static async Task<Dictionary<int, double[]>> OfAsync(World w, List<Step> steps, string? need, int uid, ITextHost texts, ILibraryHost library, CancellationToken ct)
    {
        var answer = new Dictionary<int, double[]>();
        foreach (var one in (need ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Take(30))
        {
            if (one.Split(':') is not [var a, var b] || !int.TryParse(a, out var rank) || !int.TryParse(b, out var of) || rank < 1 || rank > steps.Count || of is < 2 or > 2000) continue;
            foreach (var book in steps[rank - 1].Books.Where(b => Catalogue.VolumeOf(w.About, b) == null).Take(8))
            {
                if (!Known.TryGetValue((book.Id, of), out var ends))
                {
                    if (Known.Count > 4000) Known.Clear();
                    ends = book.Kind == MediaKind.Audiobook ? Ends((await library.BookAsync(book.Id, uid, ct))?.Chapters.Select(c => ((string?)c.Title, c.Start)).ToList(), book.Duration, of) : book.Kind == MediaKind.Book && await texts.TextAsync(book.Id, uid, ct) is { } t ? Ends([.. t.Parts.Select(p => (p.Title, p.From))], 1, of) : null;
                    Known[(book.Id, of)] = ends;
                }
                if (ends != null) answer[book.Id] = ends;
            }
        }
        return answer;
    }

    /// <summary>When as many of its parts are chapters as the map counts, a prologue more or less: those that have a number, else all but what is around the story.</summary>
    internal static double[]? Ends(List<(string? Title, double From)>? parts, double length, int of)
    {
        if (parts == null || parts.Count < 2 || length <= 0) return null;
        double[]? Cut(List<int> at) => [.. at.Select(i => i + 1 < parts.Count ? Math.Round(Math.Clamp(parts[i + 1].From / length, 0, 1), 4) : 1)];
        var numbered = Enumerable.Range(0, parts.Count).Where(i => Numbered().IsMatch((parts[i].Title ?? "").Trim())).ToList(); if (numbered.Count == of) return Cut(numbered);
        var story = Enumerable.Range(0, parts.Count).Where(i => !Around().IsMatch(parts[i].Title ?? "")).ToList(); if (story.Count == of) return Cut(story);
        // One more at the beginning: what comes before the first chapter belongs to it.
        if (story.Count == of + 1) return Cut([.. story.Skip(1)]);
        return parts.Count == of ? Cut([.. Enumerable.Range(0, parts.Count)]) : null;
    }
}
