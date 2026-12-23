using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Athenaeum.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Athenaeum.Requests;

/// <summary>
/// Requests: ask for a missing book from Athenaeum. Shelfarr and Readarr look for it,
/// Athenaeum follows the download, scans the library when the book lands and tells the person who asked.
/// </summary>
public class RequestsPlugin : IPlugin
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
                types = Types.All.Where(t => desk.ServiceFor(t) != null).ToList(),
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
            return await Try(async () => Results.Ok(await desk.SearchAsync(q, uid, admin, ct)));
        });

        api.MapGet("/", (HttpContext ctx, RequestDesk desk, bool all = false) =>
        {
            var (uid, admin) = Who(ctx);
            var allowed = desk.Library.AllowedLibraries(uid);
            return Results.Ok(desk.Store.All().Where(r => all && admin || r.UserId == uid).OrderByDescending(r => r.CreatedAt).Take(300).Select(r => new
            {
                r.Id, r.Type, r.Title, r.Author, r.Year, r.Cover, r.Status, r.CreatedAt, r.UpdatedAt, r.UserName, mine = r.UserId == uid,
                itemId = r.LibraryId is { } l && allowed.Contains(l) ? r.ItemId : null,
                // Technical words of the service: for administrators.
                detail = admin ? r.Detail : null, service = admin ? r.Service : null,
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
        manage.MapGet("/connect", async (RequestDesk desk, CancellationToken ct) =>
        {
            var address = desk.Address;
            async Task<object> Check(string id, bool set, Func<Task<string>> check, Func<Task<bool>>? hook = null)
            {
                if (!set) return new { id, set, ok = false, version = (string?)null, error = (string?)null, detail = (string?)null, hook = (bool?)null };
                try { var version = await check(); return new { id, set, ok = true, version, error = (string?)null, detail = (string?)null, hook = hook == null ? (bool?)null : await hook() }; }
                // "Not found" here is a wrong address, not a lost request.
                catch (NotFoundException) { return new { id, set, ok = false, version = (string?)null, error = (string?)$"Ce n'est pas {(id == "shelfarr" ? "Shelfarr" : "Readarr")} qui répond à cette adresse.", detail = (string?)null, hook = (bool?)null }; }
                catch (ServiceException e) { return new { id, set, ok = false, version = (string?)null, error = (string?)e.Message, detail = e.Detail, hook = (bool?)null }; }
            }
            var services = await Task.WhenAll(
                Check("shelfarr", desk.HasShelfarr, () => desk.Shelfarr().CheckAsync(ct)),
                Check("readarr", desk.HasReadarr, () => desk.Readarr("readarr").CheckAsync(ct), () => desk.Readarr("readarr").HasHookAsync(address, ct)),
                Check("readarrAudio", desk.HasReadarrAudio, () => desk.Readarr("readarrAudio").CheckAsync(ct), () => desk.Readarr("readarrAudio").HasHookAsync(address, ct)));
            return Results.Ok(new
            {
                services, address, key = desk.Store.Key, shelfarrHook = $"{address}{Prefix}/hook/shelfarr",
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

    /// <summary>Errors of the services in the form the interface shows, never a stack trace.</summary>
    private static async Task<IResult> Try(Func<Task<IResult>> work)
    {
        try { return await work(); }
        catch (ServiceException e) { return Results.Json(new { error = e.Message, detail = e.Detail }, statusCode: 409); }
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

public record AskInput(string? Offer, string? Type);

/// <summary>The embedded browser files: icons.js, lang.js and requests.js as one script, requests.css.</summary>
internal static class Asset
{
    public static readonly byte[] Script = Encoding.UTF8.GetBytes("(() => {\n" + Text("icons.js") + "\n" + Text("lang.js") + "\n" + Text("requests.js") + "\n})()\n");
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
