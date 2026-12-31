using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Metadata;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Api;

/// <summary>One page for a book in all its languages, read or listened to: which ways there are to have it, and what an administrator says about them (<see cref="Families"/>).</summary>
public static class WaysEndpoints
{
    public record FamilyInput(int With);

    /// <summary>The members of a family that this person may open, this one too.</summary>
    private static async Task<List<Series>> MembersAsync(AppDb db, UserService users, int uid, Series s, CancellationToken ct)
    {
        if (s.FamilyId is not { } family) return [s];
        var libs = users.AllowedLibraryIds(uid);
        var all = await db.Series.AsNoTracking().Include(x => x.Library).Where(x => x.FamilyId == family && libs.Contains(x.LibraryId)).For(users.SeesAdult(uid)).ToListAsync(ct);
        return all.Any(x => x.Id == s.Id) ? all : [s, .. all];
    }

    private static List<WayDto> InOrder(List<WayDto> ways, string? mine) => [.. ways.OrderBy(w => w.Kind == LibraryKind.Audiobook).ThenBy(w => w.Language == null).ThenBy(w => w.Language != mine).ThenBy(w => w.Language, StringComparer.Ordinal).ThenBy(w => w.Id)];

    /// <summary>The languages the books of a series are in, when they are not all in the same one.</summary>
    internal static List<string> TonguesIn(IEnumerable<Item> items) => [.. items.Select(i => Languages.Two(i.Language)).OfType<string>().GroupBy(l => l).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key)];

    /// <summary>In which language to show a series that has several: the one that was asked for or kept, else the one being read, else that of the person.</summary>
    internal static string? TongueFor(Series s, List<string> there, string? asked, UserPreferences mine, string? spoken, IReadOnlyDictionary<int, Progress> progress)
    {
        if (there.Count < 2) return null;
        if (Languages.Two(asked) is { } a && there.Contains(a)) return a;
        if (mine.Reader.TryGetValue($"tongue:s{s.Id}", out var kept) && kept.ValueKind == System.Text.Json.JsonValueKind.String && there.Contains(kept.GetString()!)) return kept.GetString();
        var last = s.Items.Where(i => progress.ContainsKey(i.Id) && Languages.Two(i.Language) != null).OrderByDescending(i => progress[i.Id].UpdatedAt).FirstOrDefault();
        if (last != null) return Languages.Two(last.Language);
        return spoken != null && there.Contains(spoken) ? spoken : there[0];
    }

    internal static async Task<WaysDto?> OfSeriesAsync(AppDb db, UserService users, int uid, Series s, CancellationToken ct)
    {
        var members = await MembersAsync(db, users, uid, s, ct); var ids = members.Select(m => m.Id).ToList();
        // One page alone, in one language: nothing to choose.
        if (members.Count == 1 && TonguesIn(s.Items).Count < 2) return null;
        var items = (await db.Items.AsNoTracking().Where(i => ids.Contains(i.SeriesId)).Select(i => new { i.Id, i.SeriesId, i.Language }).ToListAsync(ct)).ToLookup(i => i.SeriesId);
        var progress = (await db.Progress.AsNoTracking().Where(p => p.UserId == uid && ids.Contains(p.SeriesId)).Select(p => new { p.ItemId, p.SeriesId, p.Finished, p.Percent, p.UpdatedAt }).ToListAsync(ct)).ToDictionary(p => p.ItemId);
        var ways = new List<WayDto>();
        foreach (var m in members)
        {
            var own = items[m.Id].Select(i => (i.Id, L: Languages.Two(i.Language))).ToList(); var spoken = own.Select(i => i.L).OfType<string>().Distinct().ToList();
            foreach (var l in spoken.Count > 1 ? [.. spoken] : new List<string?> { spoken.FirstOrDefault() ?? Languages.Two(m.Language) })
            {
                var some = own.Where(i => spoken.Count < 2 || i.L == null || i.L == l).Select(i => progress.GetValueOrDefault(i.Id)).ToList();
                ways.Add(new(m.Id, m.Id, m.LibraryId, m.Library!.Kind, l, m.Name, m.CoverKey, m.CoverBlurhash, some.Count, some.Count == 0 ? 0 : Math.Round(some.Sum(p => p == null ? 0 : p.Finished ? 1 : p.Percent) / some.Count, 4), some.Count > 0 && some.All(p => p?.Finished == true))
                    { Narrators = m.Narrators, OpenedAt = some.Max(p => p?.UpdatedAt) });
            }
        }
        return ways.Count < 2 ? null : new(s.FamilyId, InOrder(ways, users.TongueOf(uid)));
    }

    private static double? PlaceOf(Item i) => i.Number ?? i.SagaNumber;
    /// <summary>Is it the same volume, in another series of the family?</summary>
    private static bool SameVolume(Item a, Item b, int mainOfA, int mainOfB)
    {
        if (a.WorkId != null && a.WorkId == b.WorkId) return true;
        if (a.IsSpecial != b.IsSpecial) return false;
        if (PlaceOf(a) is { } x && PlaceOf(b) is { } y) return x == y && (a.NumberKind == NumberKind.Chapter) == (b.NumberKind == NumberKind.Chapter);
        if (!a.IsSpecial && mainOfA == 1 && mainOfB == 1) return true;
        return NameParser.Normalize(a.Title ?? "") is { Length: > 1 } t && t == NameParser.Normalize(b.Title ?? "");
    }

    internal static async Task<WaysDto?> OfItemAsync(AppDb db, UserService users, int uid, Item i, CancellationToken ct)
    {
        var s = i.Series!; if (s.Library!.Kind == LibraryKind.Podcast) return null;
        var members = await MembersAsync(db, users, uid, s, ct); var ids = members.Select(m => m.Id).ToList(); var series = members.ToDictionary(m => m.Id);
        var pool = await db.Items.AsNoTracking().Where(x => ids.Contains(x.SeriesId)).ToListAsync(ct);
        var main = pool.Where(x => !x.IsSpecial).GroupBy(x => x.SeriesId).ToDictionary(g => g.Key, g => g.Count());
        string? Tongue(Item x) => Languages.Two(x.Language) ?? Languages.Two(series.GetValueOrDefault(x.SeriesId, s).Language);
        var mine = Tongue(i);
        var same = pool.Where(x => x.Id == i.Id || (x.SeriesId != i.SeriesId || Tongue(x) != null && Tongue(x) != mine) && SameVolume(i, x, main.GetValueOrDefault(i.SeriesId), main.GetValueOrDefault(x.SeriesId))).ToList();
        // What somebody linked by hand is the same book too.
        var linked = await db.ItemLinks.AsNoTracking().Where(l => l.AudioItemId == i.Id || l.BookItemId == i.Id).Select(l => l.AudioItemId == i.Id ? l.BookItemId : l.AudioItemId).ToListAsync(ct);
        if (linked.Count > 0)
        {
            var libs = users.AllowedLibraryIds(uid); var known = same.Select(x => x.Id).ToHashSet();
            foreach (var x in await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(x => x!.Library).Where(x => linked.Contains(x.Id) && libs.Contains(x.LibraryId)).For(users.SeesAdult(uid)).ToListAsync(ct))
                if (known.Add(x.Id)) { series.TryAdd(x.SeriesId, x.Series!); same.Add(x); }
        }
        if (same.Count < 2) return null;
        var some = same.Select(x => x.Id).ToList(); var progress = await db.Progress.AsNoTracking().Where(p => p.UserId == uid && some.Contains(p.ItemId)).ToDictionaryAsync(p => p.ItemId, ct);
        var ways = same.Select(x => { var m = series[x.SeriesId]; var p = progress.GetValueOrDefault(x.Id); return new WayDto(x.Id, x.SeriesId, x.LibraryId, m.Library!.Kind, Tongue(x), x.Title ?? m.Name, x.CoverKey ?? m.CoverKey, x.CoverKey != null ? x.CoverBlurhash : m.CoverBlurhash, 1, p?.Percent ?? 0, p?.Finished == true) { Narrators = x.Narrators ?? m.Narrators, OpenedAt = p?.UpdatedAt }; }).ToList();
        return new(s.FamilyId, InOrder(ways, users.TongueOf(uid)));
    }

    public static void MapWays(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin/series/{id:int}/family").RequireAuthorization("admin");

        // Series that could be this one in another language, or its recording. Without words: those with the same author, the nearest titles first.
        admin.MapGet("/candidates", async (int id, HttpContext ctx, AppDb db, UserService users, CancellationToken ct, string? q = null) =>
        {
            var uid = ctx.User.UserId(); var libs = users.AllowedLibraryIds(uid);
            if (await db.Series.AsNoTracking().Include(s => s.Library).FirstOrDefaultAsync(s => s.Id == id, ct) is not { } me || !libs.Contains(me.LibraryId)) return Results.NotFound();
            var drawn = me.Library!.Kind is LibraryKind.Manga or LibraryKind.Comic;
            var pool = db.Series.AsNoTracking().Include(s => s.Library).Where(s => s.Id != id && libs.Contains(s.LibraryId) && s.Library!.Kind != LibraryKind.Podcast && (s.Library.Kind == LibraryKind.Manga || s.Library.Kind == LibraryKind.Comic) == drawn).For(users.SeesAdult(uid));
            var words = NameParser.Normalize(q ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries); List<Series> found;
            HashSet<string> Words(string? x) => [.. NameParser.Normalize(x).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 2)];
            if (words.Length > 0) { foreach (var w in words) pool = pool.Where(s => s.SearchText.Contains(w)); found = await pool.OrderBy(s => s.SortName).Take(40).ToListAsync(ct); }
            else
            {
                var near = new Dictionary<int, Series>();
                foreach (var w in Words($"{me.Name} {me.OriginalName}").Concat(Words(me.Authors ?? me.Artists)).OrderByDescending(w => w.Length).Take(6)) foreach (var s in await pool.Where(s => s.SearchText.Contains(w)).Take(120).ToListAsync(ct)) near.TryAdd(s.Id, s);
                var title = Words($"{me.Name} {me.OriginalName}");
                double Score(Series s) { var t = Words($"{s.Name} {s.OriginalName}"); return (t.Count == 0 || title.Count == 0 ? 0 : 2.0 * t.Intersect(title).Count() / (t.Count + title.Count)) + (MetadataService.SamePerson(s.Authors ?? s.Artists, me.Authors ?? me.Artists) == true ? .6 : 0) + (s.ItemCount == me.ItemCount ? .1 : 0); }
                found = [.. near.Values.Select(s => (s, n: Score(s))).Where(x => x.n >= .5).OrderByDescending(x => x.n).Take(16).Select(x => x.s)];
            }
            return Results.Ok(found.Select(s => new { s.Id, s.Name, s.Authors, cover = s.CoverKey, blurhash = s.CoverBlurhash, aspect = s.CoverAspect, count = s.ItemCount, language = Languages.Two(s.Language), library = s.Library!.Name, kind = s.Library.Kind, joined = me.FamilyId != null && s.FamilyId == me.FamilyId }));
        });

        static Task Lock(AppDb db, Series s, int? family, bool said, CancellationToken ct)
        {
            var fields = string.Join(',', said ? ByHand.Locks(s.LockedFields).Append(Families.Field).Distinct() : ByHand.Locks(s.LockedFields).Where(f => f != Families.Field));
            return db.Series.Where(x => x.Id == s.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.FamilyId, family).SetProperty(x => x.LockedFields, fields), ct);
        }
        // One page from now on, with all those that each had already.
        admin.MapPut("", async (int id, FamilyInput input, AppDb db, CancellationToken ct) =>
        {
            var two = await db.Series.AsNoTracking().Include(s => s.Library).Where(s => s.Id == id || s.Id == input.With).ToListAsync(ct);
            if (id == input.With || two.Count != 2) return Results.NotFound();
            if (two.Any(s => s.Library!.Kind == LibraryKind.Podcast)) return Results.BadRequest(new { error = "Un podcast n'a pas d'autre langue." });
            var numbers = two.Select(s => s.FamilyId).OfType<int>().ToList();
            var all = await db.Series.AsNoTracking().Where(s => s.Id == id || s.Id == input.With || s.FamilyId != null && numbers.Contains(s.FamilyId.Value)).ToListAsync(ct); var family = all.Min(s => s.Id);
            foreach (var s in all) await Lock(db, s, family, true, ct);
            return Results.Ok(new { family });
        });
        // A page of its own again, and no scan joins it to anything.
        admin.MapDelete("", async (int id, AppDb db, CancellationToken ct) =>
        {
            if (await db.Series.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct) is not { } s) return Results.NotFound();
            await Lock(db, s, null, true, ct);
            if (s.FamilyId is { } f && await db.Series.AsNoTracking().Where(x => x.FamilyId == f).ToListAsync(ct) is [{ } last]) await Lock(db, last, null, false, ct);
            return Results.NoContent();
        });
        // The server finds out by itself again.
        admin.MapPost("/auto", async (int id, AppDb db, CancellationToken ct) =>
        {
            if (await db.Series.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct) is not { } s) return Results.NotFound();
            await Lock(db, s, null, false, ct); await Families.RefreshAsync(db, ct);
            return Results.Ok(new { family = await db.Series.Where(x => x.Id == id).Select(x => x.FamilyId).FirstAsync(ct) });
        });
    }
}
