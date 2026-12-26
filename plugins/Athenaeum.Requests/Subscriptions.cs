using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Athenaeum.Requests;

/// <summary>What a subscription brought, for its card.</summary>
public record Got(string Title, DateTime At);

/// <summary>A feed that is followed the way a podcast is: looked at now and then, and what is new goes to a library.</summary>
public record Subscription
{
    public required string Id { get; init; }
    public string Url { get; init; } = "";
    /// <summary>"feed", or "pepper" for Pepper&amp;Carrot, which has a list of its own.</summary>
    public string Kind { get; init; } = "feed";
    public string Title { get; init; } = "";
    public string? Cover { get; init; }
    public int LibraryId { get; init; }
    public int Hours { get; init; } = 6;
    /// <summary>How many of those that are already there: 0 none, -1 all.</summary>
    public int First { get; init; } = 3;
    /// <summary>Only the titles with one of these words.</summary>
    public string? Words { get; init; }
    public string? Lang { get; init; }
    public string? User { get; init; }
    public string? Password { get; init; }
    public bool On { get; init; } = true;
    public DateTime? CheckedAt { get; init; }
    public string? Error { get; init; }
    public string? Detail { get; init; }
    public int Added { get; init; }
    /// <summary>Looked at once: what was there then is known.</summary>
    public bool Begun { get; init; }
    public List<string> Seen { get; init; } = [];
    /// <summary>Tries that failed, by entry: after five it is left alone.</summary>
    public Dictionary<string, int> Failed { get; init; } = [];
    public List<Got> Recent { get; init; } = [];
}

/// <summary>subscriptions.json in the folder of the plugin.</summary>
public class SubscriptionStore(IPluginStorage storage)
{
    private readonly Lock _lock = new();
    private List<Subscription>? _all;
    private string Path => System.IO.Path.Combine(storage.Folder(RequestsPlugin.PluginId), "subscriptions.json");
    public string Temp => System.IO.Path.Combine(storage.Folder(RequestsPlugin.PluginId), $"{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6))}.part");

    private List<Subscription> Load()
    {
        if (_all != null) return _all;
        try { return _all = File.Exists(Path) ? JsonSerializer.Deserialize<List<Subscription>>(File.ReadAllText(Path), JsonSerializerOptions.Web) ?? [] : []; }
        catch (JsonException) { File.Move(Path, $"{Path}.unreadable", true); return _all = []; }
    }
    private void Save()
    {
        File.WriteAllText(Path + ".tmp", JsonSerializer.Serialize(_all, JsonSerializerOptions.Web), new UTF8Encoding(false));
        File.Move(Path + ".tmp", Path, true);
    }
    public List<Subscription> All() { lock (_lock) return Load().ToList(); }
    public Subscription? Get(string id) { lock (_lock) return Load().FirstOrDefault(s => s.Id == id); }
    public void Add(Subscription s) { lock (_lock) { Load().Add(s); Save(); } }
    public bool Remove(string id) { lock (_lock) { if (Load().RemoveAll(s => s.Id == id) == 0) return false; Save(); return true; } }
    public Subscription? Update(string id, Func<Subscription, Subscription> change)
    {
        lock (_lock)
        {
            var i = Load().FindIndex(s => s.Id == id);
            if (i < 0) return null;
            _all![i] = change(_all[i]);
            Save();
            return _all[i];
        }
    }
    /// <summary>What an interrupted download left behind.</summary>
    public void Sweep() { foreach (var f in Directory.EnumerateFiles(storage.Folder(RequestsPlugin.PluginId), "*.part")) try { File.Delete(f); } catch (IOException) { } }
}

/// <summary>Fetches: the books that belong to everybody, those of the catalogues, and what the subscriptions announce.</summary>
public partial class Fetcher(SubscriptionStore store, FeedClient feeds, ILibraryHost library, ILogger<Fetcher> log)
{
    private static string Env(string name, string usual) => Environment.GetEnvironmentVariable("ATHENAEUM_" + name)?.TrimEnd('/') is { Length: > 0 } set ? set : usual;
    private static readonly string Gutenberg = Env("GUTENBERG", "https://www.gutenberg.org"), LibriVox = Env("LIBRIVOX_API", "https://librivox.org"), Pepper = Env("PEPPERCARROT", "https://www.peppercarrot.com");
    public SubscriptionStore Store => store;
    private readonly SemaphoreSlim _wake = new(0, 1);
    public void Nudge() { try { _wake.Release(); } catch (SemaphoreFullException) { } }
    public Task<bool> Sleep(TimeSpan t, CancellationToken ct) => _wake.WaitAsync(t, ct);
    /// <summary>The subscriptions that are being looked at now.</summary>
    public HashSet<string> Busy { get; } = [];
    private readonly HashSet<string> _asked = [];
    /// <summary>Somebody wants to know now: looked at next, even if it is being looked at already.</summary>
    public void Ask(string id) { lock (_asked) _asked.Add(id); Nudge(); }
    public bool Asked(string id) { lock (_asked) return _asked.Remove(id); }

    /// <summary>Sources that anybody may read and keep, offered on the page. Any other address can be added.</summary>
    public static readonly object[] Suggested =
    [
        new { id = "pepper", title = "Pepper&Carrot", url = "https://www.peppercarrot.com", kind = "pepper", type = "comic", browse = false, about = "Une BD de David Revoy, en plus de vingt langues. Licence CC BY." },
        new { id = "xkcd", title = "xkcd", url = "https://xkcd.com/rss.xml", kind = "feed", type = "comic", browse = false, about = "Trois dessins par semaine sur la science et l'amour, en anglais. Licence CC BY-NC." },
        new { id = "standard", title = "Standard Ebooks", url = "https://standardebooks.org/feeds/atom/new-releases", kind = "feed", type = "book", browse = true, about = "Des classiques libres de droits, mis en page avec soin, en anglais." },
        new { id = "gutenberg", title = "Project Gutenberg", url = "https://www.gutenberg.org/ebooks/search.opds/", kind = "feed", type = "book", browse = true, about = "Plus de 70 000 livres libres de droits. À parcourir et à prendre un par un." },
    ];

    // ------------------------------------------------------------------ books that belong to everybody

    /// <summary>Project Gutenberg for books, LibriVox for audiobooks. Another country may have other rules: that is for the administrator to know.</summary>
    public async Task<List<Found>> SearchFreeAsync(string q, string[] types, CancellationToken ct)
    {
        async Task<List<Found>> Books()
        {
            var page = await feeds.OpenAsync($"{Gutenberg}/ebooks/search.opds/?query={Uri.EscapeDataString(q)}", null, ct);
            return page.Entries.Where(e => e.Detail != null).Take(12).Select(e => new Found("free", e.Detail!, e.Title, e.Author, null, e.Cover?.StartsWith("https:") == true ? e.Cover : null, null, "Project Gutenberg", [Types.Ebook], JsonSerializer.SerializeToElement(new Errand { Detail = e.Detail, Page = e.Page }))).ToList();
        }
        async Task<List<Found>> Audio()
        {
            byte[] data;
            try { data = await feeds.BytesAsync($"{LibriVox}/api/feed/audiobooks/?title={Uri.EscapeDataString("^" + q)}&format=json&limit=12", null, null, 8_000_000, "application/json", ct); }
            catch (NotFoundException) { return []; }   // its way of saying "none"
            return (JsonNode.Parse(data)?["books"] as JsonArray ?? []).Where(b => (string?)b?["url_zip_file"] is { Length: > 0 }).Select(b => new Found("free", (string)b!["url_zip_file"]!, ((string?)b["title"] ?? "?").Trim(),
                string.Join(", ", (b["authors"] as JsonArray ?? []).Select(a => $"{(string?)a?["first_name"]} {(string?)a?["last_name"]}".Trim())), int.TryParse(b["copyright_year"]?.ToString(), out var y) && y > 0 ? y : null, null, null, $"LibriVox, {(string?)b["language"]}", [Types.Audiobook],
                JsonSerializer.SerializeToElement(new Errand { File = (string)b["url_zip_file"]!, Page = (string?)b["url_librivox"] }))).ToList();
        }
        var asked = await Task.WhenAll(new[] { types.Contains(Types.Ebook) ? Books() : null, types.Contains(Types.Audiobook) ? Audio() : null }.OfType<Task<List<Found>>>().Select(async t =>
        {
            try { return await t; }
            catch (Exception e) when (e is ServiceException or JsonException or InvalidOperationException) { log.LogWarning("Free books: {Message} {Detail}", e.Message, (e as ServiceException)?.Detail); return []; }
        }));
        return asked.SelectMany(a => a).ToList();
    }

    /// <summary>What has to be fetched for a request, kept with it until it has arrived.</summary>
    public record Errand
    {
        public string? File { get; init; }
        public string? Detail { get; init; }
        public string? Page { get; init; }
        /// <summary>The catalogue that announced it, and its password if it has one.</summary>
        public string? From { get; init; }
        public string? User { get; init; }
        public string? Password { get; init; }
    }

    private HostLibrary LibraryFor(MediaKind kind, int? wanted)
    {
        var all = library.Libraries();
        return (wanted != null ? all.FirstOrDefault(l => l.Id == wanted) : all.FirstOrDefault(l => l.Kind == kind && !l.Adult)) ?? throw new ServiceException("Aucune bibliothèque pour ce genre de livre.");
    }
    private static string FolderOf(HostLibrary l) => l.Folders.FirstOrDefault(Directory.Exists) ?? throw new ServiceException("Le dossier de cette bibliothèque n'est pas accessible.", l.Name);

    /// <summary>Fetches the book of a request and puts it in its library.</summary>
    public async Task FetchAsync(BookRequest r, CancellationToken ct)
    {
        var errand = r.Payload?.Deserialize<Errand>() ?? throw new ServiceException("Demande invalide.");
        var lib = LibraryFor(Types.Kind(r.Type), r.Into);
        var folder = FolderOf(lib);
        var from = errand.From ?? errand.Detail ?? errand.File!;
        var pass = Pass(errand.From, errand.User, errand.Password);
        var file = errand.File ?? (await feeds.OpenAsync(errand.Detail!, pass, ct)).Entries.FirstOrDefault(e => e.File != null)?.File ?? throw new ServiceException("Ce livre n'a pas de fichier que la bibliothèque peut lire.");
        await SaveAsync(file, from, pass, folder, r.Title, r.Author, lib.Kind is MediaKind.Comic or MediaKind.Manga ? r.Title : null, ct);
        library.Scan(lib.Id);
    }

    private static Pass? Pass(string? url, string? user, string? password) => url != null && !string.IsNullOrEmpty(user) ? new Pass(new Uri(url).Host, user, password ?? "") : null;

    private async Task<bool> SaveAsync(string url, string from, Pass? pass, string folder, string title, string? author, string? series, CancellationToken ct)
    {
        var temp = store.Temp;
        try
        {
            await feeds.DownloadAsync(url, from, pass, temp, ct);
            var kind = Shelving.Kind(temp);
            var by = author == null ? null : Shelving.Name(author.Split(',', ';', '&')[0]);
            if (kind == "zip") return Shelving.Unpack(temp, by == null ? Path.Combine(folder, Shelving.Name(title)) : Path.Combine(folder, by, Shelving.Name(title))) > 0;
            var place = series != null ? Path.Combine(folder, Shelving.Name(series)) : by == null ? folder : Path.Combine(folder, by);
            return Shelving.Place(temp, Path.Combine(place, Shelving.Name(title) + kind));
        }
        finally { try { File.Delete(temp); } catch (IOException) { } }
    }

    // ------------------------------------------------------------------ subscriptions

    public static string Mark(string key) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..16];

    public async Task<FeedPage> ReadAsync(string kind, string url, string? lang, Pass? pass, CancellationToken ct) => kind == "pepper" ? await PepperAsync(lang ?? "en", ct) : await feeds.OpenAsync(url, pass, ct);

    /// <summary>Pepper&amp;Carrot publishes the list of its episodes, and its pages at addresses that follow a rule.</summary>
    private async Task<FeedPage> PepperAsync(string lang, CancellationToken ct)
    {
        var list = JsonNode.Parse(await feeds.BytesAsync($"{Pepper}/0_sources/episodes.json", null, null, 5_000_000, "application/json", ct)) as JsonArray ?? throw new ServiceException("Ce site répond par une erreur.", "episodes.json");
        var entries = new List<FeedEntry>();
        foreach (var e in list)
        {
            if ((string?)e?["name"] is not { } name || Episode().Match(name) is not { Success: true } m || !int.TryParse(e!["total_pages"]?.ToString(), out var pages) || pages is < 1 or > 200) continue;
            var spoken = (e["translated_languages"] as JsonArray ?? []).Select(l => l?.ToString()).ToHashSet();
            var tongue = spoken.Contains(lang) ? lang : "en";
            var n = int.Parse(m.Groups[1].Value);
            string At(int p) => $"{Pepper}/0_sources/{name}/low-res/{tongue}_Pepper-and-Carrot_by-David-Revoy_E{n:00}P{p:00}.jpg";
            entries.Add(new FeedEntry(name, m.Groups[2].Value.Replace('-', ' '), "David Revoy", null, At(1), null, $"{Pepper}/{tongue}/webcomic/{name}.html", null, null, Enumerable.Range(1, pages).Select(At).ToList(), null) { Number = n });
        }
        return new FeedPage("Pepper&Carrot", "David Revoy", entries.LastOrDefault()?.Cover, false, [], entries.OrderByDescending(e => e.Number).ToList(), null, null);
    }

    public async Task CheckAsync(string id, CancellationToken ct)
    {
        if (store.Get(id) is not { } s) return;
        lock (Busy) if (!Busy.Add(id)) return;
        try
        {
            var lib = library.Libraries().FirstOrDefault(l => l.Id == s.LibraryId) ?? throw new ServiceException("La bibliothèque de cet abonnement n'existe plus.");
            var folder = FolderOf(lib);
            var pass = Pass(s.Url, s.User, s.Password);
            var page = await ReadAsync(s.Kind, s.Url, s.Lang, pass, ct);
            var all = page.Entries.Where(e => e.Has).ToList();
            // All of them: the following pages of the catalogue too, the first time.
            for (var i = 0; !s.Begun && s.First < 0 && page.Next is { } next && i < 40; i++) { page = await feeds.OpenAsync(next, pass, ct, s.Url); all.AddRange(page.Entries.Where(e => e.Has)); }
            var words = (s.Words ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (words.Length > 0) all = all.Where(e => words.Any(w => $"{e.Title} {e.Author}".Contains(w, StringComparison.CurrentCultureIgnoreCase))).ToList();
            if (!s.Begun)
            {
                var old = s.First < 0 ? [] : all.Skip(s.First).Select(e => Mark(e.Key)).ToList();
                s = store.Update(id, x => x with { Begun = true, Seen = old, Cover = x.Cover ?? page.Image ?? all.FirstOrDefault()?.Cover })!;
            }
            var seen = s.Seen.ToHashSet();
            var fresh = all.Where(e => !seen.Contains(Mark(e.Key))).Reverse().ToList();
            ServiceException? trouble = null;
            foreach (var e in fresh.Take(40))
            {
                if (store.Get(id) is not { On: true } now) return;
                var mark = Mark(e.Key);
                try
                {
                    var arrived = await TakeAsync(now, e, folder, pass, lib.Kind, ct);
                    store.Update(id, x => x with { Seen = [.. x.Seen.TakeLast(20_000), mark], Added = x.Added + (arrived ? 1 : 0), Recent = arrived ? [new Got(e.Title, DateTime.UtcNow), .. x.Recent.Take(7)] : x.Recent });
                    if (arrived) { log.LogInformation("{Title} arrived from {Feed}", Line(e.Title), Line(now.Title)); library.Scan(lib.Id); }
                }
                catch (ServiceException ex)
                {
                    trouble = ex;
                    var tries = now.Failed.GetValueOrDefault(mark) + 1;
                    log.LogWarning("{Title} from {Feed}: {Message} {Detail}", Line(e.Title), Line(now.Title), ex.Message, Line(ex.Detail));
                    store.Update(id, x => x with { Failed = tries < 5 ? new(x.Failed) { [mark] = tries } : x.Failed.Where(f => f.Key != mark).ToDictionary(), Seen = tries < 5 ? x.Seen : [.. x.Seen, mark] });
                    // The folder cannot be written to: nor for the next ones.
                    if (ex.Message.Contains("écrire")) break;
                }
                // One at a time and without hurry: these sites are not paid for it.
                await Task.Delay(1200, ct);
            }
            // More than that at once: the rest at the next round, a moment later.
            store.Update(id, x => x with { CheckedAt = fresh.Count > 40 ? null : DateTime.UtcNow, Error = trouble?.Message, Detail = trouble?.Detail });
            if (fresh.Count > 40) Nudge();
        }
        catch (ServiceException e) { store.Update(id, x => x with { CheckedAt = DateTime.UtcNow, Error = e.Message, Detail = e.Detail }); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException) { store.Update(id, x => x with { CheckedAt = DateTime.UtcNow, Error = "Ce site répond par une erreur.", Detail = e.Message }); }
        finally { lock (Busy) Busy.Remove(id); }
    }

    private async Task<bool> TakeAsync(Subscription s, FeedEntry e, string folder, Pass? pass, MediaKind kind, CancellationToken ct)
    {
        var comics = kind is MediaKind.Comic or MediaKind.Manga;
        if (e.Images.Count == 0)
        {
            var file = e.File ?? (await feeds.OpenAsync(e.Detail!, pass, ct, s.Url)).Entries.FirstOrDefault(x => x.File != null)?.File ?? throw new ServiceException("Ce livre n'a pas de fichier que la bibliothèque peut lire.");
            return await SaveAsync(file, s.Url, pass, folder, e.Title, e.Author, comics ? s.Title : null, ct);
        }
        if (!comics) throw new ServiceException("Ce flux donne des images : choisissez une bibliothèque de BD ou de mangas.");
        var number = e.Number ?? s.Added + 1;
        var name = Shelving.Name(s.Title);
        var target = Path.Combine(folder, name, $"{name} Ch. {number.ToString("0000.###", CultureInfo.InvariantCulture)} - {Shelving.Name(e.Title, 70)}.cbz");
        if (File.Exists(target)) return false;
        List<(byte[], string)> pages = [];
        foreach (var url in e.Images)
        {
            byte[] data;
            // A page that is missing among others does not hold back the episode.
            try { data = await feeds.BytesAsync(url, s.Kind == "pepper" ? null : s.Url, pass, 60_000_000, "image/*", ct); } catch (NotFoundException) { continue; }
            if (Shelving.Picture(data) is { } ext) pages.Add((data, ext));
        }
        if (pages.Count == 0) throw new ServiceException("Aucune image n'est arrivée.", e.Page);
        var temp = store.Temp;
        try { Shelving.Bind(temp, pages, s.Title, number, e with { Author = e.Author ?? null }); return Shelving.Place(temp, target); }
        finally { File.Delete(temp); }
    }

    private static string Line(string? text) => (text ?? "").Replace("\r", " ").Replace("\n", " ");
    [GeneratedRegex(@"^ep(\d+)_(.+)$")] private static partial Regex Episode();
}

/// <summary>Looks at the subscriptions when their hour comes, and fetches what was asked for.</summary>
public class FetchWorker(Fetcher fetcher, RequestDesk desk, ILogger<FetchWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(20), ct);
        fetcher.Store.Sweep();
        while (!ct.IsCancellationRequested)
        {
            try
            {
                foreach (var r in desk.Store.All().Where(r => r is { Service: "free", Status: Steps.Searching or Steps.Downloading }).ToList()) await desk.FetchAsync(r, ct);
                foreach (var s in fetcher.Store.All().Where(s => s.On && (fetcher.Asked(s.Id) || s.CheckedAt == null || s.CheckedAt < DateTime.UtcNow.AddHours(-Math.Max(1, s.Hours)))).ToList()) await fetcher.CheckAsync(s.Id, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "Fetching failed"); }
            await fetcher.Sleep(TimeSpan.FromMinutes(5), ct);
        }
    }
}
