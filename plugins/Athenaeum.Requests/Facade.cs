using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Athenaeum.Plugins;

namespace Athenaeum.Requests;

/// <summary>
/// Lets Shelfarr use Athenaeum as its library, through the library API that it already speaks:
/// the few calls it makes, answered only when they carry this plugin's key. It then knows which books are already
/// here, and asks for a scan after each import. Nothing can be deleted this way.
/// </summary>
public partial class LibraryFacade(RequestDesk desk) : IStartupFilter
{
    // In front of everything: Athenaeum has its own /api/libraries, for its own accounts.
    [GeneratedRegex(@"(?:^|/)api/(?:(?<l>libraries)(?:/(?<id>\d+)(?:/(?<do>scan|items))?)?|(?<i>library-items|items)/(?<item>\d+))/?$", RegexOptions.IgnoreCase)]
    private static partial Regex Route();

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (ctx, go) =>
        {
            var auth = ctx.Request.Headers.Authorization.ToString();
            if (!auth.StartsWith("Bearer ath_", StringComparison.OrdinalIgnoreCase) || Route().Match(ctx.Request.Path.Value ?? "") is not { Success: true } m || !desk.Store.IsKey(auth[7..].Trim()))
            {
                await go(ctx);
                return;
            }
            await Answer(ctx, m);
        });
        next(app);
    };

    private async Task Answer(HttpContext ctx, Match m)
    {
        var ct = ctx.RequestAborted;
        var libraries = desk.Library.Libraries().Where(l => l.Kind != MediaKind.Podcast && !l.Adult).ToList();
        if (m.Groups["i"].Success)
        {
            // Shelfarr can ask to delete a file here when a request is removed: Athenaeum never deletes books.
            ctx.Response.StatusCode = HttpMethods.IsDelete(ctx.Request.Method) ? 403 : 404;
            return;
        }
        if (!m.Groups["id"].Success) { await Write(ctx, new { libraries = libraries.Select(Library).ToList() }); return; }
        var library = libraries.FirstOrDefault(l => l.Id.ToString() == m.Groups["id"].Value);
        if (library == null) { ctx.Response.StatusCode = 404; return; }
        switch (m.Groups["do"].Value.ToLowerInvariant())
        {
            case "scan":
                if (!HttpMethods.IsPost(ctx.Request.Method)) { ctx.Response.StatusCode = 405; return; }
                desk.Library.Scan(library.Id);
                desk.Nudge();
                await ctx.Response.WriteAsync("OK", ct);
                return;
            case "items":
                // No limit (or 0) means everything.
                var limit = int.TryParse(ctx.Request.Query["limit"], out var l) && l > 0 ? l : int.MaxValue;
                var page = int.TryParse(ctx.Request.Query["page"], out var p) && p > 0 ? p : 0;
                var books = await desk.Library.BooksAsync(library.Id, limit == int.MaxValue ? 0 : page * limit, limit, ct);
                await Write(ctx, new { results = books.Books.Select(Item).ToList(), total = books.Total, limit = limit == int.MaxValue ? 0 : limit, page });
                return;
            default:
                await Write(ctx, Library(library));
                return;
        }
    }

    private static Task Write(HttpContext ctx, object value) => ctx.Response.WriteAsJsonAsync(value, new JsonSerializerOptions(JsonSerializerDefaults.Web), ctx.RequestAborted);

    private object Library(HostLibrary l) => new
    {
        id = l.Id.ToString(), name = l.Name, mediaType = "book", provider = "athenaeum",
        folders = l.Folders.Select((f, i) => new { id = $"{l.Id}-{i}", fullPath = desk.ToTheirs(f), libraryId = l.Id.ToString() }).ToList(),
    };

    private object Item(HostBook b) => new
    {
        id = b.Id.ToString(), libraryId = b.LibraryId.ToString(), path = desk.ToTheirs(b.Path), mediaType = "book", isMissing = false,
        media = new
        {
            metadata = new
            {
                title = b.Title, authorName = b.Authors ?? "", narratorName = b.Narrators ?? "",
                seriesName = b.SeriesName == b.Title ? "" : b.Number is { } n ? $"{b.SeriesName} #{n.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : b.SeriesName,
                publisher = b.Publisher, language = b.Language, isbn = b.Isbn, asin = b.Asin, publishedYear = b.Year?.ToString(), description = b.Summary,
            },
        },
    };
}
