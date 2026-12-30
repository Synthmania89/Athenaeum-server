using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Athenaeum.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Athenaeum.Kobo;

/// <summary>
/// Kobo: the e-reader takes its books from here, as it does from its shop. The shelves that somebody chose fill themselves, and the page, the time that was read and
/// the passages come back. Each device has an address of its own, that opens the books of one account and can be taken back at any time.
/// </summary>
public class KoboPlugin : IPlugin
{
    // The same as guid in plugin.json.
    public static readonly Guid PluginId = Guid.Parse("b3f6a1d4-9c27-4e58-8a60-52d7c0e4f913");
    public const string Prefix = "api/plugins/kobo";

    public Guid Id => PluginId;
    public string Name => "Athenaeum Kobo";
    public string Description => "La liseuse Kobo se synchronise avec Athenaeum comme avec sa boutique : les livres choisis arrivent tout seuls, et la page, le temps de lecture et les passages reviennent. Chacun branche la sienne, et choisit ce qu'elle reçoit.";
    public Version Version => typeof(KoboPlugin).Assembly.GetName().Version!;
    public IReadOnlyList<PluginSetting> Settings => [new("shop", "Laisser marcher la boutique Kobo", SettingType.Bool, "true", "Le serveur transmet alors à Kobo ce qui n'est pas pour lui. Éteint, il ne parle jamais à Kobo.")];
    public IReadOnlyList<ClientAsset> ClientAssets => [new("css", $"{Prefix}/kobo.css?v={Asset.Version}"), new("js", $"{Prefix}/kobo.js?v={Asset.Version}")];
    public void ConfigureServices(IServiceCollection services) { services.AddHttpClient("kobo").ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = System.Net.DecompressionMethods.All }); services.AddSingleton<Store>().AddSingleton<Wire>(); }

    private static int Uid(HttpContext ctx) => int.TryParse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    public record DeviceInput(string? Name = null, List<ShelfInput>? Shelves = null, bool? Shop = null, bool? Passages = null, bool? Back = null);
    public record ShelfInput(string? Id, string Name, string Query);
    public record BooksInput(List<int>? Add = null, List<int>? Remove = null, List<int>? Series = null);

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        routes.MapGet($"/{Prefix}/kobo.js", (HttpContext ctx) => Asset.Serve(ctx, Asset.Script, "text/javascript; charset=utf-8")).AllowAnonymous();
        routes.MapGet($"/{Prefix}/kobo.css", (HttpContext ctx) => Asset.Serve(ctx, Asset.Style, "text/css; charset=utf-8")).AllowAnonymous();
        Wire.Map(routes);

        var api = routes.MapGroup($"/{Prefix}").RequireAuthorization();
        api.MapGet("/", (HttpContext ctx, Store store, IPluginSettings settings, ILibraryHost library) => Results.Ok(new { may = library.May(Uid(ctx), "download"), shop = settings.Get(PluginId, "shop") != "false", devices = store.Of(Uid(ctx)).Select(Tell) }));
        api.MapPost("/", (DeviceInput input, HttpContext ctx, Store store, IPluginSettings settings, ILibraryHost library) =>
        {
            var uid = Uid(ctx); if (!library.May(uid, "download")) return Results.Json(new { error = "Ce compte ne peut pas télécharger de fichiers." }, statusCode: 403);
            if (store.Of(uid).Count() >= 12) return Results.BadRequest(new { error = "Il y a trop de liseuses." });
            var secret = Store.Secret();
            var d = new Device(Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6)), uid, Cut(input.Name, 60) ?? "Kobo", Store.Digest(secret)) { Shop = settings.Get(PluginId, "shop") != "false", Shelves = [new(Guid.NewGuid().ToString(), "À lire", "state=want"), new(Guid.NewGuid().ToString(), "En cours", "state=reading")] };
            store.Put(d with { Shelves = Shelves(d, input.Shelves) ?? d.Shelves });
            return Results.Ok(new { device = Tell(store.Get(d.Id)!), address = Address(ctx, secret) });
        });
        api.MapPut("/{id}", (string id, DeviceInput input, HttpContext ctx, Store store, IPluginSettings settings) => Mine(ctx, store, id) is not { } d ? Results.NotFound()
            : Results.Ok(Tell(store.Change(id, o => o with { Name = Cut(input.Name, 60) ?? o.Name, Shelves = Shelves(o, input.Shelves) ?? o.Shelves, Shop = (input.Shop ?? o.Shop) && settings.Get(PluginId, "shop") != "false", Passages = input.Passages ?? o.Passages, Out = input.Back == true ? [] : o.Out })!)));
        // Another address: the one before does not open anything any more.
        api.MapPost("/{id}/address", (string id, HttpContext ctx, Store store) => { if (Mine(ctx, store, id) is not { } d) return Results.NotFound(); var secret = Store.Secret(); store.Put(d with { Secret = Store.Digest(secret), Serial = null }); return Results.Ok(new { address = Address(ctx, secret) }); });
        api.MapDelete("/{id}", (string id, HttpContext ctx, Store store) => { if (Mine(ctx, store, id) is null) return Results.NotFound(); store.Drop(id); return Results.NoContent(); });
        api.MapGet("/{id}/books", async (string id, HttpContext ctx, Store store, Wire wire, IDeviceHost host, CancellationToken ct) =>
        {
            if (Mine(ctx, store, id) is not { } d) return Results.NotFound(); var (want, _) = await wire.WantedAsync(d, ct); var all = await host.BooksAsync(want, d.User, ct);
            return Results.Ok(new { total = all.Count(b => b.Format == "epub"), left = all.Count(b => b.Format != "epub"), size = all.Where(b => b.Format == "epub").Sum(b => b.Size), books = all.Where(b => b.Format == "epub").Take(400).Select(b => new { b.Id, b.Title, b.Authors, b.Cover, there = d.Has.ContainsKey(b.Id), byHand = d.Books.Contains(b.Id), percent = b.Place?.Percent ?? 0 }) });
        });
        api.MapPost("/{id}/books", async (string id, BooksInput input, HttpContext ctx, Store store, IDeviceHost host, IShelfHost shelves, CancellationToken ct) =>
        {
            if (Mine(ctx, store, id) is not { } d) return Results.NotFound(); var add = (input.Add ?? []).ToList();
            if (input.Series is { Count: > 0 } series) add.AddRange((await shelves.SeriesAsync([.. series.Take(500)], d.User, 0, ct)).SelectMany(s => s.Items).Select(i => i.Id));
            var good = (await host.BooksAsync([.. add.Take(2000)], d.User, ct)).Where(b => b.Format == "epub").Select(b => b.Id).ToHashSet(); var gone = (input.Remove ?? []).ToHashSet();
            store.Change(id, o => o with { Books = [.. o.Books.Where(i => !gone.Contains(i)).Concat(good).Distinct().TakeLast(3000)], Out = [.. o.Out.Where(i => !good.Contains(i)).Concat(gone.Where(i => o.Has.ContainsKey(i))).Distinct()] });
            return Results.Ok(new { added = good.Count, left = add.Distinct().Count() - good.Count });
        });
    }

    private static Device? Mine(HttpContext ctx, Store store, string id) => store.Get(id) is { } d && d.User == Uid(ctx) ? d : null;
    private static string Address(HttpContext c, string secret) => $"{c.Request.Scheme}://{c.Request.Host}{c.Request.PathBase}/{Prefix}/d/{secret}";
    private static string? Cut(string? s, int max) => s?.Trim() is { Length: > 0 } t ? t[..Math.Min(max, t.Length)] : null;
    private static List<Shelf>? Shelves(Device d, List<ShelfInput>? all) => all == null ? null : [.. all.Where(s => Cut(s.Name, 80) != null && Cut(s.Query, 1000) != null).Take(30).Select(s => new Shelf(d.Shelves.FirstOrDefault(x => x.Id == s.Id)?.Id ?? Guid.NewGuid().ToString(), Cut(s.Name, 80)!, Cut(s.Query, 1000)!.TrimStart('?')))];
    private static object Tell(Device d) => new { d.Id, d.Name, d.Model, d.CreatedAt, d.SeenAt, d.Shelves, d.Shop, d.Passages, books = d.Books, has = d.Has.Count, removed = d.Out.Count, log = d.Log.Take(12) };
}

/// <summary>The files of the page, read from the DLL once.</summary>
internal static class Asset
{
    private static readonly string[] Scripts = ["lang.js", "icons.js", "kobo.js"];
    public static readonly byte[] Script = Encoding.UTF8.GetBytes($"(() => {{\n{string.Join("\n", Scripts.Select(Read))}\n}})()\n");
    public static readonly byte[] Style = Encoding.UTF8.GetBytes(Read("kobo.css"));
    public static readonly string Version = Convert.ToHexStringLower(SHA256.HashData([.. Script, .. Style]))[..12];
    private static string Read(string name) { using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!; using var r = new StreamReader(s); return r.ReadToEnd(); }
    public static IResult Serve(HttpContext ctx, byte[] body, string type) { ctx.Response.Headers.CacheControl = "public, max-age=31536000, immutable"; return Results.Bytes(body, type); }
}
