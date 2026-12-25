using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Metadata;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace AthenaeumServer.Api;

/// <summary>Name: empty takes them out of their saga.</summary>
public record SagaInput(string? Name, List<SagaBook> Books);
/// <summary>Number: its place in the saga, or null when it has none.</summary>
public record SagaBook(int Id, double? Number);

/// <summary>A saga made in one go: the books that belong to it, wherever their files are, and its page.</summary>
public static class SagaEndpoints
{
    public static void MapSagas(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin").RequireAuthorization("admin");

        // The books that can go in a saga with those of this series: its own, the others by the same people or of the same saga, and what is looked for.
        admin.MapGet("/sagas/books", async (int series, string? q, AppDb db, CancellationToken ct) =>
        {
            if (await db.Series.AsNoTracking().Include(s => s.Library).FirstOrDefaultAsync(s => s.Id == series, ct) is not { Library: { } lib } s) return Results.NotFound();
            var all = await db.Items.AsNoTracking().Where(i => i.LibraryId == lib.Id && !i.IsSpecial).Select(i => new
            {
                i.Id, i.SeriesId, Series = i.Series!.Name, Alone = i.Series.ItemCount == 1, i.Series.SortName, i.SortKey, i.Title, i.FileName, i.Number, i.NumberKind, i.NumberLabel, i.IsSpecial, i.Saga, i.SagaNumber,
                Cover = i.CoverKey, Blurhash = i.CoverBlurhash, Authors = i.Authors ?? i.Series.Authors, i.SearchText,
            }).ToListAsync(ct);
            var here = all.Where(i => i.SeriesId == series).ToList();
            var people = here.SelectMany(i => Names.Split(i.Authors, false)).Select(Names.KeyOf).ToHashSet();
            var sagas = here.Select(i => MetadataService.SagaKey(i.Saga)).Where(k => k.Length > 0).ToHashSet();
            var words = NameParser.Normalize(q).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var found = lib.Kind is not (LibraryKind.Book or LibraryKind.Audiobook) ? here
                : words.Length > 0 ? all.Where(i => $"{i.SearchText} {NameParser.Normalize($"{i.Series} {i.Authors}")}" is var text && words.All(w => text.Contains(w))).ToList()
                : all.Where(i => i.SeriesId == series || sagas.Contains(MetadataService.SagaKey(i.Saga)) || Names.Split(i.Authors, false).Any(a => people.Contains(Names.KeyOf(a)))).ToList();
            return Results.Ok(new
            {
                s.Id, s.Name, lib.Kind, lib.SagaPages, s.Authors, total = found.Count,
                // A folder of several books comes first; a book that is alone in its own is in its place among the others.
                books = found.OrderBy(i => here.Count > 1 && i.SeriesId == series ? 0 : 1).ThenBy(i => i.SortName, NaturalComparer.Instance).ThenBy(i => i.SortKey).Take(400)
                    .Select(i => new { i.Id, i.SeriesId, i.Series, i.Alone, Here = i.SeriesId == series, i.Title, i.FileName, i.Number, i.NumberKind, i.NumberLabel, i.IsSpecial, i.Saga, i.SagaNumber, i.Cover, i.Blurhash }),
            });
        });

        admin.MapPost("/sagas/books", async (SagaInput input, AppDb db, LibraryScanner scanner, MetadataService meta, SettingsService settings, IMemoryCache cache) =>
        {
            // All of it or nothing: somebody who closes the page in the middle still has a whole saga.
            var ct = CancellationToken.None;
            var places = input.Books.DistinctBy(b => b.Id).Take(1000).ToDictionary(b => b.Id, b => b.Number); var ids = places.Keys.ToList(); var name = string.IsNullOrWhiteSpace(input.Name) ? null : input.Name.Trim();
            var books = await db.Items.Include(i => i.Series).ThenInclude(s => s!.Library).Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
            if (books.Count == 0) return Results.NotFound();
            var before = ByHand.Now;
            foreach (var i in ids.Where(books.ContainsKey).Select(id => books[id]))
            {
                ByHand.Now = new(ByHand.Hand.Writes, true, i.Id);
                (i.Saga, i.SagaNumber) = (name, name == null ? null : places[i.Id]);
                i.LockedFields = string.Join(',', ByHand.Locks(i.LockedFields).Append("saga").Distinct());
                i.SearchText = NameParser.Normalize($"{i.Title} {i.Saga} {i.FileName} {i.Authors} {i.Artists} {i.Narrators}");
                await db.SaveChangesAsync(ct);
                cache.Remove($"item:{i.Id}");
            }
            ByHand.Now = null;
            foreach (var g in books.Values.GroupBy(i => i.SeriesId)) Shelving.Number(await db.Items.Where(x => x.SeriesId == g.Key).ToListAsync(ct), g.First().Series!.Library!.Kind);
            await db.SaveChangesAsync(ct);
            foreach (var id in books.Values.Select(i => i.SeriesId).Distinct()) await Titles.SortAsync(db, Titles.Order(settings.Get(Titles.Setting)), id, ct);
            var pages = 0;
            foreach (var lib in books.Values.Select(i => i.LibraryId).Distinct()) pages += (await meta.ShelveAsync(lib, name, ct)).Pages.Count;
            ByHand.Now = before;
            return Results.Ok(new { series = await db.Items.AsNoTracking().Where(i => i.Id == ids.First(books.ContainsKey)).Select(i => i.SeriesId).FirstAsync(ct), pages });
        });
    }

    /// <summary>Where the books of a series that is not there any more went.</summary>
    public static int? Went(int id)
    {
        int? to = null;
        for (var n = 0; n < 20 && LibraryScanner.Went.TryGetValue(to ?? id, out var next) && next != id; n++) to = next;
        return to;
    }
}
