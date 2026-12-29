using System.Text.Json;
using Athenaeum.Plugins;
using AthenaeumServer.Api;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Metadata;

public record PersonDto(int Id, string Name, string? Portrait, string? Blurhash, int Books);
/// <summary>Searched: the sources have been asked who it is. Until then a portrait may still come.</summary>
public record CreditedDto(int Id, string Name, string Role, string? Portrait, string? Blurhash, bool Searched = true);
/// <summary>Where a picture comes from. Generated: the server drew it from the cover.</summary>
public record PictureCreditDto(string Use, string Provider, string ProviderName, string? Author, string? License, string? LicenseUrl, string? Page, bool Generated);
public record PersonInput(string? Name, string? Summary, int? Born, int? Died, Dictionary<string, string?>? Ids);

/// <summary>People, editions, series of books, and the credits of what is shown.</summary>
public static class CatalogEndpoints
{
    private static readonly string[] Roles = ["author", "artist", "studio", "narrator", "host", "guest"];

    public static void MapCatalog(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();
        var admin = app.MapGroup("/api/admin").RequireAuthorization("admin");

        // ---------------- people
        api.MapGet("/people", async (HttpContext ctx, UserService users, AppDb db, CancellationToken ct, string role = "author", string sort = "name", string? q = null, int offset = 0, int limit = 120) =>
        {
            var uid = ctx.User.UserId();
            var libs = users.AllowedLibraryIds(uid); var adult = users.SeesAdult(uid);
            var wanted = Enum.TryParse<CreditRole>(role, true, out var r) && Enum.IsDefined(r) ? r : CreditRole.Author;
            var mine = db.Credits.Where(c => c.Role == wanted && db.Series.Any(s => s.Id == c.SeriesId && libs.Contains(s.LibraryId) && (adult || s.Adult != true || s.Library!.Adult)));
            var people = db.People.AsNoTracking().Where(p => mine.Any(c => c.PersonId == p.Id));
            if (!string.IsNullOrWhiteSpace(q)) foreach (var w in Scanning.NameParser.Normalize(q).Split(' ', StringSplitOptions.RemoveEmptyEntries)) people = people.Where(p => p.SortName.Contains(w));
            var total = await people.CountAsync(ct);
            var list = people.Select(p => new { P = p, N = mine.Count(c => c.PersonId == p.Id) });
            list = sort == "books" ? list.OrderByDescending(x => x.N).ThenBy(x => x.P.SortName) : list.OrderBy(x => x.P.SortName);
            var page = await list.Skip(Math.Max(0, offset)).Take(Math.Clamp(limit, 1, 500)).ToListAsync(ct);
            return Results.Ok(new PagedDto<PersonDto>(total, page.Select(x => new PersonDto(x.P.Id, x.P.Name, x.P.PortraitKey, x.P.PortraitBlurhash, x.N)).ToList()));
        });

        api.MapGet("/people/{id:int}", async (int id, HttpContext ctx, UserService users, AppDb db, MetadataService meta, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            var libs = users.AllowedLibraryIds(uid); var adult = users.SeesAdult(uid);
            var p = await db.People.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (p == null) return Results.NotFound();
            var credits = await db.Credits.AsNoTracking().Where(c => c.PersonId == id).ToListAsync(ct);
            var seriesIds = credits.Select(c => c.SeriesId).Distinct().ToList();
            var series = (await db.Series.AsNoTracking().Include(s => s.Library).Where(s => seriesIds.Contains(s.Id) && libs.Contains(s.LibraryId)).For(adult).ToListAsync(ct)).ToDictionary(s => s.Id);
            credits = credits.Where(c => series.ContainsKey(c.SeriesId)).ToList();
            if (credits.Count == 0) return Results.NotFound();
            var itemIds = credits.Where(c => c.ItemId != null).Select(c => c.ItemId!.Value).ToList();
            var items = await db.Items.AsNoTracking().Include(i => i.Series).Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
            var progress = await db.Progress.AsNoTracking().Where(x => x.UserId == uid && itemIds.Contains(x.ItemId)).ToDictionaryAsync(x => x.ItemId, ct);
            var cards = (await BrowseEndpoints.Cards(db, uid, credits.Where(c => c.ItemId == null).Select(c => c.SeriesId).Distinct().Select(x => series[x]).ToList(), ct)).ToDictionary(c => c.Id);
            // A volume of a series that is in the list already.
            var whole = credits.Where(c => c.ItemId == null && !MetadataService.PerItem(series[c.SeriesId].Library!.Kind)).Select(c => (c.SeriesId, c.Role)).ToHashSet();
            credits = credits.Where(c => c.ItemId == null || !whole.Contains((c.SeriesId, c.Role))).ToList();
            // What podcasts call an author is who hosts them.
            var roles = credits.GroupBy(c => c.Role == CreditRole.Author && series[c.SeriesId].Library!.Kind == LibraryKind.Podcast ? "host" : c.Role.ToString().ToLowerInvariant()).OrderBy(g => Array.IndexOf(Roles, g.Key)).Select(g => new
            {
                role = g.Key,
                books = g.Where(c => c.ItemId != null && items.ContainsKey(c.ItemId.Value)).Select(c => items[c.ItemId!.Value]).DistinctBy(i => i.Id)
                    .OrderBy(i => i.Saga ?? i.Series!.SortName).ThenBy(i => i.SagaNumber).ThenBy(i => i.SortKey).Take(200)
                    .Select(i => new ContinueDto(Map.Card(i, progress.GetValueOrDefault(i.Id)), i.Series!.Name, i.LibraryId, series[i.SeriesId].Library!.Kind) { Alone = i.Series.ItemCount == 1 }).ToList(),
                series = g.Where(c => c.ItemId == null).Select(c => cards.GetValueOrDefault(c.SeriesId)).OfType<SeriesCardDto>().DistinctBy(c => c.Id).OrderBy(c => c.Name).ToList(),
            }).ToList();
            var art = p.PortraitKey == null ? null : await db.Artworks.AsNoTracking().FirstOrDefaultAsync(a => a.Key == p.PortraitKey, ct);
            return Results.Ok(new
            {
                p.Id, p.Name, p.Summary, p.SummaryCredit, p.SummaryUrl, p.Born, p.Died, portrait = p.PortraitKey, blurhash = p.PortraitBlurhash, credit = art == null ? null : Credit("portrait", art, meta),
                links = Links(p, meta), roles, providerIds = ctx.User.IsAdmin() ? p.ProviderIds : null, lockedFields = ctx.User.IsAdmin() ? p.LockedFields : null, searched = p.CheckedAt != null,
            });
        });

        admin.MapPut("/people/{id:int}", async (int id, PersonInput input, AppDb db, CancellationToken ct) =>
        {
            if (await db.People.FindAsync([id], ct) is not { } p) return Results.NotFound();
            var locks = p.LockedFields.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
            if (!string.IsNullOrWhiteSpace(input.Name) && input.Name.Trim() != p.Name) { p.Name = input.Name.Trim(); p.SortName = Names.SortOf(p.Name); locks.Add("name"); }
            if (input.Summary != null && input.Summary != (p.Summary ?? "")) { p.Summary = string.IsNullOrWhiteSpace(input.Summary) ? null : input.Summary.Trim(); (p.SummaryCredit, p.SummaryUrl) = (null, null); locks.Add("summary"); }
            if (input.Born != null) p.Born = input.Born == 0 ? null : input.Born;
            if (input.Died != null) p.Died = input.Died == 0 ? null : input.Died;
            if (input.Ids != null) p.ProviderIds = JsonSerializer.Serialize(input.Ids.Where(x => !string.IsNullOrWhiteSpace(x.Value)).ToDictionary(x => x.Key, x => x.Value!.Trim()));
            p.LockedFields = string.Join(',', locks);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        // Asked again. forget: it was somebody else of the same name, and the search starts from nothing.
        admin.MapPost("/people/{id:int}/refresh", async (int id, CatalogService catalog, CancellationToken ct, bool forget = false) => Results.Ok(new { found = await catalog.RefreshAsync(id, forget, ct) }));
        admin.MapPost("/people/{id:int}/portrait", async (int id, HttpRequest request, AppDb db, ImageService images, CancellationToken ct) =>
        {
            if (await db.People.FindAsync([id], ct) is not { } p) return Results.NotFound();
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count == 0) return Results.BadRequest(new { error = "Image illisible" });
            var t = await SaveAsync(form.Files[0], "portrait", null, images, ct);
            if (t == null) return Results.BadRequest(new { error = "Image illisible" });
            await MetadataService.CreditAsync(db, t.Key, "upload", FromForm(form, ImageKind.Portrait), ct);
            (p.PortraitKey, p.PortraitBlurhash) = (t.Key, t.Blurhash);
            p.LockedFields = Lock(p.LockedFields, "portrait");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { portrait = t.Key });
        }).DisableAntiforgery();
        admin.MapDelete("/people/{id:int}/portrait", async (int id, AppDb db, CancellationToken ct) =>
        {
            if (await db.People.FindAsync([id], ct) is not { } p) return Results.NotFound();
            (p.PortraitKey, p.PortraitBlurhash) = (null, null);
            // Taken away on purpose: it does not come back by itself.
            p.LockedFields = Lock(p.LockedFields, "portrait");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // ---------------- around a book: its people, its series of books, its other forms, and the credits
        api.MapGet("/items/{id:int}/about", async (int id, HttpContext ctx, UserService users, AppDb db, MetadataService meta, CatalogService catalog, RatingService ratings, SettingsService settings, CancellationToken ct) =>
        {
            var i = await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(s => s!.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (i == null || !users.CanOpen(ctx.User.UserId(), i.LibraryId, i.Series!.Adult == true && !i.Series.Library!.Adult)) return Results.NotFound();
            return Results.Ok(await AboutAsync(db, users, meta, catalog, ratings, settings, ctx.User.UserId(), i.Series, i, ct));
        });
        api.MapGet("/series/{id:int}/about", async (int id, HttpContext ctx, UserService users, AppDb db, MetadataService meta, CatalogService catalog, RatingService ratings, SettingsService settings, CancellationToken ct) =>
        {
            var s = await db.Series.AsNoTracking().Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s == null || !users.CanOpen(ctx.User.UserId(), s.LibraryId, s.Adult == true && !s.Library!.Adult)) return Results.NotFound();
            var only = MetadataService.PerItem(s.Library!.Kind) && s.ItemCount == 1 ? await db.Items.AsNoTracking().FirstOrDefaultAsync(x => x.SeriesId == id, ct) : null;
            return Results.Ok(await AboutAsync(db, users, meta, catalog, ratings, settings, ctx.User.UserId(), s, only, ct));
        });
        // Every volume of the saga, those that are missing too. Asked when the page is open, and kept by the sources' cache.
        api.MapGet("/series/{id:int}/volumes", async (int id, HttpContext ctx, UserService users, AppDb db, MetadataService meta, CancellationToken ct) =>
        {
            var s = await db.Series.AsNoTracking().Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s == null || !users.CanOpen(ctx.User.UserId(), s.LibraryId, s.Adult == true && !s.Library!.Adult)) return Results.NotFound();
            return Results.Ok(await meta.SagaVolumesAsync(id, ct) ?? []);
        });
        api.MapGet("/items/{id:int}/editions", async (int id, HttpContext ctx, UserService users, AppDb db, CatalogService catalog, MetadataService meta, CancellationToken ct) =>
        {
            var i = await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(s => s!.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (i == null || !users.CanOpen(ctx.User.UserId(), i.LibraryId, i.Series!.Adult == true && !i.Series.Library!.Adult)) return Results.NotFound();
            var asin = MetadataService.ParseIds(i.ProviderIds).GetValueOrDefault("audible"); var isbn = Isbn.Clean(i.Isbn);
            return Results.Ok((await catalog.EditionsAsync(id, ct)).Select(e => new
            {
                e.Id, e.Format, e.Title, e.Isbn, e.Asin, e.Publisher, e.Language, e.Year, e.Pages, e.Duration, e.Abridged, e.Narrators, e.Url, provider = e.Provider, providerName = Name(e.Provider, meta),
                mine = (e.Isbn != null && e.Isbn == isbn) || (e.Asin != null && e.Asin == asin),
            }));
        });

        // ---------------- the sources and their conditions, for everybody: the credits some of them ask for
        api.MapGet("/sources", (MetadataService meta, SettingsService settings) =>
        {
            var used = Enum.GetValues<LibraryKind>().SelectMany(k => meta.ProvidersFor(k)).Select(p => p.Key).ToHashSet();
            // These are asked for pictures and are in no order.
            foreach (var p in meta.All.Where(p => p.Supports.Count == 0 && p.IsConfigured && meta.Allowed(p))) used.Add(p.Key);
            return meta.All.Where(p => used.Contains(p.Key)).OrderBy(p => p.Name).Select(p => new { p.Key, p.Name, terms = ProviderTerms.Of(p) });
        });

        // ---------------- the engine: what is kept, what was asked
        admin.MapGet("/metadata/engine", async (ResponseCache cache, CatalogService catalog, RatingService ratings, MetadataService meta, AppDb db, CancellationToken ct) =>
        {
            var (answers, bytes) = cache.Size(); var (unrated, without) = await ratings.CountAsync(db, ct);
            return Results.Ok(new
            {
                answers, bytes, people = await db.People.CountAsync(ct), portraits = await db.People.CountAsync(p => p.PortraitKey != null, ct), works = await db.Works.CountAsync(ct), waiting = await db.People.CountAsync(p => p.CheckedAt == null, ct), current = catalog.Current,
                ratings = new { waiting = unrated, without, current = ratings.Current },
                use = meta.All.Select(p => (p.Key, Use: cache.Use.GetValueOrDefault(p.Key), Paused: p is ProviderBase { Paused: true })).Where(x => x.Use != null || x.Paused)
                    .ToDictionary(x => x.Key, x => new { asked = x.Use?.Asked ?? 0, kept = x.Use?.Kept ?? 0, lastAt = x.Use?.LastAt, error = x.Use?.ErrorAt > DateTime.UtcNow.AddDays(-1) ? x.Use?.LastError : null, paused = x.Paused }),
            });
        });
        admin.MapDelete("/metadata/engine/answers", (ResponseCache cache) => { cache.Clear(); return Results.NoContent(); });
        admin.MapPost("/metadata/ratings/search", async (RatingService ratings, CancellationToken ct) => { await ratings.RestartAsync(ct); return Results.Accepted(); });
        admin.MapPost("/metadata/people/search", async (AppDb db, CatalogService catalog, CancellationToken ct) =>
        {
            await db.People.Where(p => p.PortraitKey == null || p.Summary == null).ExecuteUpdateAsync(u => u.SetProperty(p => p.CheckedAt, (DateTime?)null), ct);
            catalog.Nudge();
            return Results.Accepted();
        });

        // The same book twice: works with several files of the same kind, in the same language.
        admin.MapGet("/metadata/doubles", async (AppDb db, CancellationToken ct) =>
        {
            var many = await db.Items.AsNoTracking().Where(i => i.WorkId != null).GroupBy(i => i.WorkId).Where(g => g.Count() > 1).Select(g => g.Key!.Value).Take(2000).ToListAsync(ct);
            var items = await db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library).Where(i => i.WorkId != null && many.Contains(i.WorkId.Value)).ToListAsync(ct);
            // Two readings of a book are not a double: a recording has a twin when it is as long, within three per cent.
            static List<Item> Twins(IEnumerable<Item> group) { var all = group.ToList(); return all.Where(a => a.Format != ItemFormat.Audio || all.Any(b => b.Id != a.Id && a.Duration > 0 && Math.Abs(a.Duration - b.Duration) < a.Duration * .03)).ToList(); }
            return Results.Ok(items.GroupBy(i => (i.WorkId, Audio: i.Format == ItemFormat.Audio, Language: CatalogService.LanguageName(i.Language) ?? "", i.Number)).Select(Twins).Where(g => g.Count > 1)
                .Select(g => new { title = g.First().Title ?? g.First().Series!.Name, authors = g.First().Authors, items = g.Select(i => new { card = Map.Card(i, null), seriesName = i.Series!.Name, library = i.Series.Library!.Name, kind = i.Series.Library.Kind, path = i.Path, size = i.Size, i.Narrators }) })
                .OrderBy(g => g.title).Take(300));
        });

        // ---------------- pictures sent by an administrator, with what they say of their author
        admin.MapPost("/{what}/{id:int}/art/{kind}", async (string what, int id, string kind, HttpRequest request, AppDb db, ImageService images, CancellationToken ct) =>
        {
            if (!Enum.TryParse<ImageKind>(kind, true, out var k) || k is ImageKind.Logo or ImageKind.Portrait || what is not ("series" or "items")) return Results.NotFound();
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count == 0 || await SaveAsync(form.Files[0], what, MetadataService.Sizes(k), images, ct) is not { } t) return Results.BadRequest(new { error = "Image illisible" });
            if (what == "series")
            {
                if (await db.Series.FindAsync([id], ct) is not { } s) return Results.NotFound();
                MetadataService.Put(s, k, t);
            }
            else
            {
                if (await db.Items.FindAsync([id], ct) is not { } i) return Results.NotFound();
                (i.CoverKey, i.CoverBlurhash, i.CoverAspect, i.CoverLocked) = (t.Key, t.Blurhash, t.Aspect, true);
                if (await db.Series.FindAsync([i.SeriesId], ct) is { } s) await BookPictures.LeadAsync(db, s, i, ct);
            }
            await MetadataService.CreditAsync(db, t.Key, "upload", FromForm(form, k), ct);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { key = t.Key });
        }).DisableAntiforgery();
        // No strip or no tall picture any more. The cover and the backdrop have their own ways.
        admin.MapDelete("/series/{id:int}/art/{kind}", async (int id, string kind, AppDb db, CancellationToken ct) =>
        {
            if (await db.Series.FindAsync([id], ct) is not { } s) return Results.NotFound();
            if (kind.Equals("banner", StringComparison.OrdinalIgnoreCase)) s.BannerKey = null; else if (kind.Equals("poster", StringComparison.OrdinalIgnoreCase)) s.PosterKey = null; else return Results.NotFound();
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    private static string Lock(string fields, string one) => string.Join(',', fields.Split(',', StringSplitOptions.RemoveEmptyEntries).Append(one).Distinct());

    private static RemoteImage FromForm(IFormCollection f, ImageKind kind) => new("", kind)
    {
        Author = MetadataEndpoints.Short(f["author"]), License = MetadataEndpoints.Short(f["license"]), LicenseUrl = MetadataEndpoints.Link(f["licenseUrl"]), Page = MetadataEndpoints.Link(f["page"]),
    };

    private static async Task<ThumbResult?> SaveAsync(IFormFile file, string use, int[]? sizes, ImageService images, CancellationToken ct)
    {
        if (file.Length > 40_000_000) return null;
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();
        return images.Generate(bytes, ImageService.KeyFor($"{Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(bytes))}|{use}|{string.Join('-', sizes ?? [])}"), false, sizes);
    }

    private static string Name(string key, MetadataService meta) => meta.All.FirstOrDefault(p => p.Key == key)?.Name ?? key;

    private static PictureCreditDto Credit(string use, Artwork a, MetadataService meta) => new(use, a.Provider, Name(a.Provider, meta), a.Author, a.License, a.LicenseUrl, a.Page, a.Generated);

    private static List<ExternalLink> Links(Person p, MetadataService meta)
    {
        var list = new List<ExternalLink>();
        foreach (var (k, v) in MetadataService.ParseIds(p.ProviderIds))
            if (k switch { "wikidata" => $"https://www.wikidata.org/wiki/{v}", "openlibrary" => $"https://openlibrary.org/authors/{v}", "audiobookdb" => $"https://audiobookdb.org/people/{v}", _ => null } is { } url) list.Add(new ExternalLink(k, Name(k, meta), v, url));
        if (p.SummaryUrl?.Contains("wikipedia.org") == true) list.Insert(0, new ExternalLink("wikipedia", "Wikipedia", "", p.SummaryUrl));
        return list;
    }

    private static async Task<object> AboutAsync(AppDb db, UserService users, MetadataService meta, CatalogService catalog, RatingService ratings, SettingsService settings, int uid, Series s, Item? i, CancellationToken ct)
    {
        // ---- people: of the book, or of everything in the series
        var kind = s.Library!.Kind;
        var credits = await db.Credits.AsNoTracking().Where(c => c.SeriesId == s.Id && (i == null || c.ItemId == i.Id || c.ItemId == null)).Join(db.People, c => c.PersonId, p => p.Id, (c, p) => new { c.ItemId, c.Role, c.Order, p.Id, p.Name, p.PortraitKey, p.PortraitBlurhash, p.CheckedAt }).ToListAsync(ct);
        // One book: its own people, and for a volume or an episode those of its series when it names nobody in that part.
        if (i != null) credits = MetadataService.PerItem(kind) ? credits.Where(c => c.ItemId == i.Id).ToList() : credits.Where(c => c.ItemId == i.Id || !credits.Any(o => o.ItemId == i.Id && o.Role == c.Role)).ToList();
        string RoleOf(CreditRole r) => r == CreditRole.Author && kind == LibraryKind.Podcast ? "host" : r.ToString().ToLowerInvariant();
        var people = credits.GroupBy(c => (Role: RoleOf(c.Role), c.Id)).OrderBy(g => Array.IndexOf(Roles, g.Key.Role)).ThenByDescending(g => i == null ? g.Count() : 0).ThenBy(g => g.Min(c => c.Order)).Take(24)
            .Select(g => new CreditedDto(g.Key.Id, g.First().Name, g.Key.Role, g.First().PortraitKey, g.First().PortraitBlurhash, g.First().CheckedAt != null)).ToList();
        // Somebody looks at them now: before the others. The page asks again until everybody has been looked for.
        var searching = settings.GetBool("people.search") && people.Any(p => !p.Searched);
        if (searching) foreach (var p in people.Where(p => !p.Searched)) catalog.Meet(p.Id);
        var unread = !s.Indexed || i?.Indexed == false;
        if (unread) catalog.Read(s.Id);
        // Its rating too, when it has none yet. An episode has the one of its show.
        if (MetadataService.PerItem(kind) ? i != null ? i is { Rating: null, RatingCheckedAt: null } : await db.Items.AnyAsync(x => x.SeriesId == s.Id && x.Rating == null && x.RatingCheckedAt == null, ct) : i == null && s is { Rating: null, RatingCheckedAt: null })
            if (s.Library.FetchMetadata || (i?.MetadataFetchedAt ?? s.MetadataFetchedAt) != null) ratings.Soon(s.Id);
        var more = searching || unread || meta.Busy(s.Id) || ratings.Busy(s.Id);

        // ---- the series of books it belongs to, and the same book in its other forms
        var libs = users.AllowedLibraryIds(uid); var adult = users.SeesAdult(uid);
        object? saga = null;
        static bool ByHand(Item x) => x.LockedFields.Split(',').Contains("saga");
        var same = new List<ContinueDto>();
        async Task<List<ContinueDto>> CardsOf(List<Item> list)
        {
            var ids = list.Select(x => x.Id).ToList();
            var progress = await db.Progress.AsNoTracking().Where(p => p.UserId == uid && ids.Contains(p.ItemId)).ToDictionaryAsync(p => p.ItemId, ct);
            return list.Select(x => new ContinueDto(Map.Card(x, progress.GetValueOrDefault(x.Id)), x.Series!.Name, x.LibraryId, x.Series.Library!.Kind) { Alone = x.Series.ItemCount == 1 }).ToList();
        }
        if (i != null && !string.IsNullOrWhiteSpace(i.Saga))
        {
            var key = MetadataService.SagaKey(i.Saga);
            var names = (await db.Items.AsNoTracking().Where(x => x.Saga != null).Select(x => x.Saga!).Distinct().ToListAsync(ct)).Where(n => MetadataService.SagaKey(n) == key).ToList();
            var author = Names.Split(i.Authors ?? s.Authors, true).Select(Names.KeyOf).ToHashSet();
            var books = (await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(x => x!.Library).Where(x => x.Saga != null && names.Contains(x.Saga) && libs.Contains(x.LibraryId)).For(adult).ToListAsync(ct))
                // "Foundation" is the name of more than one series. What an administrator wrote is right, whoever the authors are.
                .Where(x => x.Id == i.Id || author.Count == 0 || ByHand(i) || ByHand(x) || Names.Split(x.Authors ?? x.Series!.Authors, true).Select(Names.KeyOf).Any(author.Contains))
                .Where(x => x.Format == ItemFormat.Audio == (i.Format == ItemFormat.Audio)).OrderBy(x => x.SagaNumber ?? 999).ThenBy(x => x.Year).ThenBy(x => x.SortKey).Take(100).ToList();
            var numbers = books.ToDictionary(b => b.Id, b => b.SagaNumber);
            saga = new { name = i.Saga, number = i.SagaNumber, books = (await CardsOf(books)).Select(b => new { number = numbers[b.Item.Id], book = b }) };
        }
        if (i?.WorkId != null)
            same = await CardsOf(await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(x => x!.Library).Where(x => x.WorkId == i.WorkId && x.Id != i.Id && libs.Contains(x.LibraryId)).For(adult).OrderBy(x => x.Format == ItemFormat.Audio ? 1 : 0).Take(24).ToListAsync(ct));

        // ---- credits: each picture that is shown, and where the texts were found
        var shown = new (string Use, string? Key)[] { ("cover", i?.CoverKey ?? s.CoverKey), ("backdrop", s.BackdropKey), ("banner", s.BannerKey), ("poster", s.PosterKey) }.Where(x => x.Key != null).ToList();
        var keys = shown.Select(x => x.Key!).ToList();
        var rows = await db.Artworks.AsNoTracking().Where(a => keys.Contains(a.Key)).ToDictionaryAsync(a => a.Key, ct);
        var pictures = shown.Select(x => rows.TryGetValue(x.Key!, out var a) ? Credit(x.Use, a, meta)
            // Pictures from before 2.2 have no credit written down; what is known of them is said, no more.
            : x.Use == "backdrop" && s.BackdropSource?.StartsWith("glass") == true ? new PictureCreditDto(x.Use, "athenaeum", "Athenaeum", null, null, null, null, true)
            : x.Use == "backdrop" && s.BackdropSource is { } from && from != "chosen" ? new PictureCreditDto(x.Use, from, Name(from, meta), null, null, null, null, false)
            : new PictureCreditDto(x.Use, x.Use == "cover" && !(i?.CoverLocked ?? s.CoverLocked) ? "file" : "", "", null, null, null, null, false)).ToList();
        var texts = MetadataService.ParseIds(i?.Sources ?? s.Sources).Select(x => new { field = x.Key, provider = x.Value, providerName = Name(x.Value, meta) });
        return new { people, more, saga, same, workId = i?.WorkId, pictures, texts, art = new { banner = s.BannerKey, poster = s.PosterKey } };
    }
}
