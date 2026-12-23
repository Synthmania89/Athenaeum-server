using System.Text.Json;
using System.Xml.Linq;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Podcasts;

public record SubscribeInput(string Url, int LibraryId, string? Root, FeedMode Mode, int Latest, int Keep);
public record FeedInput(FeedMode Mode, int Keep, string? Url);
public record EpisodesInput(int[] Ids, string Action);
public record ShowFound(string Title, string? Author, string? Image, string Url, int Episodes, string? Genre, int? FeedId);

public static class PodcastEndpoints
{
    public static void MapPodcasts(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/podcasts").RequireAuthorization();
        var admin = app.MapGroup("/api/podcasts").RequireAuthorization("admin");

        // The subscriptions of a library, for the people who may open it.
        api.MapGet("", async (int library, HttpContext ctx, UserService users, AppDb db, PodcastService service, CancellationToken ct) =>
        {
            if (!users.AllowedLibraryIds(ctx.User.UserId()).Contains(library)) return Results.NotFound();
            var feeds = await db.PodcastFeeds.AsNoTracking().Where(f => f.LibraryId == library).OrderBy(f => f.Title).ToListAsync(ct);
            var counts = await Counts(db, feeds.Select(f => f.Id).ToList(), ct);
            return Results.Ok(feeds.Select(f => View(f, counts, service, ctx.User.IsAdmin())));
        });

        // One subscription and what its feed announces: by its number, or by the show of the library.
        api.MapGet("/{id:int}", async (int id, HttpContext ctx, UserService users, AppDb db, PodcastService service, CancellationToken ct) => await One(await db.PodcastFeeds.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, ct), ctx, users, db, service, ct));
        api.MapGet("/show/{seriesId:int}", async (int seriesId, HttpContext ctx, UserService users, AppDb db, PodcastService service, CancellationToken ct) => await One(await db.PodcastFeeds.AsNoTracking().FirstOrDefaultAsync(f => f.SeriesId == seriesId, ct), ctx, users, db, service, ct));

        // By name (the directory of Apple, no key) or by the address of a feed.
        admin.MapGet("/search", async (string q, AppDb db, FeedReader reader, IHttpClientFactory http, CancellationToken ct) =>
        {
            q = q.Trim();
            var mine = await db.PodcastFeeds.AsNoTracking().Select(f => new { f.Id, f.Url }).ToListAsync(ct);
            int? Known(string url) => mine.FirstOrDefault(m => Same(m.Url, url))?.Id;
            if (Address(q) is { } address)
            {
                try { var d = (await reader.ReadAsync(address, null, null, ct)).Feed!; return Results.Ok(new[] { new ShowFound(d.Title, d.Author, d.Image, address, d.Items.Count, null, Known(address)) }); }
                catch (FeedException ex) { return Results.BadRequest(new { error = ex.Message }); }
            }
            try
            {
                using var client = http.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(12);
                using var doc = JsonDocument.Parse(await client.GetStringAsync($"https://itunes.apple.com/search?media=podcast&limit=25&term={Uri.EscapeDataString(q)}", ct));
                return Results.Ok(doc.RootElement.GetProperty("results").EnumerateArray().Where(r => r.TryGetProperty("feedUrl", out var u) && u.ValueKind == JsonValueKind.String).Select(r =>
                {
                    string? S(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                    return new ShowFound(S("collectionName") ?? S("trackName") ?? "?", S("artistName"), S("artworkUrl600") ?? S("artworkUrl100"), S("feedUrl")!, r.TryGetProperty("trackCount", out var n) && n.TryGetInt32(out var c) ? c : 0, S("primaryGenreName"), Known(S("feedUrl")!));
                }).DistinctBy(x => x.Url).ToList());
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
            {
                return Results.BadRequest(new { error = "L'annuaire des podcasts ne répond pas. Collez l'adresse du flux à la place." });
            }
        });

        admin.MapPost("", async (SubscribeInput input, AppDb db, FeedReader reader, PodcastService service, CancellationToken ct) =>
        {
            var lib = await db.Libraries.AsNoTracking().FirstOrDefaultAsync(l => l.Id == input.LibraryId && l.Kind == LibraryKind.Podcast, ct);
            if (lib == null) return Results.BadRequest(new { error = "Choisissez une bibliothèque de podcasts." });
            if (Address(input.Url) is not { } url) return Results.BadRequest(new { error = "Cette adresse n'est pas celle d'un flux." });
            if ((await db.PodcastFeeds.AsNoTracking().ToListAsync(ct)).FirstOrDefault(f => Same(f.Url, url)) is { } already) return Results.Ok(new { id = already.Id, already = true });
            FeedData data;
            try { data = (await reader.ReadAsync(url, null, null, ct)).Feed!; } catch (FeedException ex) { return Results.BadRequest(new { error = ex.Message }); }
            var (feed, error) = await Add(db, lib, url, data, input.Root, input.Mode, input.Keep, ct);
            if (feed == null) return Results.BadRequest(new { error });
            await service.CheckAsync(feed.Id, true, ct, Math.Clamp(input.Latest, 0, 1000));
            return Results.Ok(new { id = feed.Id, already = false });
        });

        admin.MapPut("/{id:int}", async (int id, FeedInput input, AppDb db, PodcastService service, CancellationToken ct) =>
        {
            var f = await db.PodcastFeeds.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (f == null) return Results.NotFound();
            // Turned on again: from now on, not everything that came out in between.
            if (input.Mode == FeedMode.New && f.Mode != FeedMode.New) f.Since = DateTime.UtcNow;
            var everything = input.Mode == FeedMode.Everything && f.Mode != FeedMode.Everything;
            f.Mode = input.Mode; f.Keep = Math.Clamp(input.Keep, 0, 10000);
            if (input.Url != null && Address(input.Url) is { } url && !Same(url, f.Url)) { f.Url = url; f.ETag = null; f.Modified = null; f.CheckedAt = null; f.Error = null; }
            if (everything) await db.PodcastEpisodes.Where(e => e.FeedId == id && e.State == EpisodeState.Listed).ExecuteUpdateAsync(u => u.SetProperty(e => e.State, EpisodeState.Waiting).SetProperty(e => e.Tries, 0), ct);
            var fewer = f.Keep > 0 && db.Entry(f).Property(x => x.Keep).IsModified;
            await db.SaveChangesAsync(ct);
            if (fewer) await service.TrimAsync(id, ct);
            service.Wake();
            return Results.NoContent();
        });

        // The files stay in the library.
        admin.MapDelete("/{id:int}", async (int id, AppDb db, CancellationToken ct) => await db.PodcastFeeds.Where(f => f.Id == id).ExecuteDeleteAsync(ct) > 0 ? Results.NoContent() : Results.NotFound());

        admin.MapPost("/{id:int}/check", async (int id, PodcastService service, CancellationToken ct) => { await service.CheckAsync(id, true, ct); return Results.NoContent(); });

        admin.MapPost("/{id:int}/episodes", async (int id, EpisodesInput input, AppDb db, PodcastService service, CancellationToken ct) =>
        {
            if (!await db.PodcastFeeds.AnyAsync(f => f.Id == id, ct)) return Results.NotFound();
            await service.AskAsync(id, input.Ids, input.Action, ct);
            return Results.NoContent();
        });

        // The list every podcast app can export and import.
        admin.MapPost("/opml", async (HttpRequest req, int library, AppDb db, PodcastService service, CancellationToken ct, string? root = null) =>
        {
            var lib = await db.Libraries.AsNoTracking().FirstOrDefaultAsync(l => l.Id == library && l.Kind == LibraryKind.Podcast, ct);
            if (lib == null) return Results.BadRequest(new { error = "Choisissez une bibliothèque de podcasts." });
            List<(string Title, string Url)> found;
            try
            {
                var file = req.HasFormContentType ? (await req.ReadFormAsync(ct)).Files.FirstOrDefault() : null;
                await using var s = file?.OpenReadStream() ?? throw new FeedException("Aucun fichier.");
                using var r = System.Xml.XmlReader.Create(s, new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore, XmlResolver = null, Async = true });
                found = (await XDocument.LoadAsync(r, LoadOptions.None, ct)).Descendants("outline").Where(o => o.Attribute("xmlUrl") != null).Select(o => (o.Attribute("title")?.Value ?? o.Attribute("text")?.Value ?? "Podcast", o.Attribute("xmlUrl")!.Value)).ToList();
            }
            catch (Exception ex) when (ex is System.Xml.XmlException or FeedException) { return Results.BadRequest(new { error = "Ce fichier n'est pas une liste OPML." }); }
            var known = await db.PodcastFeeds.AsNoTracking().Select(f => f.Url).ToListAsync(ct);
            var added = 0;
            foreach (var (title, raw) in found)
            {
                if (Address(raw) is not { } url || known.Any(k => Same(k, url))) continue;
                var (feed, error) = await Add(db, lib, url, new(title, null, null, null, null, false, []), root, FeedMode.New, 0, ct);
                if (feed == null) return Results.BadRequest(new { error });
                known.Add(url); added++;
            }
            service.Wake();
            return Results.Ok(new { found = found.Count, added });
        }).DisableAntiforgery();

        admin.MapGet("/opml", async (AppDb db, CancellationToken ct) =>
        {
            var feeds = await db.PodcastFeeds.AsNoTracking().OrderBy(f => f.Title).ToListAsync(ct);
            var doc = new XDocument(new XElement("opml", new XAttribute("version", "2.0"), new XElement("head", new XElement("title", "Athenaeum")),
                new XElement("body", feeds.Select(f => new XElement("outline", new XAttribute("type", "rss"), new XAttribute("text", f.Title), new XAttribute("title", f.Title), new XAttribute("xmlUrl", f.Url))))));
            return Results.File(System.Text.Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + doc), "text/x-opml", "athenaeum-podcasts.opml");
        });
    }

    private static async Task<(PodcastFeed? Feed, string? Error)> Add(AppDb db, Library lib, string url, FeedData data, string? root, FeedMode mode, int keep, CancellationToken ct)
    {
        var folders = lib.PathList.ToList();
        var parent = folders.FirstOrDefault(p => p == root) ?? folders.FirstOrDefault();
        if (parent == null) return (null, "Cette bibliothèque n'a pas de dossier.");
        // The show may already be there: under this very feed, or in a folder of the same name.
        var shows = await db.Series.AsNoTracking().Where(s => s.LibraryId == lib.Id).Select(s => new { s.Id, s.FolderPath, s.Name, s.ProviderIds }).ToListAsync(ct);
        var name = NameParser.Normalize(data.Title);
        var there = shows.FirstOrDefault(s => Metadata.MetadataService.ParseIds(s.ProviderIds).GetValueOrDefault("rss") is { } r && Same(r, url)) ?? shows.FirstOrDefault(s => NameParser.Normalize(s.Name) == name);
        var folder = there?.FolderPath ?? Path.Combine(parent, FeedReader.FileName(data.Title, 100));
        try
        {
            Directory.CreateDirectory(folder);
            var probe = Path.Combine(folder, ".athenaeum-write-test");
            await File.WriteAllTextAsync(probe, "", ct);
            File.Delete(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (null, "Le serveur n'a pas le droit d'écrire dans ce dossier."); }
        var feed = new PodcastFeed { LibraryId = lib.Id, Url = url, Title = data.Title, Author = data.Author, Summary = data.Summary, Image = data.Image, Folder = folder, SeriesId = there?.Id, Mode = mode, Keep = Math.Clamp(keep, 0, 10000) };
        db.PodcastFeeds.Add(feed);
        await db.SaveChangesAsync(ct);
        return (feed, null);
    }

    private static async Task<IResult> One(PodcastFeed? f, HttpContext ctx, UserService users, AppDb db, PodcastService service, CancellationToken ct)
    {
        if (f == null || !users.AllowedLibraryIds(ctx.User.UserId()).Contains(f.LibraryId)) return Results.NotFound();
        var admin = ctx.User.IsAdmin();
        var episodes = await db.PodcastEpisodes.AsNoTracking().Where(e => e.FeedId == f.Id).OrderByDescending(e => e.PublishedAt).ThenByDescending(e => e.Id)
            .Select(e => new { e.Id, e.Title, Summary = e.Summary == null ? null : e.Summary.Substring(0, Math.Min(400, e.Summary.Length)), e.PublishedAt, e.Duration, e.Size, e.Number, e.State, e.ItemId, e.Mine, Error = admin ? e.Error : null }).ToListAsync(ct);
        return Results.Ok(new { feed = View(f, await Counts(db, [f.Id], ct), service, admin), now = service.Now, episodes });
    }

    private static async Task<Dictionary<int, Dictionary<EpisodeState, int>>> Counts(AppDb db, List<int> ids, CancellationToken ct) =>
        (await db.PodcastEpisodes.Where(e => ids.Contains(e.FeedId)).GroupBy(e => new { e.FeedId, e.State }).Select(g => new { g.Key.FeedId, g.Key.State, N = g.Count() }).ToListAsync(ct))
            .GroupBy(x => x.FeedId).ToDictionary(g => g.Key, g => g.ToDictionary(x => x.State, x => x.N));

    private static object View(PodcastFeed f, Dictionary<int, Dictionary<EpisodeState, int>> counts, PodcastService service, bool admin)
    {
        var c = counts.GetValueOrDefault(f.Id) ?? [];
        return new
        {
            f.Id, f.LibraryId, f.Title, f.Author, f.Summary, f.Image, f.SeriesId, f.Mode, f.Keep, f.CheckedAt, url = admin ? f.Url : null, folder = admin ? f.Folder : null, error = admin ? f.Error : null,
            checking = service.Checking(f.Id), total = c.Values.Sum(), waiting = c.GetValueOrDefault(EpisodeState.Waiting), downloaded = c.GetValueOrDefault(EpisodeState.Downloaded), failed = c.GetValueOrDefault(EpisodeState.Failed),
        };
    }

    /// <summary>"feed://", "pcast://" and "itpc://" are what some sites write instead of https.</summary>
    private static string? Address(string s)
    {
        s = s.Trim();
        foreach (var p in new[] { "feed://", "pcast://", "itpc://", "podcast://" }) if (s.StartsWith(p, StringComparison.OrdinalIgnoreCase)) s = "https://" + s[p.Length..];
        if (s.StartsWith("feed:http", StringComparison.OrdinalIgnoreCase)) s = s[5..];
        return Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" && u!.Host.Length > 0 ? s : null;
    }

    private static bool Same(string a, string b) => Bare(a) == Bare(b);
    private static string Bare(string s) => s.Trim().Replace("https://", "").Replace("http://", "").TrimEnd('/').ToLowerInvariant();
}
