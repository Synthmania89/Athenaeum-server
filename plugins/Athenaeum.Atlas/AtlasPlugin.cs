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
    private const long PictureMax = Pack.PictureMax;

    public Guid Id => PluginId;
    public string Name => "Athenaeum Atlas";
    public string Description => "Les mondes des livres : cartes en relief, étoiles et planètes, personnages et œuvres d'art, sur la page de la série et à côté du texte ou du son. Ce que vous n'avez pas encore lu reste dans la brume.";
    public Version Version => typeof(AtlasPlugin).Assembly.GetName().Version!;

    public IReadOnlyList<PluginSetting> Settings =>
    [
        new("everyone", "Tout le monde peut faire ses propres mondes", SettingType.Bool, "true", "Chacun est seul à voir les siens. Ceux des administrateurs sont pour tous ceux qui peuvent ouvrir le livre."),
        new("beside", "Garder les cartes dans le dossier « Maps » des séries", SettingType.Bool, "true", "Les cartes pour tous s'écrivent à côté des livres, dans un fichier .atlas : elles suivent la bibliothèque si elle change de serveur. Il faut que la bibliothèque garde ses fiches dans ses dossiers."),
        new("galaxy", "La galaxie : toute la bibliothèque en ciel", SettingType.Bool, "true"),
        new("find", "Trouver des cartes en ligne", SettingType.Bool, "true", "L'Atlas lit une liste de cartes libres, et va chercher celles qu'on lui demande sur GitHub et Wikimedia Commons. Rien de votre bibliothèque ne leur est envoyé, sauf les mots d'une recherche."),
    ];
    public IReadOnlyList<ClientAsset> ClientAssets => [new("css", $"{Prefix}/atlas.css?v={Asset.Version}"), new("js", $"{Prefix}/atlas.js?v={Asset.Version}")];
    public void ConfigureServices(IServiceCollection services) => services.AddSingleton<Store>().AddSingleton<Catalogue>().AddSingleton<Bin>().AddSingleton<Gallery>().AddSingleton<MapFolders>().AddHostedService(s => s.GetRequiredService<MapFolders>());

    internal static int Uid(HttpContext ctx) => int.TryParse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    internal static bool Admin(HttpContext ctx) => ctx.User.FindFirstValue(ClaimTypes.Role) == "admin";
    private static bool Makes(HttpContext ctx, IPluginSettings s) => Admin(ctx) || s.Get(PluginId, "everyone") != "false";
    private static bool Finds(HttpContext ctx, IPluginSettings s) => Makes(ctx, s) && s.Get(PluginId, "find") != "false";
    private static bool Edits(HttpContext ctx, World w) => w.Personal ? w.Owner == Uid(ctx) : Admin(ctx);

    public record Input(string? Name = null, string? Text = null, bool? Personal = null, List<Link>? Links = null, List<Sheet>? Sheets = null, int? Rev = null, string? Category = null);
    public record Take(bool Personal = true, string? Lang = null, string? File = null, string? World = null, string? Name = null, List<Link>? Links = null);

    internal static async Task<string> WhoAsync(ILibraryHost library, HttpContext ctx, CancellationToken ct) => (await library.PeopleAsync(ct)).FirstOrDefault(p => p.Id == Uid(ctx))?.Name ?? "";
    private static async Task<Told> ToldAsync(World w, IShelfHost host, int uid, CancellationToken ct) => (await Books.OfAsync([w], host, uid, ct)).Of(w);
    /// <summary>A shared world is for whoever may open one of its books. One that is about no book yet is for the administrators.</summary>
    private static bool Sees(HttpContext ctx, World w, Told told) => w.Personal ? w.Owner == Uid(ctx) : told.Items.Count > 0 || told.Series.Count > 0 || Admin(ctx);

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        routes.MapGet($"/{Prefix}/atlas.js", (HttpContext ctx) => Asset.Serve(ctx, Asset.Script, "text/javascript; charset=utf-8")).AllowAnonymous();
        routes.MapGet($"/{Prefix}/atlas.css", (HttpContext ctx) => Asset.Serve(ctx, Asset.Style, "text/css; charset=utf-8")).AllowAnonymous();
        var api = routes.MapGroup($"/{Prefix}").RequireAuthorization();

        // The two engines that draw in three dimensions are heavy: they come when a map in relief or a sky is opened, and not before.
        routes.MapGet($"/{Prefix}/engines.js", (HttpContext ctx) => Asset.Serve(ctx, Asset.Engines, "text/javascript; charset=utf-8")).AllowAnonymous();
        routes.MapGet($"/{Prefix}/earth.json", (HttpContext ctx) => Asset.Serve(ctx, Asset.Earth, "application/json")).RequireAuthorization();

        // All the worlds this person sees, with the numbers of their books: the interface knows at once which book has one.
        api.MapGet("/", async (HttpContext ctx, Store store, IShelfHost host, IPluginSettings settings, Bin bin, CancellationToken ct) =>
        {
            var mine = store.All.Where(w => !w.Personal || w.Owner == Uid(ctx)).ToList(); var books = await Books.OfAsync(mine, host, Uid(ctx), ct); var list = new List<object>();
            foreach (var kept in mine)
            {
                var w = Spoken.Head(kept); var told = books.Of(kept); if (!Sees(ctx, w, told)) continue; var steps = told.Steps;
                var place = steps.Select((s, i) => s.Books.Where(b => b.Finished || b.Percent > 0).Select(b => Catalogue.VolumeOf(w.About, b) is { } v ? b.Finished ? v.To - 1 : Math.Min(v.To - 1, i + (v.Ends?.Count(x => x <= b.Percent) ?? (int)(b.Percent * (v.To - v.From + 1)))) : i).DefaultIfEmpty(-1).Max()).DefaultIfEmpty(-1).Max();
                list.Add(new { w.Id, w.Name, w.Names, w.Text, w.Texts, w.Personal, w.Source, w.Category, w.Thumb, w.Rev, kept = MapFolders.Home(w), edits = Edits(ctx, w), books = steps.Count(s => s.Books.Count > 0), items = told.Items, series = told.Series, covers = steps.Where(s => s.Books.Count > 0).Select(s => s.Books[0].Cover ?? s.Books[0].SeriesCover).Where(c => c != null).Take(4), reached = place + 1,
                    sheets = w.Sheets.Select(s => new { s.Id, s.Name, s.Names, s.Type, s.Back, s.Seed, s.Ratio, picture = s.Picture, count = s.Places.Count + s.People.Count }) });
            }
            return new { worlds = list, make = Makes(ctx, settings), find = Finds(ctx, settings), share = Admin(ctx), bin = bin.Count(ctx), galaxy = settings.Get(PluginId, "galaxy") != "false", engines = Asset.EnginesVersion };
        });

        api.MapGet("/{id}", async (string id, HttpContext ctx, Store store, IShelfHost host, Catalogue maps, CancellationToken ct) =>
        {
            if (store.Find(id) is not { } w || w.Personal && w.Owner != Uid(ctx)) return Results.NotFound();
            if ((w.About != null || w.Source != null) && Edits(ctx, w)) w = await GrownAsync(w, store, maps, host, Uid(ctx), ct);
            var told = await ToldAsync(w, host, Uid(ctx), ct); if (!Sees(ctx, w, told)) return Results.NotFound();
            return Results.Ok(new { world = Spoken.Whole(w).Shown(), kept = MapFolders.Home(w), edits = Edits(ctx, w), file = w.File != null && Edits(ctx, w) ? new { name = w.Outside == null ? Path.GetFileName(w.File) : null, w.Ours, pictures = w.Outside?.Count } : null, pages = told.Series.Count, online = Online((await maps.FindAsync(w.Source, ct))?.Online), steps = told.Steps.Select((s, i) => new { s.Title, names = i < w.About?.Books.Count ? Catalogue.All(w.About.Books[i].Title) : null, cover = s.Books.Count > 0 ? s.Books[0].Cover ?? s.Books[0].SeriesCover : null, books = s.Books.Select(b => { var v = Catalogue.VolumeOf(w.About, b); return new { b.Id, b.SeriesId, kind = b.Kind.ToString().ToLowerInvariant(), b.Percent, b.Finished, b.Language, last = v?.To, ends = v?.Ends, from = v?.Start, until = v?.End }; }) }) });
        });
        // Where the chapters of its books end, for a map that counts in chapters: asked for after it is shown, because the words of a book take a moment to be read.
        api.MapGet("/{id}/chapters", async (string id, string? need, HttpContext ctx, Store store, IShelfHost host, ITextHost texts, ILibraryHost library, CancellationToken ct) =>
        {
            if (store.Find(id) is not { } w || w.Personal && w.Owner != Uid(ctx)) return Results.NotFound();
            var told = await ToldAsync(w, host, Uid(ctx), ct); if (!Sees(ctx, w, told)) return Results.NotFound();
            return Results.Ok(await Chapters.OfAsync(w, told.Steps, need, Uid(ctx), texts, library, ct));
        });

        api.MapPost("/", (Input input, HttpContext ctx, Store store, MapFolders files, IPluginSettings settings) =>
        {
            if (!Makes(ctx, settings)) return Results.Forbid();
            if (string.IsNullOrWhiteSpace(input.Name)) return Results.BadRequest(new { error = "Il faut un nom." });
            if (!Admin(ctx) && store.All.Count(w => w.Owner == Uid(ctx)) >= 100) return Results.BadRequest(new { error = "Cent mondes, c'est déjà beaucoup." });
            var w = Merge(new World { Id = Guid.NewGuid().ToString("n")[..16], Owner = Uid(ctx), Personal = true }, input, ctx);
            var made = store.Save(w, null)!; files.Changed(made); return Results.Ok(made.Shown());
        });
        api.MapPut("/{id}", (string id, Input input, HttpContext ctx, Store store, MapFolders files) =>
        {
            if (store.Find(id) is not { } w || !Edits(ctx, w)) return Results.NotFound();
            if (store.Save(Merge(w, input, ctx), input.Rev) is { } done) files.Changed(done); else done = null; return done is { } saved ? Results.Ok(new { saved.Rev, saved.Personal }) : Results.Conflict(new { error = "Ce monde a été changé ailleurs entre-temps : rechargez la page." });
        });
        // Taken away, and not lost: it waits in the bin.
        api.MapDelete("/{id}", async (string id, bool? leave, HttpContext ctx, Store store, MapFolders files, ILibraryHost library, CancellationToken ct) =>
        {
            if (store.Find(id) is not { } w || !Edits(ctx, w)) return Results.NotFound();
            try { var gone = await files.RemoveAsync(id, leave == true, Uid(ctx), await WhoAsync(library, ctx, ct), ct); return Results.Ok(new { bin = gone.Id }); } catch (AtlasException e) { return Results.BadRequest(new { error = e.Message }); }
        });
        api.MapDelete("/{id}/sheets/{sheet}", async (string id, string sheet, HttpContext ctx, Store store, MapFolders files, ILibraryHost library, CancellationToken ct) =>
        {
            if (store.Find(id) is not { } w || !Edits(ctx, w)) return Results.NotFound();
            try { var gone = await files.RemoveSheetAsync(id, sheet, Uid(ctx), await WhoAsync(library, ctx, ct), ct); return Results.Ok(new { bin = gone.Id }); } catch (AtlasException e) { return Results.BadRequest(new { error = e.Message }); }
        });

        // The picture of its card: a view of the map itself, taken by the page of somebody who may change it.
        api.MapPost("/{id}/thumb", async (string id, HttpContext ctx, Store store, CancellationToken ct) =>
        {
            if (store.Find(id) is not { } w || !Edits(ctx, w)) return Results.NotFound(); if (ctx.Request.ContentLength is > 1_500_000 or null) return Results.BadRequest();
            using var all = new MemoryStream(); await ctx.Request.Body.CopyToAsync(all, ct); var bytes = all.ToArray(); if (Pack.Kind(bytes) is not { } ext) return Results.BadRequest(new { error = "Il faut une image JPEG, PNG ou WebP." });
            Directory.CreateDirectory(store.Folder(id)); var name = $"{Store.New()}.{ext}"; await File.WriteAllBytesAsync(Path.Combine(store.Folder(id), name), bytes, ct);
            return Results.Ok(new { thumb = store.Picturing(id, name)?.Thumb });
        });

        // ---------------- pictures: the maps that people already have. They stay in the folder of the server.
        api.MapPost("/{id}/picture", async (string id, HttpContext ctx, Store store, CancellationToken ct) =>
        {
            if (store.Find(id) is not { } w || !Edits(ctx, w)) return Results.NotFound();
            if (ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } f) f.MaxRequestBodySize = PictureMax;
            // A folder that is filled without end would fill the disk of the server.
            if (Directory.EnumerateFiles(store.Folder(id)).Count() > 150) return Results.BadRequest(new { error = "Ce monde a déjà beaucoup d'images." });
            if (ctx.Request.ContentLength > PictureMax) return Results.BadRequest(new { error = "Cette image est trop lourde : 40 Mo au plus." });
            var head = new byte[12]; var n = await ctx.Request.Body.ReadAtLeastAsync(head, 12, false, ct); var ext = n == 12 ? Pack.Kind(head) : null;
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
            if (store.Find(id) is not { } w || w.Personal && w.Owner != Uid(ctx) || !Sees(ctx, w, await ToldAsync(w, host, Uid(ctx), ct))) return Results.NotFound();
            // One of the files of this world, or nothing.
            if (store.Picture(w, name) is not { } path || !File.Exists(path) || Path.GetExtension(name).ToLowerInvariant() is not (".jpg" or ".png" or ".webp" or ".gif")) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, max-age=31536000, immutable"; ctx.Response.Headers.XContentTypeOptions = "nosniff"; ctx.Response.Headers.ContentSecurityPolicy = "default-src 'none'";
            return Results.File(path, Pack.Mime(Path.GetExtension(name).ToLowerInvariant()));
        });

        // ---------------- from one server to another: a world in one file, with its pictures. The same file as in the folder "Maps".
        api.MapGet("/{id}/export", async (string id, HttpContext ctx, Store store, IShelfHost host, CancellationToken ct) =>
        {
            if (store.Find(id) is not { } w || !Edits(ctx, w)) return Results.NotFound();
            var name = string.Concat(w.Name.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' ? c : ' ')).Trim() is { Length: > 0 } s ? s : "world";
            var steps = (await ToldAsync(w, host, Uid(ctx), ct)).Steps; int Rank(int b) => b < 0 ? b : steps.FindIndex(s => s.Books.Any(x => x.Id == b)) is var n && n >= 0 ? -n - 1 : 0;
            return Results.File(Pack.Write(w, Rank, p => store.Picture(w, p) is { } path && File.Exists(path) ? File.ReadAllBytes(path) : null), "application/zip", $"{name}.atlas");
        });
        api.MapPost("/import", async (HttpContext ctx, Store store, MapFolders files, IShelfHost host, IPluginSettings settings, CancellationToken ct) =>
        {
            if (!Makes(ctx, settings)) return Results.Forbid();
            if (!Admin(ctx) && store.All.Count(w => w.Owner == Uid(ctx)) >= 100) return Results.BadRequest(new { error = "Cent mondes, c'est déjà beaucoup." });
            if (ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } f) f.MaxRequestBodySize = Pack.FileMax;
            using var all = new MemoryStream(); try { await ctx.Request.Body.CopyToAsync(all, ct); } catch (BadHttpRequestException) { return Results.BadRequest(new { error = "Cette carte est trop lourde." }); }
            var id = Guid.NewGuid().ToString("n")[..16];
            try
            {
                // A world of the Atlas, or a map that another program made: outlines and places in GeoJSON, a table of stars, a picture.
                var (world, pictures) = Pack.Read(all.ToArray(), Path.GetFileNameWithoutExtension(ctx.Request.Query["name"].ToString()));
                var w = await Pack.TakeAsync(world, pictures, store.Folder(id), ct);
                // Its books are another library's: those that are here are found by their names, and whoever imports it says the others.
                var series = int.TryParse(ctx.Request.Query["series"], out var s0) ? s0 : 0; var links = w.About is { } about ? await Catalogue.LinksAsync(about, host, Uid(ctx), ct) : [];
                if (series > 0 && !(await host.SeriesAsync([series], Uid(ctx), 400, ct)).Any(s => s.Items.Any(i => links.Any(l => l.Type == "item" && l.Id == i.Id)))) links.Add(new Link("series", series, links.Count > 0 ? 0 : null));
                var made = store.Save(w with { Id = id, Owner = Uid(ctx), Personal = !Admin(ctx) || ctx.Request.Query["shared"] != "true", Links = links }, null)!; files.Changed(made);
                return Results.Ok(new { made.Id, books = links.Count });
            }
            catch (AtlasException e) { return Results.BadRequest(new { error = e.Message }); }
            finally { if (store.Find(id) == null && Directory.Exists(store.Folder(id))) Directory.Delete(store.Folder(id), true); }
        }).DisableAntiforgery();
        // Now rather than after the next scan.
        api.MapPost("/look", async (HttpContext ctx, MapFolders files, Gallery arts, CancellationToken ct) => { if (!Admin(ctx)) return Results.Forbid(); arts.Again(); return Results.Ok(new { came = await files.LookAsync(ct) }); });

        routes.ServiceProvider.GetRequiredService<Gallery>().Map(api); routes.ServiceProvider.GetRequiredService<Bin>().Map(api);
        MapFinding(api);
    }

    // ---------------------------------------------------------------- maps that somebody gave to everybody

    private static IEnumerable<Online> Online(List<Online>? all) => (all ?? []).Where(o => o.Url.StartsWith("https://", StringComparison.Ordinal));
    /// <summary>When each world was last looked at for books that came to the library since.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> Looked = new();
    private static async Task<World> GrownAsync(World w, Store store, Catalogue maps, IShelfHost host, int uid, CancellationToken ct)
    {
        if (Looked.TryGetValue(w.Id, out var at) && at > DateTime.UtcNow.AddMinutes(-10)) return w; Looked[w.Id] = DateTime.UtcNow;
        About? e = w.About ?? await maps.FindAsync(w.Source, ct); if (e == null || w.Parts is not { Count: > 0 }) return w;
        var more = (await Catalogue.LinksAsync(e, host, uid, ct)).Where(l => l.Part <= w.Parts.Count && w.Links.All(x => x.Type != l.Type || x.Id != l.Id) && w.Left?.Contains(l.Id) != true).ToList();
        return more.Count == 0 ? w : store.Save(w with { Links = [.. w.Links, .. more] }, w.Rev) ?? store.Find(w.Id) ?? w;
    }

    private static void MapFinding(RouteGroupBuilder api)
    {
        // What there is, those whose books are here first. Nothing goes out but the reading of the list.
        api.MapGet("/catalogue", async (string? lang, HttpContext ctx, Store store, IShelfHost host, IPluginSettings settings, Catalogue maps, CancellationToken ct) =>
        {
            if (!Makes(ctx, settings)) return Results.Forbid(); var finds = Finds(ctx, settings);
            var all = (await maps.AllAsync(finds, ct)).Worlds.Where(e => finds || e.Sheets.Any(s => s.Reader == "ready")).ToList(); var said = lang ?? "en"; var mine = await Catalogue.ByAsync(host, [.. all.SelectMany(e => e.Authors).Distinct()], Uid(ctx), ct);
            var words = all.SelectMany(e => e.Sagas).Where(x => x.Length > 2).Distinct().ToList(); var some = await host.FindAsync(new ShelfQuery { Words = words, Kinds = [MediaKind.Comic, MediaKind.Manga] }, Uid(ctx), ct); var drawn = await host.SeriesAsync([.. some.Series.Take(600)], Uid(ctx), 0, ct);
            var here = store.All.Where(w => w.Source != null && (w.Personal ? w.Owner == Uid(ctx) : true)).ToLookup(w => w.Source);
            return Results.Ok(all.Select(e =>
            {
                var books = mine.Select(i => (i, part: Catalogue.PartOf(e, i))).Where(x => x.part > 0).OrderBy(x => x.part).ToList(); var sheets = e.Sheets.Where(s => Reads.Contains(s.Reader)).ToList();
                return new
                {
                    e.Id, name = Catalogue.Say(e.Name, said), books = e.Books.Count, mine = books.Select(b => b.part).Distinct().Count(), read = books.Any(b => b.i.Percent > 0 || b.i.Finished), items = books.Select(b => b.i.Id), covers = books.DistinctBy(b => b.part).Select(b => b.i.Cover ?? b.i.SeriesCover).Where(c => c != null).Take(5), e.Language, tells = e.Covers, e.Category, text = Catalogue.Say(e.Text, said), ready = sheets.All(s => s.Reader == "ready"), thumb = Catalogue.HasThumb(e.Id), comics = drawn.Where(s => Catalogue.Drawn(e, s)).Select(s => s.Id), world = here[e.Id].FirstOrDefault()?.Id, online = Online(e.Online),
                    sheets = sheets.Select(s => new { name = Catalogue.Say(s.Name, said), s.Type, credit = s.Credit, picture = s.Reader == "picture" ? s.From : null }), people = sheets.Any(s => s.Reader is "bobiverse" or "expanse"),
                };
            }).Where(e => e.sheets.Any() || e.online.Any()).OrderByDescending(e => e.read).ThenByDescending(e => e.mine > 0));
        });

        api.MapPost("/catalogue/{key}", async (string key, Take take, HttpContext ctx, Store store, IShelfHost host, MapFolders files, IPluginSettings settings, Catalogue maps, CancellationToken ct) =>
        {
            if (!Makes(ctx, settings)) return Results.Forbid();
            if (!Admin(ctx) && store.All.Count(w => w.Owner == Uid(ctx)) >= 100) return Results.BadRequest(new { error = "Cent mondes, c'est déjà beaucoup." });
            if (await maps.FindAsync(key, ct) is not { } e || e.Sheets.Count == 0) return Results.NotFound();
            var lang = take.Lang ?? "en"; var links = await Catalogue.LinksAsync(e, host, Uid(ctx), ct);
            var id = Guid.NewGuid().ToString("n")[..16]; Directory.CreateDirectory(store.Folder(id)); var sheets = new List<Sheet>(); string? wrong = null;
            try
            {
                foreach (var r in e.Sheets.Where(s => Reads.Contains(s.Reader)).Take(20))
                    try { if (r.Reader == "ready") { var (world, pictures) = Pack.Read(Catalogue.Ready(r.From), e.Id); sheets.AddRange((await Pack.TakeAsync(world, pictures, store.Folder(id), ct)).Sheets); } else if (!Finds(ctx, settings)) continue; else if (r.Reader == "picture") sheets.Add(Readers.Picture(await maps.OneAsync(r.From, ct) is { } f ? r with { Ratio = (double)f.Width / f.Height, Credit = new(f.By, f.Licence, f.Terms, f.Home) } : r, lang) with { Picture = await KeepAsync(store, id, await maps.PictureAsync(r.From, Math.Clamp(r.Width, 200, 3840), ct), ct) }); else sheets.AddRange(Readers.Read(r, await maps.FilesAsync(r, ct), lang)); }
                    catch (AtlasException x) { wrong = x.Message; }
                if (sheets.Count == 0) return Results.BadRequest(new { error = wrong ?? "Cette carte n'est plus là où elle était." });
                var made = store.Save(new World { Id = id, Owner = Uid(ctx), Personal = !Admin(ctx) || take.Personal, Name = Catalogue.Say(e.Name, lang), Names = Catalogue.All(e.Name), Text = Catalogue.Say(e.Text, lang) is { Length: > 0 } text ? text : null, Category = e.Category, About = new() { Authors = e.Authors, Sagas = e.Sagas, Books = e.Books, Volumes = e.Volumes }, Thumb = await ThumbAsync(store, id, e.Id, ct), Source = e.Id, Parts = [.. e.Books.Select(b => new Part(Catalogue.Say(b.Title, lang)))], Links = links, Sheets = sheets }, null); files.Changed(made!);
                return Results.Ok(new { made!.Id, books = links.Select(l => l.Part).Distinct().Count(), missed = wrong != null });
            }
            finally { if (store.Find(id) == null) Directory.Delete(store.Folder(id), true); }
        });

        api.MapGet("/catalogue/{key}/thumb", (string key, HttpContext ctx) => { if (Catalogue.Thumb(key) is not { } b) return Results.NotFound(); ctx.Response.Headers.CacheControl = "public, max-age=604800"; return Results.Bytes(b, "image/webp"); });

        // Pictures of Wikimedia Commons, which anybody may use when they say whose they are.
        api.MapGet("/commons", async (string? q, HttpContext ctx, IPluginSettings settings, Catalogue maps, CancellationToken ct) =>
        {
            if (!Finds(ctx, settings)) return Results.Forbid();
            if (q?.Trim() is not { Length: > 1 and <= 120 } words) return Results.Ok(Array.Empty<object>());
            try { return Results.Ok(await maps.SearchAsync(words, ct)); } catch (AtlasException e) { return Results.BadRequest(new { error = e.Message }); }
        });
        // Seen through this server: Wikimedia learns nothing of who looks.
        api.MapGet("/commons/small", async (string file, HttpContext ctx, IPluginSettings settings, Catalogue maps, CancellationToken ct) =>
        {
            if (!Finds(ctx, settings) || file.Length > 240) return Results.NotFound();
            byte[] bytes; try { bytes = await maps.PictureAsync(file, 500, ct); } catch (AtlasException) { return Results.NotFound(); }
            if (bytes.Length < 12 || Pack.Kind(bytes) is not { } ext) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, max-age=604800"; ctx.Response.Headers.XContentTypeOptions = "nosniff"; return Results.Bytes(bytes, Pack.Mime(ext));
        });
        api.MapPost("/commons", async (Take take, HttpContext ctx, Store store, IPluginSettings settings, Catalogue maps, CancellationToken ct) =>
        {
            if (!Finds(ctx, settings)) return Results.Forbid();
            if (take.File is not { Length: > 0 and <= 240 } file) return Results.BadRequest();
            var w = take.World != null ? store.Find(take.World) : null; if (take.World != null && (w == null || !Edits(ctx, w))) return Results.NotFound();
            if (w == null && !Admin(ctx) && store.All.Count(x => x.Owner == Uid(ctx)) >= 100) return Results.BadRequest(new { error = "Cent mondes, c'est déjà beaucoup." });
            if (w?.Sheets.Count >= 40) return Results.BadRequest(new { error = "Ce monde a déjà beaucoup d'images." });
            try
            {
                if (await maps.OneAsync(file, ct) is not { } found) return Results.BadRequest(new { error = "Cette carte n'est plus là où elle était." });
                var bytes = await maps.PictureAsync(found.File, found.Width >= 2400 ? 3840 : 1920, ct);
                w ??= new World { Id = Guid.NewGuid().ToString("n")[..16], Owner = Uid(ctx), Personal = !Admin(ctx) || take.Personal, Name = take.Name?.Trim() is { Length: > 0 } n ? n[..Math.Min(n.Length, 160)] : Path.GetFileNameWithoutExtension(found.File), Links = [.. (take.Links ?? []).Where(l => l.Type is "series" or "item" && l.Id > 0).Take(200)] };
                Directory.CreateDirectory(store.Folder(w.Id));
                var sheet = Store.Clean(new Sheet { Id = Store.New(), Name = Path.GetFileNameWithoutExtension(found.File), Back = "picture", Picture = await KeepAsync(store, w.Id, bytes, ct), Ratio = Math.Round((double)found.Width / found.Height, 4), Credit = new(found.By, found.Licence, found.Terms, found.Home) });
                return store.Save(w with { Sheets = [.. w.Sheets, sheet] }, w.Rev) is { } made ? Results.Ok(new { made.Id, sheet = sheet.Id }) : Results.Conflict(new { error = "Ce monde a été changé ailleurs entre-temps : rechargez la page." });
            }
            catch (AtlasException e) { return Results.BadRequest(new { error = e.Message }); }
        });
    }
    private static async Task<string?> ThumbAsync(Store store, string world, string entry, CancellationToken ct) => Catalogue.Thumb(entry) is { } b ? await KeepAsync(store, world, b, ct) : null;
    private static readonly string[] Reads = ["ready", "picture", "geojson", "stars", "bobiverse", "dune", "expanse"];
    private static async Task<string> KeepAsync(Store store, string world, byte[] bytes, CancellationToken ct)
    {
        if (bytes.Length < 12 || Pack.Kind(bytes) is not { } ext) throw new AtlasException("Il faut une image JPEG, PNG ou WebP.");
        var name = $"{Store.New()}.{ext}"; await File.WriteAllBytesAsync(Path.Combine(store.Folder(world), name), bytes, ct); return name;
    }
    private static bool Other(string? name, string was) => !string.IsNullOrWhiteSpace(name) && name.Trim() != was;
    private static string Short(string s, int most) { s = s.Trim(); return s[..Math.Min(s.Length, most)]; }
    private static World Merge(World w, Input i, HttpContext ctx) => w with
    {
        // Another name or other words are said to everybody as they are: what the map said in the other languages was about the old ones.
        Name = Other(i.Name, w.Name) ? Short(i.Name!, 160) : w.Name, Names = Other(i.Name, w.Name) ? null : w.Names,
        Text = i.Text == null ? w.Text : i.Text.Trim() is { Length: > 0 } t ? Short(t, 6000) : null, Texts = i.Text == null || i.Text.Trim() == w.Text ? w.Texts : null,
        Personal = i.Personal is { } p && Admin(ctx) ? p : w.Personal, Category = i.Category == null ? w.Category : i.Category is "fantasy" or "scifi" or "comics" or "adventure" or "real" ? i.Category : null, Links = i.Links == null ? w.Links : [.. i.Links.Where(l => l.Type is "series" or "item" && l.Id > 0).DistinctBy(l => (l.Type, l.Id)).Take(400)],
        Left = i.Links == null || w.Source == null && w.About == null ? w.Left : [.. (w.Left ?? []).Concat(w.Links.Where(l => l.Type == "item").Select(l => l.Id)).Distinct().Where(id => i.Links.All(l => l.Type != "item" || l.Id != id)).Take(1000)], Sheets = i.Sheets == null ? w.Sheets : [.. i.Sheets.Take(40).Select(Store.Clean)],
    };
}

/// <summary>The files for the browser, inside the DLL: one script and one style, with a name that changes when they do.</summary>
internal static class Asset
{
    private static readonly string[] Scripts = ["icons.js", "earth.js", "base.js", "island.js", "view.js", "map.js", "land.js", "make.js", "solid.js", "stars.js", "sky.js", "cast.js", "galaxy.js", "edit.js", "bin.js", "arts.js", "find.js", "page.js", "band.js", "atlas.js"];
    public static readonly byte[] Script = Encoding.UTF8.GetBytes($"(() => {{\n{string.Join("\n", Scripts.Select(Read))}\n}})()\n");
    /// <summary>three.js, then our two engines, as a module that gives them: nothing of it is left on the page for others to trip on.</summary>
    public static readonly byte[] Engines = Encoding.UTF8.GetBytes($$"""
        const THREE = {}; (function (exports, module, define) { {{Read("three.js")}} })(THREE, {}, undefined);
        export const relief = (() => { {{Read("relief.js")}} return atlasView })();
        export const space = (() => { {{Read("space.js")}} return { spaceView, FLEET, MARK } })();
        """);
    public static readonly string EnginesVersion = Convert.ToHexStringLower(SHA256.HashData(Engines))[..12];
    public static readonly byte[] Earth = Raw("earth.json");
    public static byte[] Raw(string name) { using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!; using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); }
    public static readonly byte[] Style = Encoding.UTF8.GetBytes(Read("atlas.css"));
    public static readonly string Version = Convert.ToHexStringLower(SHA256.HashData([.. Script, .. Style]))[..12];
    private static string Read(string name) { using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!; using var r = new StreamReader(s); return r.ReadToEnd(); }
    public static IResult Serve(HttpContext ctx, byte[] body, string type) { ctx.Response.Headers.CacheControl = "public, max-age=31536000, immutable"; return Results.Bytes(body, type); }
}
