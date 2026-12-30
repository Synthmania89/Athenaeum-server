using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace AthenaeumServer.Api;

public record PdfKeyInput(string Password);

/// <summary>What is written in a book made of pages: the words of a PDF, and where its chapters begin.</summary>
public static class BookTextEndpoints
{
    public static void MapBookText(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/items/{id:int}").RequireAuthorization();

        // Asked when a PDF shows no page: locked, damaged, gone, or fine.
        api.MapGet("/pdf", async (int id, HttpContext ctx, AppDb db, UserService users, PdfService pdf, CancellationToken ct) =>
        {
            if (await BookAsync(id, ctx, db, users, ct) is not { Format: ItemFormat.Pdf } i) return Results.NotFound();
            if (!File.Exists(i.Path)) return Results.Ok(new { problem = "missing", pages = 0 });
            var said = await pdf.AskAsync(i.Path, d => new { problem = d.Ok ? null : d.Error == 4 ? "locked" : "damaged", pages = d.Pages });
            if (said == null) return Results.Ok(new { problem = "damaged", pages = 0 });
            // Opened with the password that somebody gave: its pages can be counted now.
            if (said.pages > 0 && said.pages != i.PageCount) await CountAsync(db, i, said.pages, ct);
            return Results.Ok(said);
        });
        api.MapPost("/pdf/key", async (int id, PdfKeyInput input, HttpContext ctx, AppDb db, UserService users, PdfService pdf, IMemoryCache cache, CancellationToken ct) =>
        {
            if (await BookAsync(id, ctx, db, users, ct) is not { Format: ItemFormat.Pdf } i || !File.Exists(i.Path)) return Results.NotFound();
            if (string.IsNullOrEmpty(input.Password) || input.Password.Length > 200) return Results.BadRequest(new { error = "Ce mot de passe n'ouvre pas ce livre." });
            var pages = await pdf.AskAsync(i.Path, d => d.Ok ? (object)d.Pages : "", input.Password);
            if (pages is not int n || n == 0) { await Task.Delay(400, ct); return Results.BadRequest(new { error = "Ce mot de passe n'ouvre pas ce livre." }); }
            pdf.Remember(i.Path, input.Password); await CountAsync(db, i, n, ct); cache.Remove($"item:{id}");
            return Results.Ok(new { pages = n });
        });

        // The words of a page with their places, to choose them with the finger over the picture of the page.
        api.MapGet("/text/{page:int}", async (int id, int page, HttpContext ctx, AppDb db, UserService users, PdfService pdf, IMemoryCache cache, CancellationToken ct) =>
        {
            if (await BookAsync(id, ctx, db, users, ct) is not { Format: ItemFormat.Pdf } i || page < 0 || page >= i.PageCount) return Results.NotFound();
            var lines = await cache.GetOrCreateAsync($"pdftext:{i.Id}:{i.Signature}:{page}", async e => { e.Size = 1; e.SlidingExpiration = TimeSpan.FromMinutes(10); return await pdf.AskAsync(i.Path, d => PdfWords.Lines(d.Letters(page))) ?? []; });
            ctx.Response.Headers.CacheControl = "private, max-age=3600";
            return Results.Ok(lines!.Select(l => new object[] { l.Text, l.X, l.Y, l.W, l.H }));
        });

        // A few pages at a time: what is found shows while the rest is looked through.
        api.MapGet("/find", async (int id, string q, HttpContext ctx, AppDb db, UserService users, PdfService pdf, CancellationToken ct, int from = 0, int count = 40) =>
        {
            if (await BookAsync(id, ctx, db, users, ct) is not { Format: ItemFormat.Pdf } i) return Results.NotFound();
            var words = PdfWords.Words(q); if (words.Length < 2) return Results.Ok(new { hits = Array.Empty<PdfHit>(), next = (int?)null });
            from = Math.Max(0, from); var to = Math.Min(i.PageCount, from + Math.Clamp(count, 1, 60));
            var hits = await pdf.AskAsync(i.Path, d => { List<PdfHit> all = []; for (var p = from; p < to && all.Count < 300 && !ct.IsCancellationRequested; p++) all.AddRange(PdfWords.Find(p, d.Letters(p), words, 60)); return all; });
            return Results.Ok(new { hits = hits ?? [], next = to < i.PageCount ? to : (int?)null });
        });

        // Where the chapters begin: the table of contents of a PDF, the marks or the folders of a comic.
        api.MapGet("/outline", async (int id, HttpContext ctx, AppDb db, UserService users, PdfService pdf, ArchiveService archives, IMemoryCache cache, CancellationToken ct) =>
        {
            if (await BookAsync(id, ctx, db, users, ct) is not { Format: ItemFormat.Pdf or ItemFormat.Archive } i || !File.Exists(i.Path)) return Results.Ok(Array.Empty<PdfChapter>());
            return Results.Ok(await cache.GetOrCreateAsync($"outline:{i.Id}:{i.Signature}", async e =>
            {
                e.Size = 1; e.SlidingExpiration = TimeSpan.FromMinutes(10);
                return i.Format == ItemFormat.Pdf ? await pdf.AskAsync(i.Path, d => d.Outline()) ?? [] : await Task.Run(() => archives.Chapters(i.Path, (i.Pages ?? "").Split('\n')), ct);
            }));
        });
    }

    private static async Task<Item?> BookAsync(int id, HttpContext ctx, AppDb db, UserService users, CancellationToken ct)
    {
        var i = await db.Items.AsNoTracking().Where(x => x.Id == id).Select(x => new { Item = new Item { Id = x.Id, LibraryId = x.LibraryId, SeriesId = x.SeriesId, Format = x.Format, Path = x.Path, Pages = x.Pages, PageCount = x.PageCount, Signature = x.Signature },
            Adult = x.Series!.Adult == true && !x.Series.Library!.Adult }).FirstOrDefaultAsync(ct);
        return i != null && users.CanOpen(ctx.User.UserId(), i.Item.LibraryId, i.Adult) ? i.Item : null;
    }

    private static async Task CountAsync(AppDb db, Item i, int pages, CancellationToken ct)
    {
        await db.Items.Where(x => x.Id == i.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.PageCount, pages), ct);
        var total = await db.Items.Where(x => x.SeriesId == i.SeriesId).SumAsync(x => (long)x.PageCount, ct);
        await db.Series.Where(x => x.Id == i.SeriesId).ExecuteUpdateAsync(s => s.SetProperty(x => x.TotalPages, total), ct);
    }
}
