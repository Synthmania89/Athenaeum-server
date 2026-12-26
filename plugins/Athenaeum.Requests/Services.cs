using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Athenaeum.Requests;

/// <summary>A message for the person, in French; the interface has the English one.</summary>
public class ServiceException(string message, string? detail = null) : Exception(message)
{
    public string? Detail { get; } = detail;
}

/// <summary>A book found by a service. <see cref="Payload"/> stays on the server.</summary>
public record Found(string Service, string Work, string Title, string? Author, int? Year, string? Cover, string? Series, string? Source, string[] Types, JsonElement? Payload)
{
    /// <summary>A whole series: how many volumes or chapters it has, when the service says so.</summary>
    public int? Parts { get; init; }
}

/// <summary>Where a request stands at the service.</summary>
public record Progress(string Status, string? Detail = null);

/// <summary>Shared HTTP part of both services: clear errors, JSON in and out.</summary>
public abstract class ServiceClient(IHttpClientFactory http, string name, string url)
{
    public string Name => name;
    protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    protected abstract void Sign(HttpRequestMessage m);
    /// <summary>An answer that is not JSON and still means "done".</summary>
    protected virtual bool Fine(string text) => false;

    /// <summary>A picture that the browser could not ask for itself. Null: there is none.</summary>
    protected async Task<(byte[] Data, string Type)?> Picture(string path, CancellationToken ct)
    {
        using var client = http.CreateClient("requests");
        client.Timeout = TimeSpan.FromSeconds(20);
        client.MaxResponseContentBufferSize = 12_000_000;
        using var m = new HttpRequestMessage(HttpMethod.Get, url.TrimEnd('/') + path);
        Sign(m);
        try
        {
            using var r = await client.SendAsync(m, ct);
            return r.IsSuccessStatusCode && r.Content.Headers.ContentType?.MediaType is "image/jpeg" or "image/png" or "image/webp" or "image/avif" or "image/gif"
                ? (await r.Content.ReadAsByteArrayAsync(ct), r.Content.Headers.ContentType!.MediaType!) : null;
        }
        catch (HttpRequestException) { return null; }
    }

    protected async Task<JsonNode?> Send(HttpMethod method, string path, object? body, CancellationToken ct, int seconds = 60)
    {
        if (!Uri.TryCreate(url.TrimEnd('/') + path, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            throw new ServiceException($"L'adresse de {name} n'est pas valide.", url);
        using var client = http.CreateClient("requests");
        client.Timeout = TimeSpan.FromSeconds(seconds);
        using var m = new HttpRequestMessage(method, uri);
        m.Headers.Accept.ParseAdd("application/json");
        Sign(m);
        // As text, so that its length is said: not every small server takes a body that comes in pieces.
        if (body != null) m.Content = new StringContent(body is JsonNode n ? n.ToJsonString() : JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json");
        HttpResponseMessage r;
        string text;
        try { r = await client.SendAsync(m, ct); text = await r.Content.ReadAsStringAsync(ct); }
        catch (HttpRequestException e) { throw new ServiceException($"{name} ne répond pas.", $"{uri.GetLeftPart(UriPartial.Authority)}: {e.Message}"); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new ServiceException($"{name} met trop de temps à répondre."); }
        using (r)
        {
            if (r.StatusCode is HttpStatusCode.Unauthorized) throw new ServiceException($"{name} refuse la clé.");
            JsonNode? json = null;
            if (r.IsSuccessStatusCode && Fine(text.Trim())) return null;
            try { json = text.Length > 0 ? JsonNode.Parse(text) : null; }
            catch (JsonException) when (!r.IsSuccessStatusCode) { }
            catch (JsonException) { throw new ServiceException($"Ce n'est pas {name} qui répond à cette adresse.", url); }
            if (r.IsSuccessStatusCode) return json;
            var said = Said(json);
            if (r.StatusCode is HttpStatusCode.Forbidden) throw new ServiceException($"La clé de {name} n'a pas les droits nécessaires.", said);
            if (r.StatusCode is HttpStatusCode.NotFound) throw new NotFoundException(name, said);
            throw new ServiceException($"{name} a refusé.", said ?? $"HTTP {(int)r.StatusCode}");
        }
    }

    /// <summary>Error texts: Shelfarr {"errors": [...]}, Readarr {"message"} or [{"errorMessage"}].</summary>
    private static string? Said(JsonNode? json)
    {
        try
        {
            if (json is JsonArray list) return Join(list.Select(x => (string?)x?["errorMessage"]));
            if (json is not JsonObject o) return null;
            if (o["errors"] is JsonArray errors) return Join(errors.Select(x => x is JsonValue ? x.ToString() : null));
            if (o["errors"] is JsonObject fields) return Join(fields.Select(f => f.Value?.ToJsonString()));
            // Kapowarr names the setting it lacks beside its error.
            if (o["result"] is JsonObject about && about["key"] is JsonValue key) return $"{o["error"]}: {key}";
            return (string?)o["message"] ?? (string?)o["error"] ?? (string?)o["title"];
        }
        catch (InvalidOperationException) { return null; }
        static string? Join(IEnumerable<string?> parts) { var s = string.Join(" ", parts.Where(p => !string.IsNullOrWhiteSpace(p))); return s.Length > 0 ? s[..Math.Min(300, s.Length)] : null; }
    }

    protected static string? Text(JsonNode? n) => n is JsonValue v ? v.ToString() is { Length: > 0 } s ? s : null : null;
    protected static int? Number(JsonNode? n) => int.TryParse(Text(n), out var i) ? i : null;
    protected static bool Flag(JsonNode? n) => Text(n) is "true" or "True";
    protected static string? Https(string? cover) => cover == null ? null : cover.StartsWith("//") ? "https:" + cover
        : cover.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? "https://" + cover[7..] : cover.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? cover : null;
}

public class NotFoundException(string name, string? detail) : ServiceException($"{name} ne connaît plus cette demande.", detail);

/// <summary>Shelfarr (https://github.com/Pedro-Revez-Silva/shelfarr), REST API v1 with a bearer token.</summary>
public class ShelfarrClient(IHttpClientFactory http, string url, string key, string? user) : ServiceClient(http, "Shelfarr", url)
{
    protected override void Sign(HttpRequestMessage m) => m.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);

    public async Task<List<Found>> SearchAsync(string q, CancellationToken ct)
    {
        var json = await Send(HttpMethod.Get, $"/api/v1/search?limit=20&q={Uri.EscapeDataString(q)}", null, ct);
        var list = new List<Found>();
        foreach (var r in json?["results"] as JsonArray ?? [])
        {
            if (Text(r?["work_id"]) is not { } work || Text(r?["title"]) is not { } title) continue;
            // A whole series or author ("collection") is a different kind of request: ask for it in Shelfarr.
            if (Text(r!["collection_id"]) != null) continue;
            var types = (r["available_book_types"] as JsonArray)?.Select(Text).OfType<string>().Where(t => Types.All.Contains(t)).ToArray() ?? [Types.Ebook, Types.Audiobook];
            var payload = new JsonObject();
            foreach (var k in new[] { "title", "author", "cover_url", "year", "content_kind", "issue_number", "release_date" }) if (r[k] is { } v) payload[k] = v.DeepClone();
            if (r["series_name"] is { } sn) payload["series"] = sn.DeepClone();
            if (r["series_position"] is { } sp) payload["series_position"] = sp.DeepClone();
            if (r["sources"] is JsonArray sources) payload["source_work_ids"] = new JsonArray(sources.Select(s => Text(s?["work_id"])).OfType<string>().Distinct().Select(s => (JsonNode)s!).ToArray());
            list.Add(new Found("shelfarr", work, title, Text(r["author"]), Number(r["year"]), Https(Text(r["cover_url"])),
                Text(r["series_name"]) is { } s ? Text(r["series_position"]) is { } p ? $"{s} #{p}" : s : null, Text(r["source_name"]), types, JsonSerializer.SerializeToElement(payload)));
        }
        return list;
    }

    /// <summary>Id of the request; null when Shelfarr queued it and will create it in a moment.</summary>
    public async Task<(int? Id, Progress Progress)> CreateAsync(BookRequest r, CancellationToken ct)
    {
        var body = r.Payload is { } p ? JsonNode.Parse(p.GetRawText()) as JsonObject ?? [] : [];
        body["work_id"] = r.Work;
        body["book_types"] = new JsonArray(r.Type);
        body["external_source"] = "athenaeum";
        body["external_user_id"] = r.UserId.ToString();
        body["notes"] = $"Athenaeum: {r.UserName}";
        if (r.Language != null) body["language"] = r.Language;
        if (!string.IsNullOrWhiteSpace(user)) body["username"] = user;
        JsonNode? json;
        try { json = await Send(HttpMethod.Post, "/api/v1/requests", body, ct); }
        catch (NotFoundException e) { throw new ServiceException("Shelfarr ne trouve pas le compte à qui attribuer la demande : indiquez-le dans les réglages du plugin.", e.Detail); }
        var made = (json?["requests"] as JsonArray)?.FirstOrDefault();
        return made != null ? (Number(made["id"]), Read(made)) : (null, new Progress(Steps.Searching));
    }

    /// <summary>The latest requests in one call: id, work and where they stand.</summary>
    public async Task<List<(int Id, string? Work, string? Type, Progress Progress)>> LatestAsync(CancellationToken ct)
    {
        var json = await Send(HttpMethod.Get, "/api/v1/requests?limit=100", null, ct, 30);
        return (json?["requests"] as JsonArray ?? []).Where(r => Number(r?["id"]) != null)
            .Select(r => (Number(r!["id"])!.Value, Text(r["book"]?["work_id"]), Text(r["book"]?["book_type"]), Read(r))).ToList();
    }

    public async Task<Progress> GetAsync(int id, CancellationToken ct) => Read(await Send(HttpMethod.Get, $"/api/v1/requests/{id}", null, ct, 30));
    public Task CancelAsync(int id, CancellationToken ct) => Send(HttpMethod.Delete, $"/api/v1/requests/{id}", null, ct, 30);
    public async Task<Progress> RetryAsync(int id, CancellationToken ct) => Read(await Send(HttpMethod.Post, $"/api/v1/requests/{id}/retry", null, ct, 30));

    /// <summary>Both rights the plugin needs: reading requests and searching.</summary>
    public async Task<string> CheckAsync(CancellationToken ct)
    {
        var json = await Send(HttpMethod.Get, "/api/v1/requests?limit=1", null, ct, 12);
        if (json?["requests"] is not JsonArray) throw new ServiceException("Ce n'est pas Shelfarr qui répond à cette adresse.");
        try { await Send(HttpMethod.Get, "/api/v1/search?q=", null, ct, 12); }
        catch (ServiceException e) when (e.Message == "Shelfarr a refusé.") { /* an empty search is refused only once the right is there */ }
        return "";
    }

    internal static Progress Read(JsonNode? r)
    {
        var attention = Flag(r?["attention_needed"]);
        var detail = Text(r?["issue_description"]);
        return Text(r?["status"]) switch
        {
            "completed" => new Progress(Steps.Arrived),
            "failed" => new Progress(Steps.Failed, detail),
            "downloading" => attention ? new Progress(Steps.Attention, detail) : new Progress(Steps.Downloading),
            "processing" => attention ? new Progress(Steps.Attention, detail) : new Progress(Steps.Importing),
            "awaiting_purchase" => new Progress(Steps.Attention, detail ?? "awaiting_purchase"),
            "not_found" => new Progress(Steps.NotFound, detail),
            _ => attention ? new Progress(Steps.Attention, detail) : new Progress(Steps.Searching),
        };
    }
}

/// <summary>Readarr and its forks, API v1 with X-Api-Key; books are added the way its own "Add new" page does.</summary>
public class ReadarrClient(IHttpClientFactory http, string service, string url, string key, string? root, string? quality, string? metadata) : ServiceClient(http, "Readarr", url)
{
    protected override void Sign(HttpRequestMessage m) => m.Headers.TryAddWithoutValidation("X-Api-Key", key);

    public async Task<List<Found>> SearchAsync(string q, string[] types, CancellationToken ct)
    {
        var json = await Send(HttpMethod.Get, $"/api/v1/search?term={Uri.EscapeDataString(q)}", null, ct, 90);
        var list = new List<Found>();
        foreach (var r in json as JsonArray ?? [])
        {
            if (r?["book"] is not JsonObject book || Text(r["foreignId"]) is not { } work || Text(book["title"]) is not { } title) continue;
            var payload = (JsonObject)book.DeepClone();
            // Readarr only looks at the edition it marked; some books have hundreds.
            if (payload["editions"] is JsonArray editions) payload["editions"] = new JsonArray(editions.Where(e => Flag(e?["monitored"])).Take(1).Select(e => e!.DeepClone()).ToArray());
            list.Add(new Found(service, work, title, Text(book["author"]?["authorName"]), DateTime.TryParse(Text(book["releaseDate"]), out var d) && d.Year > 1 ? d.Year : null,
                Https(Text(book["remoteCover"])), Text(book["seriesTitle"])?.Split(';')[0].Trim() is { Length: > 0 } s ? s : null, "Readarr", types, JsonSerializer.SerializeToElement(payload)));
            if (list.Count == 20) break;
        }
        return list;
    }

    public async Task<(int? Id, Progress Progress)> CreateAsync(BookRequest r, CancellationToken ct)
    {
        var book = r.Payload is { } p ? JsonNode.Parse(p.GetRawText()) as JsonObject : null;
        if (book?["author"] is not JsonObject author) throw new ServiceException("Readarr a refusé.", "no author");
        // Readarr downloads nothing for an author it does not watch, and watching him could bring his other books: not ours to decide.
        if (Number(author["id"]) is > 0 && !Flag(author["monitored"])) throw new ServiceException("Readarr ne surveille pas cet auteur : activez-le dans Readarr.", Text(author["authorName"]));
        // Already in Readarr (an author it follows): watch it and search now.
        if (Number(book["id"]) is > 0 and { } known)
        {
            await Send(HttpMethod.Put, "/api/v1/book/monitor", new { bookIds = new[] { known }, monitored = true }, ct);
            var there = await GetAsync(known, [], ct);
            if (there.Status != Steps.Arrived) await SearchNow(known, ct);
            return (known, there);
        }
        if (Number(author["id"]) is not > 0)
        {
            var (path, q, m) = await DefaultsAsync(ct);
            author["rootFolderPath"] = path;
            author["qualityProfileId"] = q;
            author["metadataProfileId"] = m;
            author["monitored"] = true;
            author["monitorNewItems"] = "none";
            author["tags"] = new JsonArray();
            // Only this book, not everything the author wrote.
            author["addOptions"] = new JsonObject { ["booksToMonitor"] = new JsonArray(r.Work), ["searchForMissingBooks"] = false };
        }
        book["monitored"] = true;
        book["addOptions"] = new JsonObject { ["searchForNewBook"] = true };
        var made = await Send(HttpMethod.Post, "/api/v1/book", book, ct, 120);
        return (Number(made?["id"]), new Progress(Steps.Searching));
    }

    /// <summary>Folder and profiles for a new author: the ones named in the settings, else those of the first root folder.</summary>
    private async Task<(string Path, int Quality, int Metadata)> DefaultsAsync(CancellationToken ct)
    {
        var folders = (await Send(HttpMethod.Get, "/api/v1/rootfolder", null, ct, 20) as JsonArray ?? []).OfType<JsonObject>().ToList();
        if (folders.Count == 0) throw new ServiceException("Readarr n'a pas de dossier racine.");
        static string Same(string? s) => (s ?? "").Replace('\\', '/').TrimEnd('/').ToLowerInvariant();
        var folder = string.IsNullOrWhiteSpace(root) ? folders[0] : folders.FirstOrDefault(f => Same(Text(f["path"])) == Same(root) || Same(Text(f["name"])) == Same(root))
            ?? throw new ServiceException("Readarr n'a pas ce dossier racine.", root);
        async Task<int> Profile(string path, string? wanted, int? usual)
        {
            var all = (await Send(HttpMethod.Get, path, null, ct, 20) as JsonArray ?? []).OfType<JsonObject>().ToList();
            if (!string.IsNullOrWhiteSpace(wanted))
                return Number(all.FirstOrDefault(x => Same(Text(x["name"])) == Same(wanted))?["id"]) ?? throw new ServiceException("Readarr n'a pas ce profil.", wanted);
            // "None" is Readarr's own profile for "import nothing": never by default.
            return all.Any(x => Number(x["id"]) == usual) ? usual!.Value : Number((all.FirstOrDefault(x => Text(x["name"]) != "None") ?? all.FirstOrDefault())?["id"]) ?? throw new ServiceException("Readarr n'a pas de profil.");
        }
        return (Text(folder["path"])!, await Profile("/api/v1/qualityprofile", quality, Number(folder["defaultQualityProfileId"])), await Profile("/api/v1/metadataprofile", metadata, Number(folder["defaultMetadataProfileId"])));
    }

    public Task SearchNow(int id, CancellationToken ct) => Send(HttpMethod.Post, "/api/v1/command", new { name = "BookSearch", bookIds = new[] { id } }, ct, 30);

    /// <summary>Downloads in progress, by book.</summary>
    public async Task<Dictionary<int, Progress>> QueueAsync(CancellationToken ct)
    {
        var json = await Send(HttpMethod.Get, "/api/v1/queue?page=1&pageSize=200", null, ct, 30);
        var map = new Dictionary<int, Progress>();
        foreach (var q in json?["records"] as JsonArray ?? [])
        {
            if (Number(q?["bookId"]) is not { } id) continue;
            var message = Text(q!["errorMessage"]) ?? Text((q["statusMessages"] as JsonArray)?.FirstOrDefault()?["messages"]?[0]);
            map[id] = Text(q["trackedDownloadState"]) switch
            {
                "importFailed" or "downloadFailed" or "downloadFailedPending" => new Progress(Steps.Attention, message),
                "importPending" or "importing" or "imported" => Text(q["trackedDownloadStatus"]) is "warning" or "error" ? new Progress(Steps.Attention, message) : new Progress(Steps.Importing),
                _ => Text(q["trackedDownloadStatus"]) == "error" ? new Progress(Steps.Attention, message) : new Progress(Steps.Downloading),
            };
        }
        return map;
    }

    public async Task<Progress> GetAsync(int id, Dictionary<int, Progress> queue, CancellationToken ct)
    {
        var book = await Send(HttpMethod.Get, $"/api/v1/book/{id}", null, ct, 30);
        if (Number(book?["statistics"]?["bookFileCount"]) > 0) return new Progress(Steps.Arrived);
        return queue.GetValueOrDefault(id) ?? new Progress(Steps.Searching);
    }

    /// <summary>Stops watching the book; Readarr keeps it in its list.</summary>
    public Task CancelAsync(int id, CancellationToken ct) => Send(HttpMethod.Put, "/api/v1/book/monitor", new { bookIds = new[] { id }, monitored = false }, ct, 30);

    public async Task<string> CheckAsync(CancellationToken ct)
    {
        var json = await Send(HttpMethod.Get, "/api/v1/system/status", null, ct, 12);
        var app = Text(json?["appName"]);
        if (app is "Sonarr" or "Radarr" or "Lidarr" or "Prowlarr") throw new ServiceException("Ce n'est pas Readarr qui répond à cette adresse.", app);
        if (Text(json?["version"]) is not { } version) throw new ServiceException("Ce n'est pas Readarr qui répond à cette adresse.");
        await DefaultsAsync(ct);
        return version;
    }

    public const string HookName = "Athenaeum";

    public async Task<bool> HasHookAsync(string address, CancellationToken ct) =>
        (await Send(HttpMethod.Get, "/api/v1/notification", null, ct, 12) as JsonArray ?? []).Any(n => Text(n?["name"]) == HookName
            && (n!["fields"] as JsonArray ?? []).Any(f => Text(f?["name"]) == "url" && Text(f!["value"])?.StartsWith(address, StringComparison.OrdinalIgnoreCase) == true));

    /// <summary>Creates (or corrects) the "Athenaeum" webhook; Readarr calls it once before saving it.</summary>
    public async Task ConnectAsync(string hook, string password, CancellationToken ct)
    {
        var existing = (await Send(HttpMethod.Get, "/api/v1/notification", null, ct, 20) as JsonArray ?? []).FirstOrDefault(n => Text(n?["name"]) == HookName);
        var model = (existing ?? (await Send(HttpMethod.Get, "/api/v1/notification/schema", null, ct, 20) as JsonArray ?? []).FirstOrDefault(n => Text(n?["implementation"]) == "Webhook"))?.DeepClone() as JsonObject
            ?? throw new ServiceException("Readarr n'a pas de connexion « Webhook ».");
        model["name"] = HookName;
        foreach (var on in new[] { "onGrab", "onReleaseImport", "onUpgrade", "onRename", "onBookFileDelete", "onBookDelete", "onAuthorDelete", "onDownloadFailure", "onImportFailure" })
            if (model["supports" + char.ToUpperInvariant(on[0]) + on[1..]] is not { } can || Flag(can)) model[on] = true;
        foreach (var f in model["fields"] as JsonArray ?? [])
            switch (Text(f?["name"]))
            {
                case "url": f!["value"] = hook; break;
                case "method": f!["value"] = 1; break;
                case "username": f!["value"] = "athenaeum"; break;
                case "password": f!["value"] = password; break;
            }
        if (existing != null) await Send(HttpMethod.Put, $"/api/v1/notification/{Number(existing["id"])}", model, ct, 60);
        else await Send(HttpMethod.Post, "/api/v1/notification", model, ct, 60);
    }
}
