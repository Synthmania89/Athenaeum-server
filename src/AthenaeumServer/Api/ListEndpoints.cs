using System.Globalization;
using System.IO.Compression;
using System.Text;
using AthenaeumServer.Auth;
using AthenaeumServer.Care;
using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace AthenaeumServer.Api;

public record ChosenInput(List<int>? Series, List<int>? Items, string Do);

/// <summary>
/// What is done with a list once it is found: seen as a table, taken away as a file, packed, marked in one go; and what looks like a book.
/// Everything here follows the rights of whoever asks: a list never holds what its reader could not open.
/// </summary>
public static class ListEndpoints
{
    /// <summary>One line: a book, with what is known of it, its series standing in where the book says nothing.</summary>
    private sealed record Row(int Id, int SeriesId, int LibraryId, LibraryKind Kind, string Series, string? Title, string FileName, double? Number, NumberKind NumberKind, string? NumberLabel, bool IsSpecial, string? Saga, double? SagaNumber,
        string? Authors, string? Artists, string? Narrators, string? Genres, string? Tags, string? Publisher, int? Year, string? Language, string? Isbn, double? Rating, string? AgeRating, int Pages, double Duration, long Size, DateTime AddedAt, DateTime? PublishedAt, string Path, string? Extra, string? Cover, bool Alone);

    private static IQueryable<Row> Rows(IQueryable<Item> q) => q.Select(i => new Row(i.Id, i.SeriesId, i.LibraryId, i.Series!.Library!.Kind, i.Series.Name, i.Title, i.FileName, i.Number, i.NumberKind, i.NumberLabel, i.IsSpecial, i.Saga, i.SagaNumber,
        i.Authors ?? i.Series.Authors, i.Artists ?? i.Series.Artists, i.Narrators ?? i.Series.Narrators, i.Genres ?? i.Series.Genres, i.Tags ?? i.Series.Tags, i.Publisher ?? i.Series.Publisher, i.Year ?? i.Series.Year, i.Language ?? i.Series.Language, i.Isbn, i.Rating ?? i.Series.Rating, i.AgeRating ?? i.Series.AgeRating,
        i.PageCount, i.Duration, i.Size, i.AddedAt, i.PublishedAt, i.Path, i.Extra, i.CoverKey ?? i.Series.CoverKey, i.Series.ItemCount == 1));

    private static IQueryable<Item> Books(AppDb db, UserService users, int uid, Filter f)
    {
        var series = Finder.Apply(Finder.Within(db, users, uid, f.Lib), f, db, uid);
        return db.Items.AsNoTracking().Where(i => series.Any(s => s.Id == i.SeriesId)).For(users.SeesAdult(uid));
    }

    private static IQueryable<Item> Order(IQueryable<Item> q, AppDb db, int uid, string by, bool down)
    {
        IOrderedQueryable<Item> By<T>(System.Linq.Expressions.Expression<Func<Item, T>> k) => down ? q.OrderByDescending(k) : q.OrderBy(k);
        var o = by switch
        {
            "title" => By(i => i.Title ?? i.FileName), "authors" => By(i => i.Authors ?? i.Series!.Authors), "publisher" => By(i => i.Publisher ?? i.Series!.Publisher), "genres" => By(i => i.Genres ?? i.Series!.Genres), "tags" => By(i => i.Tags ?? i.Series!.Tags),
            "narrators" => By(i => i.Narrators ?? i.Series!.Narrators), "year" => By(i => i.Year ?? i.Series!.Year), "language" => By(i => i.Language ?? i.Series!.Language), "rating" => By(i => i.Rating ?? i.Series!.Rating), "pages" => By(i => i.PageCount), "hours" => By(i => i.Duration),
            "size" => By(i => i.Size), "added" => By(i => i.AddedAt), "number" => By(i => i.Number), "saga" => By(i => i.Saga), "isbn" => By(i => i.Isbn), "library" => By(i => i.LibraryId),
            "percent" => By(i => db.Progress.Where(p => p.UserId == uid && p.ItemId == i.Id).Select(p => p.Finished ? 2 : p.Percent).FirstOrDefault()), _ => By(i => i.Series!.SortName),
        };
        return o.ThenBy(i => i.Series!.SortName).ThenBy(i => i.SortKey).ThenBy(i => i.Id);
    }

    private static object Tell(Row r, Progress? p, string? path) => new
    {
        r.Id, r.SeriesId, r.LibraryId, r.Kind, series = r.Series, r.Title, r.FileName, r.Number, r.NumberKind, r.NumberLabel, r.IsSpecial, r.Saga, r.SagaNumber, r.Authors, r.Artists, r.Narrators, r.Genres, r.Tags, r.Publisher, r.Year, r.Language, r.Isbn, r.Rating, r.AgeRating,
        r.Pages, hours = r.Duration > 0 ? Math.Round(r.Duration / 3600, 2) : 0, r.Size, r.AddedAt, r.PublishedAt, percent = p == null ? 0 : p.Finished ? 1 : Math.Round(p.Percent, 3), finished = p?.Finished == true, format = Finder.Ext(r.FileName) is { Length: > 0 } e ? e : "folder", r.Cover, r.Alone, own = OwnFields.Of(r.Extra), path,
    };

    /// <summary>A cell of a spreadsheet that begins with one of these would be read as a formula: it stays a text.</summary>
    private static string Cell(object? v)
    {
        var s = v switch { null => "", DateTime d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), IFormattable f => f.ToString(null, CultureInfo.InvariantCulture), _ => v.ToString()! };
        if (v is string && s.Length > 0 && (s[0] is '=' or '+' or '-' or '@' or '\t' or '\r')) s = "'" + s;
        return s.AsSpan().IndexOfAny("\",\n\r;") >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }

    private static readonly MemoryCache Alike = new(new MemoryCacheOptions());
    private sealed record Trait(int Id, int LibraryId, int Family, HashSet<string> Genres, HashSet<string> Tags, HashSet<string> People, HashSet<string> Sagas, int? Year, double Rating, bool Single, int? Work);

    public static void MapLists(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/find").RequireAuthorization();

        api.MapGet("/table", async ([AsParameters] Filter f, HttpContext ctx, UserService users, AppDb db, CancellationToken ct, string sort = "series", string dir = "asc", int offset = 0, int limit = 100) =>
        {
            var uid = ctx.User.UserId(); var q = Books(db, users, uid, f);
            var rows = await Rows(Order(q, db, uid, sort, dir == "desc").Skip(Math.Max(0, offset)).Take(Math.Clamp(limit, 1, 300))).ToListAsync(ct); var ids = rows.Select(r => r.Id).ToList();
            var places = await db.Progress.AsNoTracking().Where(p => p.UserId == uid && ids.Contains(p.ItemId)).ToDictionaryAsync(p => p.ItemId, ct);
            return Results.Ok(new { total = await q.CountAsync(ct), items = rows.Select(r => Tell(r, places.GetValueOrDefault(r.Id), null)) });
        });

        // The list as a file, for a spreadsheet or for a program. Where the files are is only for administrators.
        api.MapGet("/export", async ([AsParameters] Filter f, HttpContext ctx, UserService users, AppDb db, SettingsService settings, CancellationToken ct, string file = "csv") =>
        {
            var uid = ctx.User.UserId(); var admin = ctx.User.IsAdmin(); var libs = users.Libraries().ToDictionary(l => l.Id, l => l.Name); var own = OwnFields.Read(settings.Get(OwnFields.Setting));
            var rows = await Rows(Order(Books(db, users, uid, f), db, uid, "series", false)).ToListAsync(ct);
            var places = await db.Progress.AsNoTracking().Where(p => p.UserId == uid).ToDictionaryAsync(p => p.ItemId, ct);
            var name = $"athenaeum-{DateTime.UtcNow:yyyy-MM-dd}.{(file == "json" ? "json" : "csv")}";
            if (file == "json") return Results.File(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(rows.Select(r => Tell(r, places.GetValueOrDefault(r.Id), admin ? r.Path : null)), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web) { WriteIndented = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase) } }), "application/json", name);
            var text = new StringBuilder("\uFEFF");
            string[] head = ["id", "library", "kind", "series", "number", "title", "saga", "saga number", "authors", "artists", "narrators", "genres", "tags", "publisher", "year", "language", "isbn", "rating", "age", "pages", "hours", "size (MB)", "format", "added", "read", .. own.Select(o => o.Name), .. admin ? new[] { "path" } : []];
            text.AppendJoin(',', head.Select(h => Cell(h))).Append("\r\n");
            foreach (var r in rows)
            {
                var p = places.GetValueOrDefault(r.Id); var mine = OwnFields.Of(r.Extra);
                object?[] line = [r.Id, libs.GetValueOrDefault(r.LibraryId), r.Kind.ToString().ToLowerInvariant(), r.Series, r.Number, r.Title ?? r.FileName, r.Saga, r.SagaNumber, r.Authors, r.Artists, r.Narrators, r.Genres, r.Tags, r.Publisher, r.Year, r.Language, r.Isbn, r.Rating, r.AgeRating, r.Pages, Math.Round(r.Duration / 3600, 2), Math.Round(r.Size / 1048576.0, 1), Finder.Ext(r.FileName),
                    r.AddedAt, p == null ? 0 : p.Finished ? 100 : Math.Round(p.Percent * 100), .. own.Select(o => (object?)mine.GetValueOrDefault(o.Key)), .. admin ? new object?[] { r.Path } : []];
                text.AppendJoin(',', line.Select(Cell)).Append("\r\n");
            }
            return Results.File(Encoding.UTF8.GetBytes(text.ToString()), "text/csv; charset=utf-8", name);
        });

        // Several at once: read, not read, to read, or not to read any more.
        api.MapPost("/act", async (ChosenInput input, HttpContext ctx, UserService users, AppDb db, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId(); var chosen = await ChosenAsync(db, users, uid, input.Series, input.Items, 5000, ct); var ids = chosen.Select(i => i.Id).ToList(); var now = DateTime.UtcNow;
            switch (input.Do)
            {
                case "read" or "unread":
                    foreach (var some in ids.Chunk(500))
                    {
                        var had = await db.Progress.Where(p => p.UserId == uid && some.Contains(p.ItemId)).ToDictionaryAsync(p => p.ItemId, ct);
                        if (input.Do == "unread") { db.Progress.RemoveRange(had.Values); continue; }
                        foreach (var id in some)
                        {
                            if (!had.TryGetValue(id, out var p)) db.Progress.Add(p = new Progress { UserId = uid, ItemId = id, SeriesId = chosen.First(c => c.Id == id).SeriesId });
                            if (p.Finished) continue;
                            p.Finished = true; p.Percent = 1; p.FinishedAt = now; p.UpdatedAt = now;
                        }
                    }
                    await db.SaveChangesAsync(ct); if (input.Do == "unread") await Journals.JournalEndpoints.UnreadAsync(db, uid, ids, ct);
                    break;
                case "want":
                    var there = await db.WantedBooks.Where(w => w.UserId == uid).Select(w => w.ItemId).ToListAsync(ct);
                    // Of a series, the first one that is not read: nobody wants thirty volumes in their list.
                    foreach (var g in chosen.GroupBy(c => c.SeriesId))
                    {
                        var pick = input.Series?.Contains(g.Key) == true ? g.OrderBy(c => c.SortKey).Where(c => !db.Progress.Any(p => p.UserId == uid && p.ItemId == c.Id && p.Finished)).Take(1).ToList() : g.ToList();
                        foreach (var c in pick) if (!there.Contains(c.Id)) db.WantedBooks.Add(new WantedBook { UserId = uid, ItemId = c.Id });
                    }
                    await db.SaveChangesAsync(ct); break;
                case "unwant": foreach (var some in ids.Chunk(500)) await db.WantedBooks.Where(w => w.UserId == uid && some.Contains(w.ItemId)).ExecuteDeleteAsync(ct); break;
                default: return Results.BadRequest(new { error = "read, unread, want, unwant" });
            }
            return Results.Ok(new { count = ids.Count });
        });

        // Their files in one: as they are, nothing is packed twice. Written while it is sent, whatever its size.
        api.MapGet("/zip", async (HttpContext ctx, UserService users, AppDb db, CancellationToken ct, string? series = null, string? items = null) =>
        {
            if (!users.May(ctx.User, Rights.Download)) return Results.Json(new { error = "Ce compte ne peut pas télécharger de fichiers." }, statusCode: 403);
            static List<int> N(string? s) => (s ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, out var n) ? n : 0).Where(n => n > 0).Take(500).ToList();
            var chosen = await ChosenAsync(db, users, ctx.User.UserId(), N(series), N(items), 500, ct); if (chosen.Count == 0) return Results.NotFound();
            var ids = chosen.Select(c => c.Id).ToList(); var tracks = (await db.AudioTracks.AsNoTracking().Where(t => ids.Contains(t.ItemId)).OrderBy(t => t.Index).Select(t => new { t.ItemId, t.Path }).ToListAsync(ct)).ToLookup(t => t.ItemId, t => t.Path);
            if (ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpBodyControlFeature>() is { } body) body.AllowSynchronousIO = true;
            return Results.Stream(async to =>
            {
                using var zip = new ZipArchive(to, ZipArchiveMode.Create, true); HashSet<string> taken = new(StringComparer.OrdinalIgnoreCase);
                foreach (var c in chosen)
                {
                    var folder = Safe(c.Series); IEnumerable<(string File, string Name)> files = c.Format switch
                    {
                        ItemFormat.ImageFolder => (c.Pages ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(p => (Path.Combine(c.Path, p), $"{folder}/{Safe(c.FileName)}/{string.Join('/', p.Replace('\\', '/').Split('/').Select(Safe))}")),
                        ItemFormat.Audio when tracks[c.Id].Skip(1).Any() || Directory.Exists(c.Path) => tracks[c.Id].Select(p => (p, $"{folder}/{Safe(c.Title ?? c.FileName)}/{Safe(Path.GetFileName(p))}")),
                        _ => [(c.Path, $"{folder}/{Safe(Path.GetFileName(c.Path))}")],
                    };
                    foreach (var (file, name) in files)
                    {
                        if (!File.Exists(file)) continue;
                        var unique = name; for (var n = 2; !taken.Add(unique); n++) unique = $"{Path.ChangeExtension(name, null)} ({n}){Path.GetExtension(name)}";
                        await using var e = zip.CreateEntry(unique, CompressionLevel.NoCompression).Open(); await using var from = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16, true); await from.CopyToAsync(e, 1 << 16, ct);
                    }
                }
            }, "application/zip", chosen.Select(c => c.Series).Distinct().Count() == 1 ? Safe(chosen[0].Series) + ".zip" : $"athenaeum-{chosen.Count}.zip");
        });

        // What looks like it: the genres and keywords few books have weigh more than those everybody has; then who wrote it, its time, how it is liked.
        var one = app.MapGroup("/api").RequireAuthorization();
        one.MapGet("/items/{id:int}/like", async (int id, HttpContext ctx, UserService users, AppDb db, CancellationToken ct, int limit = 14) =>
            await db.Items.AsNoTracking().Where(i => i.Id == id).Select(i => new { i.SeriesId, i.LibraryId, i.Genres, i.Tags, i.Authors, i.Artists, i.Saga, i.Year, i.WorkId }).FirstOrDefaultAsync(ct) is { } i && users.CanOpen(ctx.User.UserId(), i.LibraryId, false)
                ? Results.Ok(await LikeAsync(db, users, ctx.User.UserId(), i.SeriesId, (i.Genres, i.Tags, Join(i.Authors, i.Artists), i.Saga, i.Year, i.WorkId), Math.Clamp(limit, 1, 40), ct)) : Results.NotFound());
        one.MapGet("/series/{id:int}/like", async (int id, HttpContext ctx, UserService users, AppDb db, CancellationToken ct, int limit = 14) =>
            await db.Series.AsNoTracking().Where(s => s.Id == id).Select(s => new { s.LibraryId }).FirstOrDefaultAsync(ct) is { } s && users.CanOpen(ctx.User.UserId(), s.LibraryId, false)
                ? Results.Ok(await LikeAsync(db, users, ctx.User.UserId(), id, null, Math.Clamp(limit, 1, 40), ct)) : Results.NotFound());
    }

    private static string Join(params string?[] all) => string.Join(", ", all.Where(a => !string.IsNullOrWhiteSpace(a)));
    private static readonly char[] Bad = [.. "<>:\"/\\|?*".ToCharArray(), .. Enumerable.Range(0, 32).Select(n => (char)n)];
    private static string Safe(string name) { var s = string.Concat(name.Select(c => Bad.Contains(c) ? '_' : c)).Trim().TrimEnd('.'); return s.Length == 0 || s is ".." ? "_" : s.Length > 150 ? s[..150] : s; }

    private sealed record Taken(int Id, int SeriesId, string Series, string? Title, string FileName, string Path, ItemFormat Format, string? Pages, double SortKey);
    /// <summary>What was chosen, books and whole series, as far as this person may open it.</summary>
    private static async Task<List<Taken>> ChosenAsync(AppDb db, UserService users, int uid, List<int>? series, List<int>? items, int most, CancellationToken ct)
    {
        var libs = users.AllowedLibraryIds(uid); series ??= []; items ??= [];
        return await db.Items.AsNoTracking().Where(i => libs.Contains(i.LibraryId) && (series.Contains(i.SeriesId) || items.Contains(i.Id))).For(users.SeesAdult(uid)).OrderBy(i => i.Series!.SortName).ThenBy(i => i.SortKey).Take(most)
            .Select(i => new Taken(i.Id, i.SeriesId, i.Series!.Name, i.Title, i.FileName, i.Path, i.Format, i.Pages, i.SortKey)).ToListAsync(ct);
    }

    private static HashSet<string> Set(params string?[] lists) => [.. lists.SelectMany(l => (l ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Select(x => x.ToLowerInvariant())];

    /// <summary>One line of traits for each series; looked at again after ten minutes, as it takes the whole library.</summary>
    private static async Task<(List<Trait> All, Dictionary<string, double> Weight)> TraitsAsync(AppDb db, CancellationToken ct) => (await Alike.GetOrCreateAsync("all", async e =>
    {
        e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
        var books = (await db.Items.AsNoTracking().Where(i => i.Series!.Library!.Kind != LibraryKind.Podcast).Select(i => new { i.SeriesId, i.Genres, i.Tags, i.Authors, i.Artists, i.Saga, i.WorkId }).ToListAsync(ct)).ToLookup(i => i.SeriesId);
        var all = (await db.Series.AsNoTracking().Select(s => new { s.Id, s.LibraryId, s.Library!.Kind, s.Genres, s.Tags, s.Authors, s.Artists, s.Year, s.Rating, s.ItemCount }).ToListAsync(ct)).Select(s =>
        {
            var b = books[s.Id].ToList();
            return new Trait(s.Id, s.LibraryId, s.Kind switch { LibraryKind.Comic or LibraryKind.Manga => 1, LibraryKind.Podcast => 2, _ => 0 }, Set([s.Genres, .. b.Select(x => x.Genres)]), Set([s.Tags, .. b.Select(x => x.Tags)]), Set([s.Authors, s.Artists, .. b.Select(x => x.Authors), .. b.Select(x => x.Artists)]),
                [.. b.Select(x => x.Saga?.ToLowerInvariant()).OfType<string>()], s.Year, s.Rating ?? 0, s.ItemCount == 1, s.ItemCount == 1 ? b.FirstOrDefault()?.WorkId : null);
        }).ToList();
        var n = Math.Max(1, all.Count);
        return (all, all.SelectMany(t => t.Genres.Concat(t.Tags.Select(x => "#" + x))).GroupBy(x => x).ToDictionary(g => g.Key, g => Math.Log(1 + n / (double)g.Count())));
    }))!;

    private static async Task<List<SeriesCardDto>> LikeAsync(AppDb db, UserService users, int uid, int series, (string? Genres, string? Tags, string? People, string? Saga, int? Year, int? Work)? book, int most, CancellationToken ct)
    {
        var (all, weight) = await TraitsAsync(db, ct); if (all.Find(t => t.Id == series) is not { } me) return [];
        var genres = book?.Genres is { Length: > 0 } g ? Set(g) : me.Genres; var tags = book?.Tags is { Length: > 0 } tg ? Set(tg) : me.Tags; var people = book?.People is { Length: > 0 } p ? Set(p) : me.People; var year = book?.Year ?? me.Year; var work = book?.Work ?? me.Work;
        var sagas = book?.Saga is { } sg ? [sg.ToLowerInvariant()] : me.Sagas; var libs = users.AllowedLibraryIds(uid); var full = genres.Sum(x => weight.GetValueOrDefault(x)) + tags.Sum(x => weight.GetValueOrDefault("#" + x)) * .7;
        var scored = new List<(int Id, double Score, bool Same, int? Work)>();
        foreach (var t in all)
        {
            // The rest of its saga is on its page already, and so are its other forms.
            if (t.Id == series || t.Family != me.Family || !libs.Contains(t.LibraryId) || work != null && t.Work == work || t.Sagas.Overlaps(sagas)) continue;
            var common = genres.Where(t.Genres.Contains).Sum(x => weight.GetValueOrDefault(x)) + tags.Where(t.Tags.Contains).Sum(x => weight.GetValueOrDefault("#" + x)) * .7; var same = people.Overlaps(t.People);
            if (common <= 0 && !same) continue;
            var theirs = t.Genres.Sum(x => weight.GetValueOrDefault(x)) + t.Tags.Sum(x => weight.GetValueOrDefault("#" + x)) * .7;
            var score = (full + theirs > 0 ? 2 * common / (full + theirs) : 0) + (same ? .35 : 0) + (year is { } y && t.Year is { } ty ? Math.Max(0, .12 - Math.Abs(y - ty) * .004) : 0) + t.Rating / 100;
            scored.Add((t.Id, score, same, t.Work));
        }
        // The same author four times at most, and one form of each book.
        var picked = new List<int>(); var ofAuthor = 0; HashSet<int> works = [];
        foreach (var s in scored.OrderByDescending(s => s.Score)) { if (picked.Count >= most * 2) break; if (s.Same && ofAuthor++ >= 4 || s.Work is { } w && !works.Add(w)) continue; picked.Add(s.Id); }
        var seen = await db.Series.AsNoTracking().Where(s => picked.Contains(s.Id)).For(users.SeesAdult(uid)).ToListAsync(ct);
        return await BrowseEndpoints.Cards(db, uid, [.. seen.OrderBy(s => picked.IndexOf(s.Id)).Take(most)], ct);
    }
}
