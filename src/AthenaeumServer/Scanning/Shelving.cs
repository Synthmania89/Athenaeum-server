using AthenaeumServer.Data;
using AthenaeumServer.Metadata;

namespace AthenaeumServer.Scanning;

/// <summary>The order of the books of a series.</summary>
public static class Shelving
{
    /// <summary>
    /// By their number. A folder may hold several trilogies, each with its own volume 1: then one after the other, in the order they came out. Specials are
    /// last, and what has no number follows the years or the name of its file. Podcasts begin with the newest episode.
    /// </summary>
    public static List<Item> Order(IEnumerable<Item> books, LibraryKind kind)
    {
        var all = books.ToList();
        if (kind == LibraryKind.Podcast) return all.OrderByDescending(i => i.PublishedAt).ThenBy(i => i.FileName, NaturalComparer.Instance).ToList();
        // Magazines too: today's paper is on top of the pile.
        if (kind == LibraryKind.Comic && all.Any(i => i.PublishedAt != null)) return all.OrderByDescending(i => i.PublishedAt ?? DateTime.MinValue).ThenByDescending(i => i.Number).ThenBy(i => i.FileName, NaturalComparer.Instance).ToList();
        var plain = all.Where(i => !i.IsSpecial).ToList();
        var sagas = plain.Select(Saga).Where(s => s != null).Distinct().Count();
        List<Item> Then(IEnumerable<Item> first) => [.. first, .. all.Where(i => i.IsSpecial).OrderBy(i => i.Number ?? double.MaxValue).ThenBy(i => i.FileName, NaturalComparer.Instance)];
        // All of one saga that has a place for each of them: the volumes that are written under them are the ones they follow.
        if (plain.Count > 1 && sagas == 1 && plain.All(i => i.Saga != null && i.SagaNumber != null))
            return Then(plain.OrderBy(i => i.SagaNumber).ThenBy(i => i.Number ?? double.MaxValue).ThenBy(i => i.FileName, NaturalComparer.Instance));
        var mixed = sagas > 1 || (sagas == 1 && plain.Any(i => i.Saga == null));
        // The numbers of the files say less than the sagas do: some have none, two have the same, or a trilogy would be read out of order.
        var unclear = plain.Any(i => i.Number == null) || plain.GroupBy(i => i.Number).Any(g => g.Count() > 1)
            || plain.Where(i => i.SagaNumber != null).GroupBy(Saga).Any(g => g.Key != null && g.OrderBy(i => i.Number).Select(i => i.SagaNumber!.Value).Aggregate((Ok: true, Last: double.MinValue), (x, n) => (x.Ok && n >= x.Last, n)) is { Ok: false });
        if (kind is LibraryKind.Book or LibraryKind.Audiobook && mixed && unclear && plain.Where(i => i.Saga != null).All(i => Place(i) != null))
            // Without a year, the sagas come first, then the books that belong to none.
            return Then(plain.GroupBy(i => Saga(i) ?? $"\n{i.Id}|{i.Path}").OrderBy(g => g.Min(i => i.Year) ?? int.MaxValue).ThenBy(g => Saga(g.First()) == null ? 1 : 0)
                .ThenBy(g => g.Min(i => i.Number) ?? double.MaxValue).ThenBy(g => g.Select(i => i.FileName).Order(NaturalComparer.Instance).First(), NaturalComparer.Instance)
                .SelectMany(g => g.OrderBy(i => Place(i) ?? double.MaxValue).ThenBy(i => i.Year ?? int.MaxValue).ThenBy(i => i.FileName, NaturalComparer.Instance)));
        return all.OrderBy(i => i.IsSpecial)
            .ThenBy(i => i.Number ?? (kind == LibraryKind.Audiobook ? i.Year ?? double.MaxValue : double.MaxValue))
            .ThenBy(i => i.FileName, NaturalComparer.Instance).ToList();
    }

    public static void Number(IEnumerable<Item> books, LibraryKind kind)
    {
        var n = 0;
        foreach (var i in Order(books, kind)) i.SortKey = n++;
    }

    private static string? Saga(Item i) => string.IsNullOrWhiteSpace(i.Saga) ? null : MetadataService.SagaKey(i.Saga) is { Length: > 0 } key ? key : i.Saga.Trim().ToLowerInvariant();
    private static double? Place(Item i) => i.SagaNumber ?? i.Number;
}
