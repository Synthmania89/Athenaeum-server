using System.Collections.Concurrent;
using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Athenaeum.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Athenaeum.Import;

/// <summary>
/// Import: what somebody already read somewhere else comes with them: Komga, Kavita, Audiobookshelf, and the lists of Goodreads and The StoryGraph. It is looked
/// at first, and written only when the person says so. The books themselves stay where they are: this is about pages, dates, stars and bookmarks.
/// </summary>
public class ImportPlugin : IPlugin
{
    // The same as guid in plugin.json.
    public static readonly Guid PluginId = Guid.Parse("c81e5f09-3a64-4d1b-b7f2-90ad4e6c5b38");
    public const string Prefix = "api/plugins/import";
    public Guid Id => PluginId;
    public string Name => "Athenaeum Import";
    public string Description => "Changer de maison sans perdre sa page : ce que chacun a lu, ses étoiles, ses dates et ses signets viennent de Komga, Kavita, Audiobookshelf, ou de la liste de Goodreads et de The StoryGraph. D'abord un essai à blanc, puis on écrit.";
    public Version Version => typeof(ImportPlugin).Assembly.GetName().Version!;
    public IReadOnlyList<PluginSetting> Settings => [new("everyone", "Chacun peut importer sa propre lecture", SettingType.Bool, "true", "Éteint, seuls les administrateurs le peuvent.")];
    public IReadOnlyList<ClientAsset> ClientAssets => [new("css", $"{Prefix}/import.css?v={Asset.Version}"), new("js", $"{Prefix}/import.js?v={Asset.Version}")];
    public void ConfigureServices(IServiceCollection services) => services.AddSingleton<Trials>();

    private static int Uid(HttpContext ctx) => int.TryParse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    private static bool Admin(HttpContext ctx) => ctx.User.FindFirstValue(ClaimTypes.Role) == "admin";
    private static bool May(HttpContext ctx, IPluginSettings s) => Admin(ctx) || s.Get(PluginId, "everyone") != "false";
    public record LookInput(string From, string? Url = null, string? Key = null, string? Text = null);
    public record WriteInput(string Id, List<int>? Skip = null, bool Places = true, bool History = true, bool Notes = true, bool Bookmarks = true);

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        routes.MapGet($"/{Prefix}/import.js", (HttpContext ctx) => Asset.Serve(ctx, Asset.Script, "text/javascript; charset=utf-8")).AllowAnonymous();
        routes.MapGet($"/{Prefix}/import.css", (HttpContext ctx) => Asset.Serve(ctx, Asset.Style, "text/css; charset=utf-8")).AllowAnonymous();
        var api = routes.MapGroup($"/{Prefix}").RequireAuthorization();
        api.MapGet("/", (HttpContext ctx, IPluginSettings s) => Results.Ok(new { may = May(ctx, s) }));
        api.MapPost("/look", async (LookInput input, HttpContext ctx, IPluginSettings s, Trials trials, IOutsideHost outside, CancellationToken ct) =>
        {
            if (!May(ctx, s)) return Results.Forbid(); if (!trials.Begin(Uid(ctx))) return Results.BadRequest(new { error = "Un essai est déjà en cours." });
            try
            {
                // Another server at home is for administrators to point at; anybody may point at one on the internet.
                var http = Admin(ctx) ? outside.Open : outside.Guarded; var file = input.From == "file"; if (!file && (!Uri.TryCreate(input.Url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https") || u.UserInfo.Length > 0 || string.IsNullOrWhiteSpace(input.Key))) return Results.BadRequest(new { error = "Il manque l'adresse ou la clé." });
                var found = input.From switch { "komga" => await Sources.KomgaAsync(http, input.Url!, input.Key!.Trim(), ct), "kavita" => await Sources.KavitaAsync(http, input.Url!, input.Key!.Trim(), ct), "audiobookshelf" => await Sources.AudiobookshelfAsync(http, input.Url!, input.Key!.Trim(), ct), "file" => Sources.List(input.Text is { Length: > 0 and < 30_000_000 } t ? t : throw new ImportException("Ce fichier n'est pas une liste de livres.")), _ => throw new ImportException("?") };
                return Results.Ok(await trials.LookAsync(Uid(ctx), found, ct));
            }
            catch (ImportException ex) { return Results.BadRequest(new { error = ex.Message }); }
            finally { trials.End(Uid(ctx)); }
        });
        api.MapPost("/write", async (WriteInput input, HttpContext ctx, IPluginSettings s, Trials trials, CancellationToken ct) => !May(ctx, s) ? Results.Forbid() : await trials.WriteAsync(Uid(ctx), input, ct) is { } r ? Results.Ok(r) : Results.BadRequest(new { error = "Cet essai a expiré : recommencez." }));
    }
}

public record Line(int N, Found From, int? Item, string? Title, string? Cover, string? Why);

/// <summary>What was found and what it would change here, kept for half an hour.</summary>
public class Trials(IDeviceHost books, ILibraryHost library)
{
    private readonly ConcurrentDictionary<string, (int User, DateTime At, List<Line> Lines)> _all = new(); private readonly ConcurrentDictionary<int, bool> _busy = new();
    public bool Begin(int user) => _busy.TryAdd(user, true); public void End(int user) => _busy.TryRemove(user, out _);

    public async Task<object> LookAsync(int user, List<Found> found, CancellationToken ct)
    {
        var list = new List<Line>(); var n = 0;
        foreach (var f in found)
        {
            int? id = f.File is { Length: > 0 } name ? await books.FileAsync(name, f.Size, user, ct) : null; if (id == null && f.Isbn != null) id = await books.IsbnAsync(f.Isbn, user, ct);
            // By its title only when both say who wrote it.
            if (id == null && f.Authors is { Length: > 0 }) id = (await library.FindBookAsync(f.Title, f.Authors.Split(',')[0], f.Kind, user, ct))?.Id;
            list.Add(new(n++, f, id, null, null, null));
        }
        var here = new Dictionary<int, DeviceBook>(); foreach (var some in list.Where(l => l.Item != null).Select(l => l.Item!.Value).Distinct().Chunk(400)) foreach (var b in await books.BooksAsync(some, user, ct)) here[b.Id] = b;
        list = [.. list.Select(l => l.Item is { } id && here.TryGetValue(id, out var b) ? l with { Title = b.Title, Cover = b.Cover, Why = Newer(b, l.From) ? null : "here" } : l with { Item = null, Why = "none" })];
        foreach (var (k, v) in _all) if (DateTime.UtcNow - v.At > TimeSpan.FromMinutes(30) || v.User == user) _all.TryRemove(k, out _);
        var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8)); _all[key] = (user, DateTime.UtcNow, list);
        return new
        {
            id = key, total = list.Count, matched = list.Count(l => l.Item != null), kept = list.Count(l => l.Why == "here"), missing = list.Where(l => l.Item == null).Take(500).Select(l => new { l.From.Title, l.From.Authors }),
            lines = list.Where(l => l.Item != null).Take(1500).Select(l => new { l.N, l.Item, title = l.Title, was = l.From.Title, l.Cover, l.From.State, percent = Math.Round(l.From.Percent, 3), l.From.Rating, finished = l.From.FinishedAt, note = l.From.Note != null, bookmarks = l.From.Bookmarks.Count, kept = l.Why == "here" }),
        };
    }
    /// <summary>Read further there than here, or not opened here at all.</summary>
    private static bool Newer(DeviceBook b, Found f) => b.Place is not { } p || f.State switch
    {
        "want" => false,
        "finished" => p.State != "finished" && p.Ends.Count == 0 || f.FinishedAt is { } end && p.Ends.All(e => e.Date != end.Date) || f.Rating != null && p.Rating == null,
        "paused" or "dropped" => p.State is null or "want" or "reading",
        _ => f.Percent > p.Percent + .001 && p.State != "finished" || f.StartedAt != null && (p.State is null or "want"),
    } || f.Bookmarks.Count > 0 && f.State != "want";

    public async Task<object?> WriteAsync(int user, ImportPlugin.WriteInput input, CancellationToken ct)
    {
        if (!_all.TryGetValue(input.Id, out var t) || t.User != user) return null; var skip = (input.Skip ?? []).ToHashSet(); int places = 0, history = 0, marks = 0;
        foreach (var l in t.Lines.Where(l => l.Item != null && !skip.Contains(l.N)))
        {
            var f = l.From; var id = l.Item!.Value; var b = (await books.BooksAsync([id], user, ct)).FirstOrDefault(); if (b == null) continue;
            // The history first: a place that arrives alone would say "read today".
            if (input.History && f.State != null && (f.State != "reading" || f.StartedAt != null)) history += await books.SaveReadingsAsync(user, id, [new(f.State) { StartedAt = f.StartedAt, EndedAt = f.FinishedAt, Rating = f.Rating, Note = input.Notes ? f.Note : null }], ct);
            if (input.Places && f.State == "reading" && f.Percent > 0 && (b.Place is not { Percent: > 0 } p || f.Percent > p.Percent)) if (await books.SavePlaceAsync(user, id, new(f.Percent, false, f.At ?? DateTime.UtcNow) { Page = f.Page, Position = b.Format == "audio" && b.Duration > 0 && f.Position <= 0 ? f.Percent * b.Duration : f.Position }, "file", null, null, ct)) places++;
            if (input.Bookmarks && f.Bookmarks.Count > 0 && b.Duration > 0) marks += await books.SaveMarksAsync(user, id, [.. f.Bookmarks.Select(m => new DeviceMark($"import-{m.At:0}", m.At / b.Duration, m.When ?? DateTime.UtcNow) { Position = m.At, Note = m.Title })], "file", ct);
        }
        _all.TryRemove(input.Id, out _); return new { places, history, marks };
    }
}

/// <summary>The files of the page, read from the DLL once.</summary>
internal static class Asset
{
    private static readonly string[] Scripts = ["lang.js", "icons.js", "import.js"];
    public static readonly byte[] Script = Encoding.UTF8.GetBytes($"(() => {{\n{string.Join("\n", Scripts.Select(Read))}\n}})()\n");
    public static readonly byte[] Style = Encoding.UTF8.GetBytes(Read("import.css"));
    public static readonly string Version = Convert.ToHexStringLower(SHA256.HashData([.. Script, .. Style]))[..12];
    private static string Read(string name) { using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!; using var r = new StreamReader(s); return r.ReadToEnd(); }
    public static IResult Serve(HttpContext ctx, byte[] body, string type) { ctx.Response.Headers.CacheControl = "public, max-age=31536000, immutable"; return Results.Bytes(body, type); }
}
