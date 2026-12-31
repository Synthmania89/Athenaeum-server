using System.Text.Json;
using Athenaeum.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace Athenaeum.Atlas;

/// <summary>A file that was taken out of a folder "Maps" or "Arts", and where it waits.</summary>
public sealed record Moved(string From, string Now);
/// <summary>What somebody took away: a world, one of its sheets, or a picture. <paramref name="Kind"/>: "world", "sheet" or "art".</summary>
public sealed record Gone(string Id, string Kind, string Name, string? Where, DateTime At, int By, string Who, long Size)
{
    /// <summary>What it is called in other languages.</summary>
    public Names? Names { get; init; }
    /// <summary>For a sheet: the name of the world it is from.</summary>
    public string? Of { get; init; }
    public Names? OfNames { get; init; }
    public List<Moved> Files { get; init; } = [];
    /// <summary>The world that it was, or the one that the sheet is from.</summary>
    public string? World { get; init; }
    public bool Personal { get; init; }
    /// <summary>Its sheets are the pictures of the folder: without them, nothing can come back.</summary>
    public bool Pictures { get; init; }
    public Sheet? Sheet { get; init; }
    public int Place { get; init; }
    /// <summary>The picture that shows it, in its own folder here.</summary>
    public string? Look { get; init; }
    /// <summary>A file that somebody put there, and that was left there: the Atlas does not open it as long as the world is here.</summary>
    public string? Left { get; init; }
}

/// <summary>
/// What is taken away from the Atlas is not lost at once: for thirty days it can be put back where it was. The files wait beside their folder, in one that nothing
/// looks at, on the same disk: a large picture is not copied anywhere, and nothing is ever half gone.
/// </summary>
public sealed class Bin(IPluginStorage storage, ILogger<Bin> log)
{
    public const int Days = 30;
    private const string Aside = ".removed";
    private readonly Lock _lock = new(); private Dictionary<string, Gone>? _all;
    private string Root { get { var d = Path.Combine(storage.Folder(AtlasPlugin.PluginId), "bin"); Directory.CreateDirectory(d); return d; } }
    private string List => Path.Combine(Root, "bin.json");
    /// <summary>Its own folder: a world with its pictures, or the picture of a sheet.</summary>
    public string Folder(string id) => Store.Good(id) ? Path.Combine(Root, id) : throw new ArgumentException("id");

    private Dictionary<string, Gone> Load()
    {
        if (_all != null) return _all;
        try { return _all = File.Exists(List) ? (JsonSerializer.Deserialize<List<Gone>>(File.ReadAllText(List), Store.Json) ?? []).ToDictionary(g => g.Id) : []; }
        catch (JsonException) { log.LogWarning("The bin of the Atlas could not be read: it starts again. The files are still in the folders {Name}", Aside); return _all = []; }
    }
    private void Write() { File.WriteAllText(List + ".new", JsonSerializer.Serialize(Load().Values, Store.Json)); File.Move(List + ".new", List, true); }
    public List<Gone> All { get { lock (_lock) return [.. Load().Values.OrderByDescending(g => g.At)]; } }
    public Gone? Find(string id) { lock (_lock) return Load().GetValueOrDefault(id); }
    public void Put(Gone g) { lock (_lock) { Load()[g.Id] = g; Write(); } }
    private void Forget(string id) { lock (_lock) { if (Load().Remove(id)) Write(); } }

    /// <summary>Takes these files out of a folder, all of them or none.</summary>
    /// <param name="top">The folder "Maps" or "Arts" that they are in.</param>
    public static List<Moved> Take(IEnumerable<string> files, string top, string id)
    {
        var done = new List<Moved>(); var aside = Path.Combine(top, Aside);
        try
        {
            foreach (var f in files.Where(File.Exists))
            {
                if (!Directory.Exists(aside)) { var made = Directory.CreateDirectory(aside); try { made.Attributes |= FileAttributes.Hidden; } catch (Exception e) when (e is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { /* its name says it */ } }
                var now = Path.Combine(aside, $"{id}-{done.Count}{Path.GetExtension(f)}"); File.Move(f, now); done.Add(new(f, now));
            }
            return done;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            foreach (var m in done) try { File.Move(m.Now, m.From); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { /* it is still aside */ }
            Tidy(aside); throw new AtlasException("Ce fichier ne peut pas être enlevé : le serveur n'a pas le droit d'écrire dans ce dossier, ou un autre programme s'en sert.");
        }
    }
    /// <summary>Puts them back, beside what has taken their name since. The same files, with the name that each has now.</summary>
    public static List<Moved> Return(IReadOnlyList<Moved> files)
    {
        var done = new List<Moved>();
        try
        {
            foreach (var m in files)
            {
                if (!File.Exists(m.Now)) throw new AtlasException("Ce fichier n'est plus dans la corbeille.");
                var into = Path.GetDirectoryName(m.From)!; var top = Path.GetDirectoryName(Path.GetDirectoryName(m.Now)!)!;
                if (!Directory.Exists(top)) throw new AtlasException("Le dossier de cette série n'est plus là.");
                Directory.CreateDirectory(into); var to = m.From; for (var n = 2; File.Exists(to) && n < 1000; n++) to = Path.Combine(into, $"{Path.GetFileNameWithoutExtension(m.From)} {n}{Path.GetExtension(m.From)}");
                File.Move(m.Now, to); done.Add(m with { From = to });
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or AtlasException)
        {
            foreach (var m in done) try { File.Move(m.From, m.Now); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { /* it is back */ }
            throw e is AtlasException ? e : new AtlasException("Ce fichier ne peut pas être remis : le serveur n'a pas le droit d'écrire dans ce dossier, ou un autre programme s'en sert.");
        }
        foreach (var d in files.Select(m => Path.GetDirectoryName(m.Now)!).Distinct()) Tidy(d);
        return done;
    }
    private static void Tidy(string aside) { try { if (Path.GetFileName(aside) == Aside && Directory.Exists(aside) && !Directory.EnumerateFileSystemEntries(aside).Any()) Directory.Delete(aside); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* next time */ } }

    /// <summary>It is back: the bin does not know it any more.</summary>
    public void Back(Gone g) { try { if (Directory.Exists(Folder(g.Id))) Directory.Delete(Folder(g.Id), true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log.LogInformation("{Id} stays in the bin's folder: {Why}", g.Id, e.Message); } Forget(g.Id); }
    /// <summary>Gone for good.</summary>
    public void Drop(Gone g)
    {
        foreach (var m in g.Files) try { if (File.Exists(m.Now)) File.Delete(m.Now); Tidy(Path.GetDirectoryName(m.Now)!); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log.LogInformation("{Path} could not be deleted: {Why}", m.Now, e.Message); return; }
        Back(g);
    }
    /// <summary>What has waited long enough.</summary>
    public int Purge(DateTime now) { var old = All.Where(g => g.At < now.AddDays(-Days)).ToList(); foreach (var g in old) Drop(g); if (old.Count > 0) log.LogInformation("{Count} things left the bin of the Atlas after {Days} days", old.Count, Days); return old.Count; }

    // ---------------------------------------------------------------- the page of the bin

    public record Which(List<string>? Ids);
    /// <summary>Administrators see what everybody lost; the others, what they took away themselves. A world of somebody's own is hers alone.</summary>
    private static bool May(HttpContext ctx, Gone g) => g.By == AtlasPlugin.Uid(ctx) || !g.Personal && AtlasPlugin.Admin(ctx);
    public int Count(HttpContext ctx) => All.Count(g => May(ctx, g));

    internal void Map(RouteGroupBuilder api)
    {
        api.MapGet("/bin", (HttpContext ctx) => Results.Ok(new
        {
            days = Days,
            gone = All.Where(g => May(ctx, g)).Take(2000).Select(g => new { g.Id, g.Kind, g.Name, g.Names, g.Of, g.OfNames, type = g.Sheet?.Type, g.Where, g.At, g.Who, g.Size, mine = g.By == AtlasPlugin.Uid(ctx), left = Math.Max(0, (int)Math.Ceiling((g.At.AddDays(Days) - DateTime.UtcNow).TotalDays)), picture = g.Kind == "art" || g.Look != null }),
        }));
        api.MapGet("/bin/{id}/picture", async (string id, HttpContext ctx, IFolderHost folders, CancellationToken ct) =>
        {
            if (Find(id) is not { } g || !May(ctx, g)) return Results.NotFound();
            var path = g.Kind == "art" ? g.Files.FirstOrDefault()?.Now : g.Look == null ? null : Path.Combine(Folder(id), Path.GetFileName(g.Look)); if (path == null || !File.Exists(path)) return Results.NotFound();
            ctx.Response.Headers.CacheControl = "private, max-age=3600"; ctx.Response.Headers.XContentTypeOptions = "nosniff"; ctx.Response.Headers.ContentSecurityPolicy = "default-src 'none'";
            var bytes = await File.ReadAllBytesAsync(path, ct); if (Pack.Kind(bytes) is not { } kind) return Results.NotFound();
            return bytes.Length > 300_000 && folders.Smaller(bytes, 480) is { } small ? Results.File(small, Pack.Kind(small) is { } k ? Pack.Mime(k) : "image/jpeg") : Results.File(bytes, Pack.Mime(kind));
        });
        // Puts back, all that can be: what could not says why.
        api.MapPost("/bin/back", async (Which which, HttpContext ctx, MapFolders maps, Gallery arts, ILibraryHost library, CancellationToken ct) =>
        {
            var done = new List<object>(); string? error = null;
            foreach (var g in (which.Ids ?? []).Distinct().Take(2000).Select(Find).OfType<Gone>().Where(g => May(ctx, g)).OrderBy(g => g.Kind == "sheet"))
                try
                {
                    // Somebody whose rights were taken since does not put pictures in the library any more.
                    if (g.Kind == "art" && !AtlasPlugin.Admin(ctx) && !library.May(AtlasPlugin.Uid(ctx), "edit")) throw new AtlasException("Vous n'avez plus le droit de changer cette bibliothèque.");
                    if (g.Kind == "art") { Return(g.Files); Back(g); arts.Again(); } else await maps.ReturnAsync(g, ct);
                    done.Add(new { g.Id, g.Kind, g.World });
                }
                catch (AtlasException e) { error = e.Message; }
            return done.Count == 0 && error != null ? Results.BadRequest(new { error }) : Results.Ok(new { done, error });
        });
        api.MapPost("/bin/empty", (Which which, HttpContext ctx) =>
        {
            var all = All.Where(g => May(ctx, g) && (which.Ids == null || which.Ids.Contains(g.Id))).ToList(); foreach (var g in all) Drop(g);
            return Results.Ok(new { count = all.Count(g => Find(g.Id) == null) });
        });
    }
}
