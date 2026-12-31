using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Metadata;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Api;

/// <summary>A collection, an author, a studio: where a series or a book is.</summary>
public sealed record GroupLink(int Id, string Name, string Role, int? PersonId = null);

/// <summary>One card on a shelf: a series, a saga, a trilogy; or a book.</summary>
public sealed record ShelfCard(SeriesCardDto? Series = null, ContinueDto? Book = null)
{
    /// <summary>For a series: the covers of its first volumes.</summary>
    public List<string>? Hand { get; init; }
}

/// <summary>A part of a shelf: the trilogies of an author, then the series, then the books that stand alone. Total: how many there are, of which some are here.</summary>
public sealed record ShelfPart(string Key, List<ShelfCard> Cards, int Total);

/// <summary>Somebody or something with their shelf: an author, a studio, a collection, or a series with its volumes.</summary>
public sealed record ShelfBlock(string Key, string Type, int? Id, string? Name)
{
    public string? Portrait { get; init; }
    public string? Blurhash { get; init; }
    /// <summary>The picture behind the page while this one is looked at.</summary>
    public string? Backdrop { get; init; }
    public string? Cover { get; init; }
    /// <summary>"series", "saga" or "trilogy".</summary>
    public string? Form { get; init; }
    public string? Authors { get; init; }
    public GroupLink? Within { get; init; }
    public int Series { get; init; }
    public int Books { get; init; }
    public int Finished { get; init; }
    public int? From { get; init; }
    public int? To { get; init; }
    public int Rows { get; init; } = 1;
    public List<ShelfPart> Parts { get; init; } = [];
}

/// <summary>The library as shelves: by author, by artist, by studio, by series or by collection. The grid asks "/libraries/{id}/series", as before.</summary>
public static class ShelvesEndpoints
{
    private const int CardsMost = 40;

    /// <summary>A series, with only what is needed to put it on a shelf.</summary>
    internal sealed record Light(int Id, string Name, string SortName, string? Authors, string? Artists, string? Studios, int? GroupId, int ItemCount, bool Alone, string? Form, DateTime AddedAt, DateTime? Newest, int? Year, string? Cover, string? Blurhash, string? Backdrop, string SearchText);

    /// <summary>With one card for a series that is here in several languages.</summary>
    internal static Task<IQueryable<Series>> OneEach(AppDb db, UserService users, int uid, IQueryable<Series> some, CancellationToken ct) => Families.OneEachAsync(db, users, uid, some, ct);
    internal static IQueryable<Series> Visible(AppDb db, UserService users, int uid, int library) => db.Series.AsNoTracking().Where(s => s.LibraryId == library).For(users.SeesAdult(uid));

    internal static Task<List<Light>> LightAsync(IQueryable<Series> some, CancellationToken ct) => some.Select(s => new Light(s.Id, s.Name, s.SortName, s.Authors, s.Artists, s.Studios, s.GroupId, s.ItemCount, s.Alone, s.Form, s.AddedAt, s.Items.Max(i => (DateTime?)i.AddedAt), s.Year, s.CoverKey, s.CoverBlurhash,
        s.BackdropSource != null && s.BackdropSource.StartsWith("glass") ? null : s.BackdropKey, s.SearchText)).ToListAsync(ct);

    public static void MapShelves(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/libraries/{id:int}/shelves", async (int id, HttpContext ctx, UserService users, AppDb db, CancellationToken ct, string? by = null, string sort = "name", string? q = null, string? letter = null, int offset = 0, int limit = 12) =>
        {
            var uid = ctx.User.UserId();
            if (!users.AllowedLibraryIds(uid).Contains(id) || users.Libraries().FirstOrDefault(l => l.Id == id) is not { } lib) return Results.NotFound();
            return Results.Ok(await PageAsync(db, users, uid, lib, LibraryView.Of(lib), new(by, sort, q, letter, offset, limit), ct));
        });
        // Before it is kept: the shelves as they would be with these choices. "key" asks for those of one author.
        app.MapGroup("/api/admin").RequireAuthorization("admin").MapPost("/libraries/{id:int}/view/try", async (int id, LibraryView input, HttpContext ctx, UserService users, AppDb db, CancellationToken ct, string? key = null, string? by = null) =>
            users.Libraries().FirstOrDefault(l => l.Id == id) is { } lib
                ? Results.Ok(await PageAsync(db, users, ctx.User.UserId(), lib, LibraryView.Of(new Library { Kind = lib.Kind, View = input.Text(lib.Kind) }), new(by ?? input.By, "name", null, null, 0, 3) { Key = key }, ct))
                : Results.NotFound());

        // The page of somebody: their shelves in each library, with the series they had a hand in even when they are not the first on the cover.
        api.MapGet("/people/{id:int}/shelves", async (int id, HttpContext ctx, UserService users, AppDb db, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            if (await db.People.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct) is not { } who) return Results.NotFound();
            var allowed = users.AllowedLibraryIds(uid); var shown = new List<object>();
            foreach (var lib in users.Libraries().Where(l => allowed.Contains(l.Id) && l.Kind != LibraryKind.Podcast))
            {
                var here = await db.Credits.AsNoTracking().Where(c => c.PersonId == id && (c.Role == CreditRole.Author || c.Role == CreditRole.Artist || c.Role == CreditRole.Studio)).Join(db.Series.Where(s => s.LibraryId == lib.Id), c => c.SeriesId, s => s.Id, (c, s) => new { c.SeriesId, c.Role }).ToListAsync(ct);
                if (here.Count == 0) continue;
                var ids = here.Select(c => c.SeriesId).Distinct().ToList();
                var groups = await db.Groups.AsNoTracking().Where(g => g.LibraryId == lib.Id).ToDictionaryAsync(g => g.Id, ct);
                var some = await LightAsync(await OneEach(db, users, uid, Visible(db, users, uid, lib.Id).Where(s => ids.Contains(s.Id)), ct), ct);
                if (some.Count == 0) continue;
                // What they mostly are here: a mangaka writes and draws, and has one set of shelves.
                var by = here.GroupBy(c => c.Role).OrderByDescending(g => g.Select(c => c.SeriesId).Distinct().Count()).ThenBy(g => g.Key).First().Key.ToString().ToLowerInvariant();
                if ((await FillAsync(db, users, uid, lib, LibraryView.Of(lib), [new(who.Key, by, id, who.Name, who.SortName, some)], groups, ct, most: 200)).FirstOrDefault() is { } block)
                    shown.Add(new { library = lib.Id, lib.Name, lib.Kind, lib.Category, block });
            }
            return Results.Ok(shown);
        });

        // The page of a collection, or of the folder of an author: its series with their volumes, and the books that stand alone in it.
        api.MapGet("/groups/{id:int}", async (int id, HttpContext ctx, UserService users, AppDb db, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            if (await db.Groups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == id, ct) is not { } g || !users.AllowedLibraryIds(uid).Contains(g.LibraryId) || users.Libraries().FirstOrDefault(l => l.Id == g.LibraryId) is not { } lib) return Results.NotFound();
            var groups = await db.Groups.AsNoTracking().Where(x => x.LibraryId == g.LibraryId).ToDictionaryAsync(x => x.Id, ct);
            var mine = groups.Values.Where(x => Chain(x.Id, groups).Any(y => y.Id == id)).Select(x => x.Id).ToList();
            var some = await LightAsync(await OneEach(db, users, uid, Visible(db, users, uid, g.LibraryId).Where(s => s.GroupId != null && mine.Contains(s.GroupId.Value)), ct), ct);
            if (some.Count == 0) return Results.NotFound();
            var view = LibraryView.Of(lib); var (parts, rows) = view.For(g.PersonKey ?? $"g{id}");
            // One block for each series, in the order of the shelves; then what stands alone.
            var order = parts.Select((p, n) => (p.Key, n)).ToDictionary(p => p.Key, p => p.n);
            var blocks = some.Where(s => !s.Alone).Select(s => Of(s, groups)).OrderBy(b => order.GetValueOrDefault(b.Form!, 9)).ThenBy(b => b.All[0].Year ?? int.MaxValue).ThenBy(b => b.Sort, StringComparer.Ordinal).ToList();
            if (some.Where(s => s.Alone).ToList() is { Count: > 0 } alone) blocks.Add(new("alone", "alone", null, null, "", [.. alone.OrderBy(s => s.Year ?? int.MaxValue).ThenBy(s => s.SortName, StringComparer.Ordinal)]));
            var own = view with { Parts = parts, Rows = rows, Makers = [] };
            var filled = await FillAsync(db, users, uid, lib, own, blocks, groups, ct, most: 200);
            // All of them at a glance: each series as one card, with its first volumes behind it.
            var shelf = (await FillAsync(db, users, uid, lib, own, [new($"g{id}", "collection", id, g.Name, g.SortName, some)], groups, ct, most: 200)).FirstOrDefault();
            var seriesIds = some.Select(s => s.Id).ToList();
            var items = await db.Items.AsNoTracking().Where(i => seriesIds.Contains(i.SeriesId)).Select(i => new { i.Id, i.Year, i.Duration, i.PageCount }).ToListAsync(ct);
            var next = await db.Progress.AsNoTracking().Where(p => p.UserId == uid && seriesIds.Contains(p.SeriesId) && !p.Finished && p.Percent > 0).OrderByDescending(p => p.UpdatedAt).Select(p => (int?)p.ItemId).FirstOrDefaultAsync(ct);
            var link = (await LinksAsync(db, [id], groups, ct))[id];
            // Who made what is in it: those who made most of it first.
            var makers = (await db.Credits.AsNoTracking().Where(c => seriesIds.Contains(c.SeriesId)).Join(db.People, c => c.PersonId, p => p.Id, (c, p) => new { c.Role, p.Id, p.Name, p.PortraitKey, p.PortraitBlurhash, p.CheckedAt }).ToListAsync(ct))
                .GroupBy(c => (c.Role, c.Id)).OrderBy(x => x.Key.Role).ThenByDescending(x => x.Count()).ThenBy(x => x.First().Name, StringComparer.OrdinalIgnoreCase).Take(30)
                .Select(x => new Metadata.CreditedDto(x.Key.Id, x.First().Name, x.Key.Role.ToString().ToLowerInvariant(), x.First().PortraitKey, x.First().PortraitBlurhash, x.First().CheckedAt != null)).ToList();
            // The widest picture of what is in it, the best rated first.
            var wide = await db.Series.AsNoTracking().Where(s => seriesIds.Contains(s.Id) && s.BackdropKey != null && (s.BackdropSource == null || !s.BackdropSource.StartsWith("glass"))).OrderByDescending(s => s.Rating).Select(s => new { s.BackdropKey, s.PosterKey }).FirstOrDefaultAsync(ct);
            return Results.Ok(new
            {
                g.Id, g.Name, role = link.Role, link.PersonId, g.Summary, g.LibraryId, libraryName = lib.Name, lib.Kind, lib.Category, cover = g.CoverKey, backdrop = g.BackdropKey ?? wide?.BackdropKey, poster = g.BackdropKey == null ? wide?.PosterKey : null,
                hand = some.Where(s => s.Cover != null).OrderBy(s => s.Alone).ThenByDescending(s => s.ItemCount).Select(s => s.Cover).Distinct().Take(4).ToList(),
                within = g.ParentId is { } up && groups.ContainsKey(up) ? (await LinksAsync(db, [up], groups, ct))[up] : null,
                series = some.Count(s => !s.Alone), books = items.Count, from = items.Min(i => i.Year), to = items.Max(i => i.Year), duration = items.Sum(i => i.Duration), pages = items.Sum(i => (long)i.PageCount),
                finished = await db.Progress.CountAsync(p => p.UserId == uid && seriesIds.Contains(p.SeriesId) && p.Finished, ct), nextItemId = next, rows, blocks = filled, shelf, people = makers,
                folder = ctx.User.IsAdmin() ? g.FolderPath : null, lockedFields = ctx.User.IsAdmin() ? g.LockedFields : null,
            });
        });
    }

    // ------------------------------------------------------------------ who has what

    internal sealed record Block(string Key, string Type, int? Id, string? Name, string Sort, List<Light> All) { public string? Form { get; init; } public string? Portrait { get; init; } }

    private sealed record Asked(string? By, string Sort, string? Q, string? Letter, int Offset, int Limit) { public string? Key { get; init; } }

    private static async Task<object> PageAsync(AppDb db, UserService users, int uid, Library lib, LibraryView view, Asked x, CancellationToken ct)
    {
        var by = x.By != null && LibraryView.Ways.Contains(x.By) ? x.By : view.By;
        var all = await LightAsync(await OneEach(db, users, uid, Visible(db, users, uid, lib.Id), ct), ct);
        var groups = await db.Groups.AsNoTracking().Where(g => g.LibraryId == lib.Id).ToDictionaryAsync(g => g.Id, ct);
        var reversed = lib.Kind is LibraryKind.Book or LibraryKind.Audiobook;
        var words = NameParser.Normalize(x.Q ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var shown = words.Length == 0 ? all : all.Where(s => words.All(w => s.SearchText.Contains(w) || s.SortName.Contains(w))).ToList();

        var blocks = by switch
        {
            "series" => BySeries(shown, groups),
            "collection" => ByCollection(shown, groups),
            _ => ByMaker(shown, groups, by, reversed),
        };
        if (x.Letter is { Length: 1 } letter) { var l = char.ToLowerInvariant(letter[0]); blocks = blocks.Where(b => b.Name != null && (l == '#' ? b.Sort.Length == 0 || !char.IsAsciiLetter(b.Sort[0]) : b.Sort.StartsWith(l))).ToList(); }
        if (x.Key != null) blocks = blocks.Where(b => b.Key == x.Key).ToList();
        blocks = Sorted(blocks, x.Sort);
        var (limit, offset) = (Math.Clamp(x.Limit, 1, 60), Math.Max(0, x.Offset));
        var page = await FillAsync(db, users, uid, lib, view, blocks.Skip(offset).Take(limit).ToList(), groups, ct);
        return new
        {
            by, view.Mode, view.Sort, view.Rows, view.Backdrop, total = blocks.Count, blocks = page,
            ways = Ways(all, groups, lib.Kind), kinds = blocks.Where(b => b.Type is not ("alone" or "unknown")).GroupBy(b => b.Type).ToDictionary(g => g.Key, g => g.Count()),
            top = offset == 0 && words.Length == 0 && string.IsNullOrEmpty(x.Letter) && x.Key == null ? await TopAsync(db, users, uid, lib, view, ct) : null,
        };
    }

    private static Block Of(Light s, Dictionary<int, Group> groups) => new($"s{s.Id}", "series", s.Id, s.Name, s.SortName, [s]) { Form = Forms.Of(s.Form, s.Name) };

    /// <summary>A group and those it is in, from the nearest.</summary>
    internal static IEnumerable<Group> Chain(int? id, Dictionary<int, Group> groups)
    {
        for (var n = 0; id is { } i && n < 12 && groups.TryGetValue(i, out var g); id = g.ParentId, n++) yield return g;
    }

    private static List<Block> BySeries(List<Light> all, Dictionary<int, Group> groups)
    {
        var blocks = all.Where(s => !s.Alone).Select(s => Of(s, groups)).ToList();
        if (all.Where(s => s.Alone).OrderBy(s => s.SortName, StringComparer.Ordinal).ToList() is { Count: > 0 } alone) blocks.Add(new("alone", "alone", null, null, "", alone));
        return blocks;
    }

    private static List<Block> ByCollection(List<Light> all, Dictionary<int, Group> groups)
    {
        // The largest one: a collection inside another is on the page of that one.
        var of = all.Select(s => (S: s, G: Chain(s.GroupId, groups).LastOrDefault(g => g.Role == FolderRole.Collection))).ToList();
        var blocks = of.Where(x => x.G != null).GroupBy(x => x.G!.Id).Select(g => new Block($"g{g.Key}", "collection", g.Key, groups[g.Key].Name, groups[g.Key].SortName, [.. g.Select(x => x.S)])).ToList();
        blocks.AddRange(BySeries([.. of.Where(x => x.G == null).Select(x => x.S)], groups));
        return blocks;
    }

    private static List<Block> ByMaker(List<Light> all, Dictionary<int, Group> groups, string by, bool reversed)
    {
        var role = by switch { "studio" => FolderRole.Studio, "artist" => FolderRole.Artist, _ => FolderRole.Author };
        (string Key, string Name)? Maker(Light s)
        {
            // The folder of an author says whose book it is; else the first name on it.
            if (Chain(s.GroupId, groups).FirstOrDefault(g => g.Role == role) is { PersonKey: { Length: > 0 } key } g) return (key, g.Name);
            var said = by switch { "studio" => s.Studios, "artist" => s.Artists, _ => s.Authors ?? s.Artists };
            return Names.Split(said, reversed && by == "author").FirstOrDefault() is { } first ? (Names.KeyOf(first), first) : null;
        }
        return all.Select(s => (S: s, M: Maker(s))).GroupBy(x => x.M?.Key).Select(g =>
        {
            if (g.Key == null) return new Block("unknown", "unknown", null, null, "", [.. g.Select(x => x.S)]);
            var name = g.GroupBy(x => x.M!.Value.Name).OrderByDescending(n => n.Count()).ThenByDescending(n => n.Key.Length).First().Key;
            return new Block(g.Key, by, null, name, by == "studio" ? NameParser.SortName(name) : Names.SortOf(name), [.. g.Select(x => x.S)]);
        }).ToList();
    }

    private static List<Block> Sorted(List<Block> blocks, string sort) => [.. (sort switch
    {
        "added" => blocks.OrderBy(b => b.Name == null).ThenByDescending(b => b.All.Max(s => s.Newest ?? s.AddedAt)),
        "count" => blocks.OrderBy(b => b.Name == null).ThenByDescending(b => b.All.Sum(s => s.ItemCount)),
        "year" => blocks.OrderBy(b => b.Name == null).ThenByDescending(b => b.All.Max(s => s.Year) ?? 0),
        _ => blocks.OrderBy(b => b.Name == null).ThenBy(b => b.Type == "collection" ? 0 : 1),
    }).ThenBy(b => b.Sort, StringComparer.Ordinal)];

    /// <summary>The ways to look at this library that show something: no studio, no button for it.</summary>
    private static List<string> Ways(List<Light> all, Dictionary<int, Group> groups, LibraryKind kind) =>
        kind == LibraryKind.Podcast ? [] : [.. new[]
        {
            ("author", all.Any(s => s.Authors != null || s.Artists != null) || groups.Values.Any(g => g.Role == FolderRole.Author)),
            ("artist", kind is LibraryKind.Comic or LibraryKind.Manga && (all.Any(s => s.Artists != null) || groups.Values.Any(g => g.Role == FolderRole.Artist))),
            ("studio", all.Any(s => s.Studios != null) || groups.Values.Any(g => g.Role == FolderRole.Studio)),
            ("series", true),
            ("collection", groups.Values.Any(g => g.Role == FolderRole.Collection)),
        }.Where(w => w.Item2).Select(w => w.Item1)];

    // ------------------------------------------------------------------ the cards

    internal static async Task<Dictionary<int, GroupLink>> LinksAsync(AppDb db, IEnumerable<int> ids, Dictionary<int, Group> groups, CancellationToken ct)
    {
        var some = ids.Distinct().Select(groups.GetValueOrDefault).OfType<Group>().ToList(); var keys = some.Select(g => g.PersonKey).OfType<string>().Distinct().ToList();
        var people = keys.Count == 0 ? [] : await db.People.AsNoTracking().Where(p => keys.Contains(p.Key)).ToDictionaryAsync(p => p.Key, p => p.Id, ct);
        return some.ToDictionary(g => g.Id, g => new GroupLink(g.Id, g.Name, g.Role.ToString().ToLowerInvariant(), g.PersonKey != null && people.TryGetValue(g.PersonKey, out var p) ? p : null));
    }

    /// <summary>What is on the shelves of these blocks, in four questions to the table however many there are.</summary>
    internal static async Task<List<ShelfBlock>> FillAsync(AppDb db, UserService users, int uid, Library lib, LibraryView view, List<Block> blocks, Dictionary<int, Group> groups, CancellationToken ct, int most = CardsMost)
    {
        if (blocks.Count == 0) return [];
        var recent = DateTime.UtcNow.AddDays(-45);
        var laid = blocks.Select(b =>
        {
            // The volumes of a series, or the books that stand alone.
            if (b.Type is "series" or "alone") return (B: b, view.Rows, Parts: new List<(string Key, List<Light> List)> { (b.Type == "series" ? "books" : "alone", b.All) });
            var (order, rows) = view.For(b.Key); var left = b.All.OrderBy(s => s.SortName, StringComparer.Ordinal).ToList(); var parts = new List<(string Key, List<Light> List)>();
            // What came in lately is on one shelf and not on two.
            var news = order.Any(p => p is { Key: "added", On: true }) ? left.Where(s => (s.Newest ?? s.AddedAt) > recent).OrderByDescending(s => s.Newest ?? s.AddedAt).ToList() : [];
            if (news.Count == left.Count) news = [];
            left = [.. left.Except(news)];
            foreach (var p in order.Where(p => p.On))
                if ((p.Key switch { "added" => news, "alone" => left.Where(s => s.Alone), var form => left.Where(s => !s.Alone && Forms.Of(s.Form, s.Name) == form) }).ToList() is { Count: > 0 } some) parts.Add((p.Key, some));
            return (B: b, rows, Parts: parts);
        }).ToList();

        // The books: the volumes of each series that has a shelf of its own, and the ones that stand alone.
        var open = laid.Where(x => x.B.Type == "series").Select(x => x.B.Id!.Value).ToList();
        var single = laid.SelectMany(x => x.Parts.SelectMany(p => p.List.Take(most))).Where(s => s.Alone).Select(s => s.Id).ToList();
        var wanted = open.Concat(single).Distinct().ToList();
        var items = (await db.Items.AsNoTracking().Include(i => i.Series).Where(i => wanted.Contains(i.SeriesId)).OrderBy(i => i.SortKey).ToListAsync(ct)).GroupBy(i => i.SeriesId).ToDictionary(g => g.Key, g => g.ToList());
        var ids = items.Values.SelectMany(l => l).Select(i => i.Id).ToList();
        var progress = new Dictionary<int, Progress>();
        foreach (var some in ids.Chunk(800)) foreach (var p in await db.Progress.AsNoTracking().Where(p => p.UserId == uid && some.Contains(p.ItemId)).ToListAsync(ct)) progress[p.ItemId] = p;
        ShelfCard Book(Item i) => new(Book: new(Map.Card(i, progress.GetValueOrDefault(i.Id)), i.Series!.Name, lib.Id, lib.Kind) { SeriesCover = i.Series.CoverKey, Alone = i.Series.ItemCount == 1, Authors = i.Authors ?? i.Series.Authors ?? i.Artists ?? i.Series.Artists });

        // The series, as cards with their first volumes.
        var closed = laid.Where(x => x.B.Type != "series").SelectMany(x => x.Parts.SelectMany(p => p.List.Take(most))).Where(s => !s.Alone).Select(s => s.Id).Distinct().ToList();
        var rows = await db.Series.AsNoTracking().Include(s => s.Library).Where(s => closed.Contains(s.Id)).ToListAsync(ct);
        var cards = (await BrowseEndpoints.Cards(db, uid, rows, ct)).ToDictionary(c => c.Id);
        var hands = (await db.Items.AsNoTracking().Where(i => closed.Contains(i.SeriesId) && i.CoverKey != null && i.SortKey < 4).Select(i => new { i.SeriesId, i.SortKey, i.CoverKey }).ToListAsync(ct)).GroupBy(i => i.SeriesId).ToDictionary(g => g.Key, g => g.OrderBy(i => i.SortKey).Select(i => i.CoverKey!).Distinct().Take(3).ToList());

        // The faces of the authors, and where a series is.
        var keys = blocks.Where(b => b.Type is "author" or "artist" or "studio").Select(b => b.Key).ToList();
        var people = keys.Count == 0 ? [] : await db.People.AsNoTracking().Where(p => keys.Contains(p.Key)).ToDictionaryAsync(p => p.Key, ct);
        var links = await LinksAsync(db, blocks.Where(b => b.Type == "series").Select(b => b.All[0].GroupId).OfType<int>(), groups, ct);
        var mine = blocks.SelectMany(b => b.All.Select(s => s.Id)).Distinct().ToList(); var done = new Dictionary<int, int>();
        foreach (var some in mine.Chunk(800)) foreach (var x in await db.Progress.AsNoTracking().Where(p => p.UserId == uid && p.Finished && some.Contains(p.SeriesId)).GroupBy(p => p.SeriesId).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct)) done[x.Key] = x.N;

        return laid.Where(x => x.Parts.Count > 0).Select(x =>
        {
            var (b, n, parts) = x; var p = people.GetValueOrDefault(b.Key); var g = b.Type == "collection" ? groups.GetValueOrDefault(b.Id ?? 0) : null;
            var lead = b.All.OrderByDescending(s => s.Backdrop != null).ThenByDescending(s => s.ItemCount).First();
            return new ShelfBlock(b.Key, b.Type, p?.Id ?? b.Id, p?.Name ?? b.Name)
            {
                Portrait = p?.PortraitKey, Blurhash = p?.PortraitBlurhash, Cover = g?.CoverKey ?? lead.Cover, Backdrop = g?.BackdropKey ?? lead.Backdrop, Form = b.Form, Authors = b.Type == "series" ? b.All[0].Authors ?? b.All[0].Artists : null,
                Within = b.Type == "series" && b.All[0].GroupId is { } at ? links.GetValueOrDefault(at) : null, Series = b.All.Count(s => !s.Alone), Books = b.All.Sum(s => s.ItemCount), Finished = b.All.Sum(s => done.GetValueOrDefault(s.Id)),
                From = b.All.Min(s => s.Year), To = b.All.Max(s => s.Year), Rows = n,
                Parts = [.. parts.Select(part => part.Key == "books"
                    ? new ShelfPart("books", [.. items.GetValueOrDefault(b.Id!.Value, []).Take(most).Select(Book)], items.GetValueOrDefault(b.Id!.Value, []).Count)
                    : new ShelfPart(part.Key, [.. part.List.Take(most).Select(s => s.Alone ? items.GetValueOrDefault(s.Id) is [var only, ..] ? Book(only) : null : cards.GetValueOrDefault(s.Id) is { } c ? new ShelfCard(Series: c) { Hand = hands.GetValueOrDefault(s.Id) } : null).OfType<ShelfCard>()], part.List.Count))],
            };
        }).ToList();
    }

    /// <summary>What is at the top of a library: what was begun, what came in, what came out.</summary>
    private static async Task<List<ShelfPart>> TopAsync(AppDb db, UserService users, int uid, Library lib, LibraryView view, CancellationToken ct)
    {
        var parts = new List<ShelfPart>(); var shelf = await OneEach(db, users, uid, Visible(db, users, uid, lib.Id), ct);
        foreach (var p in view.Top.Where(p => p.On))
        {
            if (p.Key == "continue")
            {
                var begun = await db.Progress.AsNoTracking().Where(x => x.UserId == uid && !x.Finished && x.Percent > 0 && x.AsideAt == null && db.Items.Any(i => i.Id == x.ItemId && i.LibraryId == lib.Id)).OrderByDescending(x => x.UpdatedAt).Take(20).ToListAsync(ct);
                var ids = begun.Select(x => x.ItemId).ToList();
                var items = await db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library).Where(i => ids.Contains(i.Id)).For(users.SeesAdult(uid)).ToDictionaryAsync(i => i.Id, ct);
                if (items.Count > 0) parts.Add(new("continue", [.. begun.Where(x => items.ContainsKey(x.ItemId)).Select(x => new ShelfCard(Book: Map.Begun(items[x.ItemId], x)))], items.Count));
            }
            else
            {
                var list = p.Key == "added" ? await Newest.AddedAsync(db, lib.Id, shelf, 24, ct) : await Newest.ReleasedAsync(db, lib.Id, shelf, 24, ct);
                // All of a small library is no news.
                if (list.Count < 4) continue;
                var cards = (await BrowseEndpoints.Cards(db, uid, [.. list.Where(e => !e.Series.Alone).Select(e => e.Series)], ct)).ToDictionary(c => c.Id);
                var ids = list.Select(e => e.Item.Id).ToList(); var progress = await db.Progress.AsNoTracking().Where(x => x.UserId == uid && ids.Contains(x.ItemId)).ToDictionaryAsync(x => x.ItemId, ct);
                ShelfCard Card(Newest.Entry e) { e.Item.Series = e.Series; return p.Key == "added" && cards.TryGetValue(e.Series.Id, out var c) ? new(Series: c) : new(Book: new(Map.Card(e.Item, progress.GetValueOrDefault(e.Item.Id)), e.Series.Name, lib.Id, lib.Kind) { SeriesCover = e.Series.CoverKey, Alone = e.Series.ItemCount == 1, PublishedAt = e.Item.PublishedAt }); }
                parts.Add(new(p.Key, [.. list.Select(Card)], list.Count));
            }
        }
        return parts;
    }
}
