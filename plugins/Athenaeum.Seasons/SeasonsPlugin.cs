using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Athenaeum.Seasons;

/// <summary>
/// The feasts of the year in the interface: snow, small piles on the covers, a garland, a scene in the corner. The browser does all of it; the
/// server hands out one script, one style sheet and small pictures, once, and remembers what the administrator chose for everybody.
/// </summary>
public class SeasonsPlugin : IPlugin
{
    // The same as ID in web/seasons.js, and as guid in plugin.json.
    public static readonly Guid PluginId = Guid.Parse("6b1f0e94-2c7d-4a58-9f3e-d15a8c60b7e2");
    private const string Prefix = "api/plugins/seasons";

    public Guid Id => PluginId;
    public string Name => "Athenaeum Seasons";
    public string Description => "Les fêtes de l'année dans l'interface : de la neige, des petits tas sur les couvertures, une guirlande, un hibou dans le coin. Sans bruit, réglable par chacun, et sans travail pour le serveur.";
    public Version Version => typeof(SeasonsPlugin).Assembly.GetName().Version!;

    public IReadOnlyList<ClientAsset> ClientAssets =>
    [
        new("css", $"{Prefix}/seasons.css?v={Asset.Version}"),
        new("js", $"{Prefix}/seasons.js?v={Asset.Version}"),
    ];

    public void ConfigureServices(IServiceCollection services) => services.AddSingleton<House>();

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        // Drawings and code, the same for everybody. The version in the address lets browsers keep them for good.
        routes.MapGet($"/{Prefix}/seasons.js", (HttpContext ctx) => Asset.Serve(ctx, Asset.Script, "text/javascript; charset=utf-8")).AllowAnonymous();
        routes.MapGet($"/{Prefix}/seasons.css", (HttpContext ctx) => Asset.Serve(ctx, Asset.Style, "text/css; charset=utf-8")).AllowAnonymous();
        routes.MapGet($"/{Prefix}/art/{{name}}.webp", (string name, HttpContext ctx) => Asset.Art(name) is { } art ? Asset.Serve(ctx, art, "image/webp") : Results.NotFound()).AllowAnonymous();

        routes.MapGet($"/{Prefix}/house", (House house) => Results.Bytes(house.Json, "application/json; charset=utf-8")).RequireAuthorization();
        routes.MapPut($"/{Prefix}/house", async (HttpContext ctx, House house, CancellationToken ct) =>
        {
            if (ctx.User.FindFirstValue(ClaimTypes.Role) != "admin") return Results.Forbid();
            if (ctx.Request.ContentLength is not (> 0 and <= 32_768)) return Results.BadRequest();
            Choice? choice;
            try { choice = await ctx.Request.ReadFromJsonAsync<Choice>(House.Options, ct); }
            catch (JsonException) { return Results.BadRequest(); }
            if (choice == null) return Results.BadRequest();
            house.Save(choice);
            return Results.NoContent();
        }).RequireAuthorization();
    }
}

/// <summary>Whether a feast shows, and the days before and after it. What is null was not chosen.</summary>
public record Feast(bool? On = null, int? B = null, int? A = null);
/// <summary>A date that the administrator added: the same day each year.</summary>
public record OwnDate(string Id, string Name, int M, int D, string? Look = null, bool? On = null, int? B = null, int? A = null);
/// <summary>What everybody sees until they choose for themselves. The page that fills it is web/page.js.</summary>
public record Choice
{
    public bool? On { get; init; }
    public bool? Locked { get; init; }
    public string? Now { get; init; }
    public string? Place { get; init; }
    public string? Fall { get; init; }
    public string? Size { get; init; }
    public string? Side { get; init; }
    public bool? Piles { get; init; }
    public bool? String { get; init; }
    public bool? Friend { get; init; }
    public bool? Hat { get; init; }
    public bool? Hello { get; init; }
    public bool? World { get; init; }
    public Dictionary<string, Feast?>? Feasts { get; init; }
    public List<OwnDate?>? Own { get; init; }
}

/// <summary>The choice of the house, ready to send: reading it costs nothing.</summary>
public partial class House
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    private readonly string _file;
    private readonly Lock _lock = new();
    public byte[] Json { get; private set; } = "{}"u8.ToArray();

    public House(IPluginStorage storage)
    {
        _file = Path.Combine(storage.Folder(SeasonsPlugin.PluginId), "house.json");
        try { if (File.Exists(_file)) Json = Bytes(JsonSerializer.Deserialize<Choice>(File.ReadAllBytes(_file), Options) ?? new()); }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { /* a damaged file: as on the first day */ }
    }

    public void Save(Choice choice)
    {
        var json = Bytes(choice);
        lock (_lock)
        {
            var part = _file + ".part";
            File.WriteAllBytes(part, json);
            File.Move(part, _file, overwrite: true);
            Json = json;
        }
    }

    private static byte[] Bytes(Choice c) => JsonSerializer.SerializeToUtf8Bytes(Tidy(c), Options);
    [GeneratedRegex("^[a-z0-9-]{1,40}$")] private static partial Regex Word();
    private static string? Clean(string? s) => s != null && Word().IsMatch(s) ? s : null;
    private static int? Days(int? n) => n is { } v ? Math.Clamp(v, 0, 90) : null;

    /// <summary>Only words, days and short names go back out to the browsers of everybody.</summary>
    private static Choice Tidy(Choice c) => c with
    {
        Now = Clean(c.Now), Place = Clean(c.Place), Fall = Clean(c.Fall), Size = Clean(c.Size), Side = Clean(c.Side),
        Feasts = c.Feasts?.Where(f => f.Value != null && Word().IsMatch(f.Key)).Take(100).ToDictionary(f => f.Key, f => (Feast?)new Feast(f.Value!.On, Days(f.Value.B), Days(f.Value.A))),
        Own = c.Own?.Where(o => o != null && Clean(o.Id) != null && !string.IsNullOrWhiteSpace(o.Name) && o.M is >= 1 and <= 12 && o.D is >= 1 and <= 31).Take(12)
            .Select(o => (OwnDate?)(o! with { Name = o.Name.Trim()[..Math.Min(40, o.Name.Trim().Length)], Look = Clean(o.Look), B = Days(o.B), A = Days(o.A) })).ToList(),
    };
}

/// <summary>The files of the page, read from the DLL once.</summary>
internal static class Asset
{
    private static readonly string[] Parts = ["icons.js", "lang.js", "marks.js", "feasts.js", "drawings.js", "sky.js", "ledges.js", "seasons.js", "page.js"];
    public static readonly byte[] Style = Read("seasons.css")!;
    private static readonly Dictionary<string, byte[]> Pictures = Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(n => n.StartsWith("art/")).ToDictionary(n => n[4..^5], n => Read(n)!);
    private static readonly string Code = string.Join("\n", Parts.Select(p => Encoding.UTF8.GetString(Read(p)!).TrimStart('\ufeff')));
    /// <summary>Changes when any of the files does.</summary>
    public static readonly string Version = Convert.ToHexStringLower(SHA256.HashData([.. Style, .. Encoding.UTF8.GetBytes(Code), .. Pictures.OrderBy(p => p.Key, StringComparer.Ordinal).SelectMany(p => SHA256.HashData(p.Value))]))[..10];
    public static readonly byte[] Script = Encoding.UTF8.GetBytes($$"""
        /* Athenaeum Seasons {{typeof(Asset).Assembly.GetName().Version!.ToString(3)}}: the feasts of the year. Runs on window.Athenaeum 2.1. */
        (() => {
        'use strict'
        if (!window.Athenaeum || window.Athenaeum.seasons) return
        const A = window.Athenaeum.plugin('seasons'), VERSION = '{{Version}}'

        """ + "\n" + Code + "\n})()\n");

    private static byte[]? Read(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (s == null) return null;
        var bytes = new byte[s.Length];
        s.ReadExactly(bytes);
        return bytes;
    }
    public static byte[]? Art(string name) => Pictures.GetValueOrDefault(name);

    public static IResult Serve(HttpContext ctx, byte[] body, string type)
    {
        ctx.Response.Headers.CacheControl = ctx.Request.Query.ContainsKey("v") ? "public, max-age=31536000, immutable" : "no-cache";
        return Results.Bytes(body, type);
    }
}
