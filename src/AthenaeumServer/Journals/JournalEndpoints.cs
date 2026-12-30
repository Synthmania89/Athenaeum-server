using AthenaeumServer.Api;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Journals;

public record ReadInput(int? ItemId, ReadState? State, DateTime? StartedAt, DateTime? EndedAt, double? Rating, string? Note, bool? NoStart = null, bool? NoEnd = null);
public record SessionInput(int? ItemId, DateTime? StartedAt, int? Seconds, double? From, double? To, int? Pages);
public record BookStateInput(string State);
public record JournalSwitch(bool On);

/// <summary>One reading, as its owner sees it. <paramref name="Item"/> is missing when the book left the library, or is closed to that account now.</summary>
public record ReadDto(int Id, ContinueDto? Item, int ItemId, string Title, string? Maker, LibraryKind Kind, ReadState State, DateTime? StartedAt, DateTime? EndedAt, DateTime At,
    double Percent, int Seconds, int Sessions, int Pages, int Nth, double? Rating, string? Note, bool ByHand);
public record SessionDto(int Id, int ItemId, int ReadId, DateTime StartedAt, DateTime EndedAt, int Seconds, double From, double To, int Pages, string Via, string? Title = null, string? Cover = null);

/// <summary>
/// The journal of each person: <c>/api/me/reads</c>, <c>/api/me/sessions</c>, <c>/api/me/wanted</c>. Everything here is about whoever asks, and nobody
/// else: there is no address for the journal of another account, administrators included.
/// </summary>
public static class JournalEndpoints
{
    /// <summary>The seconds the whole book would take at the pace this person reads it; null until enough of it was read to tell.</summary>
    private static async Task<double?> PaceAsync(IQueryable<ReadingSession> mine, CancellationToken ct)
    {
        var on = mine.Where(x => x.To > x.From && x.Seconds > 30);
        var (seconds, part) = (await on.SumAsync(x => (double)x.Seconds, ct), await on.SumAsync(x => x.To - x.From, ct));
        return seconds >= 600 && part >= .02 ? Math.Round(Math.Clamp(seconds / part, 60, 3_000_000)) : null;
    }

    /// <summary>What a person wants to read, the last one they thought of first.</summary>
    internal static async Task<List<ContinueDto>> WantedAsync(AppDb db, UserService users, int uid, int limit, CancellationToken ct)
    {
        var ids = await db.WantedBooks.AsNoTracking().Where(x => x.UserId == uid).OrderByDescending(x => x.At).Take(limit).Select(x => x.ItemId).ToListAsync(ct);
        if (ids.Count == 0) return [];
        var cards = await CardsAsync(db, users, uid, ids, ct);
        return ids.Where(cards.ContainsKey).Select(i => cards[i]).ToList();
    }

    private static readonly DateTime Oldest = new(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static void MapJournal(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api/me").RequireAuthorization();

        me.MapGet("/journal", async (HttpContext ctx, AppDb db, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            var mine = db.ReadingSessions.AsNoTracking().Where(x => x.UserId == uid);
            return Results.Ok(new
            {
                on = !await db.Users.Where(u => u.Id == uid).Select(u => u.NoJournal).FirstOrDefaultAsync(ct),
                reads = await db.BookReads.CountAsync(x => x.UserId == uid, ct), sessions = await mine.CountAsync(ct),
                seconds = await mine.SumAsync(x => (long)x.Seconds, ct), since = await mine.MinAsync(x => (DateTime?)x.StartedAt, ct),
            });
        });
        me.MapPut("/journal", async (JournalSwitch input, HttpContext ctx, AppDb db, Journal journal, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            await db.Users.Where(u => u.Id == uid).ExecuteUpdateAsync(s => s.SetProperty(u => u.NoJournal, !input.On), ct);
            journal.Forget(uid);
            return Results.NoContent();
        });
        me.MapDelete("/journal", async (HttpContext ctx, AppDb db, Journal journal, CancellationToken ct) => { await journal.EraseAsync(db, ctx.User.UserId(), false, ct); return Results.NoContent(); });
        me.MapGet("/journal/export", async (HttpContext ctx, AppDb db, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            var reads = await db.BookReads.AsNoTracking().Where(x => x.UserId == uid).OrderBy(x => x.Id).ToListAsync(ct);
            var moments = (await db.ReadingSessions.AsNoTracking().Where(x => x.UserId == uid).OrderBy(x => x.StartedAt).ToListAsync(ct)).ToLookup(x => x.ReadId);
            ctx.Response.Headers.ContentDisposition = "attachment; filename=\"reading-journal.json\"";
            return Results.Ok(reads.Select(r => new
            {
                r.Title, r.Maker, r.Kind, r.State, r.StartedAt, r.EndedAt, r.Percent, r.Rating, r.Note,
                sessions = moments[r.Id].Select(m => new { m.StartedAt, m.EndedAt, m.Seconds, m.From, m.To, m.Pages, m.Via }),
            }));
        });

        // ------------------------------------------------------------ readings
        me.MapGet("/reads", async (HttpContext ctx, AppDb db, UserService users, CancellationToken ct, string? state = null, int? year = null, string? q = null, int? item = null, string? order = null, int offset = 0, int limit = 60) =>
        {
            var uid = ctx.User.UserId(); var mine = db.BookReads.AsNoTracking().Where(x => x.UserId == uid);
            var years = await mine.Where(x => x.State == ReadState.Finished && x.EndedAt != null).GroupBy(x => x.EndedAt!.Value.Year).Select(g => new { year = g.Key, count = g.Count() }).OrderByDescending(g => g.year).ToListAsync(ct);
            if (item != null) mine = mine.Where(x => x.ItemId == item);
            if (Enum.TryParse<ReadState>(state, true, out var s)) mine = mine.Where(x => x.State == s);
            if (year is > 1900 and < 3000) { var from = new DateTime(year.Value, 1, 1, 0, 0, 0, DateTimeKind.Utc); var to = from.AddYears(1); mine = mine.Where(x => (x.EndedAt ?? x.At) >= from && (x.EndedAt ?? x.At) < to); }
            if (!string.IsNullOrWhiteSpace(q)) { var like = $"%{q.Trim().Replace("%", "").Replace("_", "")}%"; mine = mine.Where(x => EF.Functions.Like(x.Title, like) || EF.Functions.Like(x.Maker!, like)); }
            var total = await mine.CountAsync(ct);
            // Those without a date come last, whatever the order.
            var sorted = order == "oldest" ? mine.OrderBy(x => x.EndedAt == null && x.State == ReadState.Finished).ThenBy(x => x.EndedAt ?? x.At) : mine.OrderBy(x => x.EndedAt == null && x.State == ReadState.Finished).ThenByDescending(x => x.EndedAt ?? x.At);
            var page = await sorted.ThenByDescending(x => x.Id).Skip(Math.Max(0, offset)).Take(Math.Clamp(limit, 1, 200)).ToListAsync(ct);
            return Results.Ok(new { total, years, reads = await TellAsync(db, users, uid, page, ct) });
        });
        me.MapPost("/reads", async (ReadInput input, HttpContext ctx, AppDb db, UserService users, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            if (input.ItemId is not { } id || await MineAsync(db, users, uid, id, ct) is not { } i) return Results.NotFound();
            var r = Journal.Of(i, uid); r.ByHand = true; r.State = input.State ?? ReadState.Finished; r.Percent = r.State == ReadState.Finished ? 1 : 0;
            if (Change(r, input) is { } wrong) return Results.BadRequest(new { error = wrong });
            r.At = r.EndedAt ?? r.StartedAt ?? DateTime.UtcNow;
            db.BookReads.Add(r); await db.SaveChangesAsync(ct);
            return Results.Ok((await TellAsync(db, users, uid, [r], ct))[0]);
        });
        me.MapPut("/reads/{id:int}", async (int id, ReadInput input, HttpContext ctx, AppDb db, UserService users, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            if (await db.BookReads.FirstOrDefaultAsync(x => x.Id == id && x.UserId == uid, ct) is not { } r) return Results.NotFound();
            if (input.State is { } s) r.State = s;
            if (Change(r, input) is { } wrong) return Results.BadRequest(new { error = wrong });
            await db.SaveChangesAsync(ct);
            return Results.Ok((await TellAsync(db, users, uid, [r], ct))[0]);
        });
        me.MapDelete("/reads/{id:int}", async (int id, HttpContext ctx, AppDb db, Journal journal, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            if (await db.BookReads.Where(x => x.Id == id && x.UserId == uid).ExecuteDeleteAsync(ct) == 0) return Results.NotFound();
            await db.ReadingSessions.Where(x => x.ReadId == id && x.UserId == uid).ExecuteDeleteAsync(ct);
            journal.Forget(uid);
            return Results.NoContent();
        });

        // ------------------------------------------------------------ moments
        me.MapGet("/sessions", async (HttpContext ctx, AppDb db, UserService users, CancellationToken ct, int? item = null, DateTime? from = null, DateTime? to = null, int offset = 0, int limit = 100) =>
        {
            var uid = ctx.User.UserId(); var mine = db.ReadingSessions.AsNoTracking().Where(x => x.UserId == uid);
            if (item != null) mine = mine.Where(x => x.ItemId == item);
            if (from is { } a) { var x0 = a.ToUniversalTime(); mine = mine.Where(x => x.StartedAt >= x0); }
            if (to is { } b) { var x1 = b.ToUniversalTime(); mine = mine.Where(x => x.StartedAt < x1); }
            var total = await mine.CountAsync(ct); var seconds = await mine.SumAsync(x => (long)x.Seconds, ct);
            var page = await mine.OrderByDescending(x => x.StartedAt).ThenByDescending(x => x.Id).Skip(Math.Max(0, offset)).Take(Math.Clamp(limit, 1, 500)).ToListAsync(ct);
            var reads = page.Select(x => x.ReadId).Distinct().ToList();
            var names = await db.BookReads.AsNoTracking().Where(r => r.UserId == uid && reads.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Title, ct);
            var covers = await CardsAsync(db, users, uid, page.Select(x => x.ItemId), ct);
            return Results.Ok(new { total, seconds, sessions = page.Select(x => Dto(x, names.GetValueOrDefault(x.ReadId), covers.GetValueOrDefault(x.ItemId)?.Item.Cover)) });
        });
        me.MapPost("/sessions", async (SessionInput input, HttpContext ctx, AppDb db, UserService users, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            if (input.ItemId is not { } id || await MineAsync(db, users, uid, id, ct) is not { } i) return Results.NotFound();
            var x = new ReadingSession { UserId = uid, ItemId = id, Via = "hand" };
            if (Change(x, input) is { } wrong) return Results.BadRequest(new { error = wrong });
            var read = await db.BookReads.Where(r => r.UserId == uid && r.ItemId == id).OrderByDescending(r => r.Id).FirstOrDefaultAsync(ct);
            if (read == null) { read = Journal.Of(i, uid); read.ByHand = true; read.StartedAt = x.StartedAt; read.At = x.EndedAt; read.Percent = x.To; db.BookReads.Add(read); await db.SaveChangesAsync(ct); }
            x.ReadId = read.Id; db.ReadingSessions.Add(x); await db.SaveChangesAsync(ct);
            return Results.Ok(Dto(x, read.Title, null));
        });
        me.MapPut("/sessions/{id:int}", async (int id, SessionInput input, HttpContext ctx, AppDb db, Journal journal, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            if (await db.ReadingSessions.FirstOrDefaultAsync(x => x.Id == id && x.UserId == uid, ct) is not { } x) return Results.NotFound();
            if (Change(x, input) is { } wrong) return Results.BadRequest(new { error = wrong });
            await db.SaveChangesAsync(ct); journal.Forget(uid);
            return Results.Ok(Dto(x, null, null));
        });
        me.MapDelete("/sessions/{id:int}", async (int id, HttpContext ctx, AppDb db, Journal journal, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            var n = await db.ReadingSessions.Where(x => x.Id == id && x.UserId == uid).ExecuteDeleteAsync(ct); journal.Forget(uid);
            return n == 0 ? Results.NotFound() : Results.NoContent();
        });

        // ------------------------------------------------------------ to read
        me.MapGet("/wanted", async (HttpContext ctx, AppDb db, UserService users, CancellationToken ct, int limit = 200) =>
        {
            return Results.Ok(await WantedAsync(db, users, ctx.User.UserId(), Math.Clamp(limit, 1, 1000), ct));
        });

        // ------------------------------------------------------------ about one book
        var book = app.MapGroup("/api/items/{id:int}").RequireAuthorization();
        book.MapGet("/journal", async (int id, HttpContext ctx, AppDb db, UserService users, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            if (await MineAsync(db, users, uid, id, ct) == null) return Results.NotFound();
            var reads = await db.BookReads.AsNoTracking().Where(x => x.UserId == uid && x.ItemId == id).OrderByDescending(x => x.Id).ToListAsync(ct);
            var mine = db.ReadingSessions.AsNoTracking().Where(x => x.UserId == uid && x.ItemId == id);
            return Results.Ok(new
            {
                state = await StateAsync(db, uid, id, reads.FirstOrDefault(), ct), reads = await TellAsync(db, users, uid, reads, ct),
                sessions = await mine.CountAsync(ct), seconds = await mine.SumAsync(x => (long)x.Seconds, ct), last = await mine.MaxAsync(x => (DateTime?)x.EndedAt, ct),
                pace = await PaceAsync(mine, ct),
            });
        });
        // "Read" and "not read" go through the place in the book, like before; these are the other answers to "where are you with it?".
        book.MapPut("/state", async (int id, BookStateInput input, HttpContext ctx, AppDb db, UserService users, CancellationToken ct) =>
        {
            var uid = ctx.User.UserId();
            if (await MineAsync(db, users, uid, id, ct) is not { } i) return Results.NotFound();
            var read = await db.BookReads.Where(x => x.UserId == uid && x.ItemId == id).OrderByDescending(x => x.Id).FirstOrDefaultAsync(ct);
            var wanted = await db.WantedBooks.FirstOrDefaultAsync(x => x.UserId == uid && x.ItemId == id, ct);
            var place = await db.Progress.FirstOrDefaultAsync(x => x.UserId == uid && x.ItemId == id, ct);
            switch (input.State)
            {
                case "want": if (wanted == null) db.WantedBooks.Add(new WantedBook { UserId = uid, ItemId = id }); break;
                case "none": if (wanted != null) db.WantedBooks.Remove(wanted); break;
                case "paused" or "dropped" or "reading":
                    if (wanted != null) db.WantedBooks.Remove(wanted);
                    if (read == null || read.State == ReadState.Finished) { read = Journal.Of(i, uid); read.ByHand = true; read.Percent = place?.Percent ?? 0; db.BookReads.Add(read); }
                    read.State = input.State switch { "paused" => ReadState.Paused, "dropped" => ReadState.Dropped, _ => ReadState.Reading };
                    read.At = DateTime.UtcNow; read.EndedAt = read.State == ReadState.Dropped ? read.At : null;
                    // Out of "Continue" until it is read further, or chosen again here.
                    if (place != null) place.AsideAt = read.State == ReadState.Reading ? null : read.At;
                    break;
                default: return Results.BadRequest(new { error = "want, reading, paused, dropped, none" });
            }
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { state = await StateAsync(db, uid, id, read, ct) });
        });
    }

    /// <summary>"want", "reading", "paused", "dropped", "finished", or null: never opened.</summary>
    private static async Task<string?> StateAsync(AppDb db, int uid, int item, BookRead? last, CancellationToken ct)
    {
        if (last?.State is ReadState.Paused or ReadState.Dropped) return last.State.ToString().ToLowerInvariant();
        var p = await db.Progress.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == uid && x.ItemId == item, ct);
        if (p is { Finished: true }) return "finished";
        if (p != null && (p.Percent > 0 || p.Position > 0) || last?.State == ReadState.Reading) return "reading";
        return await db.WantedBooks.AnyAsync(x => x.UserId == uid && x.ItemId == item, ct) ? "want" : null;
    }

    /// <summary>"Not read": what was only marked goes, what was really read stays in the journal.</summary>
    internal static async Task UnreadAsync(AppDb db, int uid, IReadOnlyCollection<int> items, CancellationToken ct)
    {
        foreach (var some in items.Chunk(500))
            await db.BookReads.Where(r => r.UserId == uid && some.Contains(r.ItemId) && r.Note == null && r.Rating == null && !db.ReadingSessions.Any(x => x.ReadId == r.Id) && (r.ByHand || r.EndedAt == null)).ExecuteDeleteAsync(ct);
    }

    /// <summary>A whole series marked as read: nobody read it in one second, so its readings have no date.</summary>
    internal static async Task AllReadAsync(AppDb db, int uid, int series, HashSet<int> already, CancellationToken ct)
    {
        if (await db.Users.AnyAsync(u => u.Id == uid && u.NoJournal, ct)) return;
        var items = await db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library).Where(i => i.SeriesId == series).ToListAsync(ct);
        var open = await db.BookReads.Where(r => r.UserId == uid && r.SeriesId == series && r.State != ReadState.Finished).ToListAsync(ct);
        foreach (var r in open) { r.State = ReadState.Finished; r.Percent = 1; r.EndedAt = r.At = DateTime.UtcNow; }
        var told = open.Select(r => r.ItemId).ToHashSet();
        foreach (var i in items.Where(i => !already.Contains(i.Id) && !told.Contains(i.Id))) { var r = Journal.Of(i, uid); r.State = ReadState.Finished; r.Percent = 1; r.ByHand = true; db.BookReads.Add(r); }
        await db.SaveChangesAsync(ct);
    }

    private static string? Change(BookRead r, ReadInput input)
    {
        if (input.StartedAt is { } a) r.StartedAt = a.ToUniversalTime(); else if (input.NoStart == true) r.StartedAt = null;
        if (input.EndedAt is { } b) r.EndedAt = b.ToUniversalTime(); else if (input.NoEnd == true) r.EndedAt = null;
        if (r.State is ReadState.Reading or ReadState.Paused) r.EndedAt = null;
        if (input.Rating is { } n) r.Rating = n <= 0 ? null : Math.Clamp(Math.Round(n * 2) / 2, .5, 5);
        if (input.Note != null) r.Note = input.Note.Trim() is { Length: > 0 } t ? t[..Math.Min(t.Length, 8000)] : null;
        if (r.StartedAt is { } s && (s < Oldest || s > DateTime.UtcNow.AddDays(1)) || r.EndedAt is { } e && (e < Oldest || e > DateTime.UtcNow.AddDays(1))) return "Cette date n'est pas possible.";
        return r.StartedAt > r.EndedAt ? "La fin est avant le début." : null;
    }

    private static string? Change(ReadingSession x, SessionInput input)
    {
        if (input.StartedAt is { } a) x.StartedAt = a.ToUniversalTime();
        if (input.Seconds is { } n) x.Seconds = Math.Clamp(n, 0, 24 * 3600);
        if (input.From is { } f) x.From = Math.Clamp(f, 0, 1);
        if (input.To is { } t) x.To = Math.Clamp(t, 0, 1);
        if (input.Pages is { } p) x.Pages = Math.Clamp(p, 0, 100_000);
        x.EndedAt = x.StartedAt.AddSeconds(x.Seconds);
        return x.StartedAt < Oldest || x.StartedAt > DateTime.UtcNow.AddMinutes(5) ? "Cette date n'est pas possible." : x.Seconds < 1 ? "Combien de temps ?" : null;
    }

    private static async Task<Item?> MineAsync(AppDb db, UserService users, int uid, int id, CancellationToken ct)
    {
        var i = await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(x => x!.Library).For(users.SeesAdult(uid)).FirstOrDefaultAsync(x => x.Id == id, ct);
        return i != null && users.CanOpen(uid, i.LibraryId, i.Series!.Adult == true && !i.Series.Library!.Adult) ? i : null;
    }

    private static async Task<Dictionary<int, ContinueDto>> CardsAsync(AppDb db, UserService users, int uid, IEnumerable<int> items, CancellationToken ct)
    {
        var ids = items.Distinct().ToList(); var libs = users.AllowedLibraryIds(uid);
        var found = await db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library).Where(i => ids.Contains(i.Id) && libs.Contains(i.LibraryId)).For(users.SeesAdult(uid)).ToListAsync(ct);
        var places = await db.Progress.AsNoTracking().Where(p => p.UserId == uid && ids.Contains(p.ItemId)).ToDictionaryAsync(p => p.ItemId, ct);
        return found.ToDictionary(i => i.Id, i => Map.Begun(i, places.GetValueOrDefault(i.Id)));
    }

    private static async Task<List<ReadDto>> TellAsync(AppDb db, UserService users, int uid, List<BookRead> page, CancellationToken ct)
    {
        var ids = page.Select(r => r.Id).ToList(); var items = page.Select(r => r.ItemId).Distinct().ToList();
        var sums = await db.ReadingSessions.AsNoTracking().Where(x => x.UserId == uid && ids.Contains(x.ReadId)).GroupBy(x => x.ReadId)
            .Select(g => new { g.Key, Seconds = g.Sum(x => x.Seconds), Count = g.Count(), Pages = g.Sum(x => x.Pages) }).ToDictionaryAsync(g => g.Key, ct);
        var all = (await db.BookReads.AsNoTracking().Where(r => r.UserId == uid && items.Contains(r.ItemId)).Select(r => new { r.Id, r.ItemId }).ToListAsync(ct)).ToLookup(r => r.ItemId, r => r.Id);
        var cards = await CardsAsync(db, users, uid, items, ct);
        // A book that is there but closed to this account now is not told, not even its title.
        var hidden = (await db.Items.AsNoTracking().Where(i => items.Contains(i.Id)).Select(i => i.Id).ToListAsync(ct)).Where(i => !cards.ContainsKey(i)).ToHashSet();
        return [.. page.Where(r => !hidden.Contains(r.ItemId)).Select(r => new ReadDto(r.Id, cards.GetValueOrDefault(r.ItemId), r.ItemId, r.Title, r.Maker, r.Kind, r.State, r.StartedAt, r.EndedAt, r.At, r.Percent,
            sums.GetValueOrDefault(r.Id)?.Seconds ?? 0, sums.GetValueOrDefault(r.Id)?.Count ?? 0, sums.GetValueOrDefault(r.Id)?.Pages ?? 0, all[r.ItemId].Count(x => x <= r.Id), r.Rating, r.Note, r.ByHand))];
    }

    private static SessionDto Dto(ReadingSession x, string? title, string? cover) => new(x.Id, x.ItemId, x.ReadId, x.StartedAt, x.EndedAt, x.Seconds, x.From, x.To, x.Pages, x.Via, title, cover);
}
