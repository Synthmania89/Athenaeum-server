using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Athenaeum.Plugins;

namespace Athenaeum.Requests;

/// <summary>An application that looks after comics or manga, with its own sources: this plugin has none for them.</summary>
/// <param name="Auth">"key", or "user" for a name and a password.</param>
public record App(string Id, string Name, string Type, string Auth, string Example, string Site);

/// <summary>How to reach one of them. <see cref="Option"/>: its root folder (Kapowarr) or the languages to search (Suwayomi).</summary>
public record Link(string Url, string? Key = null, string? User = null, string? Password = null, string? Option = null);

/// <summary>What is connected on the page of the requests. <see cref="Use"/>: who looks for comics and manga when several could.</summary>
public record LinkBook
{
    public Dictionary<string, Link> Apps { get; init; } = [];
    public Dictionary<string, string> Use { get; init; } = [];
    /// <summary>Books that belong to everybody: Project Gutenberg and LibriVox.</summary>
    public bool Free { get; init; }
}

/// <summary>links.json in the folder of the plugin: only the server reads it, and the keys never go back to the browser.</summary>
public class LinkStore(IPluginStorage storage)
{
    private readonly Lock _lock = new();
    private LinkBook? _book;
    private string Path => System.IO.Path.Combine(storage.Folder(RequestsPlugin.PluginId), "links.json");

    public static readonly App[] Known =
    [
        new("kapowarr", "Kapowarr", Types.Comic, "key", "http://192.168.0.10:5656", "https://github.com/Casvt/Kapowarr"),
        new("mylar", "Mylar3", Types.Comic, "key", "http://192.168.0.10:8090", "https://github.com/mylar3/mylar3"),
        new("suwayomi", "Suwayomi", Types.Manga, "user", "http://192.168.0.10:4567", "https://github.com/Suwayomi/Suwayomi-Server"),
        new("uchiyomi", "Uchiyomi", Types.Manga, "key", "http://192.168.0.10:8081", "https://github.com/AngeloSha/uchiyomi"),
        new("kamiyomu", "KamiYomu", Types.Manga, "user", "http://192.168.0.10:8080", "https://github.com/KamiYomu/KamiYomu"),
    ];

    public LinkBook Book
    {
        get
        {
            lock (_lock)
            {
                if (_book != null) return _book;
                try { _book = File.Exists(Path) ? JsonSerializer.Deserialize<LinkBook>(File.ReadAllText(Path), JsonSerializerOptions.Web) : null; }
                catch (JsonException) { File.Move(Path, $"{Path}.unreadable", true); }
                return _book ??= new LinkBook();
            }
        }
    }

    public void Change(Func<LinkBook, LinkBook> change)
    {
        lock (_lock)
        {
            _book = change(Book);
            File.WriteAllText(Path + ".tmp", JsonSerializer.Serialize(_book, JsonSerializerOptions.Web), new UTF8Encoding(false));
            File.Move(Path + ".tmp", Path, true);
        }
    }

    public SeriesClient? Client(string app, IHttpClientFactory http) => Book.Apps.GetValueOrDefault(app) is { Url.Length: > 0 } link ? Make(app, link, http) : null;

    public static SeriesClient? Make(string app, Link link, IHttpClientFactory http) => app switch
    {
        "kapowarr" => new KapowarrClient(http, link),
        "mylar" => new MylarClient(http, link),
        "suwayomi" => new SuwayomiClient(http, link),
        "uchiyomi" => new UchiyomiClient(http, link),
        "kamiyomu" => new KamiYomuClient(http, link),
        _ => null,
    };
}

/// <summary>What the applications for comics and manga have in common: a whole series is asked for, and its volumes or chapters arrive one by one.</summary>
public abstract class SeriesClient(IHttpClientFactory http, string id, string name, Link link) : ServiceClient(http, name, link.Url)
{
    protected Link Link => link;
    protected string Id => id;
    public abstract Task<List<Found>> SearchAsync(string q, CancellationToken ct);
    /// <summary>Adds the series and has it looked for. The key is what the application calls it from now on.</summary>
    public abstract Task<(string Key, Progress Progress)> AddAsync(BookRequest r, CancellationToken ct);
    public abstract Task<Progress> FollowAsync(string key, CancellationToken ct);
    public abstract Task AgainAsync(string key, CancellationToken ct);
    /// <summary>Stops watching it. What has arrived stays.</summary>
    public abstract Task StopAsync(string key, CancellationToken ct);
    /// <summary>Its version, or nothing when it does not say.</summary>
    public abstract Task<string> CheckAsync(CancellationToken ct);

    protected override void Sign(HttpRequestMessage m) { }
    protected ServiceException Refused(string? detail) => new($"{Name} a refusé.", detail);

    /// <summary>Something has arrived and nothing more is on its way: that is all there is for now. The application goes on by itself.</summary>
    protected static Progress Count(int have, int all, bool busy) =>
        busy ? new(Steps.Downloading, all > 0 ? $"{have}/{all}" : null) : have > 0 ? new(Steps.Arrived, have < all ? $"{have}/{all}" : null) : new(Steps.Searching);

    protected static void Query(HttpRequestMessage m, string name, string? value)
    {
        var u = m.RequestUri!.AbsoluteUri;
        m.RequestUri = new Uri($"{u}{(u.Contains('?') ? '&' : '?')}{name}={Uri.EscapeDataString(value ?? "")}");
    }
    protected static void Basic(HttpRequestMessage m, string? user, string? password)
    {
        if (!string.IsNullOrEmpty(user)) m.Headers.TryAddWithoutValidation("Authorization", "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}")));
    }
}

/// <summary>Kapowarr: comics, a volume of ComicVine at a time.</summary>
public class KapowarrClient(IHttpClientFactory http, Link link) : SeriesClient(http, "kapowarr", "Kapowarr", link)
{
    protected override void Sign(HttpRequestMessage m) => Query(m, "api_key", Link.Key);

    public override async Task<List<Found>> SearchAsync(string q, CancellationToken ct)
    {
        JsonNode? json;
        try { json = await Send(HttpMethod.Get, $"/api/volumes/search?query={Uri.EscapeDataString(q)}", null, ct, 90); }
        catch (ServiceException e) when (e.Detail?.Contains("comicvine") == true) { throw new ServiceException("Kapowarr a besoin d'une clé de ComicVine : donnez-la-lui dans ses réglages."); }
        return (json?["result"] as JsonArray ?? []).Where(v => Text(v?["comicvine_id"]) != null && Text(v!["title"]) != null).Take(20)
            .Select(v => new Found(Id, Text(v!["comicvine_id"])!, Text(v["title"])!, null, Number(v["year"]), Https(Text(v["cover_link"])), null, Text(v["publisher"]), [Types.Comic],
                JsonSerializer.SerializeToElement(new { known = Number(v["already_added"]) })) { Parts = Number(v["issue_count"]) }).ToList();
    }

    private async Task<int> RootAsync(CancellationToken ct)
    {
        static string Same(string? s) => (s ?? "").Replace('\\', '/').TrimEnd('/').ToLowerInvariant();
        var all = (await Send(HttpMethod.Get, "/api/rootfolder", null, ct, 20))?["result"] as JsonArray ?? [];
        var one = string.IsNullOrWhiteSpace(Link.Option) ? all.FirstOrDefault() : all.FirstOrDefault(f => Same(Text(f?["folder"])) == Same(Link.Option)) ?? throw new ServiceException("Kapowarr n'a pas ce dossier racine.", Link.Option);
        return Number(one?["id"]) ?? throw new ServiceException("Kapowarr n'a pas de dossier racine.");
    }

    public override async Task<(string Key, Progress Progress)> AddAsync(BookRequest r, CancellationToken ct)
    {
        if (r.Payload is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty("known", out var known) && known.ValueKind == JsonValueKind.Number && known.TryGetInt32(out var there) && there > 0)
        {
            var now = await FollowAsync($"{there}", ct);
            if (now.Status == Steps.Searching) await AgainAsync($"{there}", ct);
            return ($"{there}", now);
        }
        var made = await Send(HttpMethod.Post, "/api/volumes", new { comicvine_id = int.Parse(r.Work), root_folder_id = await RootAsync(ct), monitor = true, monitoring_scheme = "all", monitor_new_issues = true, auto_search = true }, ct, 120);
        return (Text(made?["result"]?["id"]) ?? throw Refused("no id"), new Progress(Steps.Searching));
    }

    public override async Task<Progress> FollowAsync(string key, CancellationToken ct)
    {
        var v = (await Send(HttpMethod.Get, $"/api/volumes/{key}", null, ct, 30))?["result"];
        var queue = (await Send(HttpMethod.Get, "/api/activity/queue", null, ct, 30))?["result"] as JsonArray ?? [];
        var mine = queue.Where(q => Text(q?["volume_id"]) == key && Text(q!["status"]) is not ("failed" or "canceled")).ToList();
        if (mine.Count > 0 && mine.All(q => Text(q!["status"]) == "importing")) return new Progress(Steps.Importing);
        return Count(Number(v?["issues_downloaded"]) ?? 0, Number(v?["issue_count"]) ?? 0, mine.Count > 0);
    }

    public override Task AgainAsync(string key, CancellationToken ct) => Send(HttpMethod.Post, "/api/system/tasks", new { cmd = "auto_search", volume_id = int.Parse(key) }, ct, 30);
    public override Task StopAsync(string key, CancellationToken ct) => Send(HttpMethod.Put, $"/api/volumes/{key}", new { monitored = false }, ct, 30);

    public override async Task<string> CheckAsync(CancellationToken ct)
    {
        var version = Text((await Send(HttpMethod.Get, "/api/system/about", null, ct, 12))?["result"]?["version"]) ?? throw new ServiceException("Ce n'est pas Kapowarr qui répond à cette adresse.");
        await RootAsync(ct);
        return version.TrimStart('v', 'V');
    }
}

/// <summary>Mylar3: comics too. Its answers are always "200", with what went wrong inside.</summary>
public class MylarClient(IHttpClientFactory http, Link link) : SeriesClient(http, "mylar", "Mylar3", link)
{
    protected override void Sign(HttpRequestMessage m) => Query(m, "apikey", Link.Key);
    protected override bool Fine(string text) => text is "OK" or "\"OK\"";

    private async Task<JsonNode?> Ask(string cmd, CancellationToken ct, int seconds = 60)
    {
        var json = await Send(HttpMethod.Get, $"/api?cmd={cmd}", null, ct, seconds);
        if (json is not JsonObject o || Text(o["success"]) is not "false") return json is JsonObject d && d["data"] is { } data ? data : json;
        var said = Text(o["error"]?["message"]);
        throw said?.Contains("API key", StringComparison.OrdinalIgnoreCase) == true ? new ServiceException("Mylar3 refuse la clé.") : Refused(said);
    }

    public override async Task<List<Found>> SearchAsync(string q, CancellationToken ct) =>
        (await Ask($"findComic&name={Uri.EscapeDataString(q)}", ct, 90) as JsonArray ?? []).Where(c => Text(c?["comicid"]) != null && Text(c!["name"]) != null).Take(20)
            .Select(c => new Found(Id, Text(c!["comicid"])!, Text(c["name"])!, null, Number(c["comicyear"]), Https(Text(c["comicthumb"]) ?? Text(c["comicimage"])), null, Text(c["publisher"]), [Types.Comic], null) { Parts = Number(c["issues"]) }).ToList();

    public override async Task<(string Key, Progress Progress)> AddAsync(BookRequest r, CancellationToken ct)
    {
        await Ask($"addComic&id={Uri.EscapeDataString(r.Work)}", ct, 120);
        return (r.Work, new Progress(Steps.Searching));
    }

    public override async Task<Progress> FollowAsync(string key, CancellationToken ct)
    {
        var json = await Ask($"getComic&id={Uri.EscapeDataString(key)}", ct, 30);
        // Added a moment ago: it reads the page of the series first.
        if (json?["comic"] is not JsonArray { Count: > 0 } || json["issues"] is not JsonArray { Count: > 0 } issues) return new Progress(Steps.Searching);
        var by = issues.Select(i => Text(i?["status"]) ?? "").ToList();
        var have = by.Count(s => s is "Downloaded" or "Archived" or "Read");
        // It only looks for the issues it was told to want.
        if (have == 0 && !by.Any(s => s is "Wanted" or "Snatched" or "Failed")) return new Progress(Steps.Attention, "unwanted");
        return Count(have, by.Count, by.Any(s => s == "Snatched"));
    }

    public override async Task AgainAsync(string key, CancellationToken ct)
    {
        var json = await Ask($"getComic&id={Uri.EscapeDataString(key)}", ct, 30);
        foreach (var i in (json?["issues"] as JsonArray ?? []).Where(i => Text(i?["status"]) is "Skipped" or "Failed" or "Wanted").Take(3))
            if (Text(i!["id"]) is { } issue) await Ask($"queueIssue&id={issue}", ct, 120);
    }

    public override Task StopAsync(string key, CancellationToken ct) => Ask($"pauseComic&id={Uri.EscapeDataString(key)}", ct, 30);

    public override async Task<string> CheckAsync(CancellationToken ct) =>
        (await Ask("getVersion", ct, 12)) is JsonObject v && v.ContainsKey("current_version") ? (Text(v["current_version"]) ?? "") is { Length: 40 } commit ? commit[..7] : Text(v["current_version"]) ?? ""
            : throw new ServiceException("Ce n'est pas Mylar3 qui répond à cette adresse.");
}

/// <summary>Suwayomi: manga, from the sources that its owner added to it. Everything goes through its GraphQL address.</summary>
public class SuwayomiClient(IHttpClientFactory http, Link link) : SeriesClient(http, "suwayomi", "Suwayomi", link)
{
    private static readonly ConcurrentDictionary<string, (string Token, DateTime Until)> Tokens = new();
    private string? _token;
    private string Who => $"{Link.Url}|{Link.User}|{Link.Password}";

    protected override void Sign(HttpRequestMessage m)
    {
        if (_token != null) m.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _token);
        else Basic(m, Link.User, Link.Password);
    }

    private async Task<JsonNode?> Ask(string query, object? variables, CancellationToken ct, int seconds = 60)
    {
        if (!string.IsNullOrEmpty(Link.User) && _token == null)
        {
            if (Tokens.TryGetValue(Who, out var t) && t.Until > DateTime.UtcNow) _token = t.Token;
            else
                // Its three ways to sign in: this one gives a token, the older one takes the name and the password each time.
                try
                {
                    var login = await Send(HttpMethod.Post, "/api/graphql", new { query = "mutation($u:String!,$p:String!){login(input:{username:$u,password:$p}){accessToken}}", variables = new { u = Link.User, p = Link.Password ?? "" } }, ct, 20);
                    if (Text(login?["data"]?["login"]?["accessToken"]) is { } token) { _token = token; Tokens[Who] = (token, DateTime.UtcNow.AddMinutes(3)); }
                }
                catch (ServiceException) { /* the question itself says it better */ }
        }
        var json = await Send(HttpMethod.Post, "/api/graphql", new { query, variables }, ct, seconds);
        if (json?["errors"] is JsonArray { Count: > 0 } errors)
        {
            var said = Text(errors[0]?["message"]);
            throw said?.Contains("nauthorized", StringComparison.OrdinalIgnoreCase) == true ? new ServiceException("Suwayomi refuse ce nom ou ce mot de passe.") : Refused(said);
        }
        return json?["data"] ?? throw new ServiceException("Ce n'est pas Suwayomi qui répond à cette adresse.");
    }

    public override async Task<List<Found>> SearchAsync(string q, CancellationToken ct)
    {
        var wanted = (Link.Option ?? "").Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries).Select(l => l.ToLowerInvariant()).ToHashSet();
        var data = await Ask("{sources{nodes{id lang displayName isNsfw}}}", null, ct, 30);
        // "0" is its own folder. 18+ sources are left out: a page of requests is for the whole house.
        var sources = (data?["sources"]?["nodes"] as JsonArray ?? []).Where(s => Text(s?["id"]) is { } id && id != "0" && !Flag(s!["isNsfw"])
            && (wanted.Count == 0 || Text(s["lang"])?.ToLowerInvariant() is not { } lang || lang is "all" or "other" || wanted.Contains(lang) || wanted.Contains(lang.Split('-')[0]))).Take(12).ToList();
        if (sources.Count == 0) throw new ServiceException("Suwayomi n'a pas encore de source pour ces langues.");
        using var gate = new SemaphoreSlim(4);
        var asked = await Task.WhenAll(sources.Select(async s =>
        {
            await gate.WaitAsync(ct);
            try
            {
                var found = await Ask("mutation($s:LongString!,$q:String){fetchSourceManga(input:{source:$s,type:SEARCH,page:1,query:$q}){mangas{id title author}}}", new { s = Text(s!["id"]), q }, ct, 25);
                return (found?["fetchSourceManga"]?["mangas"] as JsonArray ?? []).Where(m => Text(m?["id"]) != null && Text(m!["title"]) != null).Take(5)
                    .Select(m => new Found(Id, Text(m!["id"])!, Text(m["title"])!, Text(m["author"]), null, $"suwayomi:{Text(m["id"])}", null, Text(s["displayName"]), [Types.Manga], null)).ToList();
            }
            // One source that is down does not hide the others.
            catch (ServiceException) { return []; }
            finally { gate.Release(); }
        }));
        return Enumerable.Range(0, 5).SelectMany(i => asked.Where(a => i < a.Count).Select(a => a[i])).Take(24).ToList();
    }

    public override async Task<(string Key, Progress Progress)> AddAsync(BookRequest r, CancellationToken ct)
    {
        var id = int.Parse(r.Work);
        await Ask("mutation($id:Int!){updateManga(input:{id:$id,patch:{inLibrary:true}}){manga{id}}}", new { id }, ct);
        await AgainAsync(r.Work, ct);
        return (r.Work, new Progress(Steps.Searching));
    }

    public override async Task AgainAsync(string key, CancellationToken ct)
    {
        var id = int.Parse(key);
        var data = await Ask("mutation($id:Int!){fetchChapters(input:{mangaId:$id}){chapters{id isDownloaded}}}", new { id }, ct, 120);
        var ids = (data?["fetchChapters"]?["chapters"] as JsonArray ?? []).Where(c => !Flag(c?["isDownloaded"])).Select(c => Number(c?["id"])).OfType<int>().ToArray();
        if (ids.Length == 0) return;
        await Ask("mutation($ids:[Int!]!){enqueueChapterDownloads(input:{ids:$ids}){downloadStatus{state}} startDownloader(input:{}){downloadStatus{state}}}", new { ids }, ct, 120);
    }

    public override async Task<Progress> FollowAsync(string key, CancellationToken ct)
    {
        var data = await Ask("query($id:Int!){manga(id:$id){downloadCount chapters{totalCount}} downloadStatus{queue{state manga{id}}}}", new { id = int.Parse(key) }, ct, 30);
        var mine = (data?["downloadStatus"]?["queue"] as JsonArray ?? []).Where(d => Text(d?["manga"]?["id"]) == key).Select(d => Text(d!["state"])).ToList();
        var have = Number(data?["manga"]?["downloadCount"]) ?? 0;
        if (have == 0 && mine.Count > 0 && mine.All(s => s == "ERROR")) return new Progress(Steps.Attention, "source");
        return Count(have, Number(data?["manga"]?["chapters"]?["totalCount"]) ?? 0, mine.Any(s => s is "QUEUED" or "DOWNLOADING"));
    }

    public override async Task StopAsync(string key, CancellationToken ct)
    {
        var id = int.Parse(key);
        var data = await Ask("query($id:Int!){manga(id:$id){chapters{nodes{id isDownloaded}}}}", new { id }, ct, 30);
        var ids = (data?["manga"]?["chapters"]?["nodes"] as JsonArray ?? []).Where(c => !Flag(c?["isDownloaded"])).Select(c => Number(c?["id"])).OfType<int>().ToArray();
        if (ids.Length > 0) await Ask("mutation($ids:[Int!]!){dequeueChapterDownloads(input:{ids:$ids}){downloadStatus{state}}}", new { ids }, ct);
        await Ask("mutation($id:Int!){updateManga(input:{id:$id,patch:{inLibrary:false}}){manga{id}}}", new { id }, ct);
    }

    public override async Task<string> CheckAsync(CancellationToken ct)
    {
        var data = await Ask("{aboutServer{name version} sources{totalCount}}", null, ct, 12);
        return Text(data?["aboutServer"]?["version"])?.TrimStart('v') ?? "";
    }

    /// <summary>The picture of a series, asked for by the server: the browser cannot sign in to Suwayomi.</summary>
    public async Task<(byte[] Data, string Type)?> CoverAsync(int id, CancellationToken ct) { await Ask("{sources{totalCount}}", null, ct, 12); return await Picture($"/api/v1/manga/{id}/thumbnail", ct); }
}

/// <summary>Uchiyomi: manga, with a token of the kind "write".</summary>
public class UchiyomiClient(IHttpClientFactory http, Link link) : SeriesClient(http, "uchiyomi", "Uchiyomi", link)
{
    protected override void Sign(HttpRequestMessage m) => m.Headers.TryAddWithoutValidation("Authorization", "Bearer " + Link.Key);

    public override async Task<List<Found>> SearchAsync(string q, CancellationToken ct) =>
        ((await Send(HttpMethod.Get, $"/api/sources/find?q={Uri.EscapeDataString(q)}", null, ct, 120))?["content"] as JsonArray ?? []).Where(f => Text(f?["sourceId"]) != null && Text(f!["title"]) != null).Take(20)
            .Select(f => new Found(Id, $"{Text(f!["source"])}|{Text(f["sourceId"])}", Text(f["title"])!, null, null, Https(Text(f["coverUrl"])), null, Text(f["name"]), [Types.Manga], null)).ToList();

    public override async Task<(string Key, Progress Progress)> AddAsync(BookRequest r, CancellationToken ct)
    {
        var at = r.Work.Split('|', 2);
        var made = await Send(HttpMethod.Post, "/api/sources/add", new { source = at[0], sourceId = at[1], autoUpdate = true }, ct, 120);
        return (Text(made?["folder"]) ?? throw Refused("no folder"), Flag(made?["started"]) ? new Progress(Steps.Downloading) : new Progress(Steps.Arrived));
    }

    public override async Task<Progress> FollowAsync(string key, CancellationToken ct)
    {
        var job = ((await Send(HttpMethod.Get, "/api/sources/jobs", null, ct, 30))?["content"] as JsonArray ?? []).FirstOrDefault(j => Text(j?["folder"]) == key);
        // It keeps a finished download for a day, and a failed one until it is seen to: gone means done.
        if (job == null) return new Progress(Steps.Arrived);
        int have = Number(job["done"]) ?? 0, all = Number(job["total"]) ?? 0;
        return Text(job["status"]) == "error" ? new Progress(have > 0 ? Steps.Attention : Steps.Failed, Text(job["reason"])) : Count(have, all, Text(job["status"]) == "downloading");
    }

    /// <summary>Adding it again only fetches what is missing: the request is sent anew.</summary>
    public override Task AgainAsync(string key, CancellationToken ct) => throw new NotFoundException(Name, null);

    public override async Task StopAsync(string key, CancellationToken ct)
    {
        try { await Send(HttpMethod.Post, $"/api/sources/jobs/{Uri.EscapeDataString(key)}/cancel", new { }, ct, 30); }
        catch (ServiceException e) when (e.Detail is "not_running" or "running") { }
    }

    public override async Task<string> CheckAsync(CancellationToken ct)
    {
        var json = await Send(HttpMethod.Get, "/api/sources", null, ct, 12);
        return json is JsonArray || json?["content"] is JsonArray ? "" : throw new ServiceException("Ce n'est pas Uchiyomi qui répond à cette adresse.");
    }
}

/// <summary>KamiYomu: manga, through the public address of its API.</summary>
public class KamiYomuClient(IHttpClientFactory http, Link link) : SeriesClient(http, "kamiyomu", "KamiYomu", link)
{
    private const string Api = "/public/api/v1";
    protected override void Sign(HttpRequestMessage m) => Basic(m, Link.User, Link.Password);

    public override async Task<List<Found>> SearchAsync(string q, CancellationToken ct)
    {
        var agents = await Send(HttpMethod.Get, $"{Api}/crawleragent?limit=12", null, ct, 20) as JsonArray ?? [];
        if (agents.Count == 0) throw new ServiceException("KamiYomu n'a pas encore de source.");
        var asked = await Task.WhenAll(agents.Select(async a =>
        {
            try
            {
                var json = await Send(HttpMethod.Get, $"{Api}/crawleragent/{Text(a?["id"])}/list-downloadable-content?limit=8&search={Uri.EscapeDataString(q)}", null, ct, 60);
                return (json?["data"] as JsonArray ?? []).Where(m => Text(m?["id"]) != null && Text(m!["title"]) != null && Text(m["isFamilySafe"]) != "false").Take(6)
                    .Select(m => new Found(Id, $"{Text(a!["id"])}|{Text(m!["id"])}", Text(m["title"])!, Text((m["authors"] as JsonArray)?.FirstOrDefault()), Number(m["year"]), Https(Text(m["coverUrl"])), null, Text(a["displayName"]), [Types.Manga], null)).ToList();
            }
            catch (ServiceException) { return []; }
        }));
        return asked.SelectMany(a => a).Take(24).ToList();
    }

    public override async Task<(string Key, Progress Progress)> AddAsync(BookRequest r, CancellationToken ct)
    {
        var at = r.Work.Split('|', 2);
        var made = await Send(HttpMethod.Post, $"{Api}/crawleragent/download-content", new { crawlerAgentId = at[0], mangaId = at[1] }, ct, 120);
        return (Text(made?["libraryId"]) ?? throw Refused("no id"), new Progress(Steps.Searching));
    }

    private async Task<List<(string Id, string Status)>> ChaptersAsync(string key, CancellationToken ct) =>
        (await Send(HttpMethod.Get, $"{Api}/collection/{key}/chapters?limit=5000", null, ct, 60) as JsonArray ?? []).Select(c => (Text(c?["chapterDownloadId"]) ?? "", Text(c?["downloadStatus"]) ?? "")).ToList();

    public override async Task<Progress> FollowAsync(string key, CancellationToken ct)
    {
        var all = await ChaptersAsync(key, ct);
        return Count(all.Count(c => c.Status is "Completed" or "3"), all.Count, all.Any(c => c.Status is "InProgress" or "Scheduled" or "ToBeRescheduled" or "0" or "1" or "2"));
    }

    public override async Task AgainAsync(string key, CancellationToken ct)
    {
        foreach (var c in (await ChaptersAsync(key, ct)).Where(c => c.Status is "Cancelled" or "4").Take(300)) await Send(HttpMethod.Patch, $"{Api}/collection/{key}/chapters/{c.Id}/reschedule", null, ct, 30);
    }

    public override async Task StopAsync(string key, CancellationToken ct)
    {
        foreach (var c in (await ChaptersAsync(key, ct)).Where(c => c.Status is not ("Completed" or "Cancelled" or "3" or "4")).Take(300)) await Send(HttpMethod.Patch, $"{Api}/collection/{key}/chapters/{c.Id}/cancel", null, ct, 30);
    }

    public override async Task<string> CheckAsync(CancellationToken ct) =>
        await Send(HttpMethod.Get, $"{Api}/crawleragent?limit=1", null, ct, 12) is JsonArray ? "" : throw new ServiceException("Ce n'est pas KamiYomu qui répond à cette adresse.");
}
