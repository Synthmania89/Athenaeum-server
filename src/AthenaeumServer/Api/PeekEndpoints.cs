using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Api;

/// <summary>A few words on a book or a series, for somebody who stops at its cover on a shelf: enough to know whether to open it, and no more.</summary>
public static class PeekEndpoints
{
    /// <param name="Series">What the card already shows. One of the two.</param>
    /// <param name="Next">The book to begin, or to go on with.</param>
    /// <param name="Volumes">The first books of a series, for their covers.</param>
    public sealed record PeekDto(SeriesCardDto? Series, ItemCardDto? Item, string SeriesName, bool Alone, LibraryKind Kind, string? Summary, string? Authors, string? Narrators, string? Genres, double? Rating, int? Year,
        ItemCardDto? Next, List<VolumeDto> Volumes, int Total)
    {
        /// <summary>Of a book that has no text of its own: what its series is about.</summary>
        public string? About { get; init; }
        public string? AgeRating { get; init; }
    }
    public sealed record VolumeDto(int Id, string? Cover, string? Blurhash, string? Title, double? Number);

    /// <summary>The text with its paragraphs: a card shows the beginning, and the rest when it is asked for.</summary>
    private static string? Words(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim() is { Length: > 6000 } t ? BrowseEndpoints.Beginning(t, 6000) : text.Trim();

    public static void MapPeek(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/peek").RequireAuthorization();

        api.MapGet("/item/{id:int}", async (int id, HttpContext ctx, UserService users, AppDb db, CancellationToken ct) =>
        {
            var i = await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(s => s!.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (i == null || !users.CanOpen(ctx.User.UserId(), i.LibraryId, i.Series!.Adult == true && !i.Series.Library!.Adult)) return Results.NotFound();
            var uid = ctx.User.UserId(); var s = i.Series!; var closed = ByHand.Locks(i.LockedFields);
            var p = await db.Progress.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == uid && x.ItemId == id, ct);
            // The text of a series says nothing of this one of its books.
            var own = s.Alone ? ByHand.Summary(i, s) : i.Summary;
            string? Or(string field, string? mine, string? its) => mine ?? (closed.Contains(field) ? null : its);
            var card = Map.Card(i, p);
            return Results.Ok(new PeekDto(null, card, s.Name, s.Alone || s.ItemCount == 1, s.Library!.Kind, Words(own), Or("authors", i.Authors, s.Authors), Or("narrators", i.Narrators, s.Narrators), Or("genres", i.Genres, s.Genres),
                i.Rating ?? (s.Alone && !closed.Contains("rating") ? s.Rating : null), i.Year ?? (s.Alone ? s.Year : null), card, [], 1) { AgeRating = Or("ageRating", i.AgeRating, s.AgeRating), About = own == null && !s.Alone ? Words(s.Summary) : null });
        });

        api.MapGet("/series/{id:int}", async (int id, HttpContext ctx, UserService users, AppDb db, CancellationToken ct) =>
        {
            var s = await db.Series.AsNoTracking().Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s == null || !users.CanOpen(ctx.User.UserId(), s.LibraryId, s.Adult == true && !s.Library!.Adult)) return Results.NotFound();
            var uid = ctx.User.UserId(); var podcast = s.Library!.Kind == LibraryKind.Podcast;
            var all = db.Items.AsNoTracking().Where(i => i.SeriesId == id);
            // The one that was touched last and is not finished, else the first that was not read. Of a podcast, the newest is the first.
            var next = await all.Join(db.Progress.Where(p => p.UserId == uid && !p.Finished && p.Percent > 0), i => i.Id, p => p.ItemId, (i, p) => new { i, p.UpdatedAt }).OrderByDescending(x => x.UpdatedAt).Select(x => x.i).FirstOrDefaultAsync(ct)
                ?? await all.Where(i => !db.Progress.Any(p => p.UserId == uid && p.ItemId == i.Id && p.Finished)).OrderBy(i => i.SortKey).FirstOrDefaultAsync(ct)
                ?? await all.OrderBy(i => i.SortKey).FirstOrDefaultAsync(ct);
            var place = next == null ? null : await db.Progress.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == uid && x.ItemId == next.Id, ct);
            var first = podcast ? [] : await all.OrderBy(i => i.SortKey).Take(7).Select(i => new { i.Id, i.CoverKey, i.CoverBlurhash, i.Title, i.Number, i.Summary, i.LockedFields }).ToListAsync(ct);
            var text = s.Summary ?? (first.Count > 0 ? ByHand.Summary(s, new Item { Summary = first[0].Summary, LockedFields = first[0].LockedFields }) : null);
            return Results.Ok(new PeekDto((await BrowseEndpoints.Cards(db, uid, [s], ct))[0], null, s.Name, s.Alone, s.Library.Kind, Words(text), s.Authors ?? s.Artists, s.Narrators, s.Genres, s.Rating, s.Year,
                next == null ? null : Map.Card(next, place), first.Select(i => new VolumeDto(i.Id, i.CoverKey, i.CoverBlurhash, i.Title, i.Number)).ToList(), s.ItemCount) { AgeRating = s.AgeRating });
        });
    }
}
