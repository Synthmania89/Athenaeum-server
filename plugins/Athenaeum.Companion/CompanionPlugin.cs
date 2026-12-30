using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Athenaeum.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Athenaeum.Companion;

/// <summary>
/// Companion: somebody who read the book with you, up to your page and not a line further. The story so far, who is who, a few lines for each chapter, and answers.
/// It is off until an administrator says where the thinking is done: a computer of the house, or a service with a key of theirs and a limit for the month.
/// </summary>
public class CompanionPlugin : IPlugin
{
    // The same as guid in plugin.json.
    public static readonly Guid PluginId = Guid.Parse("7e40b9d2-5c1f-4b83-9a6e-d3f8126b0c95");
    public const string Prefix = "api/plugins/companion";
    public Guid Id => PluginId;
    public string Name => "Athenaeum Companion";
    public string Description => "Où en étions-nous ? L'histoire jusqu'à votre page, qui est qui, un mot sur chaque chapitre, et des réponses qui ne gâchent pas la fin. Éteint au départ : il pense sur un ordinateur de la maison (Ollama), ou chez un service avec votre clé et une limite par mois.";
    public Version Version => typeof(CompanionPlugin).Assembly.GetName().Version!;
    public IReadOnlyList<ClientAsset> ClientAssets => [new("css", $"{Prefix}/companion.css?v={Asset.Version}"), new("js", $"{Prefix}/companion.js?v={Asset.Version}")];
    public void ConfigureServices(IServiceCollection services) { services.AddSingleton<Purse>(); services.AddSingleton<Speaker>(); services.AddSingleton<Notes>(); services.AddSingleton<IHostedService>(s => s.GetRequiredService<Notes>()); }

    private static int Uid(HttpContext ctx) => int.TryParse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    private static bool Admin(HttpContext ctx) => ctx.User.FindFirstValue(ClaimTypes.Role) == "admin";
    private static bool May(HttpContext ctx, Mind m) => m.On && (m.Everyone || Admin(ctx));
    private static string Lang(string? l) => l != null && Notes.Languages.ContainsKey(l) ? l : "en";

    /// <param name="Key">Null: the one that is kept, as long as the address stays the same.</param>
    public record Setup(string Kind, string Url, string Model, string? Key, int Room, double In, double Out, string? Money, double Limit, int PerDay, bool Everyone);
    public record Said(string Role, string Text);
    public record AskInput(string Q, string? Quote = null, List<Said>? Before = null);

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        routes.MapGet($"/{Prefix}/companion.js", (HttpContext ctx) => Asset.Serve(ctx, Asset.Script, "text/javascript; charset=utf-8")).AllowAnonymous();
        routes.MapGet($"/{Prefix}/companion.css", (HttpContext ctx) => Asset.Serve(ctx, Asset.Style, "text/css; charset=utf-8")).AllowAnonymous();
        var api = routes.MapGroup($"/{Prefix}").RequireAuthorization();
        api.MapGet("/", (HttpContext ctx, Purse purse) => { var m = purse.Mind; return Results.Ok(new { may = May(ctx, m), on = m.On, home = m.Home, host = m.Host, agreed = purse.Agreed(Uid(ctx)) }); });
        api.MapPost("/agree", (HttpContext ctx, Purse purse) => { if (!May(ctx, purse.Mind)) return Results.Forbid(); purse.Agree(Uid(ctx)); return Results.NoContent(); });

        api.MapGet("/books/{id:int}", async (int id, string? lang, HttpContext ctx, Purse purse, Notes notes, ITextHost texts, CancellationToken ct) =>
        {
            var m = purse.Mind; if (!May(ctx, m)) return Results.Forbid(); if (await texts.TextAsync(id, Uid(ctx), ct) is not { } t) return Results.Ok(new { words = false }); lang = Lang(lang);
            var pieces = Notes.Pieces(t); var (done, now) = Notes.Here(t, pieces); var known = notes.Of(t, lang).Where(x => x.Key < done).ToList(); var todo = pieces.Take(done).Where(p => known.All(k => k.Key != p.Index)).ToList(); var job = notes.JobOf(Uid(ctx), id);
            return Results.Ok(new
            {
                words = true, t.Title, t.Percent, t.Finished, begun = done > 0 || now.Length > 400, done, total = pieces.Count, todo = todo.Count, chapter = done < pieces.Count ? pieces[done].Title : null,
                cost = m.Home ? 0 : Math.Round(todo.Where(p => p.Text.Length >= 400).Sum(p => Purse.Cost(m, Speaker.Tokens(p.Text) + 350, 450)), 4), money = m.Money,
                job = job == null ? null : new { job.Running, job.Done, job.All, job.Error },
                chapters = known.Where(k => k.Value.Summary.Length > 0).Select(k => new { n = k.Key + 1, k.Value.Title, k.Value.Summary, k.Value.At }), people = People(known),
            });
        });
        api.MapPost("/books/{id:int}/read", async (int id, string? lang, HttpContext ctx, Purse purse, Notes notes, ITextHost texts, CancellationToken ct) => { if (!May(ctx, purse.Mind) || !purse.Agreed(Uid(ctx))) return Results.Forbid(); if (await texts.TextAsync(id, Uid(ctx), ct) == null) return Results.NotFound(); notes.Begin(Uid(ctx), id, Lang(lang)); return Results.NoContent(); });
        api.MapDelete("/books/{id:int}/read", (int id, HttpContext ctx, Notes notes) => { notes.End(Uid(ctx)); return Results.NoContent(); });
        api.MapPost("/books/{id:int}/story", async Task (int id, string? lang, HttpContext ctx, Purse purse, Notes notes, ITextHost texts, IMemoryCache cache) =>
        {
            var m = purse.Mind; var user = Uid(ctx); if (!May(ctx, m) || !purse.Agreed(user)) { ctx.Response.StatusCode = 403; return; } if (await texts.TextAsync(id, user, ctx.RequestAborted) is not { } t) { ctx.Response.StatusCode = 404; return; }
            lang = Lang(lang); var (done, now) = Notes.Here(t, Notes.Pieces(t)); var key = $"companion:{user}:{t.ItemId}:{t.Version}:{lang}:{done}:{now.Length / 1200}";
            if (cache.TryGetValue(key, out string? told) && told != null) { await Tell(ctx, One(told)); return; }
            var b = new StringBuilder(); if (await Tell(ctx, notes.StoryAsync(m, t, lang, user, ctx.RequestAborted), b)) cache.Set(key, b.ToString(), new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(2) });
        });
        api.MapPost("/books/{id:int}/ask", async Task (int id, string? lang, AskInput input, HttpContext ctx, Purse purse, Notes notes, ITextHost texts) =>
        {
            var m = purse.Mind; var user = Uid(ctx); if (!May(ctx, m) || !purse.Agreed(user)) { ctx.Response.StatusCode = 403; return; } if (string.IsNullOrWhiteSpace(input.Q) || input.Q.Length > 1000 || input.Quote?.Length > 3000) { ctx.Response.StatusCode = 400; return; } if (await texts.TextAsync(id, user, ctx.RequestAborted) is not { } t) { ctx.Response.StatusCode = 404; return; }
            await Tell(ctx, notes.AnswerAsync(m, t, Lang(lang), input.Q.Trim(), input.Quote, [.. (input.Before ?? []).Where(x => x.Role is "user" or "assistant" && x.Text?.Length > 0).Select(x => (x.Role, x.Text))], user, ctx.RequestAborted));
        });

        var admin = api.MapGroup("/setup").RequireAuthorization(p => p.RequireRole("admin"));
        admin.MapGet("/", (Purse purse, Notes notes) => { var m = purse.Mind; var (books, bytes) = notes.Size(); return Results.Ok(new { m.Kind, m.Url, m.Model, key = !string.IsNullOrEmpty(m.Key), m.Room, m.In, m.Out, m.Money, m.Limit, m.PerDay, m.Everyone, m.On, m.Home, months = purse.Months, spent = purse.Spent, books, bytes }); });
        admin.MapPut("/", (Setup s, Purse purse) => Make(s, purse) is { } m ? Save(purse, m) : Results.BadRequest(new { error = "Il manque l'adresse." }));
        admin.MapPost("/models", async (Setup s, Purse purse, Speaker speaker, CancellationToken ct) => { try { return Make(s, purse) is { } m ? Results.Ok(await speaker.ModelsAsync(m, ct)) : Results.BadRequest(new { error = "Il manque l'adresse." }); } catch (MindException ex) { return Results.BadRequest(new { error = ex.Message }); } });
        admin.MapPost("/try", async Task (string? lang, HttpContext ctx, Purse purse, Notes notes) => await Tell(ctx, notes.SayAsync(purse.Mind, $"You are a friendly owl in a library. Answer in {Notes.Languages[Lang(lang)]}, in one short sentence, plain text.", [("user", "Say hello, and that you are ready to read.")], 1500, false, null, ctx.RequestAborted)));
        admin.MapDelete("/notes", (Notes notes) => { notes.Forget(); return Results.NoContent(); });
    }
    private static IResult Save(Purse purse, Mind m) { purse.Mind = m; return Results.NoContent(); }
    private static Mind? Make(Setup s, Purse purse)
    {
        if (s.Kind == "") return purse.Mind with { Kind = "" }; if (s.Kind is not ("ollama" or "openai" or "anthropic") || !Uri.TryCreate(s.Url?.Trim(), UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https") || u.UserInfo.Length > 0) return null;
        var old = purse.Mind; var url = s.Url!.Trim().TrimEnd('/'); static double Money(double v) => double.IsFinite(v) ? Math.Clamp(v, 0, 100_000) : 0;
        // A key goes to the address that it was given for, and to no other.
        var key = string.IsNullOrWhiteSpace(s.Key) ? old.Url == url ? old.Key : null : s.Key.Trim();
        return new(s.Kind, url, (s.Model ?? "").Trim()) { Key = key, Room = Math.Clamp(s.Room, 4000, 1_000_000), In = Money(s.In), Out = Money(s.Out), Money = s.Money is { Length: > 0 and <= 4 } c ? c : "$", Limit = Money(s.Limit), PerDay = Math.Clamp(s.PerDay, 0, 10_000), Everyone = s.Everyone };
    }

    private static async IAsyncEnumerable<string> One(string s) { yield return s; await Task.CompletedTask; }
    /// <summary>Line by line, as it is written: {"t": words}, then {"end": true} or {"error": why}.</summary>
    private static async Task<bool> Tell(HttpContext ctx, IAsyncEnumerable<string> words, StringBuilder? keep = null)
    {
        ctx.Response.ContentType = "application/x-ndjson; charset=utf-8"; ctx.Response.Headers.CacheControl = "no-store, no-transform"; ctx.Response.Headers["X-Accel-Buffering"] = "no";
        async Task Line(object o) { await ctx.Response.Body.WriteAsync((byte[])[.. JsonSerializer.SerializeToUtf8Bytes(o), (byte)'\n'], ctx.RequestAborted); await ctx.Response.Body.FlushAsync(ctx.RequestAborted); }
        try { var some = false; await foreach (var w in words.WithCancellation(ctx.RequestAborted)) { some = true; keep?.Append(w); await Line(new { t = w }); } if (!some) { await Line(new { error = "Aucune réponse : ce modèle a peut-être trop réfléchi. Réessayez, ou choisissez-en un autre." }); return false; } await Line(new { end = true }); return true; }
        catch (MindException ex) { await Line(new { error = ex.Message }); return false; }
        catch (OperationCanceledException) { return false; }
    }

    /// <summary>"Alice" and "Alice Liddell" are one person when nobody else is called Alice.</summary>
    private static IEnumerable<object> People(List<KeyValuePair<int, Note>> notes)
    {
        static string Plain(string s) => new([.. s.Normalize(NormalizationForm.FormD).Where(c => char.IsLetterOrDigit(c) || c == ' ').Select(char.ToLowerInvariant)]);
        static string[] Parts(string s) => [.. Plain(s).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w is not ("the" or "le" or "la" or "les" or "l" or "mr" or "mrs" or "ms" or "miss" or "dr" or "m" or "mme" or "monsieur" or "madame"))];
        var names = notes.SelectMany(n => n.Value.People).Select(p => p.Name).GroupBy(n => string.Join(' ', Parts(n))).Where(g => g.Key.Length > 0).ToDictionary(g => g.Key, g => g.GroupBy(x => x).OrderByDescending(x => x.Count()).First().Key); var into = new Dictionary<string, string>();
        foreach (var short0 in names.Keys) { var mine = short0.Split(' '); var longer = names.Keys.Where(k => k != short0 && mine.All(k.Split(' ').Contains)).ToList(); into[short0] = longer.Count == 1 ? longer[0] : short0; }
        string End(string k) { for (var i = 0; i < 4 && into[k] != k; i++) k = into[k]; return k; }
        return notes.SelectMany(n => n.Value.People.Select(p => (Key: string.Join(' ', Parts(p.Name)), n.Value.Title, N: n.Key + 1, p.Says))).Where(x => x.Key.Length > 0).GroupBy(x => End(x.Key)).Select(g => new { name = names[g.Key], times = g.Select(x => x.N).Distinct().Count(), first = g.Min(x => x.N), last = g.Max(x => x.N), says = g.OrderByDescending(x => x.N).Select(x => new { x.N, x.Title, text = x.Says }).Take(40) }).OrderByDescending(p => p.times).ThenBy(p => p.first).Take(200);
    }
}

/// <summary>The files of the page, read from the DLL once.</summary>
internal static class Asset
{
    private static readonly string[] Scripts = ["lang.js", "icons.js", "companion.js"];
    public static readonly byte[] Script = Encoding.UTF8.GetBytes($"(() => {{\n{string.Join("\n", Scripts.Select(Read))}\n}})()\n");
    public static readonly byte[] Style = Encoding.UTF8.GetBytes(Read("companion.css"));
    public static readonly string Version = Convert.ToHexStringLower(SHA256.HashData([.. Script, .. Style]))[..12];
    private static string Read(string name) { using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!; using var r = new StreamReader(s); return r.ReadToEnd(); }
    public static IResult Serve(HttpContext ctx, byte[] body, string type) { ctx.Response.Headers.CacheControl = "public, max-age=31536000, immutable"; return Results.Bytes(body, type); }
}
