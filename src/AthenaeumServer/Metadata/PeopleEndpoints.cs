using AthenaeumServer.Api;
using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Metadata;

/// <summary>Somebody to write on a book. Ids: who it is at the sources, when they were chosen in a list.</summary>
public record NamedInput(string Name, Dictionary<string, string>? Ids);
/// <summary>Who made a book. A part that is not sent is left as it is; an empty one says that there is nobody.</summary>
public record PeopleInput(List<NamedInput>? Authors, List<NamedInput>? Artists, List<NamedInput>? Narrators, List<NamedInput>? Guests);

/// <summary>For an administrator: who made this book, by hand. People are searched for like books are.</summary>
public static class PeopleEndpoints
{
    public static void MapPeople(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin").RequireAuthorization("admin");

        // Those who are here already, then those the sources know.
        admin.MapGet("/people/search", async (string q, AppDb db, CatalogService catalog, CancellationToken ct, bool online = true) =>
        {
            q = q.Trim();
            if (q.Length < 2) return Results.Ok(new { here = Array.Empty<object>(), found = Array.Empty<object>() });
            var people = db.People.AsNoTracking().AsQueryable();
            foreach (var w in Scanning.NameParser.Normalize(q).Split(' ', StringSplitOptions.RemoveEmptyEntries)) people = people.Where(p => p.SortName.Contains(w));
            var here = await people.Select(p => new { p.Id, p.Name, portrait = p.PortraitKey, blurhash = p.PortraitBlurhash, p.Born, p.Died, books = db.Credits.Count(c => c.PersonId == p.Id) }).OrderByDescending(p => p.books).ThenBy(p => p.Name).Take(8).ToListAsync(ct);
            return Results.Ok(new { here, found = online ? await catalog.SearchAsync(q, ct) : [] });
        });
        admin.MapPost("/people/{id:int}/identify", async (int id, NamedInput input, AppDb db, CatalogService catalog, CancellationToken ct) =>
        {
            if (input.Ids is not { Count: > 0 } ids || !await catalog.IsAsync("", ids, CancellationToken.None, id)) return Results.NotFound();
            // Already looked for by the time this asks, or being: the page waits for it either way.
            for (var n = 0; n < 40 && await db.People.AnyAsync(p => p.Id == id && p.CheckedAt == null, ct); n++) await Task.Delay(500, ct);
            return Results.Ok(new { found = await db.People.AnyAsync(p => p.Id == id && (p.Summary != null || p.PortraitKey != null), ct) });
        });

        foreach (var ofItem in new[] { false, true })
        {
            var root = ofItem ? "/items/{id:int}/people" : "/series/{id:int}/people";
            // Who the title is by, for a book without an author.
            admin.MapGet(root + "/suggest", async (int id, MetadataService meta, CancellationToken ct) => Results.Ok(await meta.SuggestAuthorsAsync(ofItem, id, ct)));
            admin.MapPut(root, async (int id, PeopleInput input, AppDb db, CatalogService catalog, CancellationToken ct) =>
            {
                var i = ofItem ? await db.Items.Include(x => x.Series).ThenInclude(x => x!.Library).FirstOrDefaultAsync(x => x.Id == id, ct) : null;
                var s = ofItem ? i?.Series : await db.Series.Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
                if (s?.Library == null) return Results.NotFound();
                foreach (var (field, names) in new[] { ("authors", input.Authors), ("artists", input.Artists), ("narrators", input.Narrators), ("guests", input.Guests) })
                    if (names != null) await MetadataService.WriteAsync(db, s, i, field, Text(names), ct);
                await db.SaveChangesAsync(CancellationToken.None);
                await catalog.IndexNowAsync(s.Id, CancellationToken.None, new[] { input.Authors, input.Artists, input.Narrators, input.Guests }.SelectMany(x => x ?? []).Where(n => n.Ids is { Count: > 0 }).Select(n => (Clean(n.Name), n.Ids!)));
                return Results.NoContent();
            });
        }
    }

    // A comma parts two people: it cannot be in a name.
    private static string Clean(string name) => System.Text.RegularExpressions.Regex.Replace(name.Replace(',', ' ').Replace(';', ' '), @"\s+", " ").Trim();
    private static string? Text(List<NamedInput> names)
    {
        var list = names.Select(n => Clean(n.Name)).Where(n => n.Length > 0).DistinctBy(Names.KeyOf).Take(20).ToList();
        // "Hergé, Moebius" would be read as a last name and a first name.
        return list.Count == 0 ? null : string.Join(list.Count == 2 && !list[0].Contains(' ') ? "; " : ", ", list);
    }
}
