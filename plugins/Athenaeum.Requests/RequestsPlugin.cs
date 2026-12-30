using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace Athenaeum.Requests;

/// <summary>
/// Requests: ask for a missing book from Athenaeum. Shelfarr and Readarr look for it,
/// Athenaeum follows the download, scans the library when the book lands and tells the person who asked.
/// </summary>
public partial class RequestsPlugin : IPlugin
{
    public static readonly Guid PluginId = Guid.Parse("b2c7e0d4-53fa-4c1e-8f26-7d9a41c6e35b");
    private const string Prefix = "/api/plugins/requests";

    public Guid Id => PluginId;
    public string Name => "Athenaeum Requests";
    public string Description => "Demander un livre, un livre audio ou une BD qui manque : Shelfarr et Readarr le cherchent, Athenaeum suit le téléchargement, met la bibliothèque à jour à l'arrivée et prévient la personne.";
    public Version Version => typeof(RequestsPlugin).Assembly.GetName().Version!;

    public IReadOnlyList<PluginSetting> Settings =>
    [
        new("shelfarr.url", "Adresse de Shelfarr", SettingType.Text, "", "Exemple : http://192.168.0.10:5056. Vide : Shelfarr n'est pas utilisé."),
        new("shelfarr.key", "Clé de Shelfarr", SettingType.Password, "", "Dans Shelfarr : Profile › API tokens, avec les droits search:read, requests:read, requests:write et requests:admin."),
        new("shelfarr.user", "Compte Shelfarr", SettingType.Text, "", "Seulement avec l'ancienne clé générale de Shelfarr : le nom du compte à qui attribuer les demandes."),
        new("readarr.url", "Adresse de Readarr", SettingType.Text, "", "Exemple : http://192.168.0.10:8787. Vide : Readarr n'est pas utilisé."),
        new("readarr.key", "Clé de Readarr", SettingType.Password, "", "Dans Readarr : Settings › General › API Key."),
        new("readarr.root", "Dossier racine de Readarr", SettingType.Text, "", "Pour les nouveaux auteurs. Vide : le premier dossier racine de Readarr."),
        new("readarr.quality", "Profil de qualité de Readarr", SettingType.Text, "", "Vide : celui du dossier racine."),
        new("readarr.metadata", "Profil de métadonnées de Readarr", SettingType.Text, "", "Vide : celui du dossier racine."),
        new("readarrAudio.url", "Adresse du deuxième Readarr (livres audio)", SettingType.Text, "", "Facultatif : beaucoup ont un Readarr pour les livres et un autre pour les livres audio."),
        new("readarrAudio.key", "Clé du deuxième Readarr", SettingType.Password, ""),
        new("use.ebook", "Qui cherche les livres", SettingType.Select, "Automatique", "Automatique : Shelfarr s'il est réglé, sinon Readarr. Les BD et mangas passent toujours par Shelfarr.", ["Automatique", "Shelfarr", "Readarr", "Aucun"]),
        new("use.audiobook", "Qui cherche les livres audio", SettingType.Select, "Automatique", null, ["Automatique", "Shelfarr", "Readarr", "Aucun"]),
        new("who", "Qui peut demander", SettingType.Select, "Tout le monde", null, ["Tout le monde", "Administrateurs"]),
        new("approve", "Les demandes des membres attendent l'accord d'un administrateur", SettingType.Bool, "true"),
        new("language", "Langue demandée à Shelfarr", SettingType.Text, "", "Code à deux lettres (fr, en). Vide : le choix de Shelfarr."),
        new("paths.map", "Dossiers vus autrement par Shelfarr ou Readarr", SettingType.TextArea, "",
            "Seulement s'ils sont dans Docker ou sur une autre machine. Un par ligne : dossier chez eux = dossier ici. Exemple : /audiobooks = D:\\Livres audio"),
        new("address", "Adresse d'Athenaeum pour Shelfarr et Readarr", SettingType.Text, "", "Vide : l'adresse de ce serveur sur le réseau local."),
    ];

    public IReadOnlyList<ClientAsset> ClientAssets =>
    [
        new("css", $"api/plugins/requests/requests.css?v={Asset.Version}"),
        new("js", $"api/plugins/requests/requests.js?v={Asset.Version}"),
    ];

    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<RequestStore>();
        services.AddSingleton<Discover>();
        services.AddSingleton<LinkStore>();
        services.AddSingleton<FeedClient>();
        services.AddSingleton<SubscriptionStore>();
        services.AddSingleton<Fetcher>();
        services.AddHostedService<FetchWorker>();
        services.AddSingleton<RequestDesk>();
        services.AddHostedService<RequestWorker>();
        services.AddSingleton<IStartupFilter, LibraryFacade>();
    }

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        routes.MapGet($"{Prefix}/requests.js", (HttpContext ctx) => Asset.Serve(ctx, Asset.Script, "text/javascript; charset=utf-8")).AllowAnonymous();
        routes.MapGet($"{Prefix}/requests.css", (HttpContext ctx) => Asset.Serve(ctx, Asset.Style, "text/css; charset=utf-8")).AllowAnonymous();

        var api = routes.MapGroup(Prefix).RequireAuthorization();

        // What this account can do, and what waits for it.
        api.MapGet("/state", (HttpContext ctx, RequestDesk desk) =>
        {
            var (uid, admin) = Who(ctx);
            var all = desk.Store.All();
            var allowed = desk.Library.AllowedLibraries(uid);
            return Results.Ok(new
            {
                canAsk = admin || !desk.AdminsOnly,
                approval = desk.NeedsApproval && !admin,
                types = desk.TypesOffered,
                feeds = admin,
                waiting = admin ? all.Count(r => r.Status == Steps.Waiting) : 0,
                // Books that arrived for this person and that they have not seen yet.
                arrived = all.Where(r => r.UserId == uid && !r.Seen && r.Status == Steps.Arrived && r.ItemId != null && allowed.Contains(r.LibraryId ?? 0))
                    .Select(r => new { r.Id, r.Title, r.Type, r.ItemId }).ToList(),
            });
        });

        api.MapGet("/search", async (string? q, HttpContext ctx, RequestDesk desk, CancellationToken ct) =>
        {
            q = q?.Trim() ?? "";
            var (uid, admin) = Who(ctx);
            if (desk.AdminsOnly && !admin) return Results.Forbid();
            if (q.Length is < 2 or > 200) return Results.Ok(Array.Empty<Result>());
            return await Try(async () => Results.Ok((await desk.SearchAsync(q, uid, admin, ct)).Select(r => r with { Cover = Art(r.Cover) })));
        });

        // Books that are not here and that this person may like, each with its reason.
        api.MapGet("/discover", async (HttpContext ctx, RequestDesk desk, Discover discover, CancellationToken ct, bool again = false) =>
        {
            var (uid, admin) = Who(ctx);
            if (desk.AdminsOnly && !admin) return Results.Forbid();
            return Results.Ok((await discover.ForAsync(uid, again, ct)).Select(i => i with { Cover = Art(i.Cover) }));
        });
        api.MapPut("/discover/taste", (TasteInput input, HttpContext ctx, Discover discover) =>
        {
            static List<string> Put(List<string> l, string? v, bool on) => v is not { Length: > 0 and < 200 } ? l : on ? [.. l.Where(x => x != v), v] : [.. l.Where(x => x != v)];
            discover.Say(Who(ctx).Item1, t => t with { No = Put(t.No, input.No, input.On), More = input.Less != null ? Put(t.More, input.Less, false) : Put(t.More, input.More, input.On), Less = input.More != null ? Put(t.Less, input.More, false) : Put(t.Less, input.Less, input.On) });
            return Results.NoContent();
        });

        api.MapGet("/", (HttpContext ctx, RequestDesk desk, bool all = false) =>
        {
            var (uid, admin) = Who(ctx);
            var allowed = desk.Library.AllowedLibraries(uid);
            return Results.Ok(desk.Store.All().Where(r => all && admin || r.UserId == uid).OrderByDescending(r => r.CreatedAt).Take(300).Select(r => new
            {
                r.Id, r.Type, r.Title, r.Author, r.Year, cover = Art(r.Cover), r.Status, r.CreatedAt, r.UpdatedAt, r.UserName, mine = r.UserId == uid,
                itemId = r.LibraryId is { } l && allowed.Contains(l) ? r.ItemId : null,
                // Technical words of the service: for administrators.
                detail = admin || Parts().IsMatch(r.Detail ?? "") ? r.Detail : null, service = admin ? r.Service : null,
            }));
        });

        api.MapPost("/", async (AskInput input, HttpContext ctx, RequestDesk desk, CancellationToken ct) =>
        {
            var (uid, admin) = Who(ctx);
            if (input.Offer is not { Length: > 0 } || !Types.All.Contains(input.Type ?? "")) return Results.BadRequest(new { error = "Demande invalide." });
            return await Try(async () => Results.Ok(new { status = (await desk.CreateAsync(input.Offer, input.Type!, uid, ctx.User.FindFirstValue(ClaimTypes.Name) ?? "?", admin, ct)).Status }));
        });

        api.MapPost("/seen", (HttpContext ctx, RequestDesk desk) =>
        {
            var (uid, _) = Who(ctx);
            foreach (var r in desk.Store.All().Where(r => r.UserId == uid && r is { Status: Steps.Arrived, Seen: false, ItemId: not null })) desk.Store.Update(r.Id, x => x with { Seen = true });
            return Results.NoContent();
        });

        // Cancel an open request, or clear a finished one from the list: its owner or an administrator.
        api.MapDelete("/{id}", async (string id, HttpContext ctx, RequestDesk desk, CancellationToken ct) =>
        {
            var (uid, admin) = Who(ctx);
            if (desk.Store.Get(id) is not { } r || r.UserId != uid && !admin) return Results.NotFound();
            if (!Steps.Open(r.Status)) { desk.Store.Remove(id); return Results.NoContent(); }
            return await Try(async () => { await desk.CancelAsync(r, ct); return Results.NoContent(); });
        });

        var manage = api.MapGroup("").RequireAuthorization("admin");
        manage.MapPost("/{id}/approve", async (string id, RequestDesk desk, CancellationToken ct) =>
            desk.Store.Get(id) is not { Status: Steps.Waiting or Steps.Declined } r ? Results.NotFound() : await Try(async () => Results.Ok(new { status = (await desk.SendAsync(r, ct)).Status })));
        manage.MapPost("/{id}/decline", (string id, RequestDesk desk) =>
        {
            if (desk.Store.Get(id) is not { Status: Steps.Waiting }) return Results.NotFound();
            desk.Store.Update(id, x => x with { Status = Steps.Declined });
            return Results.NoContent();
        });
        manage.MapPost("/{id}/retry", async (string id, RequestDesk desk, CancellationToken ct) =>
            desk.Store.Get(id) is not { } r || r.Status is Steps.Waiting or Steps.Arrived ? Results.NotFound() : await Try(async () => Results.Ok(new { status = (await desk.RetryAsync(r, ct)).Status })));

        // ------------------------------------------------------------ connections (administrators)
        manage.MapGet("/connect", async (RequestDesk desk, IHttpClientFactory clients, CancellationToken ct) =>
        {
            var address = desk.Address;
            async Task<object> Check(string id, bool set, Func<Task<string>> check, Func<Task<bool>>? hook = null)
            {
                if (!set) return new { id, set, ok = false, version = (string?)null, error = (string?)null, detail = (string?)null, hook = (bool?)null };
                try { var version = await check(); return new { id, set, ok = true, version, error = (string?)null, detail = (string?)null, hook = hook == null ? (bool?)null : await hook() }; }
                // "Not found" here is a wrong address, not a lost request.
                catch (NotFoundException) { return new { id, set, ok = false, version = (string?)null, error = (string?)$"Ce n'est pas {(id == "shelfarr" ? "Shelfarr" : LinkStore.Known.FirstOrDefault(a => a.Id == id)?.Name ?? "Readarr")} qui répond à cette adresse.", detail = (string?)null, hook = (bool?)null }; }
                catch (ServiceException e) { return new { id, set, ok = false, version = (string?)null, error = (string?)e.Message, detail = e.Detail, hook = (bool?)null }; }
            }
            var apps = LinkStore.Known.Where(a => desk.Links.Book.Apps.ContainsKey(a.Id)).Select(a => Check(a.Id, true, () => desk.Links.Client(a.Id, clients)!.CheckAsync(ct)));
            var services = await Task.WhenAll([
                Check("shelfarr", desk.HasShelfarr, () => desk.Shelfarr().CheckAsync(ct)),
                Check("readarr", desk.HasReadarr, () => desk.Readarr("readarr").CheckAsync(ct), () => desk.Readarr("readarr").HasHookAsync(address, ct)),
                Check("readarrAudio", desk.HasReadarrAudio, () => desk.Readarr("readarrAudio").CheckAsync(ct), () => desk.Readarr("readarrAudio").HasHookAsync(address, ct)), .. apps]);
            return Results.Ok(new
            {
                services, known = LinkStore.Known.Select(a => new { a.Id, a.Name, a.Type, a.Auth, a.Example, a.Site, link = desk.Links.Book.Apps.GetValueOrDefault(a.Id) is { } l ? new { l.Url, l.User, l.Option, secret = (l.Key ?? l.Password) is { Length: > 0 } } : null }),
                free = desk.Links.Book.Free, use = desk.Links.Book.Use, hasShelfarr = desk.HasShelfarr,
                address, key = desk.Store.Key, shelfarrHook = $"{address}{Prefix}/hook/shelfarr",
                types = Types.All.ToDictionary(t => t, desk.ServiceFor),
                libraries = desk.Library.Libraries().Where(l => l.Kind != MediaKind.Podcast && !l.Adult).Select(l => new { l.Id, l.Name, kind = l.Kind.ToString().ToLowerInvariant(), folders = l.Folders.Select(desk.ToTheirs) }),
            });
        });
        manage.MapPost("/connect/{service}", async (string service, RequestDesk desk, CancellationToken ct) =>
            service is not ("readarr" or "readarrAudio") || !(service == "readarr" ? desk.HasReadarr : desk.HasReadarrAudio) ? Results.NotFound() : await Try(async () =>
            {
                await desk.Readarr(service).ConnectAsync($"{desk.Address}{Prefix}/hook/readarr", desk.Store.Key, ct);
                return Results.NoContent();
            }));
        manage.MapPost("/key", (RequestDesk desk) => Results.Ok(new { key = desk.Store.NewKey() }));

        // An application for comics or manga. Its key is written here, and never read back.
        manage.MapPut("/apps/{id}", async (string id, LinkInput input, RequestDesk desk, IHttpClientFactory clients, CancellationToken ct) =>
        {
            if (LinkStore.Known.FirstOrDefault(a => a.Id == id) is not { } app) return Results.NotFound();
            var old = desk.Links.Book.Apps.GetValueOrDefault(id);
            static string? Or(string? s, string? before) => string.IsNullOrWhiteSpace(s) ? before : s.Trim();
            var url = input.Url?.Trim().TrimEnd('/') ?? "";
            // The same address: a blank key means "the one you have". Another address does not get it.
            var same = old != null && old.Url.Equals(url, StringComparison.OrdinalIgnoreCase);
            var link = new Link(url, Or(input.Key, same ? old!.Key : null), Or(input.User, null), Or(input.Password, same && Or(input.User, null) == old!.User ? old.Password : null), Or(input.Option, null));
            return await Try(async () =>
            {
                var version = await LinkStore.Make(app.Id, link, clients)!.CheckAsync(ct);
                desk.Links.Change(b => b with { Apps = new(b.Apps) { [id] = link } });
                return Results.Ok(new { version });
            }, app.Name);
        });
        manage.MapDelete("/apps/{id}", (string id, RequestDesk desk) => { desk.Links.Change(b => b with { Apps = b.Apps.Where(a => a.Key != id).ToDictionary() }); return Results.NoContent(); });
        manage.MapPut("/use", (UseInput input, RequestDesk desk) =>
        {
            desk.Links.Change(b => b with { Free = input.Free ?? b.Free, Use = input.Type is Types.Comic or Types.Manga && input.Service != null ? new(b.Use) { [input.Type] = input.Service } : b.Use });
            return Results.NoContent();
        });

        // The covers of Suwayomi: the browser cannot sign in to it.
        api.MapGet("/art/suwayomi/{id:int}", async (int id, HttpContext ctx, RequestDesk desk, IHttpClientFactory clients, CancellationToken ct) =>
        {
            try
            {
                if (desk.Links.Client("suwayomi", clients) is not SuwayomiClient app || await app.CoverAsync(id, ct) is not { } art) return Results.NotFound();
                ctx.Response.Headers.CacheControl = "private, max-age=86400";
                ctx.Response.Headers.XContentTypeOptions = "nosniff";
                return Results.Bytes(art.Data, art.Type);
            }
            catch (ServiceException) { return Results.NotFound(); }
        });

        // ------------------------------------------------------------ subscriptions and catalogues (administrators)
        manage.MapGet("/feeds", (RequestDesk desk) => Results.Ok(new
        {
            feeds = desk.Fetcher.Store.All().Select(s => new { s.Id, s.Url, s.Kind, s.Title, cover = Secure(s.Cover), s.LibraryId, s.Hours, s.First, s.Words, s.Lang, s.User, s.On, s.CheckedAt, s.Error, s.Detail, s.Added, s.Recent, busy = Busy(desk, s.Id) }),
            suggested = Fetcher.Suggested,
            libraries = desk.Library.Libraries().Where(l => l.Kind is not MediaKind.Podcast).Select(l => new { l.Id, l.Name, kind = l.Kind.ToString().ToLowerInvariant() }),
        }));

        manage.MapPost("/feeds/open", async (OpenInput input, HttpContext ctx, RequestDesk desk, IMemoryCache cache, CancellationToken ct) => await Try(async () =>
        {
            var url = Address(input.Url);
            var home = input.Home is { Length: > 0 } h ? Address(h) : url;
            var pass = string.IsNullOrEmpty(input.User) ? null : new Pass(new Uri(home).Host, input.User, input.Password ?? "");
            var page = await desk.Fetcher.ReadAsync(input.Kind ?? "feed", url, input.Lang, pass, ct);
            var errand = new Fetcher.Errand { From = home, User = input.User, Password = input.Password };
            return Results.Ok(new
            {
                page.Title, page.Author, image = Secure(page.Image), page.Catalogue, page.Shelves, page.Next, page.Search,
                pictures = page.Entries.Count(e => e.Images.Count > 0), files = page.Entries.Count(e => e.File != null || e.Detail != null), entries = page.Entries.Where(e => e.Has).Take(100).Select(e =>
                {
                    var id = Fetcher.Mark(home + "|" + e.Key);
                    if (e.Images.Count == 0) cache.Set("requests:entry:" + id, (Entry: e, Errand: errand with { File = e.File, Detail = e.Detail, Page = e.Page }), TimeSpan.FromHours(3));
                    return new { id, e.Title, e.Author, e.Summary, cover = Secure(e.Cover), e.At, take = e.Images.Count == 0 };
                }),
            });
        }));

        manage.MapPost("/feeds/take", (TakeInput input, HttpContext ctx, RequestDesk desk, IMemoryCache cache) =>
        {
            if (desk.Library.Libraries().FirstOrDefault(l => l.Id == input.LibraryId && l.Kind != MediaKind.Podcast) is not { } into) return Results.BadRequest(new { error = "Choisissez une bibliothèque." });
            if (!cache.TryGetValue<(FeedEntry Entry, Fetcher.Errand Errand)>("requests:entry:" + input.Id, out var it)) return Results.Conflict(new { error = "Cette recherche a expiré : cherchez le livre à nouveau." });
            var (uid, _) = Who(ctx);
            return Results.Ok(new { status = desk.Take(it.Entry, it.Errand, into, uid, ctx.User.FindFirstValue(ClaimTypes.Name) ?? "?").Status });
        });

        manage.MapPost("/feeds", async (FeedInput input, RequestDesk desk, CancellationToken ct) => await Try(async () =>
        {
            var url = Address(input.Url);
            if (desk.Library.Libraries().All(l => l.Id != input.LibraryId || l.Kind == MediaKind.Podcast)) throw new ServiceException("Choisissez une bibliothèque.");
            if (desk.Fetcher.Store.All().Any(s => s.Url.Equals(url, StringComparison.OrdinalIgnoreCase) && s.LibraryId == input.LibraryId)) throw new ServiceException("Vous suivez déjà cette adresse.");
            var kind = input.Kind == "pepper" ? "pepper" : "feed";
            var page = await desk.Fetcher.ReadAsync(kind, url, input.Lang, string.IsNullOrEmpty(input.User) ? null : new Pass(new Uri(url).Host, input.User, input.Password ?? ""), ct);
            if (!page.Entries.Any(e => e.Has)) throw new ServiceException(page.Shelves.Count > 0 ? "Cette page mène à d'autres : ouvrez-la et choisissez une liste de livres." : "Il n'y a rien à télécharger à cette adresse.");
            var s = new Subscription
            {
                Id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6)), Url = url, Kind = kind, Title = Short(input.Title) ?? page.Title, Cover = page.Image ?? page.Entries.FirstOrDefault(e => e.Cover != null)?.Cover,
                LibraryId = input.LibraryId, Hours = Math.Clamp(input.Hours ?? 6, 1, 168), First = Math.Clamp(input.First ?? 3, -1, 100), Words = Short(input.Words), Lang = Short(input.Lang), User = Short(input.User), Password = input.Password,
            };
            desk.Fetcher.Store.Add(s);
            desk.Fetcher.Nudge();
            return Results.Ok(new { s.Id });
        }));
        manage.MapPut("/feeds/{id}", (string id, FeedInput input, RequestDesk desk) =>
        {
            if (input.LibraryId is > 0 && desk.Library.Libraries().All(l => l.Id != input.LibraryId || l.Kind == MediaKind.Podcast)) return Results.BadRequest(new { error = "Choisissez une bibliothèque." });
            var after = desk.Fetcher.Store.Update(id, s => s with
            {
                Title = Short(input.Title) ?? s.Title, LibraryId = input.LibraryId is > 0 ? input.LibraryId : s.LibraryId, Hours = Math.Clamp(input.Hours ?? s.Hours, 1, 168), Words = input.Words == null ? s.Words : Short(input.Words), On = input.On ?? s.On,
            });
            if (after is { On: true }) desk.Fetcher.Nudge();
            return after == null ? Results.NotFound() : Results.NoContent();
        });
        manage.MapPost("/feeds/{id}/check", (string id, RequestDesk desk) =>
        {
            if (desk.Fetcher.Store.Update(id, s => s with { CheckedAt = null, Error = null, Detail = null, Failed = [] }) == null) return Results.NotFound();
            desk.Fetcher.Ask(id);
            return Results.NoContent();
        });
        manage.MapDelete("/feeds/{id}", (string id, RequestDesk desk) => desk.Fetcher.Store.Remove(id) ? Results.NoContent() : Results.NotFound());

        // ------------------------------------------------------------ webhooks: the key, nothing else
        var hooks = routes.MapGroup($"{Prefix}/hook").AllowAnonymous();
        hooks.MapPost("/shelfarr", async (HttpContext ctx, RequestDesk desk) =>
        {
            if (!desk.Store.IsKey(HookKey(ctx))) return Results.Unauthorized();
            var j = await Body(ctx);
            if (Str(j, "event") == "request_completed") desk.ScanFor(Str(j, "book", "book_type") is { } t && Types.All.Contains(t) ? t : null);
            desk.Nudge();
            return Results.NoContent();
        });
        hooks.MapMethods("/readarr", ["POST", "PUT"], async (HttpContext ctx, RequestDesk desk) =>
        {
            if (!desk.Store.IsKey(HookKey(ctx))) return Results.Unauthorized();
            var j = await Body(ctx);
            if (Str(j, "eventType")?.ToLowerInvariant() is "download" or "rename" or "bookfiledelete" or "bookdelete" or "authordelete")
            {
                var paths = new List<string>();
                foreach (var list in new[] { "bookFiles", "renamedBookFiles", "deletedFiles" })
                    if (j.TryGetProperty(list, out var files) && files.ValueKind == JsonValueKind.Array) paths.AddRange(files.EnumerateArray().Select(f => f.ValueKind == JsonValueKind.Object ? Str(f, "path") : null).OfType<string>());
                if ((Str(j, "bookFile", "path") ?? Str(j, "author", "path")) is { } one) paths.Add(one);
                desk.ScanPaths(paths);
            }
            desk.Nudge();
            return Results.NoContent();
        });
    }

    private static (int Id, bool Admin) Who(HttpContext ctx) => (int.TryParse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0, ctx.User.IsInRole("admin"));

    /// <summary>The picture of a card: a cover of Suwayomi comes through here, the others from where they are.</summary>
    private static string? Art(string? cover) => cover?.StartsWith("suwayomi:") == true ? $"api/plugins/requests/art/suwayomi/{cover[9..]}" : cover;
    private static string? Secure(string? cover) => cover?.StartsWith("https://") == true ? cover : null;
    private static string? Short(string? s) => s?.Trim() is { Length: > 0 } t ? t[..Math.Min(200, t.Length)] : null;
    private static bool Busy(RequestDesk desk, string id) { lock (desk.Fetcher.Busy) return desk.Fetcher.Busy.Contains(id); }
    private static string Address(string? url) => Uri.TryCreate(url?.Trim().Contains("://") == true ? url.Trim() : "https://" + url?.Trim(), UriKind.Absolute, out var u) && u.Scheme is "http" or "https" && u.Host.Length > 0 ? u.AbsoluteUri : throw new ServiceException("Cette adresse n'est pas valide.");
    [GeneratedRegex(@"^\d+/\d+$")] private static partial Regex Parts();

    /// <summary>Errors of the services in the form the interface shows, never a stack trace.</summary>
    private static async Task<IResult> Try(Func<Task<IResult>> work, string? name = null)
    {
        try { return await work(); }
        catch (NotFoundException e) when (name != null) { return Results.Json(new { error = $"Ce n'est pas {name} qui répond à cette adresse.", detail = e.Detail }, statusCode: 409); }
        catch (ServiceException e) { return Results.Json(new { error = e.Message, detail = e.Detail }, statusCode: 409); }
        // An answer in a form that nobody expected: another version of the application, most of the time.
        catch (Exception e) when (e is InvalidOperationException or FormatException or JsonException) { return Results.Json(new { error = "Cette application a répondu autre chose que prévu.", detail = e.Message }, statusCode: 409); }
    }

    /// <summary>Shelfarr sends "Bearer key", Readarr a name and password.</summary>
    private static string? HookKey(HttpContext ctx)
    {
        var auth = ctx.Request.Headers.Authorization.ToString();
        if (auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return auth[7..].Trim();
        if (!auth.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase)) return null;
        try { return Encoding.UTF8.GetString(Convert.FromBase64String(auth[6..].Trim())).Split(':', 2).Last(); }
        catch (FormatException) { return null; }
    }

    private static async Task<JsonElement> Body(HttpContext ctx)
    {
        try { return (await JsonDocument.ParseAsync(ctx.Request.Body, default, ctx.RequestAborted)).RootElement.Clone(); }
        catch (JsonException) { return default; }
    }

    private static string? Str(JsonElement e, params string[] path)
    {
        foreach (var p in path) if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out e)) return null;
        return e.ValueKind == JsonValueKind.String ? e.GetString() : null;
    }
}

/// <summary>Not this one; more of that author; none of that author. On false takes it back.</summary>
public record TasteInput(string? No, string? More, string? Less, bool On = true);
public record AskInput(string? Offer, string? Type);
public record LinkInput(string? Url, string? Key, string? User, string? Password, string? Option);
public record UseInput(string? Type, string? Service, bool? Free);
public record OpenInput(string? Url, string? Home, string? Kind, string? Lang, string? User, string? Password);
public record TakeInput(string? Id, int LibraryId);
public record FeedInput(string? Url, string? Kind, string? Title, int LibraryId, int? Hours, int? First, string? Words, string? Lang, string? User, string? Password, bool? On);

/// <summary>The embedded browser files: icons.js, lang.js and requests.js as one script, requests.css.</summary>
internal static class Asset
{
    public static readonly byte[] Script = Encoding.UTF8.GetBytes("(() => {\n" + Text("icons.js") + "\n" + Text("lang.js") + "\n" + Text("requests.js") + "\n" + Text("feeds.js") + "\n" + Text("discover.js") + "\n})()\n");
    public static readonly byte[] Style = Encoding.UTF8.GetBytes(Text("requests.css"));
    public static readonly string Version = Convert.ToHexStringLower(SHA256.HashData([.. Script, .. Style]))[..10];

    private static string Text(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new InvalidOperationException($"Missing resource {name}");
        using var r = new StreamReader(s, Encoding.UTF8);
        return r.ReadToEnd();
    }

    public static IResult Serve(HttpContext ctx, byte[] body, string type)
    {
        ctx.Response.Headers.CacheControl = ctx.Request.Query.ContainsKey("v") ? "public, max-age=31536000, immutable" : "no-cache";
        return Results.Bytes(body, type);
    }
}
