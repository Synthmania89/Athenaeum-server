using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Athenaeum.Plugins;
using Microsoft.Extensions.Logging;

namespace Athenaeum.Requests;

/// <summary>A book that is not here, and why it is shown. Reason: "author", "genre", "like" or "now", about <see cref="Of"/>.</summary>
public record Idea(string Key, string Title, string? Author, int? Year, string? Cover, string Kind, string Reason, string? Of, double Weight)
{
    public double? Rating { get; init; }
    public string? Url { get; init; }
    public string? Source { get; init; }
}
/// <summary>What somebody said about the ideas: not this one, more of that author.</summary>
public record Taste
{
    public List<string> No { get; init; } = [];
    public List<string> More { get; init; } = [];
    public List<string> Less { get; init; } = [];
}

/// <summary>
/// Books that a person does not have and may like. What they read is looked at here, on the server; the sources are only asked "what did this author
/// write?" and "what goes with this title?", by the server: they do not know for whom. Whoever has stopped their journal gets what is read now, and no more.
/// </summary>
public class Discover
{
    private readonly IPluginStorage storage; private readonly IJournalHost journal; private readonly ILibraryHost library; private readonly IHttpClientFactory http; private readonly ILogger<Discover> log;
    public Discover(IPluginStorage storage, IJournalHost journal, ILibraryHost library, IHttpClientFactory http, ILogger<Discover> log)
    {
        (this.storage, this.journal, this.library, this.http, this.log) = (storage, journal, library, http, log);
        // Whoever erases their journal is forgotten here too.
        journal.Erased += Erase;
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly ConcurrentDictionary<int, (List<Idea> Ideas, DateTime At)> _made = new(); private readonly ConcurrentDictionary<string, (JsonNode? Answer, DateTime At)> _asked = new(); private readonly SemaphoreSlim _two = new(2, 2); private readonly Lock _lock = new();
    private string TasteFile(int user) { var d = Path.Combine(storage.Folder(RequestsPlugin.PluginId), "tastes"); Directory.CreateDirectory(d); return Path.Combine(d, $"{user}.json"); }
    public Taste TasteOf(int user) { lock (_lock) try { return File.Exists(TasteFile(user)) ? JsonSerializer.Deserialize<Taste>(File.ReadAllText(TasteFile(user)), Json) ?? new() : new(); } catch (JsonException) { return new(); } }
    public void Say(int user, Func<Taste, Taste> change) { var t = change(TasteOf(user)); lock (_lock) { File.WriteAllText(TasteFile(user) + ".new", JsonSerializer.Serialize(t with { No = [.. t.No.TakeLast(3000)], More = [.. t.More.TakeLast(100)], Less = [.. t.Less.TakeLast(300)] }, Json)); File.Move(TasteFile(user) + ".new", TasteFile(user), true); } _made.TryRemove(user, out _); }
    public void Erase(int user) { File.Delete(TasteFile(user)); _made.TryRemove(user, out _); }

    private static IEnumerable<string> Split(string? s) => (s ?? "").Split([',', ';', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(x => x.Length > 1);

    public async Task<List<Idea>> ForAsync(int user, bool again, CancellationToken ct)
    {
        if (!again && _made.TryGetValue(user, out var had) && DateTime.UtcNow - had.At < TimeSpan.FromHours(6)) return had.Ideas;
        var taste = TasteOf(user); var ideas = new List<Idea>();
        var on = await journal.OnAsync(user, ct); var readings = on ? await journal.ReadingsAsync(user, ct) : []; var liked = readings.Where(r => r.State is "finished" or "reading" && r.Kind != MediaKind.Podcast && r.Rating is null or >= 3).OrderByDescending(r => r.At).Take(120).ToList();
        var books = (await journal.BooksAsync([.. liked.Select(r => r.ItemId)], user, ct)).ToDictionary(b => b.Id);
        double Weight(HostReading r) => (r.Rating is { } s ? s / 3 : 1) * Math.Exp(-(DateTime.UtcNow - r.At).TotalDays / 240);
        List<(string Name, double W)> Top(Func<HostReadBook, string?> what, Func<HostReading, bool> of, int n) => [.. liked.Where(r => books.ContainsKey(r.ItemId) && of(r)).SelectMany(r => Split(what(books[r.ItemId])).Take(3).Select(x => (x, w: Weight(r)))).GroupBy(x => x.x, StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, g.Sum(x => x.w))).OrderByDescending(x => x.Item2).Take(n)];
        static bool Drawn(MediaKind k) => k is MediaKind.Comic or MediaKind.Manga;
        var authors = taste.More.Select(a => (Name: a, W: 9.0)).Concat(Top(b => b.Authors, r => !Drawn(r.Kind), 9)).DistinctBy(a => a.Name.ToLowerInvariant()).Where(a => !taste.Less.Contains(a.Name, StringComparer.OrdinalIgnoreCase)).Take(8).ToList();
        var genres = Top(b => b.Genres, r => !Drawn(r.Kind), 4); var manga = liked.Where(r => r.Kind == MediaKind.Manga && books.ContainsKey(r.ItemId)).Select(r => books[r.ItemId].SeriesName).Distinct().Take(5).ToList();

        var work = new List<Task<List<Idea>>>();
        foreach (var (name, w) in authors) work.Add(LibraryAsync($"author={Uri.EscapeDataString(name)}", "author", name, 1.4 + Math.Min(w, 3) * .3, 12, ct));
        foreach (var (name, w) in genres) work.Add(LibraryAsync($"subject={Uri.EscapeDataString(name.ToLowerInvariant())}", "genre", name, .7 + Math.Min(w, 4) * .15, 14, ct));
        foreach (var name in manga) work.Add(LikeAsync(name, ct));
        work.Add(NowAsync(ct)); work.Add(MangaNowAsync(ct));
        foreach (var some in await Task.WhenAll(work)) ideas.AddRange(some);

        var no = taste.No.ToHashSet(); var read = readings.Select(r => Fold(r.Title)).ToHashSet(); var kept = new List<Idea>(); var seen = new HashSet<string>(); var per = new Dictionary<string, int>();
        // A little of everything: not twelve books of one author in a row.
        foreach (var i in ideas.Where(i => !no.Contains(i.Key) && !read.Contains(Fold(i.Title)) && !(i.Author is { } a && taste.Less.Contains(a, StringComparer.OrdinalIgnoreCase))).OrderByDescending(i => i.Weight + (i.Rating ?? 3.5) * .16 + Random.Shared.NextDouble() * .5))
        {
            if (kept.Count >= 48) break;
            if (!seen.Add(Fold(i.Title)) || per.GetValueOrDefault($"{i.Reason}{i.Of}") >= (i.Reason == "now" ? 14 : 6)) continue;
            // Not here already, in a library that this person may open.
            if (await library.FindBookAsync(i.Title, i.Kind == "manga" ? null : i.Author, i.Kind == "manga" ? MediaKind.Manga : null, user, ct) != null) continue;
            per[$"{i.Reason}{i.Of}"] = per.GetValueOrDefault($"{i.Reason}{i.Of}") + 1; kept.Add(i);
        }
        if (kept.Count > 0) _made[user] = (kept, DateTime.UtcNow);
        return kept;
    }
    private static string Fold(string s) => new([.. s.Normalize(System.Text.NormalizationForm.FormD).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);

    // ---------------------------------------------------------------- the sources: Open Library for books, AniList for manga. Both are free and ask for no account

    private async Task<JsonNode?> AskAsync(string key, Func<HttpClient, Task<HttpResponseMessage>> ask, CancellationToken ct)
    {
        if (_asked.TryGetValue(key, out var had) && DateTime.UtcNow - had.At < TimeSpan.FromHours(20)) return had.Answer;
        await _two.WaitAsync(ct);
        try
        {
            var c = http.CreateClient("requests-discover"); c.Timeout = TimeSpan.FromSeconds(15); c.DefaultRequestHeaders.UserAgent.ParseAdd("AthenaeumServer/4.1 (+https://github.com/Synthmania89/Athenaeum-server)");
            using var res = await ask(c); if (!res.IsSuccessStatusCode) { log.LogDebug("Discover: {Key} answered {Status}", key.Split('?')[0], (int)res.StatusCode); return null; }
            if (res.Content.Headers.ContentLength > 5_000_000) return null;
            var node = await res.Content.ReadFromJsonAsync<JsonNode>(ct); if (_asked.Count > 1500) _asked.Clear(); _asked[key] = (node, DateTime.UtcNow); return node;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested) { log.LogDebug(ex, "Discover: a source did not answer"); return null; }
        finally { _two.Release(); }
    }
    private static Idea? Book(JsonNode? d, string reason, string? of, double weight)
    {
        var title = (string?)d?["title"]; var key = (string?)d?["key"]; if (title is not { Length: > 1 and < 200 } || key == null || d!["cover_i"] is not { } cover) return null;
        return new($"ol{key}", title, (string?)(d["author_name"] as JsonArray)?.FirstOrDefault(), (int?)d["first_publish_year"], $"https://covers.openlibrary.org/b/id/{(long)cover}-L.jpg", "book", reason, of, weight) { Rating = (double?)d["ratings_average"], Url = $"https://openlibrary.org{key}", Source = "Open Library" };
    }
    private async Task<List<Idea>> LibraryAsync(string ask, string reason, string of, double weight, int n, CancellationToken ct)
    {
        var url = $"https://openlibrary.org/search.json?{ask}&sort=rating&limit={n * 2}&fields=key,title,author_name,first_publish_year,cover_i,ratings_average,ratings_count";
        var docs = (await AskAsync(url, c => c.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct), ct))?["docs"] as JsonArray;
        return [.. (docs ?? []).Where(d => (int?)d?["ratings_count"] is >= 3).Select(d => Book(d, reason, of, weight)).OfType<Idea>().Take(n)];
    }
    private async Task<List<Idea>> NowAsync(CancellationToken ct)
    {
        const string url = "https://openlibrary.org/trending/weekly.json?limit=40";
        return [.. ((await AskAsync(url, c => c.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct), ct))?["works"] as JsonArray ?? []).Select(d => Book(d, "now", null, .55)).OfType<Idea>().Take(24)];
    }
    private const string Fields = "id title{romaji english} coverImage{large} startDate{year} averageScore siteUrl isAdult format staff(perPage:1){nodes{name{full}}}";
    private static Idea? Manga(JsonNode? m, string reason, string? of, double weight)
    {
        var title = (string?)m?["title"]?["english"] ?? (string?)m?["title"]?["romaji"]; if (title == null || (bool?)m!["isAdult"] == true || (string?)m["format"] == "NOVEL") return null;
        return new($"al{(int)m["id"]!}", title, (string?)m["staff"]?["nodes"]?[0]?["name"]?["full"], (int?)m["startDate"]?["year"], (string?)m["coverImage"]?["large"], "manga", reason, of, weight) { Rating = (double?)m["averageScore"] / 20, Url = (string?)m["siteUrl"], Source = "AniList" };
    }
    private Task<JsonNode?> AniListAsync(string query, object variables, CancellationToken ct) => AskAsync($"anilist {query.GetHashCode()} {JsonSerializer.Serialize(variables)}", c => c.PostAsJsonAsync("https://graphql.anilist.co", new { query, variables }, ct), ct);
    private async Task<List<Idea>> LikeAsync(string name, CancellationToken ct)
    {
        var m = (await AniListAsync($"query($s:String){{Media(search:$s,type:MANGA){{title{{romaji english}} recommendations(sort:RATING_DESC,perPage:10){{nodes{{rating mediaRecommendation{{{Fields}}}}}}}}}}}", new { s = name }, ct))?["data"]?["Media"];
        // The first answer of a search may be about something else altogether.
        if (m == null || !new[] { (string?)m["title"]?["english"], (string?)m["title"]?["romaji"] }.Any(t => t != null && (Fold(t).Contains(Fold(name)) || Fold(name).Contains(Fold(t))))) return [];
        return [.. (m["recommendations"]?["nodes"] as JsonArray ?? []).Where(n => (int?)n?["rating"] > 2).Select(n => Manga(n?["mediaRecommendation"], "like", name, 1.5)).OfType<Idea>()];
    }
    private async Task<List<Idea>> MangaNowAsync(CancellationToken ct)
    {
        if (!library.Libraries().Any(l => l.Kind == MediaKind.Manga && !l.Adult)) return [];
        return [.. ((await AniListAsync($"query{{Page(perPage:20){{media(type:MANGA,sort:TRENDING_DESC,isAdult:false){{{Fields}}}}}}}", new { }, ct))?["data"]?["Page"]?["media"] as JsonArray ?? []).Select(m => Manga(m, "now", null, .5)).OfType<Idea>()];
    }
}
