using Athenaeum.Plugins;

namespace Athenaeum.Atlas;

/// <summary>A book of the story, read or listened to, in one language or another: all of them are one step.</summary>
internal sealed record Step(string Title, List<ShelfItem> Books);
/// <summary>A world as one person sees it: the books of its story in their order, and every series and book that its maps are shown on.</summary>
internal sealed record Told(List<Step> Steps, HashSet<int> Series, HashSet<int> Items);

/// <summary>The books that some worlds are about, asked for once for all of them.</summary>
internal sealed class Books
{
    private readonly Dictionary<int, ShelfSeries> _series; private readonly Dictionary<int, ShelfItem> _items;
    private Books(IEnumerable<ShelfSeries> series, IEnumerable<ShelfItem> items) { _series = series.DistinctBy(s => s.Id).ToDictionary(s => s.Id); _items = items.DistinctBy(i => i.Id).ToDictionary(i => i.Id); }

    public static async Task<Books> OfAsync(IEnumerable<World> worlds, IShelfHost host, int uid, CancellationToken ct)
    {
        var links = worlds.SelectMany(w => w.Links).ToList();
        var items = await host.ItemsAsync([.. links.Where(l => l.Type == "item").Select(l => l.Id).Distinct()], uid, ct);
        var series = await host.SeriesAsync([.. links.Where(l => l.Type == "series").Select(l => l.Id).Concat(items.Select(i => i.SeriesId)).Distinct()], uid, 400, ct);
        // The same ones in the other languages, or to listen to: a map is on their page too, and what was read in one was read in all.
        var kin = await host.SeriesAsync([.. series.SelectMany(s => s.Kin).Except(series.Select(s => s.Id)).Distinct()], uid, 400, ct);
        return new(series.Concat(kin), items.Concat(series.Concat(kin).SelectMany(s => s.Items)));
    }

    private IEnumerable<ShelfSeries> Kin(int series) => _series.TryGetValue(series, out var s) ? s.Kin.Select(k => _series.GetValueOrDefault(k)).OfType<ShelfSeries>() : [];
    /// <summary>This book in the other series of its family: the same number, or each the only one.</summary>
    private IEnumerable<ShelfItem> Same(ShelfItem b)
    {
        foreach (var s in Kin(b.SeriesId))
            foreach (var x in s.Items) if (x.Special == b.Special && (b.Number ?? b.SagaNumber) is { } n ? (x.Number ?? x.SagaNumber) == n : x.Alone && b.Alone) yield return x;
    }

    public Told Of(World w)
    {
        var steps = new List<Step>(); var by = new Dictionary<string, Step>(StringComparer.OrdinalIgnoreCase); var on = new HashSet<int>(); var books = new HashSet<int>();
        void Put(Step to, ShelfItem b) { foreach (var x in Same(b).Prepend(b)) { if (to.Books.All(y => y.Id != x.Id)) to.Books.Add(x); books.Add(x.Id); on.Add(x.SeriesId); } }
        // A world that knows its books has a step for each, those that the library lacks too: the moments do not move when one arrives.
        if (w.Parts is { Count: > 0 } parts)
        {
            steps.AddRange(parts.Select(p => new Step(p.Title, [])));
            foreach (var l in w.Links.Where(l => l.Type == "item" && l.Part is { } n && n > 0 && n <= parts.Count)) if (_items.TryGetValue(l.Id, out var b)) Put(steps[l.Part!.Value - 1], b);
        }
        foreach (var l in w.Links)
        {
            var some = l.Type == "series" ? _series.GetValueOrDefault(l.Id)?.Items ?? [] : _items.TryGetValue(l.Id, out var one) ? [one] : [];
            if (l.Type == "series" && _series.ContainsKey(l.Id)) { on.Add(l.Id); foreach (var k in Kin(l.Id)) on.Add(k.Id); }
            // Of this universe, and no step of its story: a comic, or an album of pictures.
            if (l.Part == 0) { foreach (var b in some) { books.Add(b.Id); on.Add(b.SeriesId); } continue; }
            if (w.Parts is { Count: > 0 } && l.Part != null) continue;
            foreach (var b in some)
            {
                if (steps.Any(s => s.Books.Any(x => x.Id == b.Id))) continue;
                // The audiobook of a novel is the same place in the story: by its number in the saga, else by its title.
                var key = b is { Saga: { Length: > 0 } saga, SagaNumber: { } n } ? $"{saga}#{n}" : b.Title.Length > 0 ? b.Title : b.SeriesName;
                if (by.TryGetValue(key, out var step)) Put(step, b); else { by[key] = step = new(b.Title.Length > 0 ? b.Title : b.SeriesName, []); Put(step, b); steps.Add(step); }
            }
        }
        return new(steps, on, books);
    }
}
