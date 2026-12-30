using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Athenaeum.Plugins;

namespace Athenaeum.Import;

/// <summary>What another program knows of a book: what it is, and what this person did with it.</summary>
public record Found(string Title)
{
    public string? Authors { get; init; }
    public string? Isbn { get; init; }
    /// <summary>The name of its file: the surest way to know it again, when the two programs read the same folders.</summary>
    public string? File { get; init; }
    public long? Size { get; init; }
    public MediaKind? Kind { get; init; }
    /// <summary>"want", "reading", "finished", "paused", "dropped", or null.</summary>
    public string? State { get; init; }
    public double Percent { get; init; }
    public int Page { get; init; }
    public double Position { get; init; }
    public DateTime? At { get; init; }
    public DateTime? StartedAt { get; init; }
    public DateTime? FinishedAt { get; init; }
    public double? Rating { get; init; }
    public string? Note { get; init; }
    public List<(double At, string Title, DateTime? When)> Bookmarks { get; init; } = [];
}
public class ImportException(string m) : Exception(m);

/// <summary>Reads the other servers through their own doors, with the key of the person, and the lists that sites let one take away. Nothing is written there.</summary>
public static class Sources
{
    private static async Task<JsonNode> Ask(HttpClient http, HttpRequestMessage ask, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(TimeSpan.FromSeconds(60));
        try
        {
            using var r = await http.SendAsync(ask, limit.Token); if ((int)r.StatusCode is 401 or 403) throw new ImportException("L'autre serveur refuse cette clé."); if (!r.IsSuccessStatusCode) throw new ImportException($"L'autre serveur répond {(int)r.StatusCode}.");
            return JsonNode.Parse(await r.Content.ReadAsStringAsync(limit.Token)) ?? throw new ImportException("L'autre serveur ne répond pas comme prévu.");
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException && !ct.IsCancellationRequested) { throw new ImportException(ex is System.Text.Json.JsonException ? "L'autre serveur ne répond pas comme prévu." : "L'autre serveur est hors de portée."); }
        finally { ask.Dispose(); }
    }
    private static string? S(JsonNode? n) => n?.ToString() is { Length: > 0 } s ? s : null;
    private static double D(JsonNode? n) => double.TryParse(n?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : 0;
    private static DateTime? T(JsonNode? n) => S(n) is not { } s ? null : long.TryParse(s, out var ms) && ms > 100_000_000_000 ? DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime : DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) && d.Year > 1970 ? d : null;
    private static string File(string? path) => (path ?? "").Replace('\\', '/').Split('/')[^1];

    // ------------------------------------------------------------------ Komga

    public static async Task<List<Found>> KomgaAsync(HttpClient http, string url, string key, CancellationToken ct)
    {
        var all = new List<Found>(); url = url.TrimEnd('/');
        for (var page = 0; page < 400; page++)
        {
            var ask = new HttpRequestMessage(HttpMethod.Get, $"{url}/api/v1/books?read_status=READ&read_status=IN_PROGRESS&page={page}&size=500");
            // "name:password", or one of its keys.
            if (key.Contains(':')) ask.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(key))); else ask.Headers.TryAddWithoutValidation("X-API-Key", key);
            var a = await Ask(http, ask, ct);
            foreach (var b in a["content"] as JsonArray ?? [])
            {
                var p = b?["readProgress"]; if (p == null) continue; var pages = D(b!["media"]?["pagesCount"]); var read = D(p["page"]); var done = S(p["completed"]) == "true"; var at = T(p["readDate"]) ?? T(p["lastModified"]);
                all.Add(new($"{S(b["seriesTitle"])} {S(b["metadata"]?["number"])}".Trim()) { File = File(S(b["url"])), Size = (long)D(b["sizeBytes"]), Isbn = S(b["metadata"]?["isbn"]), State = done ? "finished" : "reading", Page = Math.Max(0, (int)read - 1), Percent = done ? 1 : pages > 0 ? Math.Min(.99, read / pages) : 0, At = at, FinishedAt = done ? at : null });
            }
            if (S(a["last"]) != "false") break;
        }
        return all;
    }

    // ------------------------------------------------------------------ Kavita

    public static async Task<List<Found>> KavitaAsync(HttpClient http, string url, string key, CancellationToken ct)
    {
        url = url.TrimEnd('/'); var token = S((await Ask(http, new(HttpMethod.Post, $"{url}/api/Plugin/authenticate?apiKey={Uri.EscapeDataString(key)}&pluginName=Athenaeum"), ct))["token"]) ?? throw new ImportException("L'autre serveur refuse cette clé.");
        HttpRequestMessage Req(HttpMethod m, string path, string? body = null) { var r = new HttpRequestMessage(m, url + path); r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token); if (body != null) r.Content = new StringContent(body, Encoding.UTF8, "application/json"); return r; }
        var all = new List<Found>();
        for (var page = 1; page < 400; page++)
        {
            var some = await Ask(http, Req(HttpMethod.Post, $"/api/Series/all-v2?PageNumber={page}&PageSize=200", """{"statements":[],"combination":1,"limitTo":0,"sortOptions":{"sortField":1,"isAscending":true}}"""), ct) as JsonArray ?? [];
            foreach (var s in some.Where(s => D(s?["pagesRead"]) > 0))
                foreach (var v in await Ask(http, Req(HttpMethod.Get, $"/api/Series/volumes?seriesId={S(s!["id"])}"), ct) as JsonArray ?? [])
                    foreach (var c in v?["chapters"] as JsonArray ?? [])
                    {
                        var (read, pages) = (D(c?["pagesRead"]), D(c?["pages"])); if (read <= 0 || pages <= 0) continue; var f = (c!["files"] as JsonArray)?.FirstOrDefault(); var done = read >= pages; var at = T(c["lastReadingProgressUtc"]) ?? T(c["lastReadingProgress"]);
                        all.Add(new($"{S(s!["name"])} {S(c["range"]) ?? S(c["title"])}".Trim()) { File = File(S(f?["filePath"])), Size = (long)D(f?["bytes"]), Isbn = S(c["isbn"]), State = done ? "finished" : "reading", Page = Math.Max(0, (int)read - 1), Percent = done ? 1 : read / pages, At = at, FinishedAt = done ? at : null });
                    }
            if (some.Count < 200) break;
        }
        return all;
    }

    // ------------------------------------------------------------------ Audiobookshelf

    public static async Task<List<Found>> AudiobookshelfAsync(HttpClient http, string url, string key, CancellationToken ct)
    {
        url = url.TrimEnd('/'); HttpRequestMessage Req(string path) { var r = new HttpRequestMessage(HttpMethod.Get, url + path); r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key); return r; }
        var me = await Ask(http, Req("/api/me"), ct); var marks = (me["bookmarks"] as JsonArray ?? []).GroupBy(b => S(b?["libraryItemId"]) ?? "").ToDictionary(g => g.Key, g => g.Select(b => (D(b!["time"]), S(b["title"]) ?? "", T(b["createdAt"]))).ToList()); var all = new List<Found>();
        foreach (var p in (me["mediaProgress"] as JsonArray ?? []).Where(p => S(p?["episodeId"]) == null).Take(5000))
        {
            var id = S(p!["libraryItemId"]); if (id == null) continue; JsonNode item; try { item = await Ask(http, Req($"/api/items/{Uri.EscapeDataString(id)}?expanded=1"), ct); } catch (ImportException) { continue; }
            var m = item["media"]?["metadata"]; var done = S(p["isFinished"]) == "true"; var file = (item["media"]?["audioFiles"] as JsonArray)?.FirstOrDefault()?["metadata"]?["filename"] ?? item["media"]?["ebookFile"]?["metadata"]?["filename"]; var sound = D(p["duration"]) > 0;
            all.Add(new(S(m?["title"]) ?? "?") { Authors = S(m?["authorName"]), Isbn = S(m?["isbn"]), File = S(file), Kind = sound ? MediaKind.Audiobook : MediaKind.Book, State = done ? "finished" : "reading", Position = D(p["currentTime"]), Percent = done ? 1 : Math.Clamp(sound ? D(p["progress"]) : D(p["ebookProgress"]), 0, 1), At = T(p["lastUpdate"]), StartedAt = T(p["startedAt"]), FinishedAt = T(p["finishedAt"]), Bookmarks = marks.GetValueOrDefault(id) ?? [] });
        }
        return all;
    }

    // ------------------------------------------------------------------ lists in a file

    public static List<Dictionary<string, string>> Csv(string text)
    {
        var rows = new List<List<string>>(); var row = new List<string>(); var cell = new StringBuilder(); var quoted = false; text = text.TrimStart('\ufeff');
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted) { if (c == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; } else quoted = false; } else cell.Append(c); }
            else if (c == '"') quoted = true; else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); }
            else if (c is '\n' or '\r') { if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++; row.Add(cell.ToString()); cell.Clear(); if (row.Count > 1 || row[0].Length > 0) rows.Add(row); row = []; }
            else cell.Append(c);
        }
        row.Add(cell.ToString()); if (row.Count > 1 || row[0].Length > 0) rows.Add(row); if (rows.Count < 2) return [];
        var names = rows[0].Select(n => n.Trim().ToLowerInvariant()).ToList(); return [.. rows.Skip(1).Select(r => names.Select((n, i) => (n, i)).DistinctBy(x => x.n).ToDictionary(x => x.n, x => x.i < r.Count ? r[x.i].Trim() : ""))];
    }

    /// <summary>The library that Goodreads and The StoryGraph let everybody export.</summary>
    public static List<Found> List(string text)
    {
        var rows = Csv(text); if (rows.Count == 0) throw new ImportException("Ce fichier n'est pas une liste de livres."); var all = new List<Found>(); static DateTime? Day(string? s) => DateTime.TryParse(s?.Replace('/', '-'), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) && d.Year > 1900 ? d.Date.AddHours(12) : null;
        string? G(Dictionary<string, string> r, params string[] names) => names.Select(n => r.GetValueOrDefault(n)).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        if (G(rows[0], "title") == null && !rows[0].ContainsKey("title")) throw new ImportException("Ce fichier n'est pas une liste de livres.");
        foreach (var r in rows.Take(20_000))
        {
            if (G(r, "title") is not { } title) continue; var shelf = (G(r, "exclusive shelf", "read status", "status") ?? "read").ToLowerInvariant(); var stars = double.TryParse(G(r, "my rating", "star rating", "rating"), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s is > 0 and <= 5 ? s : (double?)null;
            // "2025/01/02-2025/01/09, 2026/03/01-2026/03/05": the last time.
            var dates = G(r, "dates read")?.Split(',')[^1].Trim(); var from = dates?.Contains('-') == true ? Day(dates.Split('-')[0]) : null; var end = Day(G(r, "date read", "last date read")) ?? (dates?.Contains('-') == true ? Day(dates.Split('-')[^1]) : null);
            all.Add(new(System.Text.RegularExpressions.Regex.Replace(title, @"\s*\([^)]*#[^)]*\)\s*$", "")) { Authors = G(r, "author", "authors"), Isbn = new string([.. (G(r, "isbn13", "isbn/uid", "isbn") ?? "").Where(char.IsLetterOrDigit)]) is { Length: 10 or 13 } isbn ? isbn : null, State = shelf switch { "read" => "finished", "to-read" or "want to read" => "want", "currently-reading" => "reading", "did-not-finish" or "dnf" or "abandoned" => "dropped", "paused" => "paused", _ => "finished" }, StartedAt = from, FinishedAt = end, At = end, Rating = stars, Note = G(r, "my review", "review") is { } note ? System.Text.RegularExpressions.Regex.Replace(note, "<br ?/?>", "\n") : null, Percent = shelf == "read" ? 1 : 0 });
        }
        return all;
    }
}
