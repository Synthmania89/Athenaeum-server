using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Athenaeum.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Athenaeum.Journal;

/// <summary>
/// Journal: what somebody reads, told to them alone. Their days one after the other, what they aim at, their badges, a notebook for each book, and their
/// year at the end of it. Every address here answers for the account that is signed in: there is none for the journal of somebody else.
/// </summary>
public class JournalPlugin : IPlugin
{
    // The same as ID in web/base.js, and as guid in plugin.json.
    public static readonly Guid PluginId = Guid.Parse("6f0d8a52-2f6b-4d0e-9d57-0b7c1e9a43f1");
    public const string Prefix = "api/plugins/journal";

    public Guid Id => PluginId;
    public string Name => "Athenaeum Journal";
    public string Description => "Le journal de lecture de chacun, pour lui seul : ses jours, ses statistiques, ses objectifs, ses insignes, un carnet par livre, et le bilan de son année à partager.";
    public Version Version => typeof(JournalPlugin).Assembly.GetName().Version!;

    public IReadOnlyList<PluginSetting> Settings =>
    [
        new("badges", "Des insignes à gagner", SettingType.Bool, "true", "Éteint, personne ne voit ni insigne ni niveau."),
        new("streak", "La suite de jours", SettingType.Bool, "true", "Le nombre de jours de lecture qui se suivent."),
        new("home", "Les petites cartes sur l'accueil", SettingType.Bool, "true", "Chacun choisit les siennes, ou les enlève."),
    ];

    public IReadOnlyList<ClientAsset> ClientAssets => [new("css", $"{Prefix}/journal.css?v={Asset.Version}"), new("js", $"{Prefix}/journal.js?v={Asset.Version}")];

    public void ConfigureServices(IServiceCollection services) => services.AddSingleton<Store>().AddSingleton<Told>().AddHostedService<Follow>();

    /// <summary>What is known of somebody is worked out again when they read on, and erased with their journal.</summary>
    private sealed class Follow(IJournalHost journal, Told told, Store store) : Microsoft.Extensions.Hosting.IHostedService
    {
        private void Gone(int user) { told.Forget(user); store.Erase(user); }
        public Task StartAsync(CancellationToken ct) { journal.Changed += told.Forget; journal.Erased += Gone; return Task.CompletedTask; }
        public Task StopAsync(CancellationToken ct) { journal.Changed -= told.Forget; journal.Erased -= Gone; return Task.CompletedTask; }
    }

    private static int Uid(HttpContext ctx) => int.TryParse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    public record NoteInput(int ItemId, string Text, string? Book = null, double? Percent = null, DateTime? At = null);
    public record ChallengeInput(string Month, string? Key);
    public record ShelfInput(List<string> Badges);
    public record NotInput(int ItemId, bool Not);

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        routes.MapGet($"/{Prefix}/journal.js", (HttpContext ctx) => Asset.Serve(ctx, Asset.Script, "text/javascript; charset=utf-8")).AllowAnonymous();
        routes.MapGet($"/{Prefix}/journal.css", (HttpContext ctx) => Asset.Serve(ctx, Asset.Style, "text/css; charset=utf-8")).AllowAnonymous();
        var api = routes.MapGroup($"/{Prefix}").RequireAuthorization();
        // Nobody else, and no cache on the way, keeps it.
        api.AddEndpointFilter(async (x, next) => { x.HttpContext.Response.Headers.CacheControl = "private, no-store"; return await next(x); });

        // All that the first page and the cards of the home page need.
        api.MapGet("/", async (HttpContext ctx, Told told, Store store, IPluginSettings settings, CancellationToken ct, string? zone = null) =>
        {
            var uid = Uid(ctx); var life = await told.OfAsync(uid, zone, ct); var mine = store.Of(uid); var today = life.Today; var g = mine.Goals;
            var (now, readToday, best, bestFrom, bestTo, resting) = Streaks.Of(life, g); var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)); var month = today.ToString("yyyy-MM");
            var start = today.AddDays(-371); var reading = life.Readings.Where(r => r.State == "reading" && r.Percent is > 0 and < 1 && life.Books.ContainsKey(r.ItemId)).OrderByDescending(r => r.At).Take(8).ToList();
            var badges = On(settings, "badges") ? Badges.Of(life, mine) : [];
            return new
            {
                on = life.On, today, settings = new { badges = On(settings, "badges"), streak = On(settings, "streak"), home = On(settings, "home") }, goals = g, shelf = mine.Shelf, notThese = mine.NotThese,
                streak = new { now, today = readToday, best, bestFrom, bestTo, resting, seconds = life.Days.GetValueOrDefault(today) },
                // A square for each day: the seconds, from a Monday more than a year ago.
                days = life.Days.Where(d => d.Key >= start).OrderBy(d => d.Key).Select(d => new { d = d.Key, s = d.Value }),
                week = Enumerable.Range(0, 7).Select(i => life.Days.GetValueOrDefault(monday.AddDays(i))), weekBefore = Enumerable.Range(0, 7).Sum(i => life.Days.GetValueOrDefault(monday.AddDays(i - 7))),
                year = new { finished = life.Finished.Count(d => d.Day.Year == today.Year && d.R.Kind != MediaKind.Podcast), seconds = life.Days.Where(d => d.Key.Year == today.Year).Sum(d => (long)d.Value), day = today.DayOfYear, of = DateTime.IsLeapYear(today.Year) ? 366 : 365 },
                years = life.Moments.Select(m => m.Day.Year).Concat(life.Finished.Select(d => d.Day.Year)).Distinct().OrderDescending(),
                challenges = Challenges.Of(life, mine, month), challenge = mine.Challenges.GetValueOrDefault(month), month,
                reading = reading.Select(r => { var b = life.Books[r.ItemId]; return new { r.ItemId, b.SeriesId, b.Title, b.Authors, b.Cover, b.Blurhash, kind = b.Kind.ToString().ToLowerInvariant(), r.Percent, left = Numbers.Left(life, r) }; }),
                authors = Numbers.Stats(life, today.AddDays(-365), today) is var s ? s.GetType().GetProperty("authors")!.GetValue(s) : null, genres = s.GetType().GetProperty("genres")!.GetValue(s),
                badges, speed = new { book = Numbers.PagesAnHour(life, MediaKind.Book), comic = Numbers.PagesAnHour(life, MediaKind.Comic), manga = Numbers.PagesAnHour(life, MediaKind.Manga) },
                words = life.Marks.Where(m => m.Text is { Length: > 30 and < 420 }).ToList() is { Count: > 0 } all ? all[today.DayNumber * 7 % all.Count] is var w ? new { w.Text, w.Note, w.Book, w.ItemId, w.Chapter } : null : null,
            };
        });

        api.MapGet("/stats", async (HttpContext ctx, Told told, CancellationToken ct, string? zone = null, DateOnly? from = null, DateOnly? to = null) =>
        {
            var life = await told.OfAsync(Uid(ctx), zone, ct); var last = to is { } t && t < life.Today ? t : life.Today;
            var first = from ?? life.Moments.Select(m => m.Day).Concat(life.Finished.Select(d => d.Day)).DefaultIfEmpty(last).Min(); if (first > last) first = last;
            if (last.DayNumber - first.DayNumber > 365 * 30) first = last.AddDays(-365 * 30);
            return new { stats = Numbers.Stats(life, first, last), portrait = Numbers.Portrait(life) };
        });

        api.MapGet("/year/{year:int}", async (int year, HttpContext ctx, Told told, Store store, CancellationToken ct, string? zone = null) =>
        { var uid = Uid(ctx); return Numbers.Year(await told.OfAsync(uid, zone, ct), Math.Clamp(year, 1900, 2200), store.Of(uid).Goals) is { } x ? Results.Ok(x) : Results.NotFound(); });

        // The days, the last one first: what was read, begun, finished, marked and written.
        api.MapGet("/days", async (HttpContext ctx, Told told, Store store, CancellationToken ct, string? zone = null, DateOnly? before = null, int n = 15) =>
        {
            var uid = Uid(ctx); var life = await told.OfAsync(uid, zone, ct); var notes = store.Of(uid).Notes; var last = before ?? DateOnly.MaxValue;
            DateOnly Day(DateTime t) => DateOnly.FromDateTime(life.Local(t));
            var began = life.Readings.Where(r => r.StartedAt != null).ToLookup(r => Day(r.StartedAt!.Value)); var ended = life.Finished.ToLookup(d => d.Day); var stopped = life.Readings.Where(r => r is { State: "dropped", EndedAt: not null }).ToLookup(r => Day(r.EndedAt!.Value));
            var marks = life.Marks.ToLookup(m => Day(m.At)); var written = notes.ToLookup(x => Day(x.At)); var moments = life.Moments.ToLookup(m => m.Day);
            var days = moments.Select(g => g.Key).Concat(ended.Select(g => g.Key)).Concat(marks.Select(g => g.Key)).Concat(written.Select(g => g.Key)).Concat(stopped.Select(g => g.Key)).Distinct().Where(d => d < last).OrderDescending().Take(Math.Clamp(n, 1, 60)).ToList();
            return days.Select(d => new
            {
                day = d, seconds = life.Days.GetValueOrDefault(d),
                books = moments[d].Select(m => m.S.ItemId).Concat(ended[d].Select(x => x.R.ItemId)).Concat(stopped[d].Select(r => r.ItemId)).Concat(marks[d].Select(m => m.ItemId)).Concat(written[d].Select(w => w.ItemId)).Distinct().Select(id =>
                {
                    var mine = moments[d].Where(m => m.S.ItemId == id).ToList(); var b = life.Books.GetValueOrDefault(id);
                    return new { itemId = id, here = b != null, title = Numbers.Title(life, id) is { Length: > 0 } t ? t : marks[d].FirstOrDefault(m => m.ItemId == id)?.Book ?? written[d].FirstOrDefault(w => w.ItemId == id)?.Book ?? "", maker = b?.Authors, cover = b?.Cover, blurhash = b?.Blurhash, kind = b?.Kind.ToString().ToLowerInvariant(),
                        seconds = mine.Sum(m => m.S.Seconds), from = mine.Count > 0 ? mine.Min(m => m.S.From) : (double?)null, to = mine.Count > 0 ? mine.Max(m => m.S.To) : (double?)null,
                        began = began[d].Any(r => r.ItemId == id), finished = ended[d].Any(x => x.R.ItemId == id), dropped = stopped[d].Any(r => r.ItemId == id), rating = ended[d].FirstOrDefault(x => x.R.ItemId == id).R?.Rating,
                        marks = marks[d].Where(m => m.ItemId == id && m.Text != null).Take(3).Select(m => new { m.Text, m.Color }), marked = marks[d].Count(m => m.ItemId == id), notes = written[d].Where(w => w.ItemId == id).Select(w => w.Text) };
                }).OrderByDescending(x => x.finished).ThenByDescending(x => x.seconds),
            });
        });

        // One book: how it went, sitting after sitting, and what was written about it.
        api.MapGet("/book/{id:int}", async (int id, HttpContext ctx, Told told, Store store, CancellationToken ct, string? zone = null) =>
        {
            var uid = Uid(ctx); var life = await told.OfAsync(uid, zone, ct); var last = life.Readings.LastOrDefault(r => r.ItemId == id);
            var mine = life.Moments.Where(m => m.S.ItemId == id && (last == null || m.S.ReadingId == last.Id)).ToList(); var forward = mine.Where(m => m.S.To > m.S.From && m.S.Seconds > 30).ToList(); var b = life.Books.GetValueOrDefault(id);
            double seconds = forward.Sum(m => m.S.Seconds), part = forward.Sum(m => m.S.To - m.S.From);
            return new
            {
                days = mine.GroupBy(m => m.Day).Select(g => new { day = g.Key, seconds = g.Sum(m => m.S.Seconds), to = g.Max(m => m.S.To) }), seconds = mine.Sum(m => m.S.Seconds), sittings = mine.Count,
                // Percent of the book in an hour, and pages when it has some.
                pace = seconds > 300 && part > .005 ? new { percent = Math.Round(part / seconds * 3600 * 100, 1), pages = b is { Pages: > 0, Duration: 0 } ? Math.Round(part * b.Pages / seconds * 3600) : (double?)null } : null,
                left = last is { State: "reading" } ? Numbers.Left(life, last) : null, notes = store.Of(uid).Notes.Where(n => n.ItemId == id).OrderBy(n => n.At),
            };
        });

        api.MapPost("/notes", (NoteInput input, HttpContext ctx, Store store) =>
        {
            var text = input.Text.Trim(); if (text.Length is 0 or > 20_000) return Results.BadRequest(new { error = "Une note doit contenir de 1 à 20 000 caractères." });
            var at = input.At is { } t && t < DateTime.UtcNow && t.Year > 1900 ? DateTime.SpecifyKind(t.ToUniversalTime(), DateTimeKind.Utc) : DateTime.UtcNow;
            var note = new Entry(Guid.NewGuid().ToString("n")[..12], input.ItemId, (input.Book ?? "")[..Math.Min(input.Book?.Length ?? 0, 300)], at, text, input.Percent is { } p ? Math.Clamp(p, 0, 1) : null);
            if (store.Of(Uid(ctx)).Notes.Count >= 5000) return Results.BadRequest(new { error = "Le carnet est plein." });
            store.Change(Uid(ctx), m => m with { Notes = [.. m.Notes, note] });
            return Results.Ok(note);
        });
        api.MapPut("/notes/{id}", (string id, NoteInput input, HttpContext ctx, Store store) =>
        {
            var text = input.Text.Trim(); if (text.Length is 0 or > 20_000) return Results.BadRequest(new { error = "Une note doit contenir de 1 à 20 000 caractères." });
            if (store.Of(Uid(ctx)).Notes.All(n => n.Id != id)) return Results.NotFound();
            store.Change(Uid(ctx), m => m with { Notes = [.. m.Notes.Select(n => n.Id == id ? n with { Text = text, Edited = DateTime.UtcNow } : n)] });
            return Results.NoContent();
        });
        api.MapDelete("/notes/{id}", (string id, HttpContext ctx, Store store) => { store.Change(Uid(ctx), m => m with { Notes = [.. m.Notes.Where(n => n.Id != id)] }); return Results.NoContent(); });

        api.MapPut("/goals", (Goals input, HttpContext ctx, Store store) =>
        {
            var g = input with { Books = Math.Clamp(input.Books, 0, 2000), Hours = Math.Clamp(input.Hours, 0, 8000), Minutes = Math.Clamp(input.Minutes, 1, 240) };
            return store.Change(Uid(ctx), m => m with { Goals = g }).Goals;
        });
        api.MapPut("/challenge", (ChallengeInput input, HttpContext ctx, Store store) =>
        {
            if (!DateOnly.TryParseExact(input.Month + "-01", "yyyy-MM-dd", out _) || input.Key is { Length: > 20 }) return Results.BadRequest();
            store.Change(Uid(ctx), m => { var c = m.Challenges.ToDictionary(); if (input.Key == null) c.Remove(input.Month); else c[input.Month] = input.Key; return m with { Challenges = c }; });
            return Results.NoContent();
        });
        api.MapPut("/shelf", (ShelfInput input, HttpContext ctx, Store store) => { store.Change(Uid(ctx), m => m with { Shelf = [.. input.Badges.Where(b => b.Length < 20).Distinct().Take(3)] }); return Results.NoContent(); });
        api.MapPut("/not", (NotInput input, HttpContext ctx, Store store) => { store.Change(Uid(ctx), m => m with { NotThese = input.Not ? [.. m.NotThese.Append(input.ItemId).Distinct().TakeLast(2000)] : [.. m.NotThese.Where(x => x != input.ItemId)] }); return Results.NoContent(); });
    }

    private static bool On(IPluginSettings s, string key) => s.Get(PluginId, key) != "false";
}

/// <summary>The files for the browser, inside the DLL: one script and one style, with a name that changes when they do.</summary>
internal static class Asset
{
    private static readonly string[] Scripts = ["lang.js", "icons.js", "base.js", "share.js", "year.js", "cards.js", "pick.js", "page.js", "book.js", "journal.js"];
    public static readonly byte[] Script = Encoding.UTF8.GetBytes($"(() => {{\n{string.Join("\n", Scripts.Select(Read))}\n}})()\n");
    public static readonly byte[] Style = Encoding.UTF8.GetBytes(Read("journal.css"));
    public static readonly string Version = Convert.ToHexStringLower(SHA256.HashData([.. Script, .. Style]))[..12];
    private static string Read(string name) { using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!; using var r = new StreamReader(s); return r.ReadToEnd(); }
    public static IResult Serve(HttpContext ctx, byte[] body, string type) { ctx.Response.Headers.CacheControl = "public, max-age=31536000, immutable"; return Results.Bytes(body, type); }
}
