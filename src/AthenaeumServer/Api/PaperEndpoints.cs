using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Metadata;
using AthenaeumServer.Plugins;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace AthenaeumServer.Api;

public record PaperInput(string Text);

/// <summary>From a book of paper to the same one here: by the bars on its back, and by the words of the page that is open.</summary>
public static class PaperEndpoints
{
    /// <summary>What reads the letters of a photo, on the device of the person: one file for each language, from the makers of Tesseract. Its name, and what it must be.</summary>
    private static readonly Dictionary<string, string> Letters = new()
    {
        ["eng"] = "7d4322bd2a7749724879683fc3912cb542f19906c83bcc1a52132556427170b2", ["fra"] = "ced037562e8c80c13122dece28dd477d399af80911a28791a66a63ac1e3445ca", ["spa"] = "6f2e04d02774a18f01bed44b1111f2cd7f3ba7ac9dc4373cd3f898a40ea6b464",
        ["ita"] = "b8f89e1e785118dac4d51ae042c029a64edb5c3ee42ef73027a6d412748d8827", ["por"] = "c4932b937207a9514b7514d518b931a99938c02a28a5a5a553f8599ed58b7deb", ["deu"] = "19d219bbb6672c869d20a9636c6816a81eb9a71796cb93ebe0cb1530e2cdb22d",
        ["rus"] = "e16e5e036cce1d9ec2b00063cf8b54472625b9e14d893a169e2b0dedeb4df225", ["jpn"] = "1f5de9236d2e85f5fdf4b3c500f2d4926f8d9449f28f5394472d9e8d83b91b4d", ["ara"] = "e3206d3dc87fd50c24a0fb9f01838615911d25168f4e64415244b67d2bb3e729",
    };
    private static readonly SemaphoreSlim One = new(1);

    public static void Map(WebApplication app)
    {
        var api = app.MapGroup("/api").RequireAuthorization(); var options = app.Services.GetRequiredService<AppOptions>();

        // Is it here already? By its number first, then by another edition of the same book, then by what the sources say it is.
        api.MapGet("/isbn/{isbn}", async (string isbn, HttpContext ctx, AppDb db, UserService users, MetadataService meta, Athenaeum.Plugins.ILibraryHost library, IMemoryCache cache, CancellationToken ct) =>
        {
            if (Isbn.Clean(isbn) is not { } n) return Results.BadRequest(new { error = "Ce n'est pas le numéro d'un livre." });
            var uid = ctx.User.UserId(); var libs = users.AllowedLibraryIds(uid); var mine = db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library).Where(i => libs.Contains(i.LibraryId)).For(users.SeesAdult(uid)); var ten = n.StartsWith("978") ? n[3..12] : null;
            object Here(Item i) => new { id = i.Id, title = i.Title ?? i.Series!.Name, authors = i.Authors ?? i.Series!.Authors, cover = i.CoverKey ?? i.Series!.CoverKey, kind = i.Series!.Library!.Kind, library = i.Series.Library.Name };
            var same = await mine.Where(i => i.Isbn == n || ten != null && i.Isbn != null && i.Isbn.Length == 10 && i.Isbn.StartsWith(ten)).OrderBy(i => i.Id).Take(6).ToListAsync(ct); if (same.Count > 0) return Results.Ok(new { isbn = n, same = same.Select(Here), other = Array.Empty<object>() });
            var works = await db.Editions.Where(e => e.Isbn == n).Select(e => e.WorkId).Distinct().ToListAsync(ct); var other = works.Count == 0 ? [] : await mine.Where(i => i.WorkId != null && works.Contains(i.WorkId.Value)).OrderBy(i => i.Id).Take(6).ToListAsync(ct);
            // The sources are asked once a day for the same number.
            var known = other.Count > 0 ? null : await cache.GetOrCreateAsync($"isbn:{n}", async e => { e.Size = 1; e.AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(1); return await meta.ByIsbnAsync(n, ct); });
            if (known != null && await library.FindBookAsync(known.Title, known.Author, null, uid, ct) is { } b) other = await mine.Where(i => i.Id == b.Id).ToListAsync(ct);
            return Results.Ok(new { isbn = n, same = Array.Empty<object>(), other = other.Select(Here), book = known == null ? null : new { known.Title, known.Author, known.Year, known.CoverUrl } });
        });

        // The words of a page of paper: where are they in the book that is here?
        api.MapPost("/items/{id:int}/paper", async (int id, PaperInput input, HttpContext ctx, TextHost texts, CancellationToken ct) =>
            string.IsNullOrWhiteSpace(input.Text) || input.Text.Length > 20_000 ? Results.BadRequest() : await texts.PaperAsync(id, ctx.User.UserId(), input.Text, ct) is { } p ? Results.Ok(p) : Results.Ok(new { }));

        api.MapGet("/letters/{lang}.traineddata", async (string lang, HttpContext ctx, Athenaeum.Plugins.IOutsideHost outside, ILogger<TextHost> log, CancellationToken ct) =>
        {
            // From here on the name is the one of our list, not what was asked.
            if (Letters.FirstOrDefault(l => l.Key == lang) is not { Key: { } known, Value: { } must }) return Results.NotFound();
            var file = Path.Combine(Directory.CreateDirectory(Path.Combine(options.DataDir, "letters")).FullName, known + ".traineddata");
            if (!File.Exists(file))
            {
                await One.WaitAsync(ct);
                try
                {
                    if (!File.Exists(file))
                    {
                        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(TimeSpan.FromMinutes(2)); var from = (Environment.GetEnvironmentVariable("ATHENAEUM_LETTERS") ?? "https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/4.1.0").TrimEnd('/');
                        var bytes = await outside.Guarded.GetByteArrayAsync($"{from}/{known}.traineddata", limit.Token); if (Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)) != must) throw new HttpRequestException("not the file that was expected");
                        await File.WriteAllBytesAsync(file + ".part", bytes, ct); File.Move(file + ".part", file, true);
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException && !ct.IsCancellationRequested) { log.LogWarning("The letters of {Lang} did not come: {Why}", known, ex.Message); return Results.StatusCode(503); }
                finally { One.Release(); }
            }
            ctx.Response.Headers.CacheControl = "private, max-age=31536000, immutable"; return Results.File(file, "application/octet-stream");
        });
    }
}
