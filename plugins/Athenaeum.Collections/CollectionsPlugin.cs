using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Athenaeum.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Athenaeum.Collections;

/// <summary>
/// Collections: books, audiobooks, comics and manga of any library on one page, each saga in its own section; and, apart from them, collections of
/// podcasts. A book that a person may not open is not in what that person gets: not in the page, the numbers, the years or the pictures.
/// </summary>
public class CollectionsPlugin : IPlugin
{
    // The same as ID in web/collections.js, and as guid in plugin.json.
    public static readonly Guid PluginId = Guid.Parse("483d3ceb-ed37-4cad-a156-45b3f3e2b000");
    public const string Prefix = "api/plugins/collections";

    public Guid Id => PluginId;
    public string Name => "Athenaeum Collections";
    public string Description => "Des collections à travers toutes les bibliothèques : livres, livres audio, BD et mangas ensemble, chaque saga dans sa section, avec couverture, bannière et remplissage automatique ; et des collections de podcasts, à part.";
    public Version Version => typeof(CollectionsPlugin).Assembly.GetName().Version!;

    public IReadOnlyList<PluginSetting> Settings =>
    [
        new("everyone", "Tout le monde peut créer ses propres collections", SettingType.Bool, "false", "Chacun est seul à voir les siennes. Celles des administrateurs sont pour tout le monde."),
        new("share", "Chacun peut montrer les siennes à d'autres comptes", SettingType.Bool, "true", "Pour choisir à qui, il voit les noms des comptes."),
        new("tab", "Onglet Collections dans la barre du haut", SettingType.Bool, "true"),
        new("library", "Bouton Collections sur la page de chaque bibliothèque", SettingType.Bool, "true"),
        new("search", "Collections dans les résultats de recherche", SettingType.Bool, "true"),
    ];

    public IReadOnlyList<ClientAsset> ClientAssets =>
    [
        new("css", $"{Prefix}/collections.css?v={Asset.Version}"),
        new("js", $"{Prefix}/collections.js?v={Asset.Version}"),
    ];

    public void ConfigureServices(IServiceCollection services) => services.AddSingleton<Store>().AddSingleton<Folders>().AddSingleton<Shelves>();

    private static int Uid(HttpContext ctx) => int.TryParse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    private static bool Admin(HttpContext ctx) => ctx.User.FindFirstValue(ClaimTypes.Role) == "admin";
    private static bool Everyone(IPluginSettings settings) => settings.Get(PluginId, "everyone") == "true";
    private static bool Shares(HttpContext ctx, IPluginSettings settings) => Admin(ctx) || Everyone(settings) && (settings.Get(PluginId, "share") ?? "true") == "true";
    /// <summary>May they know that it is there?</summary>
    private static bool Sees(HttpContext ctx, IShelfHost host, Collection c) => !c.Hidden && (!c.Personal || c.Owner == Uid(ctx) || c.With.Contains(Uid(ctx))) && (!c.Adult || host.SeesAdult(Uid(ctx)));
    private static bool Edits(HttpContext ctx, Collection c) => c.Personal ? c.Owner == Uid(ctx) : Admin(ctx);

    public record Input(string? Kind = null, string? Name = null, string? Text = null, bool? Personal = null, bool? Adult = null, bool? Home = null, string? Order = null, string? Sagas = null,
        Picture? Cover = null, Picture? Banner = null, bool AutoCover = false, bool AutoBanner = false, Rules? Rules = null, List<Entry>? Add = null, List<int>? With = null);
    public record Entry(string Type, int Id);
    public record Contents(List<Entry>? Add = null, List<Entry>? Remove = null, List<Entry>? Order = null, List<Entry>? Back = null);
    public record Trial(string Kind, Rules Rules);

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        routes.MapGet($"/{Prefix}/collections.js", (HttpContext ctx) => Asset.Serve(ctx, Asset.Script, "text/javascript; charset=utf-8")).AllowAnonymous();
        routes.MapGet($"/{Prefix}/collections.css", (HttpContext ctx) => Asset.Serve(ctx, Asset.Style, "text/css; charset=utf-8")).AllowAnonymous();
        var api = routes.MapGroup($"/{Prefix}").RequireAuthorization();
        // The folders first: a collection that a scan has just found is there at the first look.
        api.AddEndpointFilter(async (x, next) =>
        {
            var services = x.HttpContext.RequestServices;
            if (HttpMethods.IsGet(x.HttpContext.Request.Method) && await services.GetRequiredService<Folders>().SyncAsync(x.HttpContext.RequestAborted)) services.GetRequiredService<Shelves>().Forget();
            return await next(x);
        });

        // Those that this person sees. One in which they may open nothing is not there, unless they look after it.
        api.MapGet("/", async (HttpContext ctx, Store store, Shelves shelves, IShelfHost host, IPluginSettings settings, CancellationToken ct) =>
        {
            var uid = Uid(ctx);
            List<object> list = [];
            foreach (var c in store.All.Where(c => Sees(ctx, host, c)).OrderBy(c => c.Personal).ThenBy(c => c.Place).ThenBy(c => Shelves.Fold(c.Name)))
            {
                var s = await shelves.GlanceAsync(c, uid, ct);
                if (!s.Empty || Edits(ctx, c)) list.Add(Glance(s, Edits(ctx, c), Uid(ctx)));
            }
            var on = Settings.ToDictionary(x => x.Key, x => (settings.Get(PluginId, x.Key) ?? x.Default) == "true");
            return Results.Ok(new { collections = list, hidden = Admin(ctx) ? store.All.Where(c => c.Hidden).Select(c => new { c.Id, c.Name }) : null, create = Admin(ctx) || on["everyone"], share = Admin(ctx), show = Shares(ctx, settings), adult = host.SeesAdult(uid), settings = on });
        });

        api.MapGet("/{id}", async (string id, HttpContext ctx, Store store, Shelves shelves, IShelfHost host, Folders folders, CancellationToken ct, string? by = null) =>
        {
            if (store.Get(id) is not { } c || !Sees(ctx, host, c)) return Results.NotFound();
            var s = await shelves.LayAsync(c, Uid(ctx), ct, by == "year");
            if (s.Empty && !Edits(ctx, c)) return Results.NotFound();
            c = s.Of;
            return Results.Ok(new
            {
                card = Glance(s, Edits(ctx, c), Uid(ctx)), text = c.Text, sections = s.Sections, years = s.Years, next = s.Next, duration = s.Duration, pages = s.Pages, last = s.Last,
                // For the window where it is changed.
                edit = !Edits(ctx, c) ? null : new { c.Personal, c.With, c.Adult, c.Home, c.Order, c.Sagas, c.Rules, c.Cover, c.Banner, members = await Members(c, s, shelves, host, folders, Uid(ctx), ct), folders = c.Folders.Select(f => new { f.Id, f.Library, f.Folder }), left = await Left(c, host, Uid(ctx), ct) },
            });
        });

        api.MapGet("/{id}/choices", async (string id, HttpContext ctx, Store store, Shelves shelves, IShelfHost host, CancellationToken ct) =>
        {
            if (store.Get(id) is not { } c || !Sees(ctx, host, c)) return Results.NotFound();
            if (!Edits(ctx, c)) return Results.Forbid();
            var (covers, banners) = await shelves.ChoicesAsync(c, Uid(ctx), ct);
            return Results.Ok(new { covers, banners });
        });

        // In which collections a series or a book is, and in which it could go.
        api.MapGet("/of/{type}/{of:int}", async (string type, int of, HttpContext ctx, Store store, Shelves shelves, IShelfHost host, CancellationToken ct, int series = 0) =>
        {
            var uid = Uid(ctx); var key = type == "series" ? $"s{of}" : $"i{of}";
            List<object> list = [];
            foreach (var c in store.All.Where(c => Sees(ctx, host, c)).OrderBy(c => c.Personal).ThenBy(c => c.Place).ThenBy(c => Shelves.Fold(c.Name)))
            {
                var s = await shelves.GlanceAsync(c, uid, ct);
                if (s.Holds.Contains(key) || Edits(ctx, c)) list.Add(new { card = Glance(s, Edits(ctx, c), uid), has = s.Holds.Contains(key), byHand = c.Members.Any(m => m.Key == key), whole = type != "series" && c.Members.All(m => m.Key != key) && s.Holds.Contains($"s{series}") });
            }
            return Results.Ok(list);
        });

        // To whom one of one's own may be shown.
        api.MapGet("/people", async (HttpContext ctx, ILibraryHost library, IPluginSettings settings, CancellationToken ct) =>
            !Shares(ctx, settings) ? Results.Ok(Array.Empty<object>()) : Results.Ok((await library.PeopleAsync(ct)).Where(p => p.Id != Uid(ctx))));

        api.MapPost("/try", async (Trial trial, HttpContext ctx, Shelves shelves, CancellationToken ct) =>
        {
            var s = await shelves.LayAsync(new Collection("try", trial.Kind == "listen" ? "listen" : "read", "") { Rules = Tidy(trial.Rules) with { On = true } }, Uid(ctx), ct);
            return Results.Ok(new { s.Counts, s.From, s.To, s.Total, cards = s.Sections.Where(x => x.Type != "latest").SelectMany(x => x.Cards.Take(x.Type == "saga" ? 1 : 12)).Take(14), sections = s.Sections.Where(x => x.Type != "latest").Select(x => new { x.Type, x.Kind, x.Title, x.Count }) });
        });

        api.MapPost("/", async (Input input, HttpContext ctx, Store store, Shelves shelves, IShelfHost host, IPluginSettings settings, CancellationToken ct) =>
        {
            if (!Admin(ctx) && !Everyone(settings)) return Results.Forbid();
            if (string.IsNullOrWhiteSpace(input.Name)) return Results.BadRequest(new { error = "Donnez un nom à la collection." });
            if (!Shares(ctx, settings)) input = input with { With = null };
            var c = new Collection(Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(5)), input.Kind == "listen" ? "listen" : "read", input.Name.Trim()) { Owner = Uid(ctx), Place = store.All.Count };
            c = Merge(c, input, ctx, host);
            if (input.Add is { Count: > 0 } add)
            {
                var (more, refused) = await Entries(c, add, host, Uid(ctx), ct);
                if (more.Count == 0 && refused) return Results.BadRequest(new { error = Mixed });
                c = c with { Members = more };
            }
            await store.ChangeAsync(all => { all.Add(c); return true; });
            return Results.Ok(new { c.Id });
        });

        api.MapPut("/{id}", async (string id, Input input, HttpContext ctx, Store store, Shelves shelves, IShelfHost host, IPluginSettings settings, Folders folders, CancellationToken ct) =>
        {
            if (store.Get(id) is not { } c || !Sees(ctx, host, c)) return Results.NotFound();
            if (!Edits(ctx, c)) return Results.Forbid();
            if (!Shares(ctx, settings)) input = input with { With = null };
            if (input.Name != null && input.Name.Trim().Length == 0) return Results.BadRequest(new { error = "Donnez un nom à la collection." });
            var now = await store.UpdateAsync(id, x => Merge(x, input, ctx, host));
            if (now is { Folders.Count: > 0 } && now.Name != c.Name) await folders.TellAsync(now, now.Name, ct);
            shelves.Forget();
            return Results.NoContent();
        });

        api.MapPut("/order", async (List<string> ids, HttpContext ctx, Store store, Shelves shelves) =>
        {
            if (!Admin(ctx)) return Results.Forbid();
            await store.ChangeAsync(all => { for (var n = 0; n < all.Count; n++) if (ids.IndexOf(all[n].Id) is >= 0 and var at) all[n] = all[n] with { Place = at }; return true; });
            shelves.Forget();
            return Results.NoContent();
        });

        api.MapPost("/{id}/contents", async (string id, Contents input, HttpContext ctx, Store store, Shelves shelves, IShelfHost host, CancellationToken ct) =>
        {
            if (store.Get(id) is not { } c || !Sees(ctx, host, c)) return Results.NotFound();
            if (!Edits(ctx, c)) return Results.Forbid();
            var (more, refused) = await Entries(c, input.Add ?? [], host, Uid(ctx), ct);
            if (more.Count == 0 && refused) return Results.BadRequest(new { error = Mixed });
            var gone = (input.Remove ?? []).Select(Key).ToHashSet(); var back = (input.Back ?? []).Select(Key).ToHashSet(); var order = input.Order?.Select(Key).ToList();
            await store.UpdateAsync(id, x =>
            {
                var members = x.Members.Where(m => !gone.Contains(m.Key)).Concat(more.Where(m => x.Members.All(y => y.Key != m.Key))).ToList();
                if (order != null) members = [.. members.OrderBy(m => order.IndexOf(m.Key) is >= 0 and var at ? at : int.MaxValue)];
                // What the rules bring in again and again has to be left out by name.
                var left = x.Left.Where(k => !back.Contains(k) && more.All(m => m.Key != k)).Concat(x.Rules is { On: true } || x.Folders.Count > 0 ? gone : []).Distinct().ToList();
                return x with { Members = members, Left = left, Order = order != null ? "hand" : x.Order };
            });
            shelves.Forget();
            return Results.Ok(new { added = more.Count, refused });
        });

        api.MapDelete("/{id}", async (string id, HttpContext ctx, Store store, Shelves shelves, IShelfHost host) =>
        {
            if (store.Get(id) is not { } c || !Sees(ctx, host, c)) return Results.NotFound();
            if (!Edits(ctx, c)) return Results.Forbid();
            // One that a folder makes would be back at the next scan: it is put away instead, and can be taken out again.
            if (c.Folders.Count > 0) await store.UpdateAsync(id, x => x with { Hidden = true });
            else
            {
                await store.ChangeAsync(all => all.RemoveAll(x => x.Id == id));
                foreach (var which in Pictures) store.DropPicture(id, which);
            }
            shelves.Forget();
            return Results.NoContent();
        });
        api.MapPost("/{id}/back", async (string id, HttpContext ctx, Store store, Shelves shelves) =>
        {
            if (!Admin(ctx)) return Results.Forbid();
            if (store.Get(id) is not { Hidden: true }) return Results.NotFound();
            await store.UpdateAsync(id, x => x with { Hidden = false });
            shelves.Forget();
            return Results.NoContent();
        });

        // ------------------------------------------------------------ pictures that were sent
        api.MapGet("/{id}/pictures/{which}", async (string id, string which, HttpContext ctx, Store store, Shelves shelves, IShelfHost host, CancellationToken ct) =>
        {
            if (!Pictures.Contains(which) || store.Get(id) is not { } c || !Sees(ctx, host, c) || store.PictureFile(id, which) is not { } file) return Results.NotFound();
            if (!Edits(ctx, c) && (await shelves.GlanceAsync(c, Uid(ctx), ct)).Empty) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
            ctx.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(file.Path, file.Mime);
        });
        api.MapPut("/{id}/pictures/{which}", async (string id, string which, HttpContext ctx, Store store, Shelves shelves, IShelfHost host, CancellationToken ct) =>
        {
            if (!Pictures.Contains(which) || store.Get(id) is not { } c || !Sees(ctx, host, c)) return Results.NotFound();
            if (!Edits(ctx, c)) return Results.Forbid();
            if (ctx.Request.ContentLength is not (> 0 and <= 15_000_000)) return Results.BadRequest(new { error = "Cette image est trop lourde." });
            using var body = new MemoryStream();
            await ctx.Request.Body.CopyToAsync(body, ct);
            var data = body.ToArray();
            if (!await store.SavePictureAsync(id, which, data)) return Results.BadRequest(new { error = "Ce fichier n'est pas une image." });
            var own = new Picture("own", V: Convert.ToHexStringLower(SHA256.HashData(data))[..10]);
            await store.UpdateAsync(id, x => which == "cover" ? x with { Cover = own } : x with { Banner = own });
            shelves.Forget();
            return Results.NoContent();
        });
    }

    private static readonly string[] Pictures = ["cover", "banner"];
    private const string Mixed = "Les podcasts ont leurs propres collections : ils ne vont pas avec les livres.";
    private static string Key(Entry e) => e.Type == "series" ? $"s{e.Id}" : $"i{e.Id}";

    /// <summary>What the lists and the home page show of a collection.</summary>
    private static object Glance(Shelf s, bool edits, int me) => new
    {
        id = s.Of.Id, kind = s.Of.Kind, name = s.Of.Name, text = s.Of.Text is { Length: > 220 } t ? t[..220] + "…" : s.Of.Text, cover = s.Cover, banner = s.Banner, from = s.From, to = s.To, last = s.Last, counts = s.Counts,
        done = s.Done, total = s.Total, personal = s.Of.Personal, shown = s.Of.Personal && s.Of.With.Count > 0, lent = s.Of.Personal && s.Of.Owner != me, adult = s.Of.Adult, home = s.Of.Home, edits, fills = s.Of.Rules?.On == true, folders = s.Of.Folders.Select(f => f.Id), updatedAt = s.Of.UpdatedAt,
    };

    private static Collection Merge(Collection c, Input i, HttpContext ctx, IShelfHost host) => c with
    {
        Name = i.Name?.Trim() is { Length: > 0 } name ? name[..Math.Min(120, name.Length)] : c.Name,
        Text = i.Text == null ? c.Text : i.Text.Trim() is { Length: > 0 } text ? text[..Math.Min(4000, text.Length)] : null,
        // Only an administrator makes one for everybody; the collection of somebody else does not change hands.
        Personal = !Admin(ctx) || (i.Personal ?? c.Personal), Owner = i.Personal == true && !c.Personal ? Uid(ctx) : c.Owner,
        Adult = host.SeesAdult(Uid(ctx)) ? i.Adult ?? c.Adult : c.Adult, Home = i.Home ?? c.Home,
        With = i.With == null ? c.With : [.. i.With.Where(u => u > 0 && u != c.Owner).Distinct().Take(200)],
        Order = i.Order is "year" or "name" or "added" or "hand" ? i.Order : c.Order, Sagas = i.Sagas is "auto" or "rows" or "covers" ? i.Sagas : c.Sagas,
        Cover = i.AutoCover ? null : i.Cover is { From: "series" or "book", Id: not null } a ? new Picture(a.From, a.Id) : c.Cover,
        Banner = i.AutoBanner ? null : i.Banner is { From: "series" or "book", Id: not null } b ? new Picture(b.From, b.Id) : c.Banner,
        Rules = i.Rules == null ? c.Rules : Tidy(i.Rules),
    };

    private static Rules Tidy(Rules r)
    {
        static List<string> Clean(List<string>? l) => [.. (l ?? []).Select(x => x?.Trim() ?? "").Where(x => x.Length is > 0 and <= 80).Distinct(StringComparer.OrdinalIgnoreCase).Take(40)];
        static int? Year(int? y) => y is > 0 and < 3000 ? y : null;
        var (from, to) = (Year(r.From), Year(r.To));
        if (from > to) (from, to) = (to, from);
        return r with { Filter = r.Filter?.Trim().TrimStart('?') is { Length: > 0 and <= 2000 } filter ? filter : null, Words = Clean(r.Words), People = Clean(r.People), Genres = Clean(r.Genres), Kinds = Clean(r.Kinds), Libraries = [.. (r.Libraries ?? []).Distinct().Take(100)], From = from, To = to };
    }

    /// <summary>Those of the entries that this person may open and that go in this kind of collection; and whether some were of the other kind.</summary>
    private static async Task<(List<Member>, bool Refused)> Entries(Collection c, List<Entry> add, IShelfHost host, int user, CancellationToken ct)
    {
        if (add.Count == 0) return ([], false);
        var series = await host.SeriesAsync([.. add.Where(e => e.Type == "series").Select(e => e.Id).Take(500)], user, 30, ct);
        var items = await host.ItemsAsync([.. add.Where(e => e.Type != "series").Select(e => e.Id).Take(500)], user, ct);
        var all = series.Where(s => c.Accepts(s.Kind)).Select(s => new Member("series", s.Id) { Title = s.Name, Author = s.Authors, Kind = s.Kind, Books = [.. s.Items.Take(40).Select(i => i.Id)] })
            .Concat(items.Where(i => c.Accepts(i.Kind)).Select(i => new Member("book", i.Id) { Title = i.Title, Author = i.Authors, Kind = i.Kind })).ToDictionary(m => m.Key);
        var kept = add.Select(Key).Distinct().Where(all.ContainsKey).Select(k => all[k]).ToList();
        return (kept, series.Any(s => !c.Accepts(s.Kind)) || items.Any(i => !c.Accepts(i.Kind)));
    }

    /// <summary>What was put in by hand and what came by itself, with a cover and a line for the window. "hidden": how many of the first this account may not open.</summary>
    private static async Task<object> Members(Collection c, Shelf s, Shelves shelves, IShelfHost host, Folders folders, int user, CancellationToken ct)
    {
        var series = (await host.SeriesAsync([.. c.Members.Where(m => m.Type == "series").Select(m => m.Id)], user, 1, ct)).ToDictionary(x => $"s{x.Id}", x => Line("series", x.Id, x.Name, x.Authors, x.Cover, x.Kind, x.Items.Min(i => i.Year) ?? x.Year, x.Count));
        var books = (await host.ItemsAsync([.. c.Members.Where(m => m.Type != "series").Select(m => m.Id)], user, ct)).ToDictionary(x => $"i{x.Id}", x => Line("book", x.Id, x.Title, x.Authors, x.Cover, x.Kind, x.Year, 1));
        var byHand = c.Members.Select(m => series.GetValueOrDefault(m.Key) ?? books.GetValueOrDefault(m.Key)).OfType<object>().ToList();
        List<object> found = [];
        if (c.Rules is { On: true } r)
        {
            var hand = c.Members.Select(m => m.Key).ToHashSet();
            var match = await shelves.FoundAsync(c.Listen, r, user, ct);
            found.AddRange((await host.SeriesAsync([.. match.Series.Where(id => !hand.Contains($"s{id}") && !c.Left.Contains($"s{id}")).Take(400)], user, 1, ct)).Select(x => Line("series", x.Id, x.Name, x.Authors, x.Cover, x.Kind, x.Items.Min(i => i.Year) ?? x.Year, x.Count)));
            found.AddRange((await host.ItemsAsync([.. match.Items.Where(id => !hand.Contains($"i{id}") && !c.Left.Contains($"i{id}")).Take(400)], user, ct)).Where(i => !hand.Contains($"s{i.SeriesId}")).Select(x => Line("book", x.Id, x.Title, x.Authors, x.Cover, x.Kind, x.Year, 1)));
        }
        // Those of its folders: they come and go with what is in them.
        var already = c.Members.Select(m => m.Key).ToHashSet();
        var lying = (await host.SeriesAsync([.. folders.Series(c).Where(id => !already.Contains($"s{id}") && !c.Left.Contains($"s{id}")).Take(600)], user, 1, ct)).Select(x => Line("series", x.Id, x.Name, x.Authors, x.Cover, x.Kind, x.Items.Min(i => i.Year) ?? x.Year, x.Count)).ToList();
        return new { hand = byHand, found, folders = lying };
    }
    private static async Task<List<object>> Left(Collection c, IShelfHost host, int user, CancellationToken ct)
    {
        static List<int> Of(List<string> l, char k) => [.. l.Where(x => x[0] == k).Select(x => int.TryParse(x[1..], out var n) ? n : 0).Where(n => n > 0)];
        return [.. (await host.SeriesAsync(Of(c.Left, 's'), user, 1, ct)).Select(x => Line("series", x.Id, x.Name, x.Authors, x.Cover, x.Kind, x.Year, x.Count)),
            .. (await host.ItemsAsync(Of(c.Left, 'i'), user, ct)).Select(x => Line("book", x.Id, x.Title, x.Authors, x.Cover, x.Kind, x.Year, 1))];
    }
    private static object Line(string type, int id, string title, string? authors, string? cover, MediaKind kind, int? year, int count) => new { type, id, title, authors, cover, kind = kind.ToString().ToLowerInvariant(), year, count };
}

/// <summary>The files of the page, read from the DLL once.</summary>
internal static class Asset
{
    private static readonly string[] Parts = ["icons.js", "lang.js", "page.js", "edit.js", "collections.js"];
    public static readonly byte[] Style = Read("collections.css");
    private static readonly string Code = string.Join("\n", Parts.Select(p => Encoding.UTF8.GetString(Read(p)).TrimStart('\ufeff')));
    /// <summary>Changes when any of the files does.</summary>
    public static readonly string Version = Convert.ToHexStringLower(SHA256.HashData([.. Style, .. Encoding.UTF8.GetBytes(Code)]))[..10];
    public static readonly byte[] Script = Encoding.UTF8.GetBytes($$"""
        /* Athenaeum Collections {{typeof(Asset).Assembly.GetName().Version!.ToString(3)}}. Runs on window.Athenaeum 3.0. */
        (() => {
        'use strict'
        if (!window.Athenaeum || window.Athenaeum.collections) return
        window.Athenaeum.collections = true
        const A = window.Athenaeum.plugin('collections'), API = '{{CollectionsPlugin.Prefix}}', ID = '{{CollectionsPlugin.PluginId}}'

        """ + "\n" + Code + "\n})()\n");

    private static byte[] Read(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new InvalidOperationException($"Missing resource {name}");
        var bytes = new byte[s.Length];
        s.ReadExactly(bytes);
        return bytes;
    }

    public static IResult Serve(HttpContext ctx, byte[] body, string type)
    {
        ctx.Response.Headers.CacheControl = ctx.Request.Query.ContainsKey("v") ? "public, max-age=31536000, immutable" : "no-cache";
        return Results.Bytes(body, type);
    }
}
