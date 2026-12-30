using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Athenaeum.Links;

/// <summary>
/// What somebody reads and marks, told to the other places where they keep it: Hardcover (what they want to read, read and rated, and how far they are), Readwise
/// (their passages), and a folder of notes for Obsidian. It goes one way: nothing there changes anything here. Only for the person who linked the service.
/// </summary>
public partial class Mirrors(People people, IDeviceHost books, IJournalHost journal, IOutsideHost outside, ILibraryHost library, IPluginSettings settings, ILogger<Mirrors> log) : BackgroundService
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, DateTime> _due = new();
    /// <summary>Reading goes on: a moment after the last page, not at each one.</summary>
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(int.TryParse(Environment.GetEnvironmentVariable("ATHENAEUM_LINKS_WAIT"), out var s) ? s : 180);
    private void On(int user) { var p = people.Of(user); if (p.Hardcover != null || p.Readwise != null || p.Vault) _due[user] = DateTime.UtcNow + Quiet; }
    public void Soon(int user) => _due[user] = DateTime.UtcNow;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        journal.Changed += On; using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Quiet.TotalSeconds < 10 ? 1 : 20));
        // What changed while the server was off.
        foreach (var u in people.Everybody) On(u);
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
                foreach (var (user, at) in _due) if (at <= DateTime.UtcNow && _due.TryRemove(user, out _)) await AllAsync(user, ct);
        }
        catch (OperationCanceledException) { }
        finally { journal.Changed -= On; }
    }

    private async Task AllAsync(int user, CancellationToken ct)
    {
        var p = people.Of(user); if (!library.May(user, "download") && !library.May(user, "ask")) return;
        async Task Try(Mirror? m, Func<Mirror, Task<int>> run, Func<Person, Mirror, Person> keep)
        {
            if (m == null) return; var began = DateTime.UtcNow; Mirror now;
            try { var n = await run(m); now = m with { Since = began, LastAt = DateTime.UtcNow, Error = null, Count = m.Count + n }; }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or FormatException or OperationCanceledException && !ct.IsCancellationRequested) { now = m with { Error = ex is OperationCanceledException ? "Pas de réponse." : ex.Message is { Length: > 200 } long_ ? long_[..200] : ex.Message }; log.LogInformation("A link could not be brought up to date: {Error}", now.Error); }
            people.Change(user, x => keep(x, now));
        }
        await Try(p.Hardcover, m => HardcoverAsync(user, m, ct), (x, m) => x.Hardcover == null ? x : x with { Hardcover = m });
        await Try(p.Readwise, m => ReadwiseAsync(user, m, ct), (x, m) => x.Readwise == null ? x : x with { Readwise = m });
        if (p.Vault) try { await VaultAsync(user, p.VaultAt, ct); people.Change(user, x => x with { VaultAt = DateTime.UtcNow }); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.LogWarning("The folder of notes: {Error}", ex.Message); }
    }

    // ------------------------------------------------------------------ Hardcover

    private async Task<JsonNode> AskAsync(string token, string query, CancellationToken ct)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Post, Courier.Host("HARDCOVER", "https://api.hardcover.app/v1/graphql")) { Content = JsonContent.Create(new { query }) };
        ask.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token); using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(TimeSpan.FromSeconds(30));
        using var r = await (Environment.GetEnvironmentVariable("ATHENAEUM_LINKS_HARDCOVER") != null ? outside.Open : outside.Guarded).SendAsync(ask, limit.Token);
        if ((int)r.StatusCode is 401 or 403) throw new InvalidOperationException("Hardcover refuse cette clé."); r.EnsureSuccessStatusCode();
        var answer = JsonNode.Parse(await r.Content.ReadAsStringAsync(limit.Token)); if (answer?["errors"] is JsonArray { Count: > 0 } e) throw new InvalidOperationException("Hardcover : " + e[0]?["message"]);
        // Sixty questions a minute, and not one more.
        await Task.Delay(Quiet.TotalSeconds < 10 ? 1 : 1100, ct); return answer?["data"] ?? throw new JsonException("Hardcover");
    }
    public async Task<string> HardcoverNameAsync(string token, CancellationToken ct) { var me = (await AskAsync(token, "query { me { id username } }", ct))["me"]; return (me is JsonArray { Count: > 0 } a ? a[0] : me)?["username"]?.ToString() ?? "Hardcover"; }

    private async Task<int> HardcoverAsync(int user, Mirror m, CancellationToken ct)
    {
        var ids = await books.ChangedAsync(user, m.Since, ct); if (ids.Count == 0) return 0; var n = 0; var me = (await AskAsync(m.Secret, "query { me { id } }", ct))["me"]; var uid = (me is JsonArray { Count: > 0 } a ? a[0] : me)?["id"]?.GetValue<int>() ?? throw new JsonException("Hardcover");
        foreach (var b in (await books.BooksAsync([.. ids.Take(400)], user, ct)).Where(b => b.Kind is MediaKind.Book or MediaKind.Audiobook && b.Place?.State != null))
        {
            if (await BookAsync(m.Secret, b, ct) is not { } book) continue; var p = b.Place!; var status = p.State switch { "want" => 1, "finished" => 3, "paused" => 4, "dropped" => 5, _ => 2 };
            var had = (await AskAsync(m.Secret, $"query {{ user_books(where: {{user_id: {{_eq: {uid}}}, book_id: {{_eq: {book.Id}}}}}, limit: 1) {{ id status_id rating edition {{ pages }} user_book_reads(order_by: {{id: desc}}, limit: 1) {{ id started_at finished_at progress_pages progress_seconds edition_id }} }} }}", ct))["user_books"] is JsonArray { Count: > 0 } l ? l[0] : null;
            var stars = p.Rating is { } r ? $", rating: {r.ToString(CultureInfo.InvariantCulture)}" : ""; var id = had?["id"]?.GetValue<int>();
            // A book that was read there, and is opened again here, is not "to read" any more; one that is finished there stays so until it is begun again.
            if (id == null) id = Good(await AskAsync(m.Secret, $"mutation {{ insert_user_book(object: {{book_id: {book.Id}, status_id: {status}{stars}}}) {{ id error }} }}", ct), "insert_user_book")?["id"]?.GetValue<int>();
            else if (had!["status_id"]?.GetValue<int>() != status && !(status == 1) || p.Rating != null && Math.Abs((double.TryParse(had["rating"]?.ToString(), CultureInfo.InvariantCulture, out var was) ? was : 0) - p.Rating.Value) > .01) Good(await AskAsync(m.Secret, $"mutation {{ update_user_book(id: {id}, object: {{status_id: {status}{stars}}}) {{ id error }} }}", ct), "update_user_book");
            if (id != null && status is 2 or 4 or 5 && p.Percent > 0)
            {
                // The service writes nothing where nothing is said: everything that the reading had is said again.
                var read = had?["user_book_reads"] is JsonArray { Count: > 0 } reads && reads[0]?["finished_at"] == null ? reads[0] : null; var pages = had?["edition"]?["pages"]?.GetValue<int?>() ?? book.Pages; string D(DateTime? d) => d is { } x ? $"\"{x:yyyy-MM-dd}\"" : "null";
                var started = read?["started_at"]?.ToString() is { Length: >= 10 } s ? $"\"{s[..10]}\"" : D(p.StartedAt ?? DateTime.UtcNow); var far = b.Kind == MediaKind.Audiobook && b.Duration > 0 ? $"progress_seconds: {(int)(p.Percent * b.Duration)}" : pages > 0 ? $"progress_pages: {(int)Math.Round(p.Percent * pages.Value)}" : null; var edition = read?["edition_id"]?.ToString() is { Length: > 0 } ed ? $", edition_id: {ed}" : "";
                if (far != null) Good(await AskAsync(m.Secret, read?["id"]?.GetValue<int>() is { } rid ? $"mutation {{ update_user_book_read(id: {rid}, object: {{started_at: {started}, {far}{edition}}}) {{ id error }} }}" : $"mutation {{ insert_user_book_read(user_book_id: {id}, user_book_read: {{started_at: {started}, {far}}}) {{ id error }} }}", ct), read != null ? "update_user_book_read" : "insert_user_book_read");
            }
            n++;
        }
        return n;
    }
    private static JsonNode? Good(JsonNode data, string what) { var x = data[what]; if (x?["error"]?.ToString() is { Length: > 0 } e) throw new InvalidOperationException("Hardcover : " + e); return x; }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, (int Id, int? Pages)?> _known = new();
    /// <summary>Its number there: the one that a source gave, or the one behind its ISBN. A title alone is not enough: the wrong book would be marked as read.</summary>
    private async Task<(int Id, int? Pages)?> BookAsync(string token, DeviceBook b, CancellationToken ct)
    {
        if (_known.TryGetValue(b.Id, out var k)) return k; (int, int?)? found = null;
        if (b.Ids.GetValueOrDefault("hardcover") is { } given && (int.TryParse(given, out var id) || int.TryParse(given.Split(':', '/')[^1], out id))) { var x = (await AskAsync(token, $"query {{ books(where: {{id: {{_eq: {id}}}}}, limit: 1) {{ id pages }} }}", ct))["books"] as JsonArray; if (x is { Count: > 0 }) found = (id, x[0]?["pages"]?.GetValue<int?>()); }
        if (found == null && b.Isbn is { } isbn && isbn.All(char.IsLetterOrDigit)) { var x = (await AskAsync(token, $"query {{ editions(where: {{{(isbn.Length == 13 ? "isbn_13" : "isbn_10")}: {{_eq: \"{isbn}\"}}}}, limit: 1) {{ book_id pages }} }}", ct))["editions"] as JsonArray; if (x is { Count: > 0 } && x[0]?["book_id"]?.GetValue<int?>() is { } of) found = (of, x[0]?["pages"]?.GetValue<int?>()); }
        _known[b.Id] = found; return found;
    }

    // ------------------------------------------------------------------ Readwise

    public async Task<bool> ReadwiseGoodAsync(string token, CancellationToken ct) { using var ask = new HttpRequestMessage(HttpMethod.Get, Courier.Host("READWISE", "https://readwise.io") + "/api/v2/auth/"); ask.Headers.TryAddWithoutValidation("Authorization", "Token " + token); using var r = await Way("READWISE").SendAsync(ask, ct); return (int)r.StatusCode == 204; }
    private HttpClient Way(string name) => Environment.GetEnvironmentVariable("ATHENAEUM_LINKS_" + name) != null ? outside.Open : outside.Guarded;

    private async Task<int> ReadwiseAsync(int user, Mirror m, CancellationToken ct)
    {
        var ids = (await journal.MarksAsync(user, null, ct)).Select(x => x.ItemId).Distinct().ToList(); var all = new List<object>();
        foreach (var b in await books.BooksAsync(ids, user, ct))
            foreach (var x in (await books.MarksAsync(user, b.Id, false, ct)).Where(x => x.Text != null && x.At > m.Since))
                all.Add(new { text = x.Text!.Length > 8000 ? x.Text[..8000] : x.Text, title = b.Title, author = b.Authors, source_type = "athenaeum", category = "books", note = x.Note ?? "", location = (int)Math.Round(x.Percent * 10000), location_type = "order", highlighted_at = DateTime.SpecifyKind(x.At, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) });
        foreach (var some in all.Chunk(100))
        {
            using var ask = new HttpRequestMessage(HttpMethod.Post, Courier.Host("READWISE", "https://readwise.io") + "/api/v2/highlights/") { Content = JsonContent.Create(new { highlights = some }) }; ask.Headers.TryAddWithoutValidation("Authorization", "Token " + m.Secret);
            using var r = await Way("READWISE").SendAsync(ask, ct); if ((int)r.StatusCode is 401 or 403) throw new InvalidOperationException("Readwise refuse cette clé."); r.EnsureSuccessStatusCode();
        }
        return all.Count;
    }

    // ------------------------------------------------------------------ notes in Markdown

    public const string Begin = "%% athenaeum %%", End = "%% /athenaeum %%";
    [GeneratedRegex(@"[\\/:*?""<>|#^\[\]\p{C}]+")] private static partial Regex Bad();
    public static string FileName(DeviceBook b) { var s = Bad().Replace((b.Authors?.Split(',')[0].Trim() is { Length: > 0 } a ? a + " - " : "") + b.Title, " ").Trim(' ', '.'); return (s.Length > 120 ? s[..120].Trim() : s.Length == 0 ? $"book {b.Id}" : s) + ".md"; }

    /// <summary>The notes of a book: its card at the top, its passages by chapter.</summary>
    public static string Note(DeviceBook b, IReadOnlyList<DeviceMark> marks)
    {
        static string Y(string? s) => JsonSerializer.Serialize(s ?? "", new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        static string One(string s) => Regex.Replace(s, @"\s*\n\s*", "\n> ").Trim(); var o = new StringBuilder("---\n"); o.Append($"title: {Y(b.Title)}\n"); if (b.Authors != null) o.Append($"author: [{string.Join(", ", b.Authors.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(Y))}]\n");
        if (b.Series != null) o.Append($"series: {Y(b.Series)}\n"); if (b.Number is { } n) o.Append($"number: {n.ToString(CultureInfo.InvariantCulture)}\n"); if (b.Year != null) o.Append($"year: {b.Year}\n"); if (b.Isbn != null) o.Append($"isbn: {Y(b.Isbn)}\n"); if (b.Genres != null) o.Append($"genres: [{string.Join(", ", b.Genres.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(Y))}]\n");
        if (b.Place?.State != null) o.Append($"status: {b.Place.State}\n"); if (b.Place?.Rating is { } r) o.Append($"rating: {r.ToString(CultureInfo.InvariantCulture)}\n"); if (b.Place?.StartedAt is { } s) o.Append($"started: {s:yyyy-MM-dd}\n"); if (b.Place is { Finished: true, FinishedAt: { } f }) o.Append($"finished: {f:yyyy-MM-dd}\n");
        o.Append($"tags: [book]\n---\n\n# {b.Title}\n\n{Begin}\n"); string? chapter = null;
        foreach (var m in marks.Where(m => m.Text != null || m.Note != null).OrderBy(m => m.Percent))
        {
            if (m.Chapter != chapter && m.Chapter is { Length: > 0 }) o.Append($"\n## {m.Chapter.ReplaceLineEndings(" ")}\n"); chapter = m.Chapter;
            if (m.Text != null) o.Append($"\n> {One(m.Text)}\n"); if (m.Note != null) o.Append($"\n{m.Note.Trim()}\n"); o.Append($"\n*{Math.Round(m.Percent * 100)} %, {m.At:yyyy-MM-dd}*\n");
        }
        return o.Append($"\n{End}\n").ToString();
    }

    /// <summary>All the books that this person marked, each with its file.</summary>
    public async Task<List<(string Name, string Text, DateTime At)>> NotesAsync(int user, CancellationToken ct)
    {
        var all = new List<(string, string, DateTime)>(); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var b in await books.BooksAsync([.. (await journal.MarksAsync(user, null, ct)).Select(m => m.ItemId).Distinct()], user, ct))
        { var marks = await books.MarksAsync(user, b.Id, false, ct); if (!marks.Any(m => m.Text != null || m.Note != null)) continue; var name = FileName(b); if (!names.Add(name)) names.Add(name = $"{name[..^3]} ({b.Id}).md"); all.Add((name, Note(b, marks), marks.Max(m => m.At))); }
        return all;
    }

    public string? VaultRoot => settings.Get(LinksPlugin.PluginId, "vault") is { } v && v.Trim() is { Length: > 2 } path && Path.IsPathFullyQualified(path) ? path : null;
    private async Task VaultAsync(int user, DateTime since, CancellationToken ct)
    {
        if (VaultRoot is not { } root || (await library.PeopleAsync(ct)).FirstOrDefault(p => p.Id == user) is not { } who) return;
        var folder = Path.Combine(root, Bad().Replace(who.Name, " ").Trim(' ', '.') is { Length: > 0 } n ? n : $"user {user}"); Directory.CreateDirectory(folder);
        foreach (var (name, text, at) in await NotesAsync(user, ct))
        {
            var file = Path.Combine(folder, name); var old = File.Exists(file) ? await File.ReadAllTextAsync(file, ct) : null; if (old != null && at < since) continue;
            // Only what stands between the two marks is ours: what the person wrote around it stays.
            var now = text; if (old != null) { var (a, z) = (old.IndexOf(Begin, StringComparison.Ordinal), old.IndexOf(End, StringComparison.Ordinal)); if (a < 0 || z < a) continue; now = old[..a] + text[text.IndexOf(Begin, StringComparison.Ordinal)..(text.IndexOf(End, StringComparison.Ordinal) + End.Length)] + old[(z + End.Length)..]; }
            if (now == old) continue; await File.WriteAllTextAsync(file + ".part", now, new UTF8Encoding(false), ct); File.Move(file + ".part", file, true);
        }
    }
}
