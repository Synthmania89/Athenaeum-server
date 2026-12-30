using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>
/// The real server, in a folder of its own, with libraries of small invented books. No source is ever asked: the libraries do not look for metadata,
/// and the addresses of the network are not used.
/// </summary>
public sealed class Server : IAsyncLifetime
{
    private readonly string _home = Path.Combine(Path.GetTempPath(), "athenaeum-tests-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly int _port;
    private readonly HttpClientHandler _handler = new() { CookieContainer = new CookieContainer(), UseProxy = false };
    private Process? _process;
    public HttpClient Http { get; }
    public string Books => Path.Combine(_home, "library");
    public string Routes => Path.Combine(_home, "routes.txt");
    public string Db => Path.Combine(_home, "data", "athenaeum.db");

    public Server()
    {
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); _port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop();
        Http = new(_handler) { BaseAddress = new($"http://127.0.0.1:{_port}/"), Timeout = TimeSpan.FromSeconds(60) };
    }

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(Books);
        // Our plugins too: what they open is looked at like the rest.
        foreach (var dll in Directory.GetFiles(AppContext.BaseDirectory, "Athenaeum.*.dll").Where(f => Path.GetFileName(f) != "Athenaeum.Plugins.dll")) { var to = Path.Combine(_home, "data", "plugins", Path.GetFileNameWithoutExtension(dll)); Directory.CreateDirectory(to); File.Copy(dll, Path.Combine(to, Path.GetFileName(dll))); }
        await StartAsync();
        (await Http.PostAsJsonAsync("api/auth/setup", new { username = "Ann", password = "ann-pass", name = "Ann", language = "en" })).EnsureSuccessStatusCode();
        await SignInAsync("Ann", "ann-pass");
    }

    public async Task StartAsync()
    {
        var config = Path.Combine(_home, "athenaeum.json");
        await File.WriteAllTextAsync(config, JsonSerializer.Serialize(new { Urls = $"http://127.0.0.1:{_port}", Athenaeum = new { DataDir = Path.Combine(_home, "data") } }));
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = AppContext.BaseDirectory };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "AthenaeumServer.dll"));
        start.Environment["ATHENAEUM_CONFIG"] = config;
        start.Environment["ATHENAEUM_CATALOG_DELAY"] = "1";
        start.Environment["ATHENAEUM_BESIDE_DELAY"] = "1";
        start.Environment["ATHENAEUM_ROUTES"] = Routes;
        start.Environment["ATHENAEUM_RELEASES"] = "http://127.0.0.1:1/none";
        _process = Process.Start(start)!;
        _process.OutputDataReceived += (_, _) => { }; _process.ErrorDataReceived += (_, _) => { };
        _process.BeginOutputReadLine(); _process.BeginErrorReadLine();
        for (var n = 0; n < 120; n++)
        {
            try { using var r = await Http.GetAsync("api/auth/state"); return; } catch (HttpRequestException) { await Task.Delay(250); }
        }
        throw new InvalidOperationException("The server did not start.");
    }

    public async Task StopAsync() { if (_process == null) return; _process.Kill(true); await _process.WaitForExitAsync(); _process = null; SqliteConnection.ClearAllPools(); }

    public async Task DisposeAsync()
    {
        await StopAsync();
        try { Directory.Delete(_home, true); } catch (IOException) { /* Windows holds on to it for a moment */ }
    }

    /// <summary>Somebody else, who only reads, in a browser of their own.</summary>
    public async Task<HttpClient> Reader(string name)
    {
        await Post("api/admin/accounts", new { username = name, password = "reader-pass", role = "user" });
        var c = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer(), UseProxy = false }) { BaseAddress = Http.BaseAddress, Timeout = Http.Timeout };
        (await c.PostAsJsonAsync("api/auth/login", new { username = name, password = "reader-pass" })).EnsureSuccessStatusCode();
        return c;
    }

    public async Task SignInAsync(string name, string password) => (await Http.PostAsJsonAsync("api/auth/login", new { username = name, password })).EnsureSuccessStatusCode();

    // ------------------------------------------------------------------ asking

    public async Task<JsonNode?> Get(string url) { using var r = await Http.GetAsync(url); return await Read(r, "GET " + url); }
    public async Task<JsonNode?> Post(string url, object? body = null) { using var r = await Http.PostAsJsonAsync(url, body ?? new { }); return await Read(r, "POST " + url); }
    public async Task<JsonNode?> Put(string url, object body) { using var r = await Http.PutAsJsonAsync(url, body); return await Read(r, "PUT " + url); }
    public async Task<JsonNode?> Delete(string url) { using var r = await Http.DeleteAsync(url); return await Read(r, "DELETE " + url); }
    private static async Task<JsonNode?> Read(HttpResponseMessage r, string what)
    {
        var text = await r.Content.ReadAsStringAsync();
        if (!r.IsSuccessStatusCode) throw new HttpRequestException($"{what}: {(int)r.StatusCode} {text}", null, r.StatusCode);
        return text.Length > 0 && text[0] is '{' or '[' ? JsonNode.Parse(text) : null;
    }

    // ------------------------------------------------------------------ libraries

    public string At(string rel) => Path.Combine(Books, rel.Replace('/', Path.DirectorySeparatorChar));

    public async Task<int> Library(string name, string kind, object? more = null)
    {
        Directory.CreateDirectory(At(name));
        var body = JsonSerializer.SerializeToNode(new { name, kind, paths = new[] { At(name) }, fetchMetadata = false, visible = true, keepBeside = false })!.AsObject();
        if (more != null) foreach (var (k, v) in JsonSerializer.SerializeToNode(more)!.AsObject()) body[k] = v?.DeepClone();
        var id = (int)(await Post("api/admin/libraries", body))!["id"]!;
        await Scanned(id);
        return id;
    }

    public async Task Scan(int library) { await Post($"api/admin/libraries/{library}/scan"); await Scanned(library); }

    private async Task Scanned(int library)
    {
        for (var n = 0; n < 240; n++)
        {
            await Task.Delay(120);
            var s = (await Get("api/admin/scan/status"))!;
            if (!(bool)s["status"]!["running"]! && s["queued"]!.AsArray().Count == 0 && s["status"]!["last"]!.AsArray().Any(l => (int)l!["libraryId"]! == library)) return;
        }
        throw new TimeoutException("The scan did not end.");
    }

    /// <summary>The series of a library: "Ember Trilogy (2) in Ivy Stone", and a book alone "The Orphan".</summary>
    public async Task<string[]> Shelves(int library) =>
        [.. await Rows("SELECT s.Name || CASE WHEN s.Alone THEN '' ELSE ' (' || s.ItemCount || ')' END || CASE WHEN g.Id IS NULL THEN '' ELSE ' in ' || g.Name END FROM Series s LEFT JOIN Groups g ON g.Id = s.GroupId WHERE s.LibraryId = $id ORDER BY 1", library)];
    /// <summary>"Ivy Stone: Author", "Realm of Ash: Collection in Ivy Stone".</summary>
    public async Task<string[]> Groups(int library) =>
        [.. await Rows("SELECT g.Name || ': ' || CASE g.Role WHEN 1 THEN 'Collection' WHEN 2 THEN 'Author' WHEN 3 THEN 'Studio' WHEN 4 THEN 'Artist' ELSE '?' END || CASE WHEN p.Id IS NULL THEN '' ELSE ' in ' || p.Name END FROM Groups g LEFT JOIN Groups p ON p.Id = g.ParentId WHERE g.LibraryId = $id ORDER BY 1", library)];

    public async Task<List<string>> Rows(string sql, int id = 0)
    {
        await using var c = new SqliteConnection($"Data Source={Db};Mode=ReadOnly;Pooling=False");
        await c.OpenAsync();
        await using var q = c.CreateCommand();
        q.CommandText = sql; q.Parameters.AddWithValue("$id", id);
        var rows = new List<string>();
        await using var r = await q.ExecuteReaderAsync();
        while (await r.ReadAsync()) rows.Add(string.Join("|", Enumerable.Range(0, r.FieldCount).Select(n => r.IsDBNull(n) ? "" : r.GetValue(n).ToString())));
        return rows;
    }
    public async Task<int> ItemId(string rel) => int.Parse((await Rows($"SELECT Id FROM Items WHERE Path = '{At(rel).Replace("'", "''")}'")).Single());
    public async Task<int> SeriesId(int library, string name) => int.Parse((await Rows($"SELECT Id FROM Series WHERE LibraryId = $id AND Name = '{name.Replace("'", "''")}'", library)).Single());

    // ------------------------------------------------------------------ small books

    private static int _n;

    public void Epub(string rel, string title, string? author, string? saga = null, double? number = null, string? artist = null)
    {
        var path = At(rel); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        void Put(string name, string text) { using var w = new StreamWriter(zip.CreateEntry(name).Open()); w.Write(text); }
        Put("mimetype", "application/epub+zip");
        Put("META-INF/container.xml", "<?xml version=\"1.0\"?><container version=\"1.0\" xmlns=\"urn:oasis:names:tc:opendocument:xmlns:container\"><rootfiles><rootfile full-path=\"c.opf\" media-type=\"application/oebps-package+xml\"/></rootfiles></container>");
        Put("c.opf", $"<?xml version=\"1.0\"?><package xmlns=\"http://www.idpf.org/2007/opf\" version=\"2.0\" unique-identifier=\"i\"><metadata xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:opf=\"http://www.idpf.org/2007/opf\"><dc:title>{title}</dc:title>"
            + (author == null ? "" : $"<dc:creator opf:role=\"aut\">{author}</dc:creator>") + (artist == null ? "" : $"<dc:contributor opf:role=\"ill\">{artist}</dc:contributor>")
            + (saga == null ? "" : $"<meta name=\"calibre:series\" content=\"{saga}\"/>" + (number == null ? "" : $"<meta name=\"calibre:series_index\" content=\"{number.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}\"/>"))
            + $"<dc:language>en</dc:language><dc:identifier id=\"i\">t{++_n}</dc:identifier></metadata><manifest><item id=\"a\" href=\"a.xhtml\" media-type=\"application/xhtml+xml\"/></manifest><spine><itemref idref=\"a\"/></spine></package>");
        Put("a.xhtml", $"<html xmlns=\"http://www.w3.org/1999/xhtml\"><body><p>{title}, {_n}</p></body></html>");
    }

    // One grey pixel.
    private static readonly byte[] Dot = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAAAAAA6fptVAAAACklEQVR4nGNoAAAAggCBd81ytgAAAABJRU5ErkJggg==");
    public void Cbz(string rel, string? writer = null, string? penciller = null)
    {
        var path = At(rel); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        for (var n = 1; n <= 2; n++) { using var s = zip.CreateEntry($"{n}.png").Open(); s.Write(Dot); }
        using var w = new StreamWriter(zip.CreateEntry("ComicInfo.xml").Open());
        w.Write($"<?xml version=\"1.0\"?><ComicInfo><Notes>{++_n}</Notes>{(writer == null ? "" : $"<Writer>{writer}</Writer>")}{(penciller == null ? "" : $"<Penciller>{penciller}</Penciller>")}</ComicInfo>");
    }

    /// <summary>A recording of a second or so, with nothing on it. The name of the file is all there is to know.</summary>
    public void Sound(string rel)
    {
        var path = At(rel); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Silent frames of an MP3: 32 kbit/s, 44.1 kHz, one channel.
        var frame = new byte[104]; (frame[0], frame[1], frame[2], frame[3]) = (0xFF, 0xFB, 0x10, 0xC4);
        using var f = File.Create(path);
        for (var n = 0; n < 60 + ++_n % 40; n++) f.Write(frame);
    }
}

[CollectionDefinition("server")] public class OneServer : ICollectionFixture<Server>;
