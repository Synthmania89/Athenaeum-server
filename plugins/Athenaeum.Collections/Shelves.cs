using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Athenaeum.Plugins;

namespace Athenaeum.Collections;

/// <summary>A part of the page of a collection: a saga or a series with its volumes, the books that stand alone, the shows, or chosen episodes.</summary>
public record Section(string Key, string Type, string? Kind, string? Title)
{
    public int? Series { get; init; }
    public string? Authors { get; init; }
    public int? From { get; init; }
    public int? To { get; init; }
    /// <summary>What there is in all; <see cref="Cards"/> may have fewer.</summary>
    public int Count { get; init; }
    public int Done { get; init; }
    public double Duration { get; init; }
    public int Pages { get; init; }
    /// <summary>For a show: its last episode.</summary>
    public DateTime? Last { get; init; }
    public string? Cover { get; init; }
    public string? Text { get; init; }
    public IReadOnlyList<object> Cards { get; init; } = [];
    /// <summary>The series itself as a cover, and those of its first volumes, which stand behind it.</summary>
    public object? Card { get; init; }
    public IReadOnlyList<string>? Hand { get; init; }
}

/// <summary>The cover of a collection: one picture, or up to four covers side by side.</summary>
public record Face(string? Key = null, string? Url = null, IReadOnlyList<string>? Keys = null, string? Tall = null);
public record Next(object Card, bool Started, int Id, string Kind, string Title);

/// <summary>What one person sees of a collection.</summary>
public record Shelf(Collection Of, IReadOnlyList<Section> Sections)
{
    public required Face Cover { get; init; }
    public Face? Banner { get; init; }
    public int? From { get; init; }
    public int? To { get; init; }
    public DateTime? Last { get; init; }
    /// <summary>Books by kind ("book", "audiobook", "comic", "manga"), "saga" for the sagas and series, "show" and "episode".</summary>
    public required IReadOnlyDictionary<string, int> Counts { get; init; }
    public double Duration { get; init; }
    public int Pages { get; init; }
    public int Done { get; init; }
    public int Total { get; init; }
    public Next? Next { get; init; }
    /// <summary>How many books came out each year.</summary>
    public IReadOnlyList<int[]> Years { get; init; } = [];
    public IReadOnlySet<string> Holds { get; init; } = new HashSet<string>();
    public bool Empty => Total == 0;
}

/// <summary>
/// Lays a collection out for one person: finds what the rules ask for, leaves out what the account may not open, puts each saga in a section of its own
/// and the other books together by kind. Nothing of it is saved: a book that comes tomorrow is in it tomorrow.
/// </summary>
public class Shelves(IShelfHost host, ILibraryHost library, Store store, Folders folders)
{
    private const int RowMost = 40, SoloMost = 300, RowsMost = 12, Latest = 20;
    private static string Name(MediaKind k) => k.ToString().ToLowerInvariant();
    private static readonly MediaKind[] Order = [MediaKind.Book, MediaKind.Audiobook, MediaKind.Comic, MediaKind.Manga, MediaKind.Podcast];

    // ------------------------------------------------------------ one collection

    /// <param name="byYear">One section for each year instead of the sagas and the kinds.</param>
    public async Task<Shelf> LayAsync(Collection c, int user, CancellationToken ct, bool byYear = false)
    {
        c = await MendAsync(c, ct);
        var (series, loose) = await ContentAsync(c, user, ct);
        var hand = c.Members.Select((m, n) => (m.Key, n)).GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.First().n);
        return c.Listen ? await ListenAsync(c, user, series, loose, hand, ct) : await ReadAsync(c, user, series, loose, hand, byYear, ct);
    }

    private async Task<(List<ShelfSeries>, List<ShelfItem>)> ContentAsync(Collection c, int user, CancellationToken ct)
    {
        var left = c.Left.ToHashSet();
        var series = c.Members.Where(m => m.Type == "series").Select(m => m.Id).ToList();
        var items = c.Members.Where(m => m.Type != "series").Select(m => m.Id).ToList();
        series.AddRange(folders.Series(c).Where(id => !left.Contains($"s{id}")));
        if (c.Rules is { On: true } r)
        {
            var found = await FoundAsync(c.Listen, r, user, ct);
            series.AddRange(found.Series.Where(id => !left.Contains($"s{id}")));
            // A single book is taken out under its own number, or under that of its series.
            items.AddRange(found.Items.Where(id => !left.Contains($"i{id}")).Take(c.Listen ? 200 : 3000));
        }
        var whole = (await host.SeriesAsync(series.Distinct().ToList(), user, c.Listen ? Latest : 0, ct)).Where(s => c.Accepts(s.Kind)).ToList();
        var inside = whole.Select(s => s.Id).ToHashSet();
        var single = (await host.ItemsAsync(items.Distinct().ToList(), user, ct)).Where(i => c.Accepts(i.Kind) && (c.Listen || !inside.Contains(i.SeriesId)) && !left.Contains($"i{i.Id}")).ToList();
        if (c.Rules is { On: true } || c.Folders.Count > 0) whole = whole.Where(s => s.Count != 1 || s.Items.Count == 0 || !left.Contains($"i{s.Items[0].Id}")).ToList();
        return (whole, single);
    }

    /// <summary>What the lines and the filter find together: a book answers to all of those that are filled.</summary>
    public async Task<ShelfMatches> FoundAsync(bool listen, Rules r, int user, CancellationToken ct)
    {
        var query = Query(listen, r);
        if (r.Filter is not { Length: > 0 }) return await host.FindAsync(query, user, ct);
        var kept = await host.FilterAsync(r.Filter, user, 3000, ct);
        if (query.Empty) return new(kept, []);
        var found = await host.FindAsync(query, user, ct); var within = kept.ToHashSet();
        var books = (await host.ItemsAsync([.. found.Items.Take(3000)], user, ct)).Where(i => within.Contains(i.SeriesId)).Select(i => i.Id).ToList();
        return new([.. found.Series.Where(within.Contains)], books);
    }

    public static ShelfQuery Query(bool listen, Rules r) => new()
    {
        Words = r.Words, People = r.People, Genres = r.Genres, Libraries = r.Libraries, From = r.From, To = r.To,
        Kinds = listen ? [MediaKind.Podcast] : r.Kinds.Select(k => Enum.TryParse<MediaKind>(k, true, out var kind) ? kind : MediaKind.Podcast).Where(k => k != MediaKind.Podcast).ToList() is { Count: > 0 } some ? some : [MediaKind.Book, MediaKind.Audiobook, MediaKind.Comic, MediaKind.Manga],
    };

    // ------------------------------------------------------------ books, audiobooks, comics and manga

    private record Group(string Key, string Title, MediaKind Kind, int? Series, string? Authors, List<ShelfItem> Items, ShelfSeries? Of, int Hand, DateTime Added);

    private async Task<Shelf> ReadAsync(Collection c, int user, List<ShelfSeries> series, List<ShelfItem> loose, Dictionary<string, int> hand, bool byYear, CancellationToken ct)
    {
        int Place(string key) => hand.GetValueOrDefault(key, int.MaxValue);
        var sagas = series.Where(s => s.Items.Count > 1).Select(s => new Group($"s{s.Id}", s.Name, s.Kind, s.Id, s.Authors, [.. s.Items], s, Place($"s{s.Id}"), s.AddedAt)).ToList();
        var single = series.Where(s => s.Items.Count == 1).Select(s => (Item: s.Items[0], Hand: Place($"s{s.Id}"))).Concat(loose.Select(i => (Item: i, Hand: Math.Min(Place($"i{i.Id}"), Place($"s{i.SeriesId}"))))).DistinctBy(x => x.Item.Id).ToList();

        // Several volumes picked from one series, or books of one saga that are each in a folder of their own: they belong together too.
        void Together(Func<ShelfItem, string?> by, Func<List<ShelfItem>, string, Group> make)
        {
            foreach (var g in single.Where(x => by(x.Item) != null).GroupBy(x => by(x.Item)!).Where(g => g.Count() > 1).ToList())
            {
                var list = g.Select(x => x.Item).ToList();
                sagas.Add(make(list, g.Key) with { Hand = g.Min(x => x.Hand) });
                single.RemoveAll(x => list.Contains(x.Item));
            }
        }
        Together(i => i.Saga == null ? null : $"{Fold(i.Saga)}|{(i.Kind == MediaKind.Audiobook ? "a" : "t")}", (l, key) =>
        {
            l = [.. l.OrderBy(i => i.SagaNumber ?? double.MaxValue).ThenBy(i => i.Year)];
            return new($"g{key}", l[0].Saga!, l[0].Kind, null, l[0].Authors, l, null, 0, l.Max(i => i.AddedAt));
        });
        Together(i => i.Alone ? null : i.SeriesId.ToString(CultureInfo.InvariantCulture), (l, key) => new($"p{key}", l[0].SeriesName, l[0].Kind, l[0].SeriesId, l[0].Authors, l, null, 0, l.Max(i => i.AddedAt)));

        static int First(IEnumerable<ShelfItem> l) => l.Min(i => i.Year) ?? int.MaxValue;
        sagas = [.. (c.Order switch
        {
            "name" => sagas.OrderBy(g => Fold(g.Title)),
            "hand" => sagas.OrderBy(g => g.Hand).ThenBy(g => First(g.Items)),
            "added" => sagas.OrderByDescending(g => g.Added),
            _ => sagas.OrderBy(g => First(g.Items)),
        }).ThenBy(g => Fold(g.Title)).ThenBy(g => Array.IndexOf(Order, g.Kind))];
        single = [.. (c.Order switch
        {
            "name" => single.OrderBy(x => Fold(x.Item.Title)),
            "hand" => single.OrderBy(x => x.Hand).ThenBy(x => x.Item.Year ?? int.MaxValue),
            "added" => single.OrderByDescending(x => x.Item.AddedAt),
            _ => single.OrderBy(x => x.Item.Year ?? int.MaxValue),
        }).ThenBy(x => Fold(x.Item.Title))];

        List<Section> sections = [];
        var rows = c.Sagas == "rows" || (c.Sagas != "covers" && sagas.Count <= RowsMost);
        // A picture of a series is all there is of it when each has no row; those without a page of their own keep their row.
        foreach (var g in sagas.Where(g => rows || g.Of == null)) sections.Add(Saga(g));
        if (!rows)
            foreach (var k in Order)
                if (sagas.Where(g => g.Kind == k && g.Of != null).ToList() is { Count: > 0 } some)
                    sections.Add(Sum(new($"c{Name(k)}", "covers", Name(k), null), [.. some.SelectMany(g => g.Items)]) with { Count = some.Count, Cards = [.. some.Take(SoloMost).Select(g => g.Of!.Card)] });
        foreach (var k in Order)
            if (single.Where(x => x.Item.Kind == k).Select(x => x.Item).ToList() is { Count: > 0 } some)
                sections.Add(Sum(new($"k{Name(k)}", "solo", Name(k), null), some) with { Cards = [.. some.Take(SoloMost).Select(i => i.Card)] });

        List<ShelfItem> all = [.. sagas.SelectMany(g => g.Items), .. single.Select(x => x.Item)];
        if (byYear)
            sections = [.. all.OrderBy(i => i.Year ?? int.MaxValue).ThenBy(i => Fold(i.SeriesName)).ThenBy(i => i.SagaNumber).Take(1200).GroupBy(i => i.Year)
                .Select(g => Sum(new($"y{g.Key}", "year", null, g.Key?.ToString(CultureInfo.InvariantCulture)), [.. g]) with { Cards = [.. g.Select(i => i.Card)] })];
        var faces = sagas.Select(g => g.Of?.Cover ?? g.Items[0].Cover).Concat(single.Select(x => x.Item.Cover)).Concat(all.Select(i => i.Cover));
        var counts = all.GroupBy(i => Name(i.Kind)).ToDictionary(g => g.Key, g => g.Count());
        if (sagas.Count > 0) counts["saga"] = sagas.Count;
        return new Shelf(c, sections)
        {
            Cover = await CoverAsync(c, user, series, all, faces, ct), Banner = await BannerAsync(c, user, series, all, ct), Counts = counts,
            From = all.Min(i => i.Year), To = all.Max(i => i.Year), Duration = all.Sum(i => i.Duration), Pages = all.Sum(i => i.Pages), Done = all.Count(i => i.Finished), Total = all.Count,
            Next = Following(all), Years = Years(all), Holds = Held(series, all),
        };
    }

    private static Section Saga(Group g) => Sum(new(g.Key, "saga", Name(g.Kind), g.Title), g.Items) with
    {
        Series = g.Series, Authors = g.Authors, Text = g.Of?.Summary is { } t ? t.Length > 400 ? t[..400] : t : null, Cover = g.Of?.Cover ?? g.Items[0].Cover, Cards = [.. g.Items.Take(RowMost).Select(i => i.Card)],
        Card = g.Of?.Card, Hand = [.. g.Items.Take(3).Select(i => i.Cover).OfType<string>().Distinct()],
    };
    private static Section Sum(Section s, List<ShelfItem> items) => s with
    {
        From = items.Min(i => i.Year), To = items.Max(i => i.Year), Count = items.Count, Done = items.Count(i => i.Finished), Duration = items.Sum(i => i.Duration), Pages = items.Sum(i => i.Pages),
    };

    // ------------------------------------------------------------ podcasts and audio shows

    private async Task<Shelf> ListenAsync(Collection c, int user, List<ShelfSeries> shows, List<ShelfItem> chosen, Dictionary<string, int> hand, CancellationToken ct)
    {
        DateTime? LastOf(ShelfSeries s) => s.Items.Max(i => i.PublishedAt);
        shows = [.. (c.Order switch
        {
            "name" => shows.OrderBy(s => Fold(s.Name)),
            "hand" => shows.OrderBy(s => hand.GetValueOrDefault($"s{s.Id}", int.MaxValue)),
            "added" => shows.OrderByDescending(s => s.AddedAt),
            // A show is as old as its last episode.
            _ => shows.OrderByDescending(LastOf),
        }).ThenBy(s => Fold(s.Name))];
        List<Section> sections = [];
        var latest = shows.SelectMany(s => s.Items).OrderByDescending(i => i.PublishedAt).ToList();
        // A show that speaks every day leaves some room to the others.
        var most = Math.Max(2, (int)Math.Ceiling(Latest / (double)Math.Max(1, shows.Count)));
        latest = [.. latest.GroupBy(i => i.SeriesId).SelectMany(g => g.Take(most)).OrderByDescending(i => i.PublishedAt).Take(Latest)];
        foreach (var s in shows)
            sections.Add(new Section($"s{s.Id}", "show", "podcast", s.Name)
            {
                Series = s.Id, Authors = s.Authors, Count = s.Count, Last = LastOf(s), Cover = s.Cover, Text = s.Summary is { } t ? t.Length > 400 ? t[..400] : t : null, Cards = [.. s.Items.Take(1).Select(i => i.Card)],
            });
        var newest = chosen.OrderByDescending(i => i.PublishedAt).ToList();
        if (chosen.Count > 0) sections.Add(Sum(new("chosen", "chosen", "podcast", null), chosen) with { Cards = [.. (c.Order == "hand" ? chosen.OrderBy(i => hand.GetValueOrDefault($"i{i.Id}", int.MaxValue)).ToList() : newest).Take(SoloMost).Select(i => i.Card)] });
        if (latest.Count > 0) sections.Add(new Section("latest", "latest", "podcast", null) { Count = latest.Count, Cards = [.. latest.Select(i => i.Card)] });

        List<ShelfItem> all = [.. latest, .. chosen.Where(i => latest.All(l => l.Id != i.Id))];
        var since = shows.Select(s => s.Year).Concat(all.Select(i => i.Year)).Where(y => y != null).ToList();
        return new Shelf(c, sections)
        {
            Cover = await CoverAsync(c, user, shows, all, shows.Select(s => s.Cover).Concat(newest.Select(i => i.Cover)), ct), Banner = await BannerAsync(c, user, shows, all, ct),
            Counts = new Dictionary<string, int> { ["show"] = shows.Count, ["episode"] = shows.Sum(s => s.Count) + chosen.Count(i => shows.All(s => s.Id != i.SeriesId)) },
            From = since.Min(), To = since.Max(), Last = all.Max(i => i.PublishedAt), Done = all.Count(i => i.Finished), Total = shows.Count + chosen.Count, Next = Following(all, newest: true), Holds = Held(shows, chosen),
        };
    }

    // ------------------------------------------------------------ pictures to choose from

    public record Choice(string From, int Id, string Key, string Title, string Kind);
    /// <summary>The covers and the wide pictures of what is in it, for this person.</summary>
    public async Task<(List<Choice> Covers, List<Choice> Banners)> ChoicesAsync(Collection c, int user, CancellationToken ct)
    {
        var (series, loose) = await ContentAsync(c, user, ct);
        var parents = await host.SeriesAsync([.. loose.Select(i => i.SeriesId).Distinct().Except(series.Select(s => s.Id)).Take(200)], user, 0, ct);
        var covers = series.Where(s => s.Cover != null).Select(s => new Choice("series", s.Id, s.Cover!, s.Name, Name(s.Kind)))
            .Concat(series.Where(s => s.Items.Count > 1).SelectMany(s => s.Items.Take(30)).Concat(loose).Where(i => i.Cover != null).Select(i => new Choice("book", i.Id, i.Cover!, i.Title, Name(i.Kind)))).DistinctBy(x => x.Key).Take(400).ToList();
        return (covers, [.. series.Concat(parents).Where(s => (s.Backdrop ?? s.Banner) != null).Select(s => new Choice("series", s.Id, (s.Backdrop ?? s.Banner)!, s.Name, Name(s.Kind))).DistinctBy(x => x.Key)]);
    }

    // ------------------------------------------------------------ what both have

    /// <summary>What was begun last; else the first that is not finished.</summary>
    private static Next? Following(List<ShelfItem> all, bool newest = false)
    {
        var begun = all.Where(i => !i.Finished && i.Percent > 0).MaxBy(i => i.OpenedAt);
        var next = begun ?? (newest ? all.OrderByDescending(i => i.PublishedAt) : all.AsEnumerable()).FirstOrDefault(i => !i.Finished);
        return next == null ? null : new(next.Card, begun != null, next.Id, Name(next.Kind), next.Title);
    }

    private static List<int[]> Years(List<ShelfItem> all) => [.. all.Where(i => i.Year is > 0).GroupBy(i => i.Year!.Value).OrderBy(g => g.Key).Select(g => new[] { g.Key, g.Count() })];

    private static HashSet<string> Held(List<ShelfSeries> series, List<ShelfItem> items) =>
        [.. series.Select(s => $"s{s.Id}"), .. items.Select(i => $"i{i.Id}"), .. series.SelectMany(s => s.Items).Select(i => $"i{i.Id}"), .. items.Where(i => i.Alone).Select(i => $"s{i.SeriesId}")];

    /// <summary>The chosen picture, when this person may see where it comes from; else covers of what they do see.</summary>
    private async Task<Face> CoverAsync(Collection c, int user, List<ShelfSeries> series, List<ShelfItem> items, IEnumerable<string?> faces, CancellationToken ct)
    {
        if (c.Cover is { From: "own", V: { } v } && store.PictureFile(c.Id, "cover") != null) return new(Url: Address(c, "cover", v));
        if (c.Cover is { Id: { } id } p)
        {
            var key = p.From == "series" ? (series.FirstOrDefault(s => s.Id == id) ?? (await host.SeriesAsync([id], user, 0, ct)).FirstOrDefault())?.Cover
                : (items.FirstOrDefault(i => i.Id == id) ?? (await host.ItemsAsync([id], user, ct)).FirstOrDefault())?.Cover;
            if (key != null) return new(key);
        }
        // The one that was given to the folder in Athenaeum.
        if (c.Folders.Select(f => folders.Group(f.Id)?.Cover).FirstOrDefault(k => k != null) is { } own) return new(own);
        return new(Keys: [.. faces.OfType<string>().Distinct().Take(5)]);
    }

    private async Task<Face?> BannerAsync(Collection c, int user, List<ShelfSeries> series, List<ShelfItem> items, CancellationToken ct)
    {
        if (c.Banner is { From: "own", V: { } v } && store.PictureFile(c.Id, "banner") != null) return new(Url: Address(c, "banner", v));
        static string? Wide(ShelfSeries s) => s.Backdrop ?? s.Banner;
        if (c.Banner is { Id: { } id } p)
        {
            var of = p.From == "series" ? id : items.FirstOrDefault(i => i.Id == id)?.SeriesId ?? id;
            if ((series.FirstOrDefault(s => s.Id == of) ?? (await host.SeriesAsync([of], user, 0, ct)).FirstOrDefault()) is { } s && Wide(s) is { } key) return new(key, Tall: s.Poster);
        }
        if (c.Folders.Select(f => folders.Group(f.Id)?.Backdrop).FirstOrDefault(k => k != null) is { } own) return new(own);
        // The best rated one that has a wide picture; those of books picked one by one as well.
        var best = series.Where(s => Wide(s) != null).MaxBy(s => s.Rating ?? 0);
        if (best == null && items.Select(i => i.SeriesId).Distinct().Except(series.Select(s => s.Id)).Take(40).ToList() is { Count: > 0 } more)
            best = (await host.SeriesAsync(more, user, 0, ct)).Where(s => Wide(s) != null).MaxBy(s => s.Rating ?? 0);
        return best == null ? null : new(Wide(best), Tall: best.Poster);
    }
    private static string Address(Collection c, string which, string v) => $"{CollectionsPlugin.Prefix}/{c.Id}/pictures/{which}?v={v}";

    /// <summary>Small letters without accents, for sorting and comparing.</summary>
    public static string Fold(string s)
    {
        var b = new StringBuilder(s.Length);
        foreach (var ch in s.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) b.Append(char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : ' ');
        return string.Join(' ', b.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    // ------------------------------------------------------------ what moved

    private readonly ConcurrentDictionary<string, DateTime> _mended = new();

    /// <summary>
    /// A series that got another number (its books went to the page of their saga) and a book whose file was replaced are found again. What is not found
    /// stays in the list, unseen: its disk may be back tomorrow.
    /// </summary>
    private async Task<Collection> MendAsync(Collection c, CancellationToken ct)
    {
        if (c.Members.Count == 0 || (_mended.TryGetValue(c.Id, out var when) && DateTime.UtcNow - when < TimeSpan.FromMinutes(2))) return c;
        _mended[c.Id] = DateTime.UtcNow;
        var places = await host.PlacesAsync([.. c.Members.SelectMany(m => m.Type == "series" ? m.Books ?? [] : [m.Id]).Distinct()], ct);
        var changed = new Dictionary<string, Member>();
        foreach (var m in c.Members)
        {
            if (m.Type == "series")
            {
                var now = (m.Books ?? []).Where(places.ContainsKey).GroupBy(b => places[b]).OrderByDescending(g => g.Key == m.Id).ThenByDescending(g => g.Count()).FirstOrDefault()?.Key;
                if (now is { } to && to != m.Id) changed[m.Key] = m with { Id = to };
            }
            else if (!places.ContainsKey(m.Id) && m.Title != null && await library.FindBookAsync(m.Title, m.Author, m.Kind, null, ct) is { } same) changed[m.Key] = m with { Id = same.Id };
        }
        if (changed.Count == 0) return c;
        return await store.UpdateAsync(c.Id, x => x with { Members = [.. x.Members.Select(m => changed.GetValueOrDefault(m.Key, m)).DistinctBy(m => m.Key)] }, touch: false) ?? c;
    }

    // ------------------------------------------------------------ kept for a moment, for the home page and the lists

    private readonly ConcurrentDictionary<(string, int), (DateTime Until, Collection Of, Shelf Shelf)> _kept = new();

    public async Task<Shelf> GlanceAsync(Collection c, int user, CancellationToken ct)
    {
        if (_kept.TryGetValue((c.Id, user), out var k) && k.Until > DateTime.UtcNow && ReferenceEquals(k.Of, c)) return k.Shelf;
        var shelf = await LayAsync(c, user, ct);
        if (_kept.Count > 4000) _kept.Clear();
        _kept[(c.Id, user)] = (DateTime.UtcNow.AddSeconds(45), store.Get(c.Id) ?? c, shelf);
        return shelf;
    }
    public void Forget() => _kept.Clear();
}
