using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Api;

/// <summary>"Read and listen": an audiobook linked by hand to its book, seen by every account that may open both.</summary>
public static class LinkEndpoints
{
    public static void MapLinks(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin/items/{id:int}/link").RequireAuthorization("admin");

        // Books (for an audiobook) or audiobooks (for a book). Without words: the best guesses from title and author.
        admin.MapGet("/candidates", async (int id, HttpContext ctx, AppDb db, UserService users, CancellationToken ct, string? q = null) =>
        {
            var uid = ctx.User.UserId();
            var libs = users.AllowedLibraryIds(uid);
            var me = await db.Items.AsNoTracking().Include(i => i.Series).FirstOrDefaultAsync(i => i.Id == id, ct);
            if (me == null || !libs.Contains(me.LibraryId)) return Results.NotFound();
            var audio = me.Format == ItemFormat.Audio;
            var pool = db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library)
                .Where(i => libs.Contains(i.LibraryId) && (audio ? i.Format != ItemFormat.Audio : i.Format == ItemFormat.Audio)).For(users.SeesAdult(uid));

            var words = NameParser.Normalize(q ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            List<Item> found;
            if (words.Length > 0)
            {
                foreach (var w in words) pool = pool.Where(i => i.SearchText.Contains(w) || i.Series!.SearchText.Contains(w));
                found = await pool.OrderBy(i => i.Format == ItemFormat.Epub || i.Format == ItemFormat.Audio ? 0 : 1).ThenBy(i => i.Series!.SortName).ThenBy(i => i.SortKey).Take(200).ToListAsync(ct);
            }
            else
            {
                // One query per telling word (rare words first would need counts; the longest ones do well), then scored here.
                if (audio) pool = pool.Where(i => i.Format == ItemFormat.Epub || i.Format == ItemFormat.Pdf);
                var keys = Words($"{me.Title} {me.Series!.Name}").Concat(Words(me.Authors)).Where(w => w.Length > 2).Distinct().OrderByDescending(w => w.Length).Take(6).ToList();
                var byId = new Dictionary<int, Item>();
                foreach (var w in keys)
                    foreach (var i in await pool.Where(i => i.SearchText.Contains(w) || i.Series!.SearchText.Contains(w)).Take(300).ToListAsync(ct))
                        byId.TryAdd(i.Id, i);
                found = byId.Values.ToList();
            }
            var scored = found.Select(i => (Item: i, Score: Score(me, i))).Where(x => words.Length > 0 || x.Score >= 0.3)
                .OrderByDescending(x => x.Score).Take(words.Length > 0 ? 40 : 12).ToList();
            var ids = scored.Select(x => x.Item.Id).ToList();
            var progress = await db.Progress.AsNoTracking().Where(p => p.UserId == uid && ids.Contains(p.ItemId)).ToDictionaryAsync(p => p.ItemId, ct);
            // An audiobook goes with one book: the dialog says when it already has another.
            var links = await db.ItemLinks.AsNoTracking().Where(l => ids.Contains(l.AudioItemId) || l.AudioItemId == id || l.BookItemId == id).ToListAsync(ct);
            return Results.Ok(scored.Select(x => new LinkCandidateDto(Companion(x.Item, progress.GetValueOrDefault(x.Item.Id)), Math.Round(x.Score, 2),
                links.Any(l => audio ? l.AudioItemId == id && l.BookItemId == x.Item.Id : l.AudioItemId == x.Item.Id && l.BookItemId == id),
                audio ? null : links.FirstOrDefault(l => l.AudioItemId == x.Item.Id && l.BookItemId != id)?.BookItemId)).ToList());
        });

        // Link from either side; an audiobook that had another book moves to this one.
        admin.MapPut("", async (int id, LinkInput input, AppDb db, CancellationToken ct) =>
        {
            var pair = await db.Items.AsNoTracking().Where(i => i.Id == id || i.Id == input.OtherId).Select(i => new { i.Id, i.Format }).ToListAsync(ct);
            if (pair.Count != 2) return Results.NotFound();
            var audio = pair.Where(i => i.Format == ItemFormat.Audio).ToList();
            if (audio.Count != 1) return Results.BadRequest(new { error = "Il faut un livre audio et un livre à lire." });
            var audioId = audio[0].Id;
            var bookId = pair.First(i => i.Id != audioId).Id;
            var link = await db.ItemLinks.FirstOrDefaultAsync(l => l.AudioItemId == audioId, ct);
            if (link == null) db.ItemLinks.Add(new ItemLink { AudioItemId = audioId, BookItemId = bookId });
            else { link.BookItemId = bookId; link.CreatedAt = DateTime.UtcNow; }
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        admin.MapDelete("/{other:int}", async (int id, int other, AppDb db, CancellationToken ct) =>
        {
            await db.ItemLinks.Where(l => (l.AudioItemId == id && l.BookItemId == other) || (l.AudioItemId == other && l.BookItemId == id)).ExecuteDeleteAsync(ct);
            return Results.NoContent();
        });
    }

    /// <summary>The linked books of these items, with the user's progress; only from libraries the user may open.</summary>
    internal static async Task<Dictionary<int, List<CompanionDto>>> CompanionsAsync(AppDb db, int uid, UserService users, List<int> ids, CancellationToken ct)
    {
        var links = await db.ItemLinks.AsNoTracking().Where(l => ids.Contains(l.AudioItemId) || ids.Contains(l.BookItemId)).ToListAsync(ct);
        if (links.Count == 0) return [];
        var pairs = links.SelectMany(l => new[] { (From: l.AudioItemId, To: l.BookItemId), (From: l.BookItemId, To: l.AudioItemId) }).Where(p => ids.Contains(p.From)).ToList();
        var others = pairs.Select(p => p.To).Distinct().ToList();
        var items = (await db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library).Where(i => others.Contains(i.Id)).ToListAsync(ct))
            .Where(i => users.CanOpen(uid, i.LibraryId, i.Series!.Adult == true && !i.Series.Library!.Adult)).ToDictionary(i => i.Id);
        var progress = await db.Progress.AsNoTracking().Where(p => p.UserId == uid && others.Contains(p.ItemId)).ToDictionaryAsync(p => p.ItemId, ct);
        // The one opened last comes first: "read and listen" takes it.
        return pairs.Where(p => items.ContainsKey(p.To)).GroupBy(p => p.From).ToDictionary(g => g.Key, g => g
            .OrderByDescending(p => progress.GetValueOrDefault(p.To)?.UpdatedAt ?? DateTime.MinValue).ThenBy(p => items[p.To].SortKey)
            .Select(p => Companion(items[p.To], progress.GetValueOrDefault(p.To))).ToList());
    }

    private static CompanionDto Companion(Item i, Progress? p) =>
        new(Map.Card(i, p), i.Series!.Name, i.Series.Library!.Name, i.LibraryId, i.Series.Library.Kind, i.Authors ?? i.Series.Authors, i.Narrators ?? i.Series.Narrators);

    private static readonly HashSet<string> Small = ["the", "and", "les", "des", "une", "aux", "sur", "dans", "par", "for", "with", "livre", "book", "tome", "volume", "vol", "audiobook", "audio", "unabridged"];
    private static string[] Words(string? s) => NameParser.Normalize(s ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !Small.Contains(w)).Distinct().ToArray();

    /// <summary>Shared title words (the item's own title or its series name, whichever fits best), then the author.</summary>
    private static double Score(Item a, Item b)
    {
        double Dice(string[] x, string[] y) => x.Length == 0 || y.Length == 0 ? 0 : 2.0 * x.Intersect(y).Count() / (x.Length + y.Length);
        string[][] Names(Item i) => new[] { i.Title, i.Series!.Name }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(Words).Where(w => w.Length > 0).ToArray();
        var title = Names(a).SelectMany(x => Names(b).Select(y => Dice(x, y))).DefaultIfEmpty(0).Max();
        // Same series, another volume: "Tome 2" does not go with "Tome 3".
        if (a.Number != null && b.Number != null && a.Number != b.Number) title *= 0.6;
        var wa = Words(a.Authors ?? a.Series!.Authors); var wb = Words(b.Authors ?? b.Series!.Authors);
        var author = wa.Length > 0 && wb.Length > 0 && wa.Intersect(wb).Any();
        return Math.Min(1, title * 0.8 + (author ? 0.2 : 0));
    }
}
