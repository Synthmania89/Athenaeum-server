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

namespace Athenaeum.Enhanced;

/// <summary>
/// Athenaeum Enhanced: badges, shortcuts, bookmarks and more for books, comics, audiobooks and podcasts.
/// The browser part (enhanced.js) draws the badges, shortcuts, panel and page additions through window.Athenaeum;
/// this class serves it and keeps the data that belongs on the server (bookmarks, reviews).
/// </summary>
public class EnhancedPlugin : IPlugin
{
    public static readonly Guid PluginId = Guid.Parse("6f1d3c2a-8b47-4e5d-9a1c-2e7f4b8d0a91");
    private const string Prefix = "/api/plugins/enhanced";

    public Guid Id => PluginId;
    public string Name => "Athenaeum Enhanced";
    public string Description => "Qui est là et ce que chacun lit ou écoute, une cloche pour les nouveautés des séries suivies. 95 thèmes de plus (doux, clairs, sombres, vifs, de plusieurs couleurs), pastilles sur les affiches (format, genres, langue, note, nouveauté), raccourcis clavier, bouton Au hasard, contenu masqué, signets, avis, minuterie de sommeil et liens externes.";
    public Version Version => typeof(EnhancedPlugin).Assembly.GetName().Version!;

    // Defaults for everyone; each user changes them in their own Enhanced panel.
    public IReadOnlyList<PluginSetting> Settings =>
    [
        new("themes.pastel", "Thèmes doux, clairs et sombres (28)", SettingType.Bool, "true"),
        new("themes.light", "Thèmes clairs (12)", SettingType.Bool, "true"),
        new("themes.dark", "Thèmes sombres (12)", SettingType.Bool, "true"),
        new("themes.vivid", "Thèmes vifs (15)", SettingType.Bool, "true"),
        new("themes.mixed", "Thèmes de plusieurs couleurs (28)", SettingType.Bool, "true"),
        new("tags.look", "Verre des pastilles", SettingType.Select, "glass", null, ["glass", "crystal", "enamel", "quiet"]),
        new("tags.size", "Taille des pastilles (%)", SettingType.Number, "100"),
        new("tags.glint", "Reflet quand on pointe une affiche", SettingType.Bool, "true"),
        new("tags.format", "Pastille de format (EPUB, CBZ, M4B…)", SettingType.Bool, "true"),
        new("tags.formatLook", "Le format : en lettres, ou en un trait de couleur", SettingType.Select, "text", null, ["text", "line"]),
        new("tags.genre", "Icônes de genres", SettingType.Bool, "true"),
        new("tags.language", "Pastille de langue", SettingType.Bool, "true"),
        new("tags.rating", "Note", SettingType.Bool, "true"),
        new("tags.age", "Classification d'âge", SettingType.Bool, "true"),
        new("tags.status", "Statut de la série (terminée, en cours)", SettingType.Bool, "false"),
        new("tags.count", "Nombre de tomes non lus", SettingType.Bool, "true"),
        new("tags.new", "Pastille « Nouveau »", SettingType.Bool, "true"),
        new("tags.newDays", "« Nouveau » pendant (jours)", SettingType.Number, "14"),
        new("here.enabled", "Personnes connectées dans le menu du haut", SettingType.Bool, "true"),
        new("here.who", "Qui voit les personnes connectées", SettingType.Select, "everyone", null, ["everyone", "admins"]),
        new("here.adult", "18+ : toujours « lecture personnelle », même pour ceux qui y ont droit", SettingType.Bool, "false"),
        new("bell.button", "Cloche des nouveautés dans le menu du haut", SettingType.Bool, "true"),
        new("random.button", "Bouton Au hasard dans le menu du haut", SettingType.Bool, "true"),
        new("details.fileInfo", "Infos de fichier et temps de lecture sur les pages", SettingType.Bool, "true"),
        new("details.endTime", "Heure de fin d'écoute", SettingType.Bool, "true"),
        new("details.links", "Liens de recherche (Goodreads, Babelio, Bédéthèque…)", SettingType.Bool, "true"),
        new("details.elsewhere", "« Où le trouver » (librairies, bibliothèques)", SettingType.Bool, "true"),
        new("details.region", "Région pour « Où le trouver »", SettingType.Select, "CA", null, ["CA", "FR", "BE", "CH", "US", "UK"]),
        new("reviews.enabled", "Avis des utilisateurs du serveur", SettingType.Bool, "true"),
        new("links.custom", "Liens personnalisés", SettingType.TextArea, "",
            "Un par ligne : Nom|https://exemple/recherche?q={title}. Variables : {title} {author} {isbn} {asin} {year} {series}."),
        new("links.customAdminOnly", "Liens personnalisés visibles des administrateurs seulement", SettingType.Bool, "true"),
        new("words.enabled", "Dictionnaire quand on choisit un mot dans un livre", SettingType.Bool, "true"),
        new("words.online", "Chercher aussi dans le Wiktionnaire (libre, en ligne)", SettingType.Bool, "true", "Le serveur pose la question : le dictionnaire ne sait pas qui lit."),
        new("translate.enabled", "Traduire un passage", SettingType.Bool, "true"),
        new("translate.engine", "Traducteur", SettingType.Select, "mymemory", "MyMemory est gratuit et sans compte, avec une limite par jour. LibreTranslate peut tourner chez vous. DeepL demande une clé.", ["mymemory", "libre", "deepl", "off"]),
        new("translate.url", "Adresse de LibreTranslate", SettingType.Text, "", "Par exemple http://192.0.2.10:5000"),
        new("translate.key", "Clé de DeepL ou de LibreTranslate", SettingType.Password, ""),
        new("shortcuts.enabled", "Raccourcis clavier activés par défaut", SettingType.Bool, "true"),
        new("playback.autoPause", "Pause quand l'onglet est caché (par défaut)", SettingType.Bool, "false"),
    ];

    public IReadOnlyList<ClientAsset> ClientAssets =>
    [
        new("css", $"api/plugins/enhanced/enhanced.css?v={Asset.Version}"),
        new("js", $"api/plugins/enhanced/enhanced.js?v={Asset.Version}"),
    ];

    public void ConfigureServices(IServiceCollection services) => services.AddSingleton<EnhancedStore>().AddSingleton<Here>().AddSingleton<Follows>().AddHostedService<FollowNews>().AddSingleton<Words>().AddSingleton<IThemeSource, EnhancedThemes>().AddSingleton<ILogoSource, EnhancedLogos>().AddSingleton<ILogoSource, EnhancedMascots>();

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        // The browser files, served from the DLL; the version in the URL changes with them.
        routes.MapGet($"{Prefix}/enhanced.js", (HttpContext ctx) => Asset.Serve(ctx, Asset.Script, "text/javascript; charset=utf-8")).AllowAnonymous();
        routes.MapGet($"{Prefix}/enhanced.css", (HttpContext ctx) => Asset.Serve(ctx, Asset.Style, "text/css; charset=utf-8")).AllowAnonymous();

        var api = routes.MapGroup(Prefix).RequireAuthorization();

        // Admin defaults, merged with each user's own choices in the browser.
        // The mascots, for the sign-in page too.
        routes.MapGet($"{Prefix}/logos/{{id}}.webp", (string id, HttpContext ctx) => EnhancedMascots.Picture(id) is { } picture ? Asset.Serve(ctx, picture, "image/webp") : Results.NotFound()).AllowAnonymous();
        api.MapGet("/config", (IPluginSettings settings) =>
        {
            var saved = settings.All(PluginId);
            return Results.Ok(Settings.Where(s => s.Type != SettingType.Password && s.Key != "translate.url").ToDictionary(s => s.Key, s => saved.TryGetValue(s.Key, out var v) ? v : s.Default ?? ""));
        });

        // ------------------------------------------------------------ who is here: each page says so, and is told who else is
        api.MapPost("/here", async (HereInput input, HttpContext ctx, Here here, CancellationToken ct) =>
        {
            if (!here.On) return Results.Ok(new { on = false, count = 0, people = Array.Empty<object>() });
            await here.HearAsync(Uid(ctx), ctx.User.Identity?.Name ?? "?", ctx.Request.Headers.UserAgent, input, ct);
            return input.Leaving ? Results.NoContent() : Results.Ok(await here.TellAsync(Uid(ctx), ctx.User.IsInRole("admin"), ct));
        });
        api.MapGet("/here", async (HttpContext ctx, Here here, CancellationToken ct) => Results.Ok(await here.TellAsync(Uid(ctx), ctx.User.IsInRole("admin"), ct)));
        api.MapPut("/here/show", async (HereShow input, HttpContext ctx, Here here) => await here.ShowAsync(Uid(ctx), input.Show) ? Results.NoContent() : Results.BadRequest());

        // ------------------------------------------------------------ the bell: what is new in what a person follows
        api.MapGet("/bell", async (HttpContext ctx, Follows follows, CancellationToken ct) => Results.Ok(await follows.TellAsync(Uid(ctx), ct)));
        api.MapPost("/bell/seen", async (HttpContext ctx, Follows follows) => { await follows.SeenAsync(Uid(ctx)); return Results.NoContent(); });
        api.MapPut("/follow/{series:int}", async (int series, FollowInput input, HttpContext ctx, Follows follows, CancellationToken ct) => await follows.SetAsync(Uid(ctx), series, input.On, ct) ? Results.NoContent() : Results.NotFound());

        // ------------------------------------------------------------ words: what they mean, in another language, and those a person keeps
        api.MapGet("/define", async (string word, HttpContext ctx, Words words, CancellationToken ct, string ui = "en", string? name = null) =>
        {
            if (word.Length > 80) return Results.Ok(Array.Empty<Entry>());
            var all = words.InOwn(word);
            try { if (await words.DefineAsync(word, ui, name, ct) is { } e) all.Add(e); } catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested) { /* the dictionary is away */ }
            return Results.Ok(all);
        });
        api.MapPost("/translate", async (TranslateInput input, HttpContext ctx, Words words, IPluginSettings settings, CancellationToken ct) =>
        {
            if (settings.Get(PluginId, "translate.enabled") == "false") return Results.NotFound();
            var (text, error) = await words.TranslateAsync(input, ct);
            return text == null ? Results.BadRequest(new { error }) : Results.Ok(new { text, engine = words.Engine switch { "deepl" => "DeepL", "libre" => "LibreTranslate", _ => "MyMemory" } });
        });
        api.MapGet("/words", async (HttpContext ctx, EnhancedStore store) => Results.Ok((await store.Words(Uid(ctx))).OrderByDescending(w => w.At)));
        api.MapGet("/words/export", async (HttpContext ctx, EnhancedStore store) => Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(string.Concat((await store.Words(Uid(ctx))).OrderBy(w => w.Word).Select(w => string.Join('\t', new[] { w.Word, w.Meaning, w.Sentence, w.Book }.Select(x => (x ?? "").Replace('\t', ' ').ReplaceLineEndings(" "))) + "\r\n")))).ToArray(), "text/tab-separated-values; charset=utf-8", "words.tsv"));
        api.MapPost("/words", async (WordInput input, HttpContext ctx, EnhancedStore store) => string.IsNullOrWhiteSpace(input.Word) || input.Word.Length > 80 ? Results.BadRequest(new { error = "Quel mot ?" }) : await store.KeepWord(Uid(ctx), input) is { } w ? Results.Ok(w) : Results.BadRequest(new { error = "Il y a trop de mots." }));
        api.MapPut("/words/{id}", async (string id, KnownInput input, HttpContext ctx, EnhancedStore store) => await store.KnowWord(Uid(ctx), id, input.Known) is { } w ? Results.Ok(w) : Results.NotFound());
        api.MapDelete("/words/{id}", async (string id, HttpContext ctx, EnhancedStore store) => await store.DropWord(Uid(ctx), id) ? Results.NoContent() : Results.NotFound());
        // Dictionaries of one's own: an administrator brings them, everybody uses them.
        api.MapGet("/dictionaries", (HttpContext ctx, Words words) => ctx.User.IsInRole("admin") ? Results.Ok(words.Dictionaries()) : Results.Forbid());
        api.MapPost("/dictionaries", async (HttpContext ctx, Words words, CancellationToken ct) =>
        {
            if (!ctx.User.IsInRole("admin")) return Results.Forbid();
            if (ctx.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size) size.MaxRequestBodySize = 600L << 20;
            var form = await ctx.Request.ReadFormAsync(new Microsoft.AspNetCore.Http.Features.FormOptions { MultipartBodyLengthLimit = 600L << 20 }, ct); var file = form.Files.FirstOrDefault(); if (file == null) return Results.BadRequest(new { error = "Aucun fichier." });
            await using var data = file.OpenReadStream();
            return await words.AddAsync(file.FileName, data, ct) is { } error ? Results.BadRequest(new { error }) : Results.Ok(words.Dictionaries());
        });
        api.MapDelete("/dictionaries/{id}", (string id, HttpContext ctx, Words words) => !ctx.User.IsInRole("admin") ? Results.Forbid() : words.Remove(id) ? Results.NoContent() : Results.NotFound());

        // ------------------------------------------------------------ bookmarks from before server 4.1, which keeps them now: read once, then erased
        api.MapGet("/bookmarks", async (HttpContext ctx, EnhancedStore store) => Results.Ok(await store.Bookmarks(Uid(ctx))));
        api.MapPost("/bookmarks", async (BookmarkInput input, HttpContext ctx, EnhancedStore store) =>
        {
            if (input.ItemId <= 0 || input.Type is not ("audio" or "page" or "epub")) return Results.BadRequest(new { error = "Signet invalide." });
            if (input.Cfi is { Length: > 2000 } || input.Kind is { Length: > 40 }) return Results.BadRequest(new { error = "Signet invalide." });
            return await store.AddBookmark(Uid(ctx), input) is { } made ? Results.Ok(made) : Results.BadRequest(new { error = "Signet invalide." });
        });
        api.MapPut("/bookmarks/{id}", async (string id, LabelInput input, HttpContext ctx, EnhancedStore store) =>
            await store.RenameBookmark(Uid(ctx), id, input.Label) ? Results.NoContent() : Results.NotFound());
        api.MapDelete("/bookmarks/{id}", async (string id, HttpContext ctx, EnhancedStore store) =>
            await store.DeleteBookmark(Uid(ctx), id) ? Results.NoContent() : Results.NotFound());

        // ------------------------------------------------------------ reviews (shared by the server's users)
        api.MapGet("/reviews/{seriesId:int}", async (int seriesId, HttpContext ctx, EnhancedStore store, IShelfHost shelf, CancellationToken ct) =>
        {
            if (!await Opens(shelf, seriesId, ctx, ct)) return Results.NotFound();
            var all = await store.Reviews(seriesId);
            var uid = Uid(ctx);
            return Results.Ok(new
            {
                mine = all.FirstOrDefault(r => r.UserId == uid),
                others = all.Where(r => r.UserId != uid).OrderByDescending(r => r.UpdatedAt),
                average = all.Count > 0 ? Math.Round(all.Average(r => r.Stars), 1) : (double?)null,
                count = all.Count,
                parts = ReviewParts.Select(p => (p, of: all.Where(r => r.Parts?.ContainsKey(p) == true).Select(r => r.Parts![p]).ToList())).Where(x => x.of.Count > 0).ToDictionary(x => x.p, x => Math.Round(x.of.Average(), 1)),
            });
        });
        api.MapPut("/reviews/{seriesId:int}", async (int seriesId, ReviewInput input, HttpContext ctx, EnhancedStore store, IPluginSettings settings, IShelfHost shelf, CancellationToken ct) =>
        {
            if (!await Opens(shelf, seriesId, ctx, ct)) return Results.NotFound();
            if (settings.Get(PluginId, "reviews.enabled") == "false") return Results.NotFound();
            if (input.Stars is < 0.5 or > 5) return Results.BadRequest(new { error = "Note de 0,5 à 5 étoiles." });
            var text = (input.Text ?? "").Trim();
            if (text.Length > 2000) text = text[..2000];
            var parts = input.Parts?.Where(p => ReviewParts.Contains(p.Key) && p.Value is >= .5 and <= 5).ToDictionary(p => p.Key, p => Math.Round(p.Value * 2) / 2);
            await store.SaveReview(seriesId, new Review(Uid(ctx), ctx.User.FindFirstValue(ClaimTypes.Name) ?? "?", Math.Round(input.Stars * 2) / 2, text, DateTime.UtcNow, parts is { Count: > 0 } ? parts : null, input.Tells && text.Length > 0));
            return Results.NoContent();
        });
        api.MapDelete("/reviews/{seriesId:int}", async (int seriesId, HttpContext ctx, EnhancedStore store) =>
        {
            await store.DeleteReview(seriesId, Uid(ctx));
            return Results.NoContent();
        });
        // An administrator can remove anyone's review.
        api.MapDelete("/reviews/{seriesId:int}/{userId:int}", async (int seriesId, int userId, HttpContext ctx, EnhancedStore store) =>
        {
            if (!ctx.User.IsInRole("admin")) return Results.Forbid();
            await store.DeleteReview(seriesId, userId);
            return Results.NoContent();
        });
    }

    private static readonly string[] ReviewParts = ["story", "people", "writing", "world", "art", "voice"];

    /// <summary>What is said of a series is for those who may open it.</summary>
    private static async Task<bool> Opens(IShelfHost shelf, int series, HttpContext ctx, CancellationToken ct) => (await shelf.SeriesAsync([series], Uid(ctx), 0, ct)).Count > 0;

    private static int Uid(HttpContext ctx) => int.TryParse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
}

public record BookmarkInput(int ItemId, int SeriesId, string Type, double? Time, int? Page, string? Cfi, double? Percent, string? Label, string? Title, string? SeriesName, string? Kind);
public record LabelInput(string? Label);
public record ReviewInput(double Stars, string? Text, Dictionary<string, double>? Parts = null, bool Tells = false);
public record Bookmark(string Id, int ItemId, int SeriesId, string Type, double? Time, int? Page, string? Cfi, double? Percent, string? Label,
    string? Title, string? SeriesName, string? Kind, DateTime CreatedAt);
/// <summary>Parts: stars for the story, its people, the writing… of whoever wanted to say more. Tells: the words give away the story, and are covered until somebody asks.</summary>
public record Review(int UserId, string UserName, double Stars, string Text, DateTime UpdatedAt, Dictionary<string, double>? Parts = null, bool Tells = false);

/// <summary>JSON files in the plugin's own folder (data\plugin-data\&lt;id&gt;), written atomically.</summary>
public class EnhancedStore(IPluginStorage storage)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly SemaphoreSlim _lock = new(1, 1);
    private string Dir => storage.Folder(EnhancedPlugin.PluginId);

    private async Task<T> Read<T>(string file) where T : new()
    {
        var path = Path.Combine(Dir, file);
        if (!File.Exists(path)) return new T();
        try { await using var s = File.OpenRead(path); return await JsonSerializer.DeserializeAsync<T>(s, Json) ?? new T(); }
        catch (JsonException) { return new T(); }
    }

    private async Task Write<T>(string file, T value)
    {
        var path = Path.Combine(Dir, file);
        var tmp = path + ".tmp";
        await File.WriteAllTextAsync(tmp, JsonSerializer.Serialize(value, Json), new UTF8Encoding(false));
        File.Move(tmp, path, true);
    }

    private async Task<T> Locked<T>(Func<Task<T>> work)
    {
        await _lock.WaitAsync();
        try { return await work(); } finally { _lock.Release(); }
    }

    // ------------------------------------------------------------ words

    private static string WordFile(int uid) => $"words-{uid}.json";
    public Task<List<KeptWord>> Words(int uid) => Locked(() => Read<List<KeptWord>>(WordFile(uid)));
    private static string? Cut(string? s, int most) => s?.Trim() is { Length: > 0 } t ? t.Length > most ? t[..most] : t : null;
    public Task<KeptWord?> KeepWord(int uid, WordInput x) => Locked(async () =>
    {
        var all = await Read<List<KeptWord>>(WordFile(uid)); var word = x.Word.Trim();
        if (all.FirstOrDefault(w => w.Word.Equals(word, StringComparison.OrdinalIgnoreCase)) is { } had) return had;
        if (all.Count >= 5000) return null;
        var made = new KeptWord(Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(5)), word, Cut(x.Language, 10), Cut(x.Sentence, 600), Cut(x.Meaning, 1000), x.ItemId, Cut(x.Book, 200), DateTime.UtcNow);
        all.Add(made); await Write(WordFile(uid), all); return made;
    });
    private static readonly int[] Again = [0, 1, 3, 7, 21, 60];
    public Task<KeptWord?> KnowWord(int uid, string id, bool known) => Locked(async () =>
    {
        var all = await Read<List<KeptWord>>(WordFile(uid)); var i = all.FindIndex(w => w.Id == id); if (i < 0) return null;
        var box = known ? Math.Min(5, all[i].Box + 1) : 0;
        all[i] = all[i] with { Box = box, Due = DateTime.UtcNow.AddDays(Again[box]) }; await Write(WordFile(uid), all); return (KeptWord?)all[i];
    });
    public Task<bool> DropWord(int uid, string id) => Locked(async () => { var all = await Read<List<KeptWord>>(WordFile(uid)); if (all.RemoveAll(w => w.Id == id) == 0) return false; await Write(WordFile(uid), all); return true; });

    private static string BookmarkFile(int uid) => $"bookmarks-{uid}.json";

    public Task<List<Bookmark>> Bookmarks(int uid) => Locked(() => Read<List<Bookmark>>(BookmarkFile(uid)));

    public Task<Bookmark?> AddBookmark(int uid, BookmarkInput b) => Locked<Bookmark?>(async () =>
    {
        var list = await Read<List<Bookmark>>(BookmarkFile(uid));
        if (list.Count >= 10_000) return null;
        var item = new Bookmark(Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6)), b.ItemId, b.SeriesId, b.Type, b.Time, b.Page, b.Cfi, b.Percent,
            Trim(b.Label, 120), Trim(b.Title, 200), Trim(b.SeriesName, 200), b.Kind, DateTime.UtcNow);
        list.Add(item);
        await Write(BookmarkFile(uid), list);
        return item;
    });

    public Task<bool> RenameBookmark(int uid, string id, string? label) => Locked(async () =>
    {
        var list = await Read<List<Bookmark>>(BookmarkFile(uid));
        var i = list.FindIndex(b => b.Id == id);
        if (i < 0) return false;
        list[i] = list[i] with { Label = Trim(label, 120) };
        await Write(BookmarkFile(uid), list);
        return true;
    });

    public Task<bool> DeleteBookmark(int uid, string id) => Locked(async () =>
    {
        var list = await Read<List<Bookmark>>(BookmarkFile(uid));
        if (list.RemoveAll(b => b.Id == id) == 0) return false;
        await Write(BookmarkFile(uid), list);
        return true;
    });

    public Task<List<Review>> Reviews(int seriesId) => Locked(async () =>
        (await Read<Dictionary<int, List<Review>>>("reviews.json")).GetValueOrDefault(seriesId) ?? []);

    public Task<bool> SaveReview(int seriesId, Review r) => Locked(async () =>
    {
        var all = await Read<Dictionary<int, List<Review>>>("reviews.json");
        var list = all.GetValueOrDefault(seriesId) ?? [];
        list.RemoveAll(x => x.UserId == r.UserId);
        list.Add(r);
        all[seriesId] = list;
        await Write("reviews.json", all);
        return true;
    });

    public Task<bool> DeleteReview(int seriesId, int uid) => Locked(async () =>
    {
        var all = await Read<Dictionary<int, List<Review>>>("reviews.json");
        if (all.TryGetValue(seriesId, out var list) && list.RemoveAll(x => x.UserId == uid) > 0)
        {
            if (list.Count == 0) all.Remove(seriesId);
            await Write("reviews.json", all);
        }
        return true;
    });

    public Task<List<(int User, FollowList List)>> AllFollows() => Locked(async () =>
    {
        var all = new List<(int, FollowList)>();
        foreach (var f in Directory.EnumerateFiles(Dir, "follows-*.json")) if (int.TryParse(Path.GetFileNameWithoutExtension(f)[8..], out var id)) all.Add((id, await Read<FollowList>(Path.GetFileName(f))));
        return all;
    });
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(int, int), DateTime> _told = new();
    /// <summary>True once for each arrival.</summary>
    public bool Told(int user, int series, DateTime last) { if (_told.TryGetValue((user, series), out var d) && d >= last) return false; _told[(user, series)] = last; return true; }
    public Task<FollowList> Follows(int uid) => Locked(() => Read<FollowList>($"follows-{uid}.json"));
    public Task<FollowList> ChangeFollows(int uid, Func<FollowList, FollowList> change) => Locked(async () =>
    {
        var old = await Read<FollowList>($"follows-{uid}.json"); var now = change(old);
        if (now != old) await Write($"follows-{uid}.json", now);
        return now;
    });

    // Only those who chose something else than "all".
    public Task<Dictionary<int, string>> HereShows() => Locked(() => Read<Dictionary<int, string>>("here.json"));
    public Task<bool> SaveHereShows(Dictionary<int, string> shows) => Locked(async () => { await Write("here.json", shows); return true; });

    private static string? Trim(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().Length > max ? s.Trim()[..max] : s.Trim();
}

/// <summary>The embedded browser files: icons.js, lang.js and enhanced.js as one script, enhanced.css.</summary>
internal static class Asset
{
    public static readonly byte[] Script = Encoding.UTF8.GetBytes("(() => {\n" + Text("icons.js") + "\n" + Text("lang.js") + "\n" + Text("pop.js") + "\n" + Text("here.js") + "\n" + Text("bell.js") + "\n" + Text("words.js") + "\n" + Text("enhanced.js") + "\n})()\n");
    public static readonly byte[] Style = Encoding.UTF8.GetBytes(Text("enhanced.css"));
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
