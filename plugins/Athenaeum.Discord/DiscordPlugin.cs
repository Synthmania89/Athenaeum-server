using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Athenaeum.Discord;

/// <summary>
/// What each person reads or listens to, on their Discord profile. The server does it: nothing to install or to leave open on a computer,
/// and it also works for what is read on a phone, in KOReader or in Mihon. Nobody is shown before they link their own account.
/// </summary>
public partial class DiscordPlugin : IPlugin
{
    public static readonly Guid PluginId = Guid.Parse("9c4e2b71-0d5a-4f83-b6e9-51c7a8f2d034");
    private const string Prefix = "/" + Pictures.Prefix;

    public Guid Id => PluginId;
    public string Name => "Athenaeum Discord";
    public string Description => "Montre sur votre profil Discord ce que vous lisez ou écoutez : couverture, page, chapitre, temps. Rien à installer sur un ordinateur ; chacun relie son compte et choisit ce qui se voit.";
    public Version Version => typeof(DiscordPlugin).Assembly.GetName().Version!;

    public IReadOnlyList<ClientAsset> ClientAssets =>
    [
        new("css", $"{Pictures.Prefix}/discord.css?v={Asset.Version}"),
        new("js", $"{Pictures.Prefix}/discord.js?v={Asset.Version}"),
    ];

    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<Store>();
        services.AddSingleton<DiscordApi>();
        services.AddSingleton<Pictures>();
        services.AddSingleton<Presence>();
        services.AddHostedService(sp => sp.GetRequiredService<Presence>());
    }

    [GeneratedRegex(@"^\d{15,22}$")] private static partial Regex AppId();
    public record ChoicesBody(Choices? Choices);
    public record PreviewBody(Choices? Choices, string? Doing, int? Item, string? Lang, int? TimeZone);
    public record HideBody(int Series, bool Hidden);
    public record SetupBody(string? App, string? Address, string? Covers, bool AdminsOnly, bool Open);

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        routes.MapGet($"{Prefix}/discord.js", (HttpContext ctx) => Asset.Serve(ctx, Asset.Script, "text/javascript; charset=utf-8")).AllowAnonymous();
        routes.MapGet($"{Prefix}/discord.css", (HttpContext ctx) => Asset.Serve(ctx, Asset.Style, "text/css; charset=utf-8")).AllowAnonymous();

        // For Discord, which is not signed in: the drawings, and the covers whose address was made by this server.
        routes.MapGet($"{Prefix}/ping", (Pictures pictures) => Results.Text(pictures.Word)).AllowAnonymous();
        routes.MapGet($"{Prefix}/art/{{name}}.png", (string name, HttpContext ctx) =>
        {
            if (Asset.Art(name) is not { } art) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "public, max-age=604800";
            return Results.Bytes(art, "image/png");
        }).AllowAnonymous();
        routes.MapGet($"{Prefix}/cover/{{file}}", async (string file, HttpContext ctx, Pictures pictures, CancellationToken ct) =>
        {
            if (pictures.Read(file) is not { } asked || await pictures.DrawAsync(asked.Item, asked.Style, ct) is not { } cover) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "public, max-age=86400";
            ctx.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.Bytes(cover, "image/jpeg");
        }).AllowAnonymous();

        var api = routes.MapGroup(Prefix).RequireAuthorization();

        // Asked by every page when it opens: is there somebody to follow?
        api.MapGet("/state", (HttpContext ctx, Store store) =>
        {
            var (uid, admin) = Who(ctx);
            var p = store.Of(uid);
            return Results.Ok(new { ready = store.Setup.App.Length > 0, may = admin || !store.Setup.AdminsOnly, linked = p.Link != null, on = p.Choices.On, lost = p.Lost, noSeries = p.Choices.NoSeries });
        });

        api.MapPost("/beat", async (Beat beat, HttpContext ctx, Store store, Presence presence, CancellationToken ct) =>
        {
            var (uid, admin) = Who(ctx);
            // The address that an administrator uses is a good one for the pictures, when it is on the Internet.
            if (admin && Pictures.Clean(beat.Address) is { } a && a != store.Setup.Seen) store.ChangeSetup(s => s with { Seen = a });
            await presence.HearAsync(uid, beat, ct);
            return Results.NoContent();
        });

        var me = api.MapGroup("/me");
        me.MapGet("", async (HttpContext ctx, Store store, Presence presence, Pictures pictures, ILibraryHost library, CancellationToken ct) =>
        {
            var (uid, admin) = Who(ctx);
            var p = store.Of(uid);
            var allowed = library.AllowedLibraries(uid);
            var (showing, why, problem, item, doing) = presence.State(uid);
            return Results.Ok(new
            {
                ready = store.Setup.App.Length > 0, may = admin || !store.Setup.AdminsOnly, admin, lost = p.Lost,
                link = p.Link == null ? null : new { p.Link.Name, p.Link.Avatar, p.Link.Since },
                choices = p.Choices, state = new { showing, why, problem, item, doing },
                libraries = library.Libraries().Where(l => allowed.Contains(l.Id)).Select(l => new { l.Id, l.Name, kind = Card.KindOf(l.Kind), l.Adult }),
                hidden = await Named(library, uid, p.Choices.NoSeries, ct),
                open = presence.ButtonAddress != null,
            });
        });
        me.MapGet("/state", (HttpContext ctx, Presence presence) =>
        {
            var (showing, why, problem, item, doing) = presence.State(Who(ctx).Id);
            return Results.Ok(new { showing, why, problem, item, doing });
        });
        me.MapPut("/choices", (ChoicesBody body, HttpContext ctx, Store store, Presence presence) =>
        {
            var (uid, _) = Who(ctx);
            if (body.Choices is not { } c) return Results.BadRequest();
            // The hidden series are changed from their own pages (/hide): an older page must not bring them back.
            var saved = store.Change(uid, p => p with { Choices = (c with { NoSeries = p.Choices.NoSeries }).Tidy() });
            presence.Changed(uid);
            return Results.Ok(saved.Choices);
        });
        me.MapPost("/hide", (HideBody body, HttpContext ctx, Store store, Presence presence) =>
        {
            var (uid, _) = Who(ctx);
            var saved = store.Change(uid, p => p with { Choices = (p.Choices with { NoSeries = body.Hidden ? [.. p.Choices.NoSeries, body.Series] : [.. p.Choices.NoSeries.Where(s => s != body.Series)] }).Tidy() });
            presence.Changed(uid);
            return Results.Ok(new { noSeries = saved.Choices.NoSeries });
        });

        me.MapPost("/link", async (HttpContext ctx, Store store, Presence presence, CancellationToken ct) =>
        {
            var (uid, admin) = Who(ctx);
            if (store.Setup.AdminsOnly && !admin) return Results.Forbid();
            var (code, problem) = await presence.LinkAsync(uid, ct);
            return Results.Ok(new { state = code != null ? "wait" : problem, code = code?.UserCode, url = code?.Url, open = code?.FullUrl, until = code?.ExpiresAt });
        });
        me.MapGet("/link", (HttpContext ctx, Presence presence) =>
        {
            var (state, code) = presence.LinkState(Who(ctx).Id);
            return Results.Ok(new { state, code = code?.UserCode, url = code?.Url, open = code?.FullUrl, until = code?.ExpiresAt });
        });
        me.MapDelete("/link", async (HttpContext ctx, Presence presence, CancellationToken ct) => { await presence.UnlinkAsync(Who(ctx).Id, ct); return Results.NoContent(); });

        // The card as friends will see it, with the choices of the page, saved or not.
        me.MapPost("/preview", async (PreviewBody body, HttpContext ctx, Store store, Presence presence, Pictures pictures, ILibraryHost library, IReadingHost reading, CancellationToken ct) =>
        {
            var (uid, _) = Who(ctx);
            var p = store.Of(uid);
            var c = (body.Choices ?? p.Choices).Tidy();
            var now = await presence.CurrentAsync(uid, ct);
            var live = now != null && (body.Doing == null || Same(now.Doing, body.Doing));
            var m = live ? now : await Sample(uid, body, library, reading, ct);
            if (m == null) return Results.Ok(new { card = (object?)null });
            if (body.TimeZone is { } tz) m = m with { TimeZone = Math.Clamp(tz, -900, 900) };
            var lang = Texts.Has(body.Lang) ? body.Lang : p.Lang;
            var address = presence.ButtonAddress;
            var card = Card.Of(m, c, lang, address, presence.About);
            var cover = card.Style != "owl" && !m.Book.Book.Adult && await library.CoverAsync(m.Book.Book.Id, 300, ct) != null;
            var words = Card.Words(m, Texts.In(c.Lang.Length > 0 ? c.Lang : lang));
            return Results.Ok(new
            {
                live, item = m.Book.Book.Id, sound = m.Book.Book.Kind is MediaKind.Audiobook or MediaKind.Podcast,
                card = new
                {
                    card.Verb, card.App, card.One, card.Two, card.Big, card.Small, card.List, card.Buttons, card.Start, card.End,
                    picture = cover ? pictures.Path(m.Book.Book.Id, card.Style) : $"{Pictures.Prefix}/art/{card.Drawing}.png",
                    icon = card.Icon == null ? null : $"{Pictures.Prefix}/art/{card.Icon}.png",
                },
                words,
                presets = Card.PresetNames.ToDictionary(n => n, n => { var x = Card.Of(m with { Doing = m.Doing is "done" or "paused" ? m.Book.Duration > 0 ? "listen" : "read" : m.Doing }, c with { Preset = n }, lang, address, presence.About); return new { x.One, x.Two }; }),
            });
        });

        // ------------------------------------------------------------ for administrators
        var setup = api.MapGroup("/setup").RequireAuthorization("admin");
        async Task<object> Told(Store store, Pictures pictures, bool again, CancellationToken ct)
        {
            var a = pictures.Address;
            return new { store.Setup.App, store.Setup.Address, store.Setup.Covers, store.Setup.AdminsOnly, store.Setup.Open, seen = Pictures.Clean(store.Setup.Seen), used = a, reached = a != null && await pictures.ReachedAsync(a, again, ct), linked = store.Linked.Count() };
        }
        setup.MapGet("", async (Store store, Pictures pictures, CancellationToken ct, bool again = false) => Results.Ok(await Told(store, pictures, again, ct)));
        setup.MapPut("", async (SetupBody b, Store store, Pictures pictures, Presence presence, CancellationToken ct) =>
        {
            var app = (b.App ?? "").Trim();
            if (app.Length > 0 && !AppId().IsMatch(app)) return Results.BadRequest(new { error = "Un Application ID est un nombre de 17 à 20 chiffres." });
            var address = (b.Address ?? "").Trim();
            if (address.Length > 0 && Pictures.Clean(address) == null) return Results.BadRequest(new { error = "Il faut une adresse en https que l'on peut ouvrir depuis Internet." });
            store.ChangeSetup(s => s with { App = app, Address = address, Covers = b.Covers is "here" or "web" or "owl" ? b.Covers : "auto", AdminsOnly = b.AdminsOnly, Open = b.Open });
            presence.SetupChanged();
            return Results.Ok(await Told(store, pictures, true, ct));
        });
    }

    private static bool Same(string doing, string asked) => doing == asked || doing == "paused" && asked == "listen";

    /// <summary>With nothing open: the book given by the page (the last one read), or any of the library.</summary>
    private static async Task<Moment?> Sample(int uid, PreviewBody body, ILibraryHost library, IReadingHost reading, CancellationToken ct)
    {
        var book = body.Item is { } id ? await library.BookAsync(id, uid, ct) : null;
        if (book == null)
        {
            var allowed = library.AllowedLibraries(uid);
            foreach (var l in library.Libraries().Where(l => allowed.Contains(l.Id) && !l.Adult).OrderBy(l => (l.Kind is MediaKind.Audiobook or MediaKind.Podcast) != (body.Doing is "listen" or "paused")))
                if ((await library.BooksAsync(l.Id, 0, 1, ct)).Books.FirstOrDefault() is { Adult: false } first && (book = await library.BookAsync(first.Id, uid, ct)) != null) break;
        }
        if (book == null) return null;
        var place = await reading.PlaceAsync(uid, book.Book.Id, ct);
        var percent = place is { Percent: > .01 and < .99 } ? place.Percent : .42;
        var position = place is { Position: > 60 } && place.Position < book.Duration ? place.Position : book.Duration * percent;
        var sound = book.Book.Kind is MediaKind.Audiobook or MediaKind.Podcast;
        return new Moment
        {
            Book = book, Doing = body.Doing is "paused" or "done" ? body.Doing : sound ? "listen" : "read", Percent = body.Doing == "done" ? 1 : sound && book.Duration > 0 ? position / book.Duration : percent,
            Page = place is { Page: > 0 } ? place.Page : (int)(book.Pages * percent), Position = position,
            Since = DateTime.UtcNow.AddMinutes(-23), Zero = DateTime.UtcNow.AddSeconds(-position), Stats = await reading.StatsAsync(uid, ct),
        };
    }

    private static async Task<List<object>> Named(ILibraryHost library, int uid, IReadOnlyList<int> series, CancellationToken ct)
    {
        var left = series.ToHashSet(); var out_ = new List<object>();
        if (left.Count == 0) return out_;
        var allowed = library.AllowedLibraries(uid);
        foreach (var l in library.Libraries().Where(l => allowed.Contains(l.Id)))
            for (var skip = 0; left.Count > 0; skip += 1000)
            {
                var page = await library.BooksAsync(l.Id, skip, 1000, ct);
                foreach (var b in page.Books) if (left.Remove(b.SeriesId)) out_.Add(new { id = b.SeriesId, name = b.SeriesName });
                if (skip + 1000 >= page.Total) break;
            }
        return out_;
    }

    private static (int Id, bool Admin) Who(HttpContext ctx) => (int.Parse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier)!), ctx.User.IsInRole("admin"));
}

internal static class Asset
{
    public static readonly byte[] Script = Encoding.UTF8.GetBytes("(() => {\n" + Text("icons.js") + "\n" + Text("lang.js") + "\n" + Text("discord.js") + "\n})()\n");
    public static readonly byte[] Style = Encoding.UTF8.GetBytes(Text("discord.css"));
    public static readonly string Version = Convert.ToHexStringLower(SHA256.HashData([.. Script, .. Style]))[..10];

    private static byte[]? Bytes(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (s == null) return null;
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }
    private static string Text(string name) => Encoding.UTF8.GetString(Bytes(name) ?? throw new InvalidOperationException($"Missing resource {name}")).TrimStart('\ufeff');
    public static byte[]? Art(string name) => name.All(char.IsAsciiLetterLower) ? Bytes($"art/{name}.png") : null;

    public static IResult Serve(HttpContext ctx, byte[] body, string type)
    {
        ctx.Response.Headers.CacheControl = ctx.Request.Query.ContainsKey("v") ? "public, max-age=31536000, immutable" : "no-cache";
        return Results.Bytes(body, type);
    }
}
