using System.IO.Compression;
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

namespace Athenaeum.Links;

/// <summary>
/// Links: a book sent to an e-reader by mail, the news on the phone, what one reads told to Hardcover, the passages to Readwise and to Obsidian. Each person links
/// their own, with their own keys, and nothing leaves the server for somebody who linked nothing.
/// </summary>
public partial class LinksPlugin : IPlugin
{
    // The same as guid in plugin.json.
    public static readonly Guid PluginId = Guid.Parse("2d9c6b70-58ae-4f3b-9a15-e06f4b81c7d2");
    public const string Prefix = "api/plugins/links";
    private static readonly string[] Types = ["ntfy", "telegram", "discord", "pushover", "mail", "webhook", "browser"];

    public Guid Id => PluginId;
    public string Name => "Athenaeum Links";
    public string Description => "Des liens vers l'extérieur, que chacun branche pour soi : un livre envoyé au Kindle ou à une adresse, les nouvelles sur le téléphone (ntfy, Telegram, Discord, Pushover, courriel, navigateur), Hardcover, Readwise, et des notes pour Obsidian.";
    public Version Version => typeof(LinksPlugin).Assembly.GetName().Version!;
    public IReadOnlyList<PluginSetting> Settings =>
    [
        new("mail", "Envoyer des livres par courriel", SettingType.Bool, "true", "Il faut un serveur de courriel dans les réglages, et le droit de télécharger."),
        new("perDay", "Livres par personne et par jour", SettingType.Number, "25"),
        new("vault", "Dossier des notes (Obsidian)", SettingType.Text, null, "Un dossier du serveur, chacun y a le sien. Vide : les notes se téléchargent seulement."),
    ];
    public IReadOnlyList<ClientAsset> ClientAssets => [new("css", $"{Prefix}/links.css?v={Asset.Version}"), new("js", $"{Prefix}/links.js?v={Asset.Version}")];
    public void ConfigureServices(IServiceCollection services) => services.AddSingleton<People>().AddSingleton<Courier>().AddHostedService(x => x.GetRequiredService<Courier>()).AddSingleton<Mirrors>().AddHostedService(x => x.GetRequiredService<Mirrors>());

    private static int Uid(HttpContext ctx) => int.TryParse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    private static bool Admin(HttpContext ctx) => ctx.User.FindFirstValue(ClaimTypes.Role) == "admin";
    public record ChannelInput(string? Type = null, string? Name = null, string? Url = null, string? To = null, string? Secret = null, List<string>? Kinds = null, bool? On = null, string? Language = null);
    public record AddressInput(string Name, string Mail);
    public record MailInput(string Address, List<int> Items);
    public record KeyInput(string? Key, bool? Old = null);
    public record SwitchInput(bool On);
    [GeneratedRegex(@"^[^\s@<>,;:""\\]+@[^\s@<>,;:""\\]+\.[A-Za-z0-9-]{2,}$")] private static partial Regex Mail();

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        routes.MapGet($"/{Prefix}/links.js", (HttpContext ctx) => Asset.Serve(ctx, Asset.Script, "text/javascript; charset=utf-8")).AllowAnonymous();
        routes.MapGet($"/{Prefix}/links.css", (HttpContext ctx) => Asset.Serve(ctx, Asset.Style, "text/css; charset=utf-8")).AllowAnonymous();
        var api = routes.MapGroup($"/{Prefix}").RequireAuthorization();
        api.AddEndpointFilter(async (x, next) => { x.HttpContext.Response.Headers.CacheControl = "private, no-store"; return await next(x); });

        api.MapGet("/", (HttpContext ctx, People people, IMailHost mail, IPluginSettings settings, ILibraryHost library, Mirrors mirrors, INoticeHost news) =>
        {
            var p = people.Of(Uid(ctx)); using var key = people.BrowserKey();
            return Results.Ok(new
            {
                admin = Admin(ctx), mail = mail.Ready, books = mail.Ready && settings.Get(PluginId, "mail") != "false" && library.May(Uid(ctx), "download"), address = news.Address.Length > 0, vault = mirrors.VaultRoot != null, browserKey = Browser.B64(Browser.Public(key.ExportParameters(false))),
                channels = p.Channels.Select(Tell), addresses = p.Addresses, sent = p.Sent.Take(30), hardcover = Tell(p.Hardcover), readwise = Tell(p.Readwise), notes = p.Vault,
            });
        });

        // ------------------------------------------------------------ news
        api.MapPost("/channels", async (ChannelInput input, HttpContext ctx, People people, Courier courier, CancellationToken ct) =>
        {
            if (!courier.MayTry(Uid(ctx))) return Results.BadRequest(new { error = "C'est assez d'essais pour cette heure." });
            var uid = Uid(ctx); if (people.Of(uid).Channels.Count >= 12) return Results.BadRequest(new { error = "Il y a trop de liens." });
            var c = Fill(new Channel(People.Id(), Types.Contains(input.Type) ? input.Type! : "ntfy") { Kinds = [.. Courier.ForAll, .. Admin(ctx) ? Courier.ForAdmins : []] }, input, Admin(ctx)); if (Wrong(c) is { } why) return Results.BadRequest(new { error = why });
            people.Change(uid, p => p with { Language = Words.Knows(input.Language ?? "") ? input.Language! : p.Language, Channels = [.. p.Channels.Where(x => c.Type != "browser" || x.Url != c.Url), c] });
            // It is tried at once: a mistake is seen now, not on the day of the first news.
            var error = await courier.SendAsync(uid, c, new("Athenaeum", Words.Say(people.Of(uid).Language, "test"), null, null, "test"), Admin(ctx), ct); return Results.Ok(new { channel = Tell(people.Of(uid).Channels.FirstOrDefault(x => x.Id == c.Id) ?? c), error });
        });
        api.MapPut("/channels/{id}", (string id, ChannelInput input, HttpContext ctx, People people) =>
        {
            var uid = Uid(ctx); if (people.Of(uid).Channels.FirstOrDefault(c => c.Id == id) is not { } c) return Results.NotFound(); var now = Fill(c, input, Admin(ctx)); if (Wrong(now) is { } why) return Results.BadRequest(new { error = why });
            people.Change(uid, p => p with { Channels = [.. p.Channels.Select(x => x.Id == id ? now : x)] }); return Results.Ok(Tell(now));
        });
        api.MapPost("/channels/{id}/try", async (string id, HttpContext ctx, People people, Courier courier, CancellationToken ct) => people.Of(Uid(ctx)).Channels.FirstOrDefault(c => c.Id == id) is not { } c ? Results.NotFound() : !courier.MayTry(Uid(ctx)) ? Results.BadRequest(new { error = "C'est assez d'essais pour cette heure." }) : Results.Ok(new { error = await courier.SendAsync(Uid(ctx), c, new("Athenaeum", Words.Say(people.Of(Uid(ctx)).Language, "test"), null, null, "test"), Admin(ctx), ct) }));
        api.MapDelete("/channels/{id}", (string id, HttpContext ctx, People people) => { people.Change(Uid(ctx), p => p with { Channels = [.. p.Channels.Where(c => c.Id != id)] }); return Results.NoContent(); });

        // ------------------------------------------------------------ books by mail
        api.MapPost("/addresses", (AddressInput input, HttpContext ctx, People people) =>
        {
            if (input.Mail?.Trim() is not { Length: <= 254 } mail || !Mail().IsMatch(mail)) return Results.BadRequest(new { error = "Cette adresse n'est pas valable." }); if (people.Of(Uid(ctx)).Addresses.Count >= 20) return Results.BadRequest(new { error = "Il y a trop d'adresses." });
            var a = new Address(People.Id(), Cut(input.Name, 60) ?? mail, mail); people.Change(Uid(ctx), p => p with { Addresses = [.. p.Addresses, a] }); return Results.Ok(a);
        });
        api.MapDelete("/addresses/{id}", (string id, HttpContext ctx, People people) => { people.Change(Uid(ctx), p => p with { Addresses = [.. p.Addresses.Where(a => a.Id != id)] }); return Results.NoContent(); });
        api.MapPost("/mail", async (MailInput input, HttpContext ctx, People people, IDeviceHost host, IMailHost mail, ILibraryHost library, IPluginSettings settings, CancellationToken ct) =>
        {
            var uid = Uid(ctx); if (!mail.Ready || settings.Get(PluginId, "mail") == "false") return Results.BadRequest(new { error = "Aucun serveur de courriel n'est réglé." });
            if (!library.May(uid, "download")) return Results.Json(new { error = "Ce compte ne peut pas télécharger de fichiers." }, statusCode: 403);
            if (people.Of(uid).Addresses.FirstOrDefault(a => a.Id == input.Address) is not { } to) return Results.NotFound();
            var most = int.TryParse(settings.Get(PluginId, "perDay"), out var n) ? n : 25; var left = most - people.Of(uid).Sent.Count(s => s.Error == null && s.At > DateTime.UtcNow.AddDays(-1)); var list = new List<object>();
            foreach (var b in await host.BooksAsync([.. (input.Items ?? []).Distinct().Take(20)], uid, ct))
            {
                string? error = b.Format is not ("epub" or "pdf") ? "Seuls les EPUB et les PDF partent par courriel." : left-- <= 0 ? "C'est assez pour aujourd'hui." : !File.Exists(b.File) ? "Ce fichier n'est plus là." : null;
                error ??= await mail.SendAsync(to.Mail, b.Title, b.Title + (b.Authors != null ? "\n" + b.Authors : ""), [new(Safe(b) + (b.Format == "epub" ? ".epub" : ".pdf"), b.Format == "epub" ? "application/epub+zip" : "application/pdf", b.File)], ct);
                people.Change(uid, p => p with { Sent = [new(DateTime.UtcNow, b.Title, to.Name, error), .. p.Sent.Take(199)] }); list.Add(new { b.Title, error });
            }
            return Results.Ok(list);
        });

        // ------------------------------------------------------------ services
        api.MapPut("/hardcover", async (KeyInput input, HttpContext ctx, People people, Mirrors mirrors, CancellationToken ct) =>
        {
            if (Key(input.Key) is not { } key) { people.Change(Uid(ctx), p => p with { Hardcover = null }); return Results.NoContent(); }
            key = key.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? key[7..].Trim() : key;
            try { var name = await mirrors.HardcoverNameAsync(key, ct); people.Change(Uid(ctx), p => p with { Hardcover = new(key) { Name = name, Since = input.Old == true ? DateTime.MinValue : DateTime.UtcNow } }); } catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException) { return Results.BadRequest(new { error = ex is InvalidOperationException ? ex.Message : "Ce service ne répond pas." }); }
            mirrors.Soon(Uid(ctx)); return Results.Ok(Tell(people.Of(Uid(ctx)).Hardcover));
        });
        api.MapPut("/readwise", async (KeyInput input, HttpContext ctx, People people, Mirrors mirrors, CancellationToken ct) =>
        {
            if (Key(input.Key) is not { } key) { people.Change(Uid(ctx), p => p with { Readwise = null }); return Results.NoContent(); }
            try { if (!await mirrors.ReadwiseGoodAsync(key, ct)) return Results.BadRequest(new { error = "Readwise refuse cette clé." }); } catch (HttpRequestException) { return Results.BadRequest(new { error = "Ce service ne répond pas." }); }
            people.Change(Uid(ctx), p => p with { Readwise = new(key) { Since = input.Old == true ? DateTime.MinValue : DateTime.UtcNow } }); mirrors.Soon(Uid(ctx)); return Results.Ok(Tell(people.Of(Uid(ctx)).Readwise));
        });
        api.MapPut("/notes", (SwitchInput input, HttpContext ctx, People people, Mirrors mirrors) => { if (input.On && mirrors.VaultRoot == null) return Results.BadRequest(new { error = "L'administrateur n'a pas choisi de dossier." }); people.Change(Uid(ctx), p => p with { Vault = input.On, VaultAt = DateTime.MinValue }); if (input.On) mirrors.Soon(Uid(ctx)); return Results.NoContent(); });
        api.MapGet("/notes.zip", async (HttpContext ctx, Mirrors mirrors, CancellationToken ct) =>
        {
            using var m = new MemoryStream(); using (var zip = new ZipArchive(m, ZipArchiveMode.Create, true)) foreach (var (name, text, _) in await mirrors.NotesAsync(Uid(ctx), ct)) { using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)); w.Write(text); }
            return Results.File(m.ToArray(), "application/zip", "athenaeum-notes.zip");
        });
    }

    private static string Safe(DeviceBook b) => Mirrors.FileName(b)[..^3];
    private static string? Cut(string? s, int max) => s?.Trim() is { Length: > 0 } t ? new string([.. t.Where(c => !char.IsControl(c))]) is { Length: > 0 } u ? u[..Math.Min(max, u.Length)] : null : null;
    private static string? Key(string? s) => Cut(s, 3000);
    private static Channel Fill(Channel c, ChannelInput i, bool admin) => c with
    {
        Name = Cut(i.Name, 60) ?? c.Name, Url = i.Url == null ? c.Url : Cut(i.Url, 1000), To = i.To == null ? c.To : Cut(i.To, 300), Secret = string.IsNullOrWhiteSpace(i.Secret) || i.Secret.Contains('•') ? c.Secret : Cut(i.Secret, 2000), On = i.On ?? c.On,
        Kinds = i.Kinds == null ? c.Kinds : [.. i.Kinds.Where(k => Courier.ForAll.Contains(k) || admin && Courier.ForAdmins.Contains(k)).Distinct()],
    };
    private static string? Wrong(Channel c)
    {
        static bool Web(string? u) => Uri.TryCreate(u, UriKind.Absolute, out var x) && x.Scheme is "http" or "https" && x.UserInfo.Length == 0;
        return c.Type switch
        {
            "ntfy" => c.Url is { Length: > 0 } && !Web(c.Url) ? "Cette adresse n'est pas valable." : !Regex.IsMatch(c.To ?? "", "^[A-Za-z0-9_-]{1,64}$") ? "Le sujet n'a que des lettres, des chiffres, - et _." : null,
            "telegram" => !Regex.IsMatch(c.Secret ?? "", @"^\d{5,}:[\w-]{20,}$") ? "La clé du robot Telegram n'est pas valable." : c.To is not { Length: > 0 } ? "Il manque le numéro de la conversation." : null,
            "discord" => Courier.IsDiscord(c.Secret) ? null : "Cette adresse n'est pas celle d'un webhook Discord.", "pushover" => c.Secret is not { Length: > 10 } || c.To is not { Length: > 10 } ? "Il manque une des deux clés." : null,
            "mail" => c.To is { } m && Mail().IsMatch(m) ? null : "Cette adresse n'est pas valable.", "webhook" => Web(c.Url) ? null : "Cette adresse n'est pas valable.", "browser" => Web(c.Url) && c.Url!.StartsWith("https://") && (c.Secret ?? "").Split(' ').Length == 2 ? null : "Ce navigateur n'a pas donné sa permission.", _ => "?",
        };
    }
    private static object Tell(Channel c) => new { c.Id, c.Type, c.Name, url = c.Type == "browser" ? null : c.Url, c.To, secret = c.Secret is { Length: > 0 }, c.Kinds, c.On, c.LastAt, c.Error };
    private static object? Tell(Mirror? m) => m == null ? null : new { m.Name, m.LastAt, m.Error, m.Count };
}

/// <summary>The files of the page, read from the DLL once.</summary>
internal static class Asset
{
    private static readonly string[] Scripts = ["lang.js", "icons.js", "links.js"];
    public static readonly byte[] Script = Encoding.UTF8.GetBytes($"(() => {{\n{string.Join("\n", Scripts.Select(Read))}\n}})()\n");
    public static readonly byte[] Style = Encoding.UTF8.GetBytes(Read("links.css"));
    public static readonly string Version = Convert.ToHexStringLower(SHA256.HashData([.. Script, .. Style]))[..12];
    private static string Read(string name) { using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!; using var r = new StreamReader(s); return r.ReadToEnd(); }
    public static IResult Serve(HttpContext ctx, byte[] body, string type) { ctx.Response.Headers.CacheControl = "public, max-age=31536000, immutable"; return Results.Bytes(body, type); }
}
