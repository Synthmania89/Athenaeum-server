using Athenaeum.Plugins;
using AthenaeumServer.Api;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Plugins;

/// <summary>The libraries as one person sees them, for the shelves of plugins (<see cref="IShelfHost"/>).</summary>
public class ShelfHost(IDbContextFactory<AppDb> dbf, UserService users) : IShelfHost
{
    public bool SeesAdult(int userId) => users.SeesAdult(userId);

    public async Task<IReadOnlyList<ShelfSeries>> SeriesAsync(IReadOnlyCollection<int> ids, int userId, int episodes, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        await using var db = await dbf.CreateDbContextAsync(ct);
        var allowed = users.AllowedLibraryIds(userId);
        var found = await db.Series.AsNoTracking().Include(s => s.Library).Where(s => ids.Contains(s.Id) && allowed.Contains(s.LibraryId)).For(users.SeesAdult(userId)).ToDictionaryAsync(s => s.Id, ct);
        var list = ids.Distinct().Where(found.ContainsKey).Select(id => found[id]).ToList();
        if (list.Count == 0) return [];

        var books = list.Where(s => s.Library!.Kind != LibraryKind.Podcast).Select(s => s.Id).ToList();
        var items = (await db.Items.AsNoTracking().Where(i => books.Contains(i.SeriesId)).OrderBy(i => i.SortKey).ToListAsync(ct)).GroupBy(i => i.SeriesId).ToDictionary(g => g.Key, g => g.ToList());
        // A show may have thousands of episodes.
        foreach (var show in list.Where(s => s.Library!.Kind == LibraryKind.Podcast))
            items[show.Id] = episodes <= 0 ? [] : await db.Items.AsNoTracking().Where(i => i.SeriesId == show.Id).OrderByDescending(i => i.PublishedAt).ThenBy(i => i.SortKey).Take(episodes).ToListAsync(ct);

        var wanted = items.Values.SelectMany(l => l).Select(i => i.Id).ToList();
        var progress = await Progress(db, userId, wanted, ct);
        var cards = (await BrowseEndpoints.Cards(db, userId, list, ct)).ToDictionary(c => c.Id);
        var families = list.Where(s => s.FamilyId != null).Select(s => s.FamilyId!.Value).Distinct().ToList();
        var kin = (families.Count == 0 ? [] : await db.Series.AsNoTracking().Where(s => s.FamilyId != null && families.Contains(s.FamilyId.Value) && allowed.Contains(s.LibraryId)).For(users.SeesAdult(userId)).Select(s => new { s.Id, F = s.FamilyId!.Value }).ToListAsync(ct)).ToLookup(x => x.F, x => x.Id);
        return list.Select(s => new ShelfSeries(s.Id, s.LibraryId, (MediaKind)(int)s.Library!.Kind, s.Name)
        {
            Authors = s.Authors ?? s.Artists, Summary = s.Summary, Genres = s.Genres, Year = s.Year, Rating = s.Rating, Adult = s.Adult == true || s.Library.Adult, Cover = s.CoverKey,
            Backdrop = s.BackdropSource?.StartsWith("glass") == true ? null : s.BackdropKey, Banner = s.BannerKey, Poster = s.PosterKey, Count = s.ItemCount, AddedAt = s.AddedAt, Card = cards[s.Id], Language = Metadata.Languages.Two(s.Language), Kin = s.FamilyId is { } f ? [.. kin[f].Where(x => x != s.Id)] : [],
            Items = items.GetValueOrDefault(s.Id, []).Select(i => Shelf(i, s, progress.GetValueOrDefault(i.Id))).ToList(),
        }).ToList();
    }

    public async Task<IReadOnlyList<ShelfItem>> ItemsAsync(IReadOnlyCollection<int> ids, int userId, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        await using var db = await dbf.CreateDbContextAsync(ct);
        var allowed = users.AllowedLibraryIds(userId);
        var found = await db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library).Where(i => ids.Contains(i.Id) && allowed.Contains(i.LibraryId)).For(users.SeesAdult(userId)).ToDictionaryAsync(i => i.Id, ct);
        var progress = await Progress(db, userId, found.Keys, ct);
        return ids.Distinct().Where(found.ContainsKey).Select(id => Shelf(found[id], found[id].Series!, progress.GetValueOrDefault(id))).ToList();
    }

    public async Task<IReadOnlyDictionary<int, int>> PlacesAsync(IReadOnlyCollection<int> items, CancellationToken ct)
    {
        if (items.Count == 0) return new Dictionary<int, int>();
        await using var db = await dbf.CreateDbContextAsync(ct);
        return await db.Items.AsNoTracking().Where(i => items.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.SeriesId, ct);
    }

    private record Row(int Id, int SeriesId, string? Title, string? Saga, string? People, string? Genres, int? Year);

    public async Task<IReadOnlyList<int>> FilterAsync(string query, int userId, int most, CancellationToken ct)
    {
        var f = new Api.Filter(); var said = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(query);
        foreach (var p in typeof(Api.Filter).GetProperties())
            if (said.TryGetValue(char.ToLowerInvariant(p.Name[0]) + p.Name[1..], out var v) && v.ToString() is { Length: > 0 and <= 1000 } text)
                p.SetValue(f, p.PropertyType == typeof(string) ? text : p.PropertyType == typeof(bool?) ? text == "true" : p.PropertyType == typeof(int?) ? int.TryParse(text, out var n) ? n : null : double.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null);
        await using var db = await dbf.CreateDbContextAsync(ct);
        return await Api.Finder.Apply(Api.Finder.Within(db, users, userId, f.Lib), f, db, userId).OrderByDescending(s => s.AddedAt).Select(s => s.Id).Take(Math.Clamp(most, 1, 5000)).ToListAsync(ct);
    }

    public async Task<ShelfMatches> FindAsync(ShelfQuery query, int userId, CancellationToken ct)
    {
        if (query.Empty) return new([], []);
        await using var db = await dbf.CreateDbContextAsync(ct);
        var libs = users.AllowedLibraryIds(userId).Where(id => query.Libraries.Count == 0 || query.Libraries.Contains(id)).ToHashSet();
        if (query.Kinds.Count > 0) { var kinds = query.Kinds.Select(k => (int)k).ToHashSet(); libs.IntersectWith(users.Libraries().Where(l => kinds.Contains((int)l.Kind)).Select(l => l.Id)); }
        if (libs.Count == 0) return new([], []);

        var words = Phrases(query.Words); var people = Phrases(query.People); var genres = Phrases(query.Genres);
        var adult = users.SeesAdult(userId);
        // The base takes away most of them; accents, and where the words stand, are looked at here.
        var pool = db.Items.AsNoTracking().Where(i => libs.Contains(i.LibraryId)).For(adult);
        foreach (var some in new[] { words, people })
            if (some.Count > 0) pool = pool.Where(Any(some.Select(p => p.OrderByDescending(w => w.Length).First()).Distinct().ToList()));
        if (query.From is { } from) pool = pool.Where(i => (i.Year ?? (i.PublishedAt != null ? i.PublishedAt.Value.Year : i.Series!.Year)) >= from);
        if (query.To is { } to) pool = pool.Where(i => (i.Year ?? (i.PublishedAt != null ? i.PublishedAt.Value.Year : i.Series!.Year)) <= to);
        var rows = await pool.OrderBy(i => i.SeriesId).ThenBy(i => i.SortKey).Take(60_000).Select(i => new Row(i.Id, i.SeriesId, i.Title ?? i.FileName, i.Saga, (i.Authors ?? "") + "," + (i.Artists ?? "") + "," + (i.Narrators ?? "") + "," + (i.Guests ?? ""), i.Genres, i.Year)).ToListAsync(ct);
        var ids = rows.Select(r => r.SeriesId).Distinct().ToList();
        var series = await db.Series.AsNoTracking().Where(s => libs.Contains(s.LibraryId)).For(adult).Where(s => ids.Contains(s.Id))
            .Select(s => new { s.Id, s.Name, s.OriginalName, People = (s.Authors ?? "") + "," + (s.Artists ?? "") + "," + (s.Narrators ?? ""), s.Genres, s.ItemCount }).ToDictionaryAsync(s => s.Id, ct);

        List<int> whole = [], single = [];
        foreach (var g in rows.GroupBy(r => r.SeriesId))
        {
            if (!series.TryGetValue(g.Key, out var s)) continue;
            bool named = Has(s.Name, words) || Has(s.OriginalName, words), by = Names(s.People, people), like = Names(s.Genres, genres);
            var agree = g.Where(r => (named || Has(r.Title, words) || Has(r.Saga, words)) && (by || Names(r.People, people)) && (like || Names(r.Genres, genres))).Select(r => r.Id).ToList();
            if (agree.Count == 0) continue;
            if (agree.Count >= s.ItemCount) whole.Add(s.Id); else single.AddRange(agree);
        }
        return new(whole, single);
    }

    /// <summary>One of these words, in what is searched of the book or of its series.</summary>
    private static System.Linq.Expressions.Expression<Func<Item, bool>> Any(List<string> words)
    {
        System.Linq.Expressions.Expression<Func<Item, bool>> one = i => false;
        var item = one.Parameters[0];
        System.Linq.Expressions.Expression? all = null;
        foreach (var w in words)
        {
            System.Linq.Expressions.Expression<Func<Item, bool>> has = i => i.SearchText.Contains(w) || i.Series!.SearchText.Contains(w);
            var body = new Swap(has.Parameters[0], item).Visit(has.Body);
            all = all == null ? body : System.Linq.Expressions.Expression.OrElse(all, body);
        }
        return System.Linq.Expressions.Expression.Lambda<Func<Item, bool>>(all!, item);
    }
    private class Swap(System.Linq.Expressions.ParameterExpression from, System.Linq.Expressions.ParameterExpression to) : System.Linq.Expressions.ExpressionVisitor
    {
        protected override System.Linq.Expressions.Expression VisitParameter(System.Linq.Expressions.ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }

    private static List<string[]> Phrases(IReadOnlyList<string> said) => said.Select(x => NameParser.Normalize(x).Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(x => x.Length > 0).ToList();
    /// <summary>One of the phrases is in the text: its words one after the other, the last one perhaps not to its end ("alien" in "Aliens").</summary>
    private static bool Has(string? text, List<string[]> phrases)
    {
        if (phrases.Count == 0) return true;
        var all = NameParser.Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return phrases.Any(p =>
        {
            for (var at = 0; at + p.Length <= all.Length; at++)
            {
                var n = 0;
                while (n < p.Length && (n == p.Length - 1 ? all[at + n].StartsWith(p[n]) : all[at + n] == p[n])) n++;
                if (n == p.Length) return true;
            }
            return false;
        });
    }

    /// <summary>One of them in a list with commas: "Stone King" is nobody when Ivy Stone and Ana King wrote it.</summary>
    private static bool Names(string? list, List<string[]> phrases) => phrases.Count == 0 || (list ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries).Any(n => Has(n, phrases));

    private static async Task<Dictionary<int, Progress>> Progress(AppDb db, int userId, IReadOnlyCollection<int> ids, CancellationToken ct) =>
        await db.Progress.AsNoTracking().Where(p => p.UserId == userId && ids.Contains(p.ItemId)).ToDictionaryAsync(p => p.ItemId, ct);

    private static ShelfItem Shelf(Item i, Series s, Progress? p)
    {
        var kind = s.Library!.Kind;
        i.Series ??= s;
        return new ShelfItem(i.Id, s.Id, i.LibraryId, (MediaKind)(int)kind, s.Name, i.Title ?? (s.ItemCount == 1 ? s.Name : i.NumberLabel != null || i.Number != null ? $"{s.Name} {i.NumberLabel ?? i.Number!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : Path.GetFileNameWithoutExtension(i.FileName)))
        {
            Authors = i.Authors ?? s.Authors ?? i.Artists ?? s.Artists, Year = i.Year ?? i.PublishedAt?.Year ?? s.Year, Saga = i.Saga, SagaNumber = i.SagaNumber, Cover = i.CoverKey ?? s.CoverKey, SeriesCover = s.CoverKey,
            Pages = i.PageCount, Duration = i.Duration, Adult = s.Adult == true || s.Library.Adult, Alone = s.ItemCount == 1, Number = i.Number, Special = i.IsSpecial, Language = Metadata.Languages.Two(i.Language), PublishedAt = i.PublishedAt, AddedAt = i.AddedAt,
            Percent = p == null ? 0 : p.Finished ? 1 : p.Percent, Finished = p?.Finished == true, OpenedAt = p?.UpdatedAt,
            Card = kind == LibraryKind.Podcast
                ? new { episode = new EpisodeDto(Map.Card(i, p), BrowseEndpoints.Beginning(i.Summary, 420), i.PublishedAt, i.Rating, Speakers(i, s)), show = new { s.Id, s.Name, kind, cover = s.CoverKey, blurhash = s.CoverBlurhash, s.Rating } }
                : new ContinueDto(Map.Card(i, p), s.Name, i.LibraryId, kind) { SeriesCover = s.CoverKey, Alone = s.ItemCount == 1, Authors = i.Authors ?? s.Authors ?? i.Artists ?? s.Artists },
        };
    }

    private static List<EpisodePersonDto> Speakers(Item i, Series s) => new[] { (Names: i.Authors ?? s.Authors, Role: "host"), (Names: i.Guests, Role: "guest") }
        .SelectMany(x => (x.Names ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(n => new EpisodePersonDto(null, n, x.Role, null, null))).DistinctBy(p => p.Name).ToList();
}
