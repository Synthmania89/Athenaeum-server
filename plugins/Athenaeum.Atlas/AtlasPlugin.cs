using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Athenaeum.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Athenaeum.Atlas;

/// <summary>
/// Atlas: the worlds that books tell of. Maps with their places and their journeys, charts of stars, and the people of a story as a sky. They open beside
/// the book, read or listened to, and follow it: what the reader has not come to yet stays in the mist.
/// </summary>
public class AtlasPlugin : IPlugin
{
    // The same as ID in web/base.js, and as guid in plugin.json.
    public static readonly Guid PluginId = Guid.Parse("a3b1f7c6-90d4-4f5e-8c1b-5de2a7f04c19");
    public const string Prefix = "api/plugins/atlas";
    private const long PictureMax = 40_000_000;

    public Guid Id => PluginId;
    public string Name => "Athenaeum Atlas";
    public string Description => "Les mondes des livres : cartes vivantes, cartes d'étoiles et personnages, à côté du texte ou du son. Ce que vous n'avez pas encore lu reste dans la brume.";
    public Version Version => typeof(AtlasPlugin).Assembly.GetName().Version!;

    public IReadOnlyList<PluginSetting> Settings =>
    [
        new("everyone", "Tout le monde peut faire ses propres mondes", SettingType.Bool, "true", "Chacun est seul à voir les siens. Ceux des administrateurs sont pour tous ceux qui peuvent ouvrir le livre."),
        new("galaxy", "La galaxie : toute la bibliothèque en ciel", SettingType.Bool, "true"),
    ];
    public IReadOnlyList<ClientAsset> ClientAssets => [new("css", $"{Prefix}/atlas.css?v={Asset.Version}"), new("js", $"{Prefix}/atlas.js?v={Asset.Version}")];
    public void ConfigureServices(IServiceCollection services) => services.AddSingleton<Store>();

    private static int Uid(HttpContext ctx) => int.TryParse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    private static bool Admin(HttpContext ctx) => ctx.User.FindFirstValue(ClaimTypes.Role) == "admin";
    private static bool Makes(HttpContext ctx, IPluginSettings s) => Admin(ctx) || s.Get(PluginId, "everyone") != "false";
    private static bool Edits(HttpContext ctx, World w) => w.Personal ? w.Owner == Uid(ctx) : Admin(ctx);

    public record Input(string? Name = null, string? Text = null, bool? Personal = null, List<Link>? Links = null, List<Sheet>? Sheets = null, int? Rev = null);
    /// <summary>A book of the story, read or listened to: the same one in several forms is one step.</summary>
    private sealed record Step(string Title, List<ShelfItem> Books);

    /// <summary>The books of a world as this person sees them, in the order of the story.</summary>
    private static async Task<List<Step>> StepsAsync(World w, IShelfHost host, int uid, CancellationToken ct)
    {
        var series = (await host.SeriesAsync([.. w.Links.Where(l => l.Type == "series").Select(l => l.Id)], uid, 400, ct)).ToDictionary(s => s.Id);
        var items = (await host.ItemsAsync([.. w.Links.Where(l => l.Type == "item").Select(l => l.Id)], uid, ct)).ToDictionary(i => i.Id);
        var steps = new List<Step>(); var by = new Dictionary<string, Step>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in w.Links)
            foreach (var b in l.Type == "series" ? series.GetValueOrDefault(l.Id)?.Items ?? [] : items.TryGetValue(l.Id, out var one) ? [one] : [])
            {
                // The audiobook of a novel, or its translation, is the same place in the story: by its number in the saga, else by its title.
                var key = b is { Saga: { Length: > 0 } saga, SagaNumber: { } n } ? $"{saga}#{n}" : b.Title.Length > 0 ? b.Title : b.SeriesName;
                if (by.TryGetValue(key, out var step)) { if (step.Books.All(x => x.Id != b.Id)) step.Books.Add(b); }
                else { by[key] = step = new(b.Title.Length > 0 ? b.Title : b.SeriesName, [b]); steps.Add(step); }
            }
        return steps;
    }
    /// <summary>A shared world is for whoever may open one of its books. One that is about no book yet is for the administrators.</summary>
    private static bool Sees(HttpContext ctx, World w, List<Step> steps) => w.Personal ? w.Owner == Uid(ctx) : steps.Count > 0 || Admin(ctx);

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        routes.MapGet($"/{Prefix}/atlas.js", (HttpContext ctx) => Asset.Serve(ctx, Asset.Script, "text/javascript; charset=utf-8")).AllowAnonymous();
        routes.MapGet($"/{Prefix}/atlas.css", (HttpContext ctx) => Asset.Serve(ctx, Asset.Style, "text/css; charset=utf-8")).AllowAnonymous();
        var api = routes.MapGroup($"/{Prefix}").RequireAuthorization();

        // All the worlds this person sees, with the numbers of their books: the interface knows at once which book has one.
        api.MapGet("/", async (HttpContext ctx, Store store, IShelfHost host, IPluginSettings settings, CancellationToken ct) =>
        {
            var list = new List<object>();
            foreach (var w in store.All.Where(w => !w.Personal || w.Owner == Uid(ctx)))
            {
                var steps = await StepsAsync(w, host, Uid(ctx), ct); if (!Sees(ctx, w, steps)) continue;
                var place = steps.FindLastIndex(s => s.Books.Any(b => b.Finished || b.Percent > 0));
                list.Add(new { w.Id, w.Name, w.Text, w.Personal, edits = Edits(ctx, w), books = steps.Count, items = steps.SelectMany(s => s.Books).Select(b => b.Id), series = w.Links.Where(l => l.Type == "series").Select(l => l.Id), covers = steps.Select(s => s.Books[0].Cover ?? s.Books[0].SeriesCover).Where(c => c != null).Take(4), reached = place + 1,
                    sheets = w.Sheets.Select(s => new { s.Id, s.Name, s.Type, s.Back, s.Seed, s.Ratio, picture = s.Picture, count = s.Places.Count + s.People.Count }) });
            }
            return new { worlds = list, make = Makes(ctx, settings), share = Admin(ctx), galaxy = settings.Get(PluginId, "galaxy") != "false" };
        });

        api.MapGet("/{id}", async (string id, HttpContext ctx, Store store, IShelfHost host, CancellationToken ct) =>
        {
            if (store.Find(id) is not { } w || w.Personal && w.Owner != Uid(ctx)) return Results.NotFound();
            var steps = await StepsAsync(w, host, Uid(ctx), ct); if (!Sees(ctx, w, steps)) return Results.NotFound();
            return Results.Ok(new { world = w, edits = Edits(ctx, w), steps = steps.Select(s => new { s.Title, cover = s.Books[0].Cover ?? s.Books[0].SeriesCover, books = s.Books.Select(b => new { b.Id, b.SeriesId, kind = b.Kind.ToString().ToLowerInvariant(), b.Percent, b.Finished }) }) });
        });

        api.MapPost("/", (Input input, HttpContext ctx, Store store, IPluginSettings settings) =>
        {
            if (!Makes(ctx, settings)) return Results.Forbid();
            if (string.IsNullOrWhiteSpace(input.Name)) return Results.BadRequest(new { error = "Il faut un nom." });
            if (!Admin(ctx) && store.All.Count(w => w.Owner == Uid(ctx)) >= 100) return Results.BadRequest(new { error = "Cent mondes, c'est déjà beaucoup." });
            var w = Merge(new World { Id = Guid.NewGuid().ToString("n")[..16], Owner = Uid(ctx), Personal = true }, input, ctx);
            return Results.Ok(store.Save(w, null));
        });
        api.MapPut("/{id}", (string id, Input input, HttpContext ctx, Store store) =>
        {
            if (store.Find(id) is not { } w || !Edits(ctx, w)) return Results.NotFound();
            return store.Save(Merge(w, input, ctx), input.Rev) is { } saved ? Results.Ok(new { saved.Rev, saved.Personal }) : Results.Conflict(new { error = "Ce monde a été changé ailleurs entre-temps : rechargez la page." });
        });
        api.MapDelete("/{id}", (string id, HttpContext ctx, Store store) => { if (store.Find(id) is not { } w || !Edits(ctx, w)) return Results.NotFound(); store.Delete(id); return Results.NoContent(); });

        // ---------------- pictures: the maps that people already have. They stay in the folder of the server.
        api.MapPost("/{id}/picture", async (string id, HttpContext ctx, Store store, CancellationToken ct) =>
        {
            if (store.Find(id) is not { } w || !Edits(ctx, w)) return Results.NotFound();
            if (ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } f) f.MaxRequestBodySize = PictureMax;
            // A folder that is filled without end would fill the disk of the server.
            if (Directory.EnumerateFiles(store.Folder(id)).Count() > 150) return Results.BadRequest(new { error = "Ce monde a déjà beaucoup d'images." });
            if (ctx.Request.ContentLength > PictureMax) return Results.BadRequest(new { error = "Cette image est trop lourde : 40 Mo au plus." });
            var head = new byte[12]; var n = await ctx.Request.Body.ReadAtLeastAsync(head, 12, false, ct); var ext = n == 12 ? Kind(head) : null;
            if (ext == null) return Results.BadRequest(new { error = "Il faut une image JPEG, PNG ou WebP." });
            var name = $"{Store.New()}.{ext}"; var path = Path.Combine(store.Folder(id), name); long size = n;
            try
            {
                await using var file = File.Create(path); await file.WriteAsync(head, ct); var part = new byte[81920]; int got;
                while ((got = await ctx.Request.Body.ReadAsync(part, ct)) > 0) { if ((size += got) > PictureMax) throw new InvalidDataException(); await file.WriteAsync(part.AsMemory(0, got), ct); }
            }
            catch (InvalidDataException) { File.Delete(path); return Results.BadRequest(new { error = "Cette image est trop lourde : 40 Mo au plus." }); }
            catch { File.Delete(path); throw; }
            return Results.Ok(new { picture = name });
        });
        api.MapGet("/{id}/picture/{name}", async (string id, string name, HttpContext ctx, Store store, IShelfHost host, CancellationToken ct) =>
        {
            if (store.Find(id) is not { } w || w.Personal && w.Owner != Uid(ctx) || !Sees(ctx, w, await StepsAsync(w, host, Uid(ctx), ct))) return Results.NotFound();
            // One of the files of this world, or nothing.
            var path = Directory.Exists(store.Folder(w.Id)) ? Directory.EnumerateFiles(store.Folder(w.Id)).FirstOrDefault(f => Path.GetFileName(f) == name) : null; var type = Path.GetExtension(path) switch { ".jpg" => "image/jpeg", ".png" => "image/png", ".webp" => "image/webp", _ => null };
            if (type == null || path == null) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, max-age=31536000, immutable"; ctx.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(path, type);
        });

        // ---------------- from one server to another: a world in one file, with its pictures
        api.MapGet("/{id}/export", async (string id, HttpContext ctx, Store store, IShelfHost host, CancellationToken ct) =>
        {
            if (store.Find(id) is not { } w || !Edits(ctx, w)) return Results.NotFound();
            var pictures = w.Sheets.Where(s => s.Picture != null && File.Exists(Path.Combine(store.Folder(id), s.Picture))).Select(s => s.Picture!).Distinct().ToDictionary(p => p, p => Convert.ToBase64String(File.ReadAllBytes(Path.Combine(store.Folder(id), p))));
            var name = string.Concat(w.Name.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' ? c : ' ')).Trim() is { Length: > 0 } s ? s : "world";
            // The numbers of the books mean nothing elsewhere: their rank in the story is what is kept.
            var steps = await StepsAsync(w, host, Uid(ctx), ct); int Rank(int b) => b < 0 ? b : steps.FindIndex(s => s.Books.Any(x => x.Id == b)) is var n && n >= 0 ? -n - 1 : 0;
            return Results.File(JsonSerializer.SerializeToUtf8Bytes(new { athenaeum = "atlas", version = 1, world = w with { Owner = 0, Links = [], Sheets = [.. w.Sheets.Select(s => Store.Rename(s, Rank))] }, pictures }, Store.Json), "application/json", $"{name}.atlas.json");
        });
        api.MapPost("/import", async (HttpContext ctx, Store store, IPluginSettings settings, CancellationToken ct) =>
        {
            if (!Makes(ctx, settings)) return Results.Forbid();
            if (!Admin(ctx) && store.All.Count(w => w.Owner == Uid(ctx)) >= 100) return Results.BadRequest(new { error = "Cent mondes, c'est déjà beaucoup." });
            if (ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } f) f.MaxRequestBodySize = PictureMax * 4;
            Packed? file; try { file = await JsonSerializer.DeserializeAsync<Packed>(ctx.Request.Body, Store.Json, ct); } catch (JsonException) { file = null; }
            if (file?.World is not { } w || file.Athenaeum != "atlas") return Results.BadRequest(new { error = "Ce fichier n'est pas un monde de l'Atlas." });
            var id = Guid.NewGuid().ToString("n")[..16]; Directory.CreateDirectory(store.Folder(id)); var names = new Dictionary<string, string>();
            foreach (var (name, data) in (file.Pictures ?? []).Take(60))
            {
                byte[] bytes; try { bytes = Convert.FromBase64String(data); } catch (FormatException) { continue; }
                if (bytes.Length < 12 || bytes.Length > PictureMax || Kind(bytes) is not { } ext) continue;
                names[name] = $"{Store.New()}.{ext}"; await File.WriteAllBytesAsync(Path.Combine(store.Folder(id), names[name]), bytes, ct);
            }
            // Its books are another library's: whoever imports it says which ones they are here, in their order, and the moments follow.
            var made = store.Save(w with { Id = id, Owner = Uid(ctx), Personal = true, Rev = 0, Name = string.IsNullOrWhiteSpace(w.Name) ? "Atlas" : w.Name[..Math.Min(w.Name.Length, 160)], Text = w.Text?[..Math.Min(w.Text.Length, 6000)], Links = [], Sheets = [.. (w.Sheets ?? []).Take(40).Select(s => Store.Clean(s) with { Picture = s.Picture != null && names.TryGetValue(s.Picture, out var n) ? n : null })] }, null);
            return Results.Ok(new { made!.Id });
        }).DisableAntiforgery();
    }
    private sealed record Packed(string? Athenaeum, World? World, Dictionary<string, string>? Pictures);

    private static World Merge(World w, Input i, HttpContext ctx) => w with
    {
        Name = string.IsNullOrWhiteSpace(i.Name) ? w.Name : i.Name.Trim()[..Math.Min(i.Name.Trim().Length, 160)], Text = i.Text == null ? w.Text : i.Text.Trim() is { Length: > 0 } t ? t[..Math.Min(t.Length, 6000)] : null,
        Personal = i.Personal is { } p && Admin(ctx) ? p : w.Personal, Links = i.Links == null ? w.Links : [.. i.Links.Where(l => l.Type is "series" or "item" && l.Id > 0).DistinctBy(l => (l.Type, l.Id)).Take(200)], Sheets = i.Sheets == null ? w.Sheets : [.. i.Sheets.Take(40).Select(Store.Clean)],
    };
    /// <summary>What a file really is, by its first bytes and not by its name. An SVG can hold a program: none here.</summary>
    private static string? Kind(byte[] h) => h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF ? "jpg" : h[0] == 0x89 && h[1] == 'P' && h[2] == 'N' && h[3] == 'G' ? "png" : h[0] == 'R' && h[1] == 'I' && h[2] == 'F' && h[3] == 'F' && h[8] == 'W' && h[9] == 'E' && h[10] == 'B' && h[11] == 'P' ? "webp" : null;
}

/// <summary>The files for the browser, inside the DLL: one script and one style, with a name that changes when they do.</summary>
internal static class Asset
{
    private static readonly string[] Scripts = ["icons.js", "earth.js", "base.js", "island.js", "view.js", "map.js", "stars.js", "cast.js", "galaxy.js", "edit.js", "page.js", "atlas.js"];
    public static readonly byte[] Script = Encoding.UTF8.GetBytes($"(() => {{\n{string.Join("\n", Scripts.Select(Read))}\n}})()\n");
    public static readonly byte[] Style = Encoding.UTF8.GetBytes(Read("atlas.css"));
    public static readonly string Version = Convert.ToHexStringLower(SHA256.HashData([.. Script, .. Style]))[..12];
    private static string Read(string name) { using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!; using var r = new StreamReader(s); return r.ReadToEnd(); }
    public static IResult Serve(HttpContext ctx, byte[] body, string type) { ctx.Response.Headers.CacheControl = "public, max-age=31536000, immutable"; return Results.Bytes(body, type); }
}
