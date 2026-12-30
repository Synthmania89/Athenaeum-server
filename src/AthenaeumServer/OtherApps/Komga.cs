using System.Globalization;
using System.Text.Json;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace AthenaeumServer.OtherApps;

/// <summary>
/// The part of the Komga API that comic readers use: Mihon and its relatives connect with their "Komga" extension, and read the comics and
/// manga of this server with the reading progress kept here. Libraries of comics and of manga only: these apps show pictures.
/// </summary>
public static class Komga
{
    private static readonly LibraryKind[] Kinds = [LibraryKind.Comic, LibraryKind.Manga];

    public static void MapKomga(this IEndpointRouteBuilder app)
    {
        static async ValueTask<object?> Open(EndpointFilterInvocationContext c, EndpointFilterDelegate next) =>
            c.HttpContext.RequestServices.GetRequiredService<SettingsService>().GetBool("apps.others") ? await next(c) : Results.NotFound();
        var v1 = app.MapGroup("/api/v1").RequireAuthorization().AddEndpointFilter(Open);
        var v2 = app.MapGroup("/api/v2").RequireAuthorization().AddEndpointFilter(Open);

        foreach (var g in new[] { v1, v2 })
            g.MapGet("/users/me", (HttpContext ctx) => Results.Ok(new { id = ctx.User.UserId().ToString(), email = ctx.User.Identity!.Name, roles = ctx.User.IsAdmin() ? new[] { "ADMIN", "USER", "FILE_DOWNLOAD", "PAGE_STREAMING" } : ["USER", "FILE_DOWNLOAD", "PAGE_STREAMING"], sharedAllLibraries = true, sharedLibrariesIds = Array.Empty<string>(), labelsAllow = Array.Empty<string>(), labelsExclude = Array.Empty<string>() }));

        v1.MapGet("/libraries", (HttpContext ctx, Shelf shelf) => Results.Ok(shelf.Libraries(ctx.User.UserId()).Where(l => Kinds.Contains(l.Kind)).Select(l => new { id = l.Id.ToString(), name = l.Name, root = "", unavailable = false })));

        // ---------------- lists
        v1.MapPost("/series/list", async (JsonElement body, HttpContext ctx, Shelf shelf, CancellationToken ct, int page = 0, int size = 20, string? sort = null, bool unpaged = false) =>
            Results.Ok(await SeriesPage(shelf, ctx.User.UserId(), Condition.Of(body), Text(body), sort, unpaged ? 0 : page, unpaged ? int.MaxValue : size, ct)));
        // The list as it was before Komga 1.19.
        v1.MapGet("/series", async (HttpContext ctx, Shelf shelf, CancellationToken ct, string? search = null, int page = 0, int size = 20, string? sort = null, bool unpaged = false) =>
            Results.Ok(await SeriesPage(shelf, ctx.User.UserId(), Condition.Of(ctx.Request.Query), search, sort, unpaged ? 0 : page, unpaged ? int.MaxValue : size, ct)));
        foreach (var (path, by) in new[] { ("/series/new", "createdDate,desc"), ("/series/updated", "lastModifiedDate,desc"), ("/series/latest", "lastModifiedDate,desc") })
            v1.MapGet(path, async (HttpContext ctx, Shelf shelf, CancellationToken ct, int page = 0, int size = 20) => Results.Ok(await SeriesPage(shelf, ctx.User.UserId(), Condition.Of(ctx.Request.Query), null, by, page, size, ct)));

        v1.MapPost("/books/list", async (JsonElement body, HttpContext ctx, Shelf shelf, CancellationToken ct, int page = 0, int size = 20, string? sort = null) =>
            Results.Ok(await BookPage(shelf, ctx.User.UserId(), Condition.Of(body), Text(body), sort, page, size, ct)));

        // ---------------- one series
        v1.MapGet("/series/{id:int}", async (int id, HttpContext ctx, Shelf shelf, CancellationToken ct) =>
            await shelf.Series(ctx.User.UserId(), Kinds).FirstOrDefaultAsync(s => s.Id == id, ct) is { } s ? Results.Ok(View(s, (await States(shelf, ctx.User.UserId(), [s.Id], ct)).GetValueOrDefault(s.Id))) : Results.NotFound());
        v1.MapGet("/series/{id:int}/thumbnail", async (int id, HttpContext ctx, Shelf shelf, CancellationToken ct) =>
            await Picture(ctx, shelf, (await shelf.Series(ctx.User.UserId(), Kinds).FirstOrDefaultAsync(s => s.Id == id, ct))?.CoverKey, ct));
        v1.MapGet("/series/{id:int}/books", async (int id, HttpContext ctx, Shelf shelf, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            var s = await shelf.Series(uid, Kinds).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s == null) return Results.NotFound();
            var books = await shelf.Db.Items.AsNoTracking().Where(i => i.SeriesId == id).OrderBy(i => i.SortKey).ToListAsync(ct);
            var progress = await shelf.Db.Progress.AsNoTracking().Where(p => p.UserId == uid && p.SeriesId == id).ToDictionaryAsync(p => p.ItemId, ct);
            // Every book at once, whatever was asked: a page of fifty would only make the app come back.
            return Results.Ok(Pages(Numbered(books).Select(b => View(b.Item, s, b.Number, progress.GetValueOrDefault(b.Item.Id))).ToList(), 0, Math.Max(20, books.Count), books.Count));
        });

        // ---------------- one book
        v1.MapGet("/books/{id:int}", async (int id, HttpContext ctx, Shelf shelf, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            var i = await shelf.Item(uid, id, ct);
            if (i == null || !Kinds.Contains(i.Series!.Library!.Kind)) return Results.NotFound();
            var number = Numbered(await shelf.Db.Items.AsNoTracking().Where(x => x.SeriesId == i.SeriesId).OrderBy(x => x.SortKey).ToListAsync(ct)).First(b => b.Item.Id == id).Number;
            return Results.Ok(View(i, i.Series, number, await shelf.Db.Progress.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == uid && p.ItemId == id, ct)));
        });
        v1.MapGet("/books/{id:int}/thumbnail", async (int id, HttpContext ctx, Shelf shelf, CancellationToken ct) => await Picture(ctx, shelf, await shelf.Item(ctx.User.UserId(), id, ct) is { } i ? i.CoverKey ?? i.Series!.CoverKey : null, ct));
        v1.MapGet("/books/{id:int}/pages", async (int id, HttpContext ctx, Shelf shelf, CancellationToken ct) =>
        {
            var i = await shelf.Item(ctx.User.UserId(), id, ct);
            if (i == null) return Results.NotFound();
            var names = (i.Pages ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
            return Results.Ok(Enumerable.Range(0, i.PageCount).Select(n => new { number = n + 1, fileName = n < names.Length ? Path.GetFileName(names[n]) : $"{n + 1:0000}.jpg", mediaType = n < names.Length ? ArchiveService.MimeFor(names[n]) : "image/jpeg", width = (int?)null, height = (int?)null, sizeBytes = (long?)null, size = "" }));
        });
        v1.MapGet("/books/{id:int}/pages/{n:int}", async (int id, int n, HttpContext ctx, Shelf shelf, CancellationToken ct, string? convert = null) =>
        {
            var i = await shelf.Item(ctx.User.UserId(), id, ct);
            SKEncodedImageFormat? format = convert switch { "png" => SKEncodedImageFormat.Png, "jpeg" => SKEncodedImageFormat.Jpeg, _ => null };
            if (i == null || await shelf.Page(i, n - 1, null, format, ct) is not { } p) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.File(p.Data, p.Mime);
        });
        v1.MapGet("/books/{id:int}/file", async (int id, HttpContext ctx, Shelf shelf, CancellationToken ct) =>
            !shelf.Users.May(ctx.User, Rights.Download) ? Results.StatusCode(403) : await shelf.Item(ctx.User.UserId(), id, ct) is { } i && File.Exists(i.Path) ? Results.File(i.Path, "application/octet-stream", Path.GetFileName(i.Path), enableRangeProcessing: true) : Results.NotFound());
        v1.MapPatch("/books/{id:int}/read-progress", async (int id, ReadInput input, HttpContext ctx, Shelf shelf, CancellationToken ct) =>
        {
            var i = await shelf.Item(ctx.User.UserId(), id, ct);
            if (i == null) return Results.NotFound();
            await shelf.Save(ctx.User.UserId(), i, p =>
            {
                var done = input.Completed == true || input.Page >= i.PageCount;
                p.Page = done ? Math.Max(0, i.PageCount - 1) : Math.Clamp((input.Page ?? 1) - 1, 0, Math.Max(0, i.PageCount - 1));
                p.Finished = done; p.Percent = done ? 1 : i.PageCount > 0 ? (p.Page + 1) / (double)i.PageCount : 0;
            }, ct);
            return Results.NoContent();
        });
        v1.MapDelete("/books/{id:int}/read-progress", async (int id, HttpContext ctx, Shelf shelf, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            await shelf.Db.Progress.Where(p => p.UserId == uid && p.ItemId == id).ExecuteDeleteAsync(ct);
            return Results.NoContent();
        });

        // ---------------- how far the series is read, for the tracker of Mihon
        v2.MapGet("/series/{id:int}/read-progress/tachiyomi", async (int id, HttpContext ctx, Shelf shelf, CancellationToken ct) => await Track(shelf, ctx.User.UserId(), id, ct) is { } t ? Results.Ok(t) : Results.NotFound());
        v2.MapPut("/series/{id:int}/read-progress/tachiyomi", async (int id, TrackInput input, HttpContext ctx, Shelf shelf, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            if (await shelf.Series(uid, Kinds).FirstOrDefaultAsync(s => s.Id == id, ct) == null) return Results.NotFound();
            var done = (await shelf.Db.Progress.AsNoTracking().Where(p => p.UserId == uid && p.SeriesId == id && p.Finished).Select(p => p.ItemId).ToListAsync(ct)).ToHashSet();
            foreach (var (i, number) in Numbered(await shelf.Db.Items.AsNoTracking().Where(x => x.SeriesId == id).OrderBy(x => x.SortKey).ToListAsync(ct)))
                if (number <= input.LastBookNumberSortRead + 0.0001 && !done.Contains(i.Id))
                    await shelf.Save(uid, i, p => { p.Finished = true; p.Percent = 1; p.Page = Math.Max(0, i.PageCount - 1); }, ct);
            return Results.NoContent();
        });

        // ---------------- what the filters of the app offer
        v1.MapGet("/genres", async (HttpContext ctx, Shelf shelf, CancellationToken ct) => Results.Ok(await Words(shelf, ctx.User.UserId(), s => s.Genres, ct)));
        v1.MapGet("/tags", async (HttpContext ctx, Shelf shelf, CancellationToken ct) => Results.Ok(await Words(shelf, ctx.User.UserId(), s => s.Tags, ct)));
        v1.MapGet("/publishers", async (HttpContext ctx, Shelf shelf, CancellationToken ct) => Results.Ok((await shelf.Series(ctx.User.UserId(), Kinds).Where(s => s.Publisher != null).Select(s => s.Publisher!).Distinct().ToListAsync(ct)).Order(StringComparer.OrdinalIgnoreCase)));
        v1.MapGet("/authors", async (HttpContext ctx, Shelf shelf, CancellationToken ct) => Results.Ok(((await Words(shelf, ctx.User.UserId(), s => s.Authors, ct)).Concat(await Words(shelf, ctx.User.UserId(), s => s.Artists, ct)).Distinct()).Select(n => new { name = n, role = "writer" })));
        // Collections and reading lists do not exist here.
        foreach (var path in new[] { "/collections", "/readlists" }) v1.MapGet(path, () => Results.Ok(Pages(Array.Empty<object>(), 0, 20, 0)));
    }

    // ================================================================== what is asked

    private record ReadInput(int? Page, bool? Completed);
    private record TrackInput(float LastBookNumberSortRead);

    private static string? Text(JsonElement body) => body.ValueKind == JsonValueKind.Object && body.TryGetProperty("fullTextSearch", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()?.Replace("\\", "") : null;

    private enum State { Unread, Reading, Read }

    /// <summary>"All of", "any of" and the few comparisons a filter of the app can hold.</summary>
    private abstract record Condition
    {
        public abstract bool Fits(Series s, State state);
        private record All(List<Condition> List) : Condition { public override bool Fits(Series s, State state) => List.TrueForAll(c => c.Fits(s, state)); }
        private record Any(List<Condition> List) : Condition { public override bool Fits(Series s, State state) => List.Count == 0 || List.Exists(c => c.Fits(s, state)); }
        private record Is(Func<Series, State, bool> Test, bool Not) : Condition { public override bool Fits(Series s, State state) => Test(s, state) != Not; }

        public static Condition Of(JsonElement body) => body.ValueKind == JsonValueKind.Object && body.TryGetProperty("condition", out var c) ? Read(c) : new All([]);

        private static Condition Read(JsonElement e)
        {
            var list = new List<Condition>();
            if (e.ValueKind != JsonValueKind.Object) return new All(list);
            foreach (var p in e.EnumerateObject())
            {
                if (p.Value.ValueKind == JsonValueKind.Null) continue;
                if (p.Name is "allOf" or "anyOf") { var inner = p.Value.EnumerateArray().Select(Read).ToList(); list.Add(p.Name == "allOf" ? new All(inner) : new Any(inner)); continue; }
                if (p.Value.ValueKind != JsonValueKind.Object) continue;
                var not = p.Value.TryGetProperty("operator", out var op) && op.GetString() is "isNot" or "doesNotContain";
                var value = p.Value.TryGetProperty("value", out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.ValueKind == JsonValueKind.Object && v.TryGetProperty("name", out var n) ? n.GetString() : v.ToString() : null;
                if (One(p.Name, value) is { } test) list.Add(new Is(test, not));
            }
            return new All(list);
        }

        /// <summary>?library_id=1&amp;read_status=UNREAD, from the apps that use the older list.</summary>
        public static Condition Of(IQueryCollection q)
        {
            var list = new List<Condition>();
            foreach (var (name, key) in new[] { ("library_id", "libraryId"), ("read_status", "readStatus"), ("status", "seriesStatus"), ("genre", "genre"), ("tag", "tag"), ("publisher", "publisher"), ("collection_id", "collectionId") })
                if (q.TryGetValue(name, out var values) && values.SelectMany(x => (x ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)).ToList() is { Count: > 0 } any)
                    list.Add(new Any(any.Select(x => One(key, x)).OfType<Func<Series, State, bool>>().Select(t => (Condition)new Is(t, false)).ToList()));
            return new All(list);
        }

        private static Func<Series, State, bool>? One(string name, string? value) => name switch
        {
            "libraryId" => (s, _) => s.LibraryId.ToString() == value,
            "readStatus" => (_, state) => state == value switch { "READ" => State.Read, "IN_PROGRESS" => State.Reading, _ => State.Unread },
            "seriesStatus" => (s, _) => Status(s) == value,
            "genre" => (s, _) => Has(s.Genres, value),
            "tag" => (s, _) => Has(s.Tags, value),
            "publisher" => (s, _) => string.Equals(s.Publisher, value, StringComparison.OrdinalIgnoreCase),
            "author" => (s, _) => Has(s.Authors, value) || Has(s.Artists, value),
            "collectionId" => (_, _) => false,
            _ => null,
        };

        private static bool Has(string? list, string? one) => list != null && list.Split(',', StringSplitOptions.TrimEntries).Contains(one, StringComparer.OrdinalIgnoreCase);
    }

    // ================================================================== lists

    private static async Task<object> SeriesPage(Shelf shelf, int user, Condition condition, string? search, string? sort, int page, int size, CancellationToken ct)
    {
        var (list, states) = await Find(shelf, user, condition, search, sort, ct);
        size = Math.Clamp(size, 1, int.MaxValue); page = Math.Max(0, page);
        return Pages(list.Skip((int)Math.Min(int.MaxValue, (long)page * size)).Take(size).Select(s => View(s, states.GetValueOrDefault(s.Id))).ToList(), page, size, list.Count);
    }

    private static async Task<(List<Series>, Dictionary<int, (int Read, int Reading)>)> Find(Shelf shelf, int user, Condition condition, string? search, string? sort, CancellationToken ct)
    {
        var query = shelf.Series(user, Kinds);
        foreach (var word in NameParser.Normalize(search).Split(' ', StringSplitOptions.RemoveEmptyEntries)) query = query.Where(s => s.SearchText.Contains(word));
        var all = await query.ToListAsync(ct);
        var states = await States(shelf, user, null, ct);
        all = all.Where(s => condition.Fits(s, states.GetValueOrDefault(s.Id) is var (read, reading) && read >= s.ItemCount && s.ItemCount > 0 ? State.Read : read + reading > 0 ? State.Reading : State.Unread)).ToList();
        var parts = (sort ?? "").Split(','); var down = parts.Length > 1 && parts[1].Equals("desc", StringComparison.OrdinalIgnoreCase);
        IEnumerable<Series> sorted = parts[0] switch
        {
            "createdDate" or "created" => all.OrderBy(s => s.AddedAt),
            "lastModifiedDate" or "lastModified" => all.OrderBy(s => s.UpdatedAt),
            "random" => all.OrderBy(_ => Random.Shared.Next()),
            _ => all.OrderBy(s => s.SortName, StringComparer.OrdinalIgnoreCase),
        };
        return ((down ? sorted.Reverse() : sorted).ToList(), states);
    }

    private static async Task<object> BookPage(Shelf shelf, int user, Condition condition, string? search, string? sort, int page, int size, CancellationToken ct)
    {
        var (series, _) = await Find(shelf, user, condition, null, null, ct);
        var ids = series.Select(s => s.Id).ToList();
        var query = shelf.Db.Items.AsNoTracking().Where(i => ids.Contains(i.SeriesId));
        foreach (var word in NameParser.Normalize(search).Split(' ', StringSplitOptions.RemoveEmptyEntries)) query = query.Where(i => i.SearchText.Contains(word) || i.Series!.SearchText.Contains(word));
        var total = await query.CountAsync(ct);
        var down = sort?.EndsWith(",desc", StringComparison.OrdinalIgnoreCase) == true;
        query = sort?.Split(',')[0] is "createdDate" ? down ? query.OrderByDescending(i => i.AddedAt) : query.OrderBy(i => i.AddedAt) : sort?.Split(',')[0] is "lastModifiedDate" ? down ? query.OrderByDescending(i => i.UpdatedAt) : query.OrderBy(i => i.UpdatedAt)
            : down ? query.OrderByDescending(i => i.Series!.SortName).ThenByDescending(i => i.SortKey) : query.OrderBy(i => i.Series!.SortName).ThenBy(i => i.SortKey);
        var list = await query.Skip(Math.Max(0, page) * size).Take(size).ToListAsync(ct);
        var by = series.ToDictionary(s => s.Id); var wanted = list.Select(i => i.Id).ToList();
        var progress = await shelf.Db.Progress.AsNoTracking().Where(p => p.UserId == user && wanted.Contains(p.ItemId)).ToDictionaryAsync(p => p.ItemId, ct);
        return Pages(list.Select(i => View(i, by[i.SeriesId], i.Number ?? i.SortKey + 1, progress.GetValueOrDefault(i.Id))).ToList(), page, size, total);
    }

    private static async Task<Dictionary<int, (int Read, int Reading)>> States(Shelf shelf, int user, List<int>? only, CancellationToken ct) =>
        (await shelf.Db.Progress.AsNoTracking().Where(p => p.UserId == user && (only == null || only.Contains(p.SeriesId))).GroupBy(p => p.SeriesId).Select(g => new { g.Key, Read = g.Count(p => p.Finished), Reading = g.Count(p => !p.Finished && p.Percent > 0) }).ToListAsync(ct))
            .ToDictionary(x => x.Key, x => (x.Read, x.Reading));

    private static async Task<List<string>> Words(Shelf shelf, int user, Func<Series, string?> of, CancellationToken ct) =>
        (await shelf.Series(user, Kinds).ToListAsync(ct)).SelectMany(s => (of(s) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>
    /// Mihon puts the chapters in order by a number, and keeps its own place by it: the numbers of the files when they all have one and none
    /// comes twice, their rank otherwise.
    /// </summary>
    private static List<(Item Item, double Number)> Numbered(List<Item> books)
    {
        var own = books.TrueForAll(b => b.Number != null && !b.IsSpecial) && books.Select(b => b.Number).Distinct().Count() == books.Count;
        return books.Select((b, n) => (b, own ? b.Number!.Value : n + 1)).ToList();
    }

    private static async Task<object?> Track(Shelf shelf, int user, int id, CancellationToken ct)
    {
        if (await shelf.Series(user, Kinds).FirstOrDefaultAsync(s => s.Id == id, ct) == null) return null;
        var books = Numbered(await shelf.Db.Items.AsNoTracking().Where(i => i.SeriesId == id).OrderBy(i => i.SortKey).ToListAsync(ct));
        var progress = await shelf.Db.Progress.AsNoTracking().Where(p => p.UserId == user && p.SeriesId == id).ToDictionaryAsync(p => p.ItemId, ct);
        var read = books.Count(b => progress.GetValueOrDefault(b.Item.Id)?.Finished == true);
        var reading = books.Count(b => progress.GetValueOrDefault(b.Item.Id) is { Finished: false, Percent: > 0 });
        var last = books.OrderBy(b => b.Number).TakeWhile(b => progress.GetValueOrDefault(b.Item.Id)?.Finished == true).Select(b => b.Number).DefaultIfEmpty(0).Last();
        return new { booksCount = books.Count, booksReadCount = read, booksUnreadCount = books.Count - read - reading, booksInProgressCount = reading, lastReadContinuousNumberSort = last, maxNumberSort = books.Count == 0 ? 0 : books.Max(b => b.Number) };
    }

    private static async Task<IResult> Picture(HttpContext ctx, Shelf shelf, string? key, CancellationToken ct)
    {
        if (await shelf.Cover(key, 400, ct) is not { } jpg) return Results.NotFound();
        ctx.Response.Headers.CacheControl = "private, max-age=86400";
        return Results.File(jpg, "image/jpeg");
    }

    // ================================================================== what is answered

    private static object Pages<T>(IReadOnlyCollection<T> content, int number, int size, int total)
    {
        var pages = (int)Math.Ceiling(total / (double)size);
        return new { content, empty = content.Count == 0, first = number == 0, last = number >= pages - 1, number, numberOfElements = content.Count, size, totalElements = total, totalPages = pages };
    }

    private static string Iso(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    private static string[] List(string? s) => (s ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToArray();
    private static string Status(Series s) => s.Status switch { "ended" or "completed" => "ENDED", "hiatus" => "HIATUS", "cancelled" => "ABANDONED", _ => "ONGOING" };
    private static object[] People(string? names, string? artists) => List(names).Select(n => (object)new { name = n, role = "writer" }).Concat(List(artists).Select(n => new { name = n, role = "penciller" })).ToArray();

    private static object View(Series s, (int Read, int Reading) state) => new
    {
        id = s.Id.ToString(), libraryId = s.LibraryId.ToString(), name = s.Name, url = "", created = Iso(s.AddedAt), lastModified = Iso(s.UpdatedAt), fileLastModified = Iso(s.UpdatedAt),
        booksCount = s.ItemCount, booksReadCount = state.Read, booksUnreadCount = s.ItemCount - state.Read - state.Reading, booksInProgressCount = state.Reading, deleted = false, oneshot = s.ItemCount == 1,
        metadata = new
        {
            status = Status(s), statusLock = false, created = Iso(s.AddedAt), lastModified = Iso(s.UpdatedAt), title = s.Name, titleLock = false, titleSort = s.SortName, titleSortLock = false, summary = s.Summary ?? "", summaryLock = false,
            readingDirection = Media.Reading.ModeOf(s.Library?.Kind ?? LibraryKind.Comic, s.Origin, s.LongStrip, s.ReadingMode, s.Library?.ReadingMode) switch { "rtl" => "RIGHT_TO_LEFT", "vertical" => "WEBTOON", _ => "LEFT_TO_RIGHT" }, readingDirectionLock = false, publisher = s.Publisher ?? "", publisherLock = false,
            ageRating = s.Adult == true ? 18 : (int?)null, ageRatingLock = false, language = s.Language is { Length: >= 2 and <= 5 } l ? l : "", languageLock = false, genres = List(s.Genres), genresLock = false, tags = List(s.Tags), tagsLock = false,
            totalBookCount = (int?)null, totalBookCountLock = false, sharingLabels = Array.Empty<string>(), sharingLabelsLock = false, links = Array.Empty<object>(), linksLock = false, alternateTitles = Array.Empty<object>(), alternateTitlesLock = false,
        },
        booksMetadata = new { authors = People(s.Authors, s.Artists), tags = Array.Empty<string>(), releaseDate = s.Year is > 0 ? $"{s.Year:0000}-01-01" : null, summary = "", summaryNumber = "", created = Iso(s.AddedAt), lastModified = Iso(s.UpdatedAt) },
    };

    private static object View(Item i, Series s, double number, Progress? p)
    {
        var label = i.NumberLabel ?? number.ToString(CultureInfo.InvariantCulture);
        var kind = i.NumberKind == NumberKind.Chapter ? "Ch. " : i.NumberKind == NumberKind.Issue ? "#" : "Vol. ";
        return new
        {
            id = i.Id.ToString(), seriesId = s.Id.ToString(), seriesTitle = s.Name, libraryId = s.LibraryId.ToString(), name = Path.GetFileNameWithoutExtension(i.FileName), url = "", number = (float)number,
            created = Iso(i.AddedAt), lastModified = Iso(i.UpdatedAt), fileLastModified = Iso(i.UpdatedAt), sizeBytes = i.Size, size = $"{(i.Size / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture)} MiB",
            media = new { status = i.PageCount > 0 ? "READY" : "ERROR", mediaType = i.Format == ItemFormat.Pdf ? "application/pdf" : i.Format == ItemFormat.Epub ? "application/epub+zip" : "application/zip", pagesCount = i.PageCount, comment = "", mediaProfile = i.Format == ItemFormat.Pdf ? "PDF" : i.Format == ItemFormat.Epub ? "EPUB" : "DIVINA", epubDivinaCompatible = false, epubIsKepub = false },
            metadata = new
            {
                title = i.Title is { Length: > 0 } t && t != s.Name ? t : i.Number != null || i.NumberLabel != null ? kind + label : Path.GetFileNameWithoutExtension(i.FileName), titleLock = false, summary = i.Summary ?? "", summaryLock = false,
                number = label, numberLock = false, numberSort = (float)number, numberSortLock = false, releaseDate = i.Year is > 0 ? $"{i.Year:0000}-01-01" : null, releaseDateLock = false,
                authors = People(i.Authors ?? s.Authors, i.Artists ?? s.Artists), authorsLock = false, tags = List(i.Tags), tagsLock = false, isbn = i.Isbn ?? "", isbnLock = false, links = Array.Empty<object>(), linksLock = false, created = Iso(i.AddedAt), lastModified = Iso(i.UpdatedAt),
            },
            readProgress = p == null || p.Percent <= 0 && !p.Finished ? null : new { page = p.Finished ? i.PageCount : p.Page + 1, completed = p.Finished, readDate = Iso(p.UpdatedAt), created = Iso(p.UpdatedAt), lastModified = Iso(p.UpdatedAt), deviceId = "", deviceName = "" },
            deleted = false, fileHash = "", oneshot = s.ItemCount == 1,
        };
    }
}
