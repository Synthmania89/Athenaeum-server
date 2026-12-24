using Athenaeum.Plugins;
using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Metadata;

public record ProviderOrderInput(LibraryKind Kind, List<string> Providers);
/// <summary>Saga: a series of books as a whole, and not one of its books.</summary>
public record MetadataApplyInput(string Provider, string ExternalId, List<FoundAt>? Also = null, bool Saga = false, string? Language = null);
/// <summary>A picture chosen in the "Images" window, with what is known of where it comes from.</summary>
public record RemoteImageInput(string Url, ImageKind Kind = ImageKind.Cover, string? Provider = null, string? Author = null, string? License = null, string? LicenseUrl = null, string? Page = null, string? ExternalId = null)
{
    internal RemoteImage Image => new(Url, Kind) { Author = MetadataEndpoints.Short(Author), License = MetadataEndpoints.Short(License), LicenseUrl = MetadataEndpoints.Link(LicenseUrl), Page = MetadataEndpoints.Link(Page) };
}

/// <summary>
/// The admin side of metadata:
/// Identify, Refresh metadata (missing / replace all, with or without images), External ids, Images.
/// Every action exists for a series and for a single book or episode.
/// </summary>
public static class MetadataEndpoints
{
    /// <summary>"missing" (default) or "replaceAll", any case.</summary>
    internal static string? Short(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim() is { Length: > 200 } l ? l[..200] : s.Trim();
    internal static string? Link(string? s) => Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? s : null;

    private static RefreshMode Mode(string? s) => Enum.TryParse<RefreshMode>(s, true, out var m) ? m : RefreshMode.Missing;

    /// <summary>A proxy in front of the server hangs up after a minute or so: the answer comes before, and the work goes on.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(25);
    private static IResult Refreshed(bool? matched) => matched switch { true => Results.NoContent(), false => Results.Ok(new { matched = false }), _ => Results.Ok(new { running = true }) };

    /// <summary>Pictures looked for on purpose: who can be asked, and what one of them has.</summary>
    private static void Pictures(RouteGroupBuilder group, bool item)
    {
        group.MapGet("/images/sources", async (int id, MetadataService meta, CancellationToken ct) => await meta.PictureStartAsync(item, id, ct) is { } start ? Results.Ok(start) : Results.NotFound());
        group.MapGet("/images/search", async (int id, string source, MetadataService meta, CancellationToken ct, string? kind = null, string? title = null, string? author = null, string? lang = null) =>
            await meta.FindPicturesAsync(item, id, source, Enum.TryParse<ImageKind>(kind, true, out var k) ? k : ImageKind.Cover, title, author, lang, ct) is { } answer ? Results.Ok(answer) : Results.NotFound());
    }

    public static void MapMetadata(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin").RequireAuthorization("admin");

        // ---------------- providers
        admin.MapGet("/metadata/providers", (MetadataService meta, SettingsService settings) => new
        {
            providers = meta.All.Select(p => new
            {
                p.Key, p.Name, p.IdLabel, supports = p.Supports.Order(), configured = p.IsConfigured, images = p is IMetadataImageProvider, perItem = p.PerItem, sagas = p is IBookSeriesProvider,
                custom = p is CustomAbsProvider,
                description = (p as IMetadataProviderSetup)?.Description, signupUrl = (p as IMetadataProviderSetup)?.SignupUrl,
                keyNeed = (p as IMetadataProviderSetup)?.KeyNeed ?? KeyNeed.None, pluginId = (p as IMetadataProviderSetup)?.SettingsPluginId,
                settingKeys = (p as IMetadataProviderSetup)?.SettingKeys ?? [], terms = ProviderTerms.Of(p), allowed = meta.Allowed(p),
            }),
            // The order of a new server: the open databases first.
            recommended = Enum.GetValues<LibraryKind>().ToDictionary(k => k.ToString().ToLowerInvariant(), k => SettingsService.Defaults[MetadataService.OrderKey(k)].Split(',')),
            order = Enum.GetValues<LibraryKind>().ToDictionary(k => k.ToString().ToLowerInvariant(),
                k => settings.Get(MetadataService.OrderKey(k)).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)),
            // Ids that are not a provider but are still worth storing and showing.
            extraIds = MetadataService.OtherSites.Select(x => new { key = x.Key, label = x.Key == "isbn" ? "ISBN" : $"{x.Value.Name} id" }),
        });

        // "Test" button of a provider card: one real request with the saved keys.
        admin.MapPost("/metadata/providers/{key}/check", async (string key, MetadataService meta, CancellationToken ct) =>
        {
            var p = meta.All.FirstOrDefault(x => x.Key == key);
            if (p == null) return Results.NotFound();
            if (p is not IMetadataProviderSetup setup) return Results.Ok(new ProviderCheck(true, "ok"));
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(25));
            try { return Results.Ok(await setup.CheckAsync(timeout.Token)); }
            catch (OperationCanceledException) { return Results.Ok(new ProviderCheck(false, "unreachable", Detail: "timeout")); }
        });

        // Providers left out of the list are turned off for that kind.
        admin.MapPut("/metadata/order", (ProviderOrderInput input, MetadataService meta, SettingsService settings) =>
        {
            var kind = MetadataService.KindOf(input.Kind);
            var valid = input.Providers.Where(k => meta.All.Any(p => p.Key == k && p.Supports.Contains(kind))).Distinct().ToList();
            settings.Save(new Dictionary<string, string> { [MetadataService.OrderKey(input.Kind)] = string.Join(',', valid) });
            return Results.Ok(valid);
        });

        // The same for pictures. None at all: the server chooses.
        admin.MapGet("/metadata/images/sources", (MetadataService meta) => Enum.GetValues<LibraryKind>().ToDictionary(k => k.ToString().ToLowerInvariant(), k => new { order = meta.PictureOrder(k), sources = meta.OwnPictureSources(k) }));
        admin.MapPut("/metadata/images/order", (ProviderOrderInput input, MetadataService meta, SettingsService settings) =>
        {
            var there = meta.OwnPictureSources(input.Kind).Select(s => s.Key).ToHashSet();
            var valid = input.Providers.Where(there.Contains).Distinct().ToList();
            settings.Save(new Dictionary<string, string> { [MetadataService.PictureOrderKey(input.Kind)] = string.Join(',', valid) });
            return Results.Ok(valid);
        });

        // Banners: how many come from a source, how many the server drew, and a new search.
        admin.MapGet("/metadata/banners", async (AppDb db, BannerService banners, CancellationToken ct) => new
        {
            real = await db.Series.CountAsync(s => s.BackdropKey != null && (s.BackdropSource == null || !s.BackdropSource.StartsWith("glass")), ct),
            glass = await db.Series.CountAsync(s => s.BackdropSource != null && s.BackdropSource.StartsWith("glass"), ct),
            none = await db.Series.CountAsync(s => s.BackdropKey == null, ct),
            waiting = await db.Series.CountAsync(s => s.BackdropCheckedAt == null && s.Library!.Kind != LibraryKind.Podcast && (s.BackdropKey == null || (s.BackdropSource != null && s.BackdropSource.StartsWith("glass"))), ct),
            current = banners.Current,
        });
        admin.MapPost("/metadata/banners/search", async (AppDb db, BannerService banners, CancellationToken ct) =>
        {
            await db.Series.Where(s => s.BackdropKey == null || (s.BackdropSource != null && s.BackdropSource.StartsWith("glass"))).ExecuteUpdateAsync(u => u.SetProperty(s => s.BackdropCheckedAt, (DateTime?)null), ct);
            banners.Nudge();
            return Results.Accepted();
        });

        admin.MapPost("/metadata/banners/wake", (BannerService banners) => { banners.Nudge(); return Results.Accepted(); });

        admin.MapGet("/metadata/status", (MetadataService meta) => meta.Status());

        // mode=missing (default) fills what is empty; mode=replaceAll re-fetches everything not locked. images=true also replaces covers.
        admin.MapPost("/libraries/{id:int}/metadata/refresh", async (int id, AppDb db, MetadataService meta, CancellationToken ct,
            string? mode = null, bool images = false) =>
        {
            if (!await db.Libraries.AnyAsync(l => l.Id == id, ct)) return Results.NotFound();
            meta.Enqueue(id, Mode(mode), images);
            return Results.Accepted();
        });

        // ---------------- series
        var series = admin.MapGroup("/series/{id:int}");
        series.MapPost("/identify", async (int id, IdentifyInput input, MetadataService meta, CancellationToken ct) =>
            Results.Ok(input.Saga ? await meta.FindSagaAsync(id, input, ct) : await meta.FindSeriesAsync(id, input, ct)));
        // What was chosen is kept even when the page is closed before the end, and its people are on the page that is drawn next.
        series.MapPost("/metadata/apply", async (int id, MetadataApplyInput input, MetadataService meta, CatalogService catalog) =>
        {
            if (!(input.Saga ? await meta.ApplySagaAsync(id, input.Provider, input.ExternalId, input.Also, CancellationToken.None, input.Language) : await meta.ApplySeriesAsync(id, input.Provider, input.ExternalId, CancellationToken.None, input.Also, input.Language))) return Results.BadRequest(new { error = "Fiche introuvable chez ce fournisseur." });
            await catalog.IndexNowAsync(id, CancellationToken.None);
            return Results.NoContent();
        });
        series.MapPost("/metadata/refresh", async (int id, MetadataService meta, CancellationToken ct, string? mode = null, bool images = false) =>
            Refreshed(await meta.RefreshAsync(false, id, Mode(mode), images, Patience, ct)));
        series.MapPut("/ids", async (int id, Dictionary<string, string?> ids, MetadataService meta, CancellationToken ct) =>
            await meta.SetSeriesIdsAsync(id, ids, ct) ? Results.NoContent() : Results.NotFound());
        series.MapGet("/images/remote", async (int id, MetadataService meta, CancellationToken ct, string? type = null) =>
            Results.Ok((await meta.RemoteImagesForSeriesAsync(id, ct)).Where(x => type == null || x.Kind.ToString().Equals(type, StringComparison.OrdinalIgnoreCase))));
        Pictures(series, false);
        series.MapPost("/images/remote", async (int id, RemoteImageInput input, MetadataService meta, CancellationToken ct) =>
            await meta.SetSeriesImageAsync(id, input, ct) ? Results.NoContent() : Results.BadRequest(new { error = "Image illisible." }));
        series.MapDelete("/metadata", async (int id, MetadataService meta, CancellationToken ct) =>
        {
            await meta.ResetSeriesAsync(id, ct);
            return Results.NoContent();
        });

        // ---------------- single book, volume or episode
        var item = admin.MapGroup("/items/{id:int}");
        item.MapPost("/identify", async (int id, IdentifyInput input, MetadataService meta, CancellationToken ct) =>
            Results.Ok(await meta.FindItemAsync(id, input, ct)));
        item.MapPost("/metadata/apply", async (int id, MetadataApplyInput input, MetadataService meta, CatalogService catalog, AppDb db) =>
        {
            if (!await meta.ApplyItemAsync(id, input.Provider, input.ExternalId, CancellationToken.None, input.Also, input.Language)) return Results.BadRequest(new { error = "Fiche introuvable chez ce fournisseur." });
            await catalog.IndexNowAsync(await db.Items.Where(i => i.Id == id).Select(i => i.SeriesId).FirstOrDefaultAsync(), CancellationToken.None);
            return Results.NoContent();
        });
        item.MapPost("/metadata/refresh", async (int id, MetadataService meta, CancellationToken ct, string? mode = null, bool images = false) =>
            Refreshed(await meta.RefreshAsync(true, id, Mode(mode), images, Patience, ct)));
        item.MapPut("/ids", async (int id, Dictionary<string, string?> ids, MetadataService meta, CancellationToken ct) =>
            await meta.SetItemIdsAsync(id, ids, ct) ? Results.NoContent() : Results.NotFound());
        item.MapGet("/images/remote", async (int id, MetadataService meta, CancellationToken ct) =>
            Results.Ok(await meta.RemoteImagesForItemAsync(id, ct)));
        Pictures(item, true);
        item.MapPost("/images/remote", async (int id, RemoteImageInput input, MetadataService meta, CancellationToken ct) =>
            await meta.SetItemImageAsync(id, input, ct) ? Results.NoContent() : Results.BadRequest(new { error = "Image illisible." }));
        item.MapDelete("/metadata", async (int id, MetadataService meta, CancellationToken ct) =>
        {
            await meta.ResetItemAsync(id, ct);
            return Results.NoContent();
        });
    }
}
