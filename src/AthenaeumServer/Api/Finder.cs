using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Api;

/// <summary>
/// What somebody looks for: a genre, a language, a length, a state… Everything is optional, and everything that is said must be true at the same time.
/// Inside one of them, "a|b" means one or the other, and a "-" in front means none of them ("-Horror|Thriller").
/// </summary>
public sealed class Filter
{
    public string? Lib { get; set; }
    public string? Kind { get; set; }
    public string? Q { get; set; }
    public string? Letter { get; set; }
    public string? Genre { get; set; }
    public string? Tag { get; set; }
    public string? Author { get; set; }
    public string? Artist { get; set; }
    public string? Narrator { get; set; }
    public string? Publisher { get; set; }
    public string? Language { get; set; }
    /// <summary>"manga", "manhwa" or "manhua".</summary>
    public string? Origin { get; set; }
    public string? Status { get; set; }
    public string? Age { get; set; }
    public string? Format { get; set; }
    /// <summary>"want", "reading", "finished", "unread", "paused", "dropped".</summary>
    public string? State { get; set; }
    /// <summary>What a page does not have: "cover", "summary", "genres", "author", "year", "language", "rating", "publisher".</summary>
    public string? Missing { get; set; }
    public int? From { get; set; }
    public int? To { get; set; }
    public int? MinPages { get; set; }
    public int? MaxPages { get; set; }
    public double? MinHours { get; set; }
    public double? MaxHours { get; set; }
    public double? Rating { get; set; }
    /// <summary>Came in during the last days, as many as this.</summary>
    public int? Days { get; set; }
    /// <summary>Series with a volume that is not there between two that are.</summary>
    public bool? Holes { get; set; }
    /// <summary>A field of the house: "lent:Marie|Paul", or "lent:*" for what has something there.</summary>
    public string? Own { get; set; }
    /// <summary>One card for a book in all its forms (text, recording, translation) when each is alone in its folder: the text first.</summary>
    public bool? One { get; set; }
}

public static class Finder
{
    /// <summary>What a person may see of all libraries, or of those that are asked for.</summary>
    public static IQueryable<Series> Within(AppDb db, UserService users, int uid, string? libraries)
    {
        var mine = users.AllowedLibraryIds(uid);
        var asked = Numbers(libraries);
        var libs = asked.Count == 0 ? mine.ToList() : mine.Where(asked.Contains).ToList();
        return db.Series.AsNoTracking().Where(s => libs.Contains(s.LibraryId)).For(users.SeesAdult(uid));
    }

    private static List<int> Numbers(string? text) => (text ?? "").Split([',', '|'], StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, out var n) ? n : 0).Where(n => n > 0).Take(200).ToList();

    /// <summary>"-a|b" is (not, [a, b]). Nobody needs fifty at once.</summary>
    private static (bool Not, List<string> Any) Words(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return (false, []);
        var not = text.StartsWith('-');
        return (not, (not ? text[1..] : text).Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(50).ToList());
    }

    private static string Like(string word) => word.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    /// <summary>One name in "A, B, C", whole: "Fantasy" does not find "Science Fantasy".</summary>
    private static string InList(string word) => $"%, {Like(word)}, %";

    /// <summary>Several "or" on one column, as one condition the database understands.</summary>
    private static IQueryable<Series> Any(IQueryable<Series> query, string? text, Func<string, System.Linq.Expressions.Expression<Func<Series, bool>>> one)
    {
        var (not, words) = Words(text);
        if (words.Count == 0) return query;
        var s = System.Linq.Expressions.Expression.Parameter(typeof(Series), "s");
        System.Linq.Expressions.Expression? all = null;
        foreach (var w in words)
        {
            var test = one(w);
            var body = new Swap(test.Parameters[0], s).Visit(test.Body)!;
            all = all == null ? body : System.Linq.Expressions.Expression.OrElse(all, body);
        }
        if (not) all = System.Linq.Expressions.Expression.Not(all!);
        return query.Where(System.Linq.Expressions.Expression.Lambda<Func<Series, bool>>(all!, s));
    }

    private sealed class Swap(System.Linq.Expressions.ParameterExpression from, System.Linq.Expressions.ParameterExpression to) : System.Linq.Expressions.ExpressionVisitor
    {
        protected override System.Linq.Expressions.Expression VisitParameter(System.Linq.Expressions.ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }

    public static IQueryable<Series> Apply(IQueryable<Series> query, Filter f, AppDb db, int uid)
    {
        if (!string.IsNullOrWhiteSpace(f.Q))
            foreach (var token in NameParser.Normalize(f.Q).Split(' ', StringSplitOptions.RemoveEmptyEntries))
                query = query.Where(s => s.SearchText.Contains(token));
        if (!string.IsNullOrWhiteSpace(f.Letter))
        {
            var l = f.Letter.ToLowerInvariant();
            query = l == "#" ? query.Where(s => string.Compare(s.SortName, "a") < 0) : query.Where(s => s.SortName.StartsWith(l));
        }
        query = Any(query, f.Kind, w => Enum.TryParse<LibraryKind>(w, true, out var k) ? s => s.Library!.Kind == k : s => false);
        // Genres that are only written on the books of a series count for it.
        query = Any(query, f.Genre, w => { var g = InList(w); return s => EF.Functions.Like(", " + s.Genres + ", ", g, "\\") || (s.Genres == null || s.Genres == "") && s.Items.Any(i => EF.Functions.Like(", " + i.Genres + ", ", g, "\\")); });
        query = Any(query, f.Tag, w => { var g = InList(w); return s => EF.Functions.Like(", " + s.Tags + ", ", g, "\\") || s.Items.Any(i => EF.Functions.Like(", " + i.Tags + ", ", g, "\\")); });
        query = Any(query, f.Author, w => { var g = InList(w); return s => EF.Functions.Like(", " + s.Authors + ", ", g, "\\") || s.Items.Any(i => EF.Functions.Like(", " + i.Authors + ", ", g, "\\")); });
        query = Any(query, f.Artist, w => { var g = InList(w); return s => EF.Functions.Like(", " + s.Artists + ", ", g, "\\") || s.Items.Any(i => EF.Functions.Like(", " + i.Artists + ", ", g, "\\")); });
        query = Any(query, f.Narrator, w => { var g = InList(w); return s => EF.Functions.Like(", " + s.Narrators + ", ", g, "\\") || s.Items.Any(i => EF.Functions.Like(", " + i.Narrators + ", ", g, "\\")); });
        query = Any(query, f.Publisher, w => { var g = Like(w); return s => s.Publisher != null && EF.Functions.Like(s.Publisher, g, "\\") || s.Items.Any(i => i.Publisher != null && EF.Functions.Like(i.Publisher, g, "\\")); });
        // "fr" finds "fr", "fr-CA" and what is written "fre" in some files.
        query = Any(query, f.Language, w => { var g = Like(w) + "%"; return s => s.Language != null && EF.Functions.Like(s.Language, g, "\\") || s.Language == null && s.Items.Any(i => i.Language != null && EF.Functions.Like(i.Language, g, "\\")); });
        // In a manga library, what no source knows is taken for a manga; in one of manhwa, for a manhwa.
        query = Any(query, f.Origin, w => w switch
        {
            "manga" => s => s.Origin == "jp" || (s.Origin == null || s.Origin == "") && s.Library!.Kind == LibraryKind.Manga && s.Library.Category != "manhwa",
            "manhwa" => s => s.Origin == "kr" || (s.Origin == null || s.Origin == "") && s.Library!.Kind == LibraryKind.Manga && s.Library.Category == "manhwa",
            "manhua" => s => s.Origin == "cn" || s.Origin == "tw" || s.Origin == "hk",
            _ => s => false,
        });
        query = Any(query, f.Status, w => { var g = Like(w); return s => s.Status != null && EF.Functions.Like(s.Status, g, "\\"); });
        query = Any(query, f.Age, w => { var g = Like(w); return s => s.AgeRating != null && EF.Functions.Like(s.AgeRating, g, "\\"); });
        query = Any(query, f.Format, w =>
        {
            var ext = "%." + Like(w);
            // An audiobook in a folder has the format of its files.
            return w is "mp3" or "m4a" or "m4b" or "flac" or "ogg" or "opus" or "aac" or "wma" or "wav"
                ? s => s.Items.Any(i => EF.Functions.Like(i.Path, ext, "\\") || db.AudioTracks.Any(t => t.ItemId == i.Id && EF.Functions.Like(t.Path, ext, "\\")))
                : s => s.Items.Any(i => EF.Functions.Like(i.Path, ext, "\\"));
        });
        query = Any(query, f.State, w => w switch
        {
            "want" => s => db.WantedBooks.Any(x => x.UserId == uid && s.Items.Any(i => i.Id == x.ItemId)),
            "finished" => s => s.ItemCount > 0 && db.Progress.Count(p => p.UserId == uid && p.SeriesId == s.Id && p.Finished) >= s.ItemCount,
            "reading" => s => db.Progress.Any(p => p.UserId == uid && p.SeriesId == s.Id) && db.Progress.Count(p => p.UserId == uid && p.SeriesId == s.Id && p.Finished) < s.ItemCount,
            "unread" => s => !db.Progress.Any(p => p.UserId == uid && p.SeriesId == s.Id),
            "paused" => s => db.BookReads.Any(r => r.UserId == uid && r.SeriesId == s.Id && r.State == ReadState.Paused),
            "dropped" => s => db.BookReads.Any(r => r.UserId == uid && r.SeriesId == s.Id && r.State == ReadState.Dropped),
            _ => s => false,
        });
        query = Any(query, f.Missing, w => w switch
        {
            "cover" => s => s.CoverKey == null,
            "summary" => s => (s.Summary == null || s.Summary == "") && !s.Items.Any(i => i.Summary != null && i.Summary != ""),
            "genres" => s => (s.Genres == null || s.Genres == "") && !s.Items.Any(i => i.Genres != null && i.Genres != ""),
            "author" => s => (s.Authors == null || s.Authors == "") && !s.Items.Any(i => i.Authors != null && i.Authors != ""),
            "year" => s => s.Year == null,
            "language" => s => (s.Language == null || s.Language == "") && !s.Items.Any(i => i.Language != null && i.Language != ""),
            "rating" => s => s.Rating == null,
            "publisher" => s => (s.Publisher == null || s.Publisher == "") && !s.Items.Any(i => i.Publisher != null && i.Publisher != ""),
            _ => s => false,
        });
        if (f.From is { } from) query = query.Where(s => s.Year >= from || s.Items.Any(i => i.Year >= from));
        if (f.To is { } to) query = query.Where(s => s.Year <= to || s.Year == null && s.Items.Any(i => i.Year <= to));
        // The length is that of one book: a series of thirty short ones is not a long book.
        if (f.MinPages is { } minp) query = query.Where(s => s.Items.Any(i => i.PageCount >= minp));
        if (f.MaxPages is { } maxp) query = query.Where(s => s.Items.Any(i => i.PageCount > 0 && i.PageCount <= maxp));
        if (f.MinHours is { } minh) query = query.Where(s => s.Items.Any(i => i.Duration >= minh * 3600));
        if (f.MaxHours is { } maxh) query = query.Where(s => s.Items.Any(i => i.Duration > 0 && i.Duration <= maxh * 3600));
        if (f.Rating is { } r) query = query.Where(s => s.Rating >= r);
        if (f.Days is > 0 and var days) { var since = DateTime.UtcNow.AddDays(-Math.Min(days, 36500)); query = query.Where(s => s.Items.Any(i => i.AddedAt >= since)); }
        if (f.Own is { Length: > 2 } own && own.IndexOf(':') is > 0 and var colon && Care.OwnFields.Good(own[..colon]))
        {
            var path = "$." + own[..colon];
            query = own[(colon + 1)..] == "*" ? query.Where(s => s.Items.Any(i => AppDb.Json(i.Extra, path) != null)) : Any(query, own[(colon + 1)..], w => { var g = Like(w); return s => s.Items.Any(i => EF.Functions.Like(AppDb.Json(i.Extra, path)!, g, "\\")); });
        }
        if (f.Holes == true)
        {
            var holed = db.Items.Where(i => i.Number >= 1 && !i.IsSpecial && (i.NumberKind == NumberKind.Volume || i.NumberKind == NumberKind.Issue || i.NumberKind == NumberKind.Chapter))
                .GroupBy(i => new { i.SeriesId, i.NumberKind })
                // Volumes are counted from the first; the issues and the chapters from where they begin here.
                .Where(g => g.Select(i => (int)i.Number!).Distinct().Count() < g.Max(i => (int)i.Number!) - (g.Key.NumberKind == NumberKind.Volume ? 0 : g.Min(i => (int)i.Number!) - 1))
                .Select(g => g.Key.SeriesId);
            query = query.Where(s => holed.Contains(s.Id));
        }
        return query;
    }

    /// <summary>One or two orders: "author,year". What is left is by name.</summary>
    public static IQueryable<Series> Order(IQueryable<Series> query, AppDb db, int uid, string sort, bool desc, string? then = null, bool thenDesc = false)
    {
        if (sort == "random") return query.OrderBy(s => EF.Functions.Random());
        IOrderedQueryable<Series>? o = null;
        foreach (var (key, down) in new[] { (sort, desc), (then ?? "", thenDesc) })
        {
            if (key.Length == 0 || key == sort && o != null) continue;
            IOrderedQueryable<Series> By<T>(System.Linq.Expressions.Expression<Func<Series, T>> k, bool d) => o == null ? d ? query.OrderByDescending(k) : query.OrderBy(k) : d ? o.ThenByDescending(k) : o.ThenBy(k);
            switch (key)
            {
                // What came in on one day is in the order of its release.
                case "added": o = By(s => s.AddedAt.Date, down); o = By(s => s.Year, down); o = By(s => s.AddedAt, down); break;
                case "updated": o = By(s => s.Items.Max(i => (DateTime?)i.AddedAt), down); break;
                // By its last episode, or by the year of its last volume.
                case "released":
                    if (!down) o = By(s => (s.Items.Max(i => i.PublishedAt != null ? i.PublishedAt.Value.Year : i.Year) ?? s.Year) == null, false);
                    o = By(s => s.Items.Max(i => i.PublishedAt != null ? i.PublishedAt.Value.Year : i.Year) ?? s.Year, down); o = By(s => s.Items.Max(i => i.PublishedAt), down); break;
                case "year": if (!down) o = By(s => s.Year == null, false); o = By(s => s.Year, down); break;
                case "count": o = By(s => s.ItemCount, down); break;
                case "rating": if (!down) o = By(s => s.Rating == null, false); o = By(s => s.Rating, down); break;
                // The one of the cover, then in the order of the names. Those that have none are last.
                case "author": if (!down) o = By(s => s.Authors == null || s.Authors == "", false); o = By(s => s.Authors, down); break;
                case "length": if (!down) o = By(s => s.TotalDuration == 0 && s.TotalPages == 0, false); o = By(s => s.TotalDuration, down); o = By(s => s.TotalPages, down); break;
                case "size": o = By(s => s.Items.Sum(i => i.Size), down); break;
                case "progress": o = By(s => s.ItemCount == 0 ? 0 : db.Progress.Count(p => p.UserId == uid && p.SeriesId == s.Id && p.Finished) * 1.0 / s.ItemCount, down); o = By(s => db.Progress.Any(p => p.UserId == uid && p.SeriesId == s.Id), down); break;
                case "read": o = By(s => db.Progress.Where(p => p.UserId == uid && p.SeriesId == s.Id).Max(p => (DateTime?)p.UpdatedAt), down); break;
                default: o = By(s => s.SortName, down); break;
            }
        }
        return (o ?? query.OrderBy(s => s.SortName)).ThenBy(s => s.SortName).ThenBy(s => s.Id);
    }

    /// <summary>The cards that go behind another one of the same book, and what each that stays also is.</summary>
    internal static async Task<(HashSet<int> Drop, Dictionary<int, List<LibraryKind>> Also)> FormsAsync(AppDb db, IQueryable<Series> query, CancellationToken ct)
    {
        var alone = await query.Where(s => s.ItemCount == 1).SelectMany(s => s.Items, (s, i) => new { s.Id, i.WorkId, s.Library!.Kind, s.CoverKey }).Where(x => x.WorkId != null).ToListAsync(ct);
        HashSet<int> drop = []; Dictionary<int, List<LibraryKind>> also = [];
        foreach (var g in alone.GroupBy(x => x.WorkId).Where(g => g.Count() > 1))
        {
            var first = g.OrderBy(x => x.Kind == LibraryKind.Audiobook).ThenBy(x => x.CoverKey == null).ThenBy(x => x.Id).First();
            foreach (var x in g) if (x.Id != first.Id) drop.Add(x.Id);
            also[first.Id] = [.. g.Select(x => x.Kind).Distinct()];
        }
        return (drop, also);
    }

    private sealed record Choice(string Name, int Count);

    public static void MapFind(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/find").RequireAuthorization();

        // Everything that answers to a filter, in one library or in all of them. limit=0 returns everything.
        api.MapGet("", async ([AsParameters] Filter f, HttpContext ctx, UserService users, AppDb db, CancellationToken ct,
            string sort = "name", string dir = "asc", string? then = null, string? thenDir = null, int offset = 0, int limit = 100) =>
        {
            var uid = ctx.User.UserId();
            var query = Apply(Within(db, users, uid, f.Lib), f, db, uid);
            (HashSet<int> Drop, Dictionary<int, List<LibraryKind>> Also)? forms = f.One == true ? await FormsAsync(db, query, ct) : null;
            if (forms is { Drop.Count: > 0 }) { var drop = forms.Value.Drop; query = query.Where(s => !drop.Contains(s.Id)); }
            // The same series in two languages is one answer; and, where a card stands for all its forms, its text and its recording too.
            var faces = await Families.FacesAsync(db, users, uid, query, ct, apart: f.One != true); query = faces.Of(query);
            var total = await query.CountAsync(ct);
            var sorted = Order(query, db, uid, sort, dir.Equals("desc", StringComparison.OrdinalIgnoreCase), then, "desc".Equals(thenDir, StringComparison.OrdinalIgnoreCase));
            if (offset > 0) sorted = sorted.Skip(offset);
            if (limit > 0) sorted = sorted.Take(Math.Min(limit, 1000));
            var cards = await BrowseEndpoints.Cards(db, uid, await sorted.ToListAsync(ct), ct);
            return Results.Ok(new PagedDto<SeriesCardDto>(total, [.. cards.Select(c => c with { Also = forms?.Also.GetValueOrDefault(c.Id) ?? faces.Also.GetValueOrDefault(c.Id) ?? c.Also, Tongues = faces.Tongues.GetValueOrDefault(c.Id) ?? c.Tongues })]));
        });

        // The genres that are here, with a few covers of each; a cover stands for one genre only, as long as there are others.
        api.MapGet("/genres", async (HttpContext ctx, UserService users, AppDb db, CancellationToken ct) =>
        {
            var mine = Within(db, users, ctx.User.UserId(), null);
            var rows = await mine.Select(s => new { s.Id, s.Genres, s.CoverKey, s.Rating }).ToListAsync(ct);
            var bare = (await db.Items.AsNoTracking().Where(i => i.Genres != null && i.Genres != "" && mine.Any(s => s.Id == i.SeriesId && (s.Genres == null || s.Genres == ""))).Select(i => new { i.SeriesId, i.Genres }).ToListAsync(ct)).ToLookup(i => i.SeriesId, i => i.Genres!);
            Dictionary<string, (int Count, List<(double Rating, string Cover)> Covers)> all = new(StringComparer.OrdinalIgnoreCase);
            foreach (var r in rows)
                foreach (var g in (string.IsNullOrEmpty(r.Genres) ? bare[r.Id].SelectMany(x => x.Split(',')) : r.Genres.Split(',')).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (!all.TryGetValue(g, out var had)) had = (0, []);
                    if (r.CoverKey != null) had.Covers.Add((r.Rating ?? 0, r.CoverKey));
                    all[g] = (had.Count + 1, had.Covers);
                }
            HashSet<string> shown = []; List<GenreTile> tiles = [];
            foreach (var (name, (count, covers)) in all.OrderBy(x => x.Value.Count))
            {
                var mineFirst = covers.OrderBy(c => shown.Contains(c.Cover)).ThenByDescending(c => c.Rating).Take(3).Select(c => c.Cover).ToList();
                shown.UnionWith(mineFirst); tiles.Add(new(name, count, mineFirst));
            }
            return Results.Ok(tiles.OrderByDescending(g => g.Count).ThenBy(g => g.Name));
        });

        // What there is to choose from, with how many of each: a filter never offers what is not there.
        api.MapGet("/choices", async (HttpContext ctx, UserService users, AppDb db, CancellationToken ct, string? lib = null) =>
        {
            var uid = ctx.User.UserId();
            var mine = Within(db, users, uid, lib);
            var rows = await mine.Select(s => new { s.Id, s.Library!.Kind, s.Library.Category, s.Genres, s.Tags, s.Publisher, s.Language, s.Origin, s.Status, s.AgeRating, s.Year }).ToListAsync(ct);
            // What is only written on the books of a series counts once for it.
            var books = await db.Items.AsNoTracking().Where(i => mine.Any(s => s.Id == i.SeriesId)).Select(i => new { i.SeriesId, i.Genres, i.Tags, i.Publisher, i.Language, i.Year, i.FileName, i.Format, i.PageCount, i.Duration }).ToListAsync(ct);
            var of = books.ToLookup(b => b.SeriesId);
            static IEnumerable<string> Parts(string? s) => (s ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            List<Choice> Count(IEnumerable<IEnumerable<string>> each, int most) => each.SelectMany(x => x.Distinct(StringComparer.OrdinalIgnoreCase)).GroupBy(x => x, StringComparer.OrdinalIgnoreCase)
                .Select(g => new Choice(g.GroupBy(x => x).MaxBy(x => x.Count())!.Key, g.Count())).OrderByDescending(c => c.Count).ThenBy(c => c.Name).Take(most).ToList();
            var folders = await (from t in db.AudioTracks.AsNoTracking() join i in db.Items on t.ItemId equals i.Id where t.Index == 0 && mine.Any(s => s.Id == i.SeriesId) select new { i.SeriesId, t.Path }).ToListAsync(ct);
            var years = rows.Select(r => r.Year).Concat(books.Select(b => b.Year)).Where(y => y is > 0 and < 2200).ToList();
            return Results.Ok(new
            {
                total = rows.Count,
                genres = Count(rows.Select(r => string.IsNullOrEmpty(r.Genres) ? of[r.Id].SelectMany(b => Parts(b.Genres)) : Parts(r.Genres)), 400),
                tags = Count(rows.Select(r => Parts(r.Tags).Concat(of[r.Id].SelectMany(b => Parts(b.Tags)))), 200),
                publishers = Count(rows.Select(r => of[r.Id].Select(b => b.Publisher).Append(r.Publisher).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!)), 300),
                languages = Count(rows.Select(r => (r.Language != null ? [r.Language] : of[r.Id].Select(b => b.Language)).Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l!.Split('-', '_')[0].ToLowerInvariant())), 60),
                origins = Count(rows.Where(r => r.Kind == LibraryKind.Manga).Select(r => Media.Reading.Type(r.Origin) ?? (string.IsNullOrEmpty(r.Origin) ? r.Category == "manhwa" ? "manhwa" : "manga" : "")).Select(o => o.Length == 0 ? Array.Empty<string>() : [o]), 3),
                statuses = Count(rows.Select(r => string.IsNullOrWhiteSpace(r.Status) ? Array.Empty<string>() : [r.Status]), 20),
                ages = Count(rows.Select(r => string.IsNullOrWhiteSpace(r.AgeRating) ? Array.Empty<string>() : [r.AgeRating]), 30),
                formats = Count(books.Where(b => b.Format != ItemFormat.ImageFolder).Select(b => (b.SeriesId, Ext: Ext(b.FileName))).Concat(folders.Select(t => (t.SeriesId, Ext: Ext(t.Path)))).Where(x => x.Ext.Length > 0)
                    .GroupBy(x => x.SeriesId).Select(g => g.Select(x => x.Ext)), 30),
                years = years.Count == 0 ? null : new { from = years.Min(), to = years.Max() },
                pages = books.Count == 0 ? 0 : books.Max(b => b.PageCount), hours = books.Count == 0 ? 0 : Math.Ceiling(books.Max(b => b.Duration) / 3600),
            });
        });
    }

    private sealed record GenreTile(string Name, int Count, List<string> Covers);

    internal static string Ext(string? file) => Path.GetExtension(file ?? "").TrimStart('.').ToLowerInvariant() is { Length: > 0 and <= 5 } e && e.All(char.IsAsciiLetterOrDigit) && !e.All(char.IsAsciiDigit) ? e : "";
}
