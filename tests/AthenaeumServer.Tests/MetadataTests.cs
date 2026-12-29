using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>Putting a wrong entry right: somebody out of a series and of its books, fields forgotten one by one, and another identification.</summary>
[Collection("server")]
public class MetadataTests(Server s)
{
    private async Task<string[]> Said(int library, string what) => [.. await s.Rows($"SELECT Title || ': ' || COALESCE({what}, '-') FROM Items WHERE LibraryId = $id ORDER BY Title", library)];
    /// <summary>The page of somebody is made in the background: it is waited for.</summary>
    private async Task Credited(string person, params string[] titles)
    {
        string[] now = [];
        for (var n = 0; n < 80; n++)
        {
            now = [.. await s.Rows($"SELECT DISTINCT i.Title FROM Credits c JOIN People p ON p.Id = c.PersonId JOIN Items i ON i.Id = c.ItemId WHERE p.Name = '{person}' ORDER BY 1")];
            if (now.SequenceEqual(titles)) return;
            await Task.Delay(250);
        }
        Assert.Equal(titles, now);
    }

    [Fact]
    public async Task Somebody_is_taken_out_of_a_series_and_of_all_of_its_books_and_of_nothing_else()
    {
        for (var n = 1; n <= 3; n++) s.Epub($"Out/Vera Moss/Glass/Glass {n}.epub", $"Glass {n}", "Vera Moss", artist: n < 3 ? "Wrong Hand, Mo Reed" : "Wrong Hand");
        for (var n = 1; n <= 2; n++) s.Epub($"Out/Vera Moss/Stone/Stone {n}.epub", $"Stone {n}", "Vera Moss", artist: "Wrong Hand");
        var lib = await s.Library("Out", "book"); var glass = await s.SeriesId(lib, "Glass");
        object Ask(string scope, bool sure, string who = "Wrong Hand", string field = "artists") => new Dictionary<string, object?> { ["do"] = "remove", ["name"] = who, ["fields"] = new[] { field }, ["books"] = scope == "books", ["sure"] = sure };

        // Asked first: how many, and nothing is done. Cancelling is not asking again.
        var count = (await s.Post($"api/admin/series/{glass}/people/change", Ask("books", false)))!;
        Assert.Equal((1, 3), ((int)count["series"]!, (int)count["books"]!));
        Assert.Equal(["Glass 1: Wrong Hand, Mo Reed", "Glass 2: Wrong Hand, Mo Reed", "Glass 3: Wrong Hand", "Stone 1: Wrong Hand", "Stone 2: Wrong Hand"], await Said(lib, "Artists"));

        // The page alone: its books still say it.
        await s.Post($"api/admin/series/{glass}/people/change", Ask("page", true));
        Assert.Equal(["Mo Reed"], await s.Rows("SELECT Artists FROM Series WHERE Id = $id", glass));
        Assert.Equal("Glass 3: Wrong Hand", (await Said(lib, "Artists"))[2]);

        // Something fails in the middle: all of the books are as they were.
        var third = await s.ItemId("Out/Vera Moss/Glass/Glass 3.epub");
        await Sql($"CREATE TRIGGER stop BEFORE UPDATE OF Artists ON Items WHEN NEW.Id = {third} BEGIN SELECT RAISE(ABORT, 'no'); END");
        await Assert.ThrowsAsync<HttpRequestException>(() => s.Post($"api/admin/series/{glass}/people/change", Ask("books", true)));
        Assert.Equal(["Glass 1: Wrong Hand, Mo Reed", "Glass 2: Wrong Hand, Mo Reed", "Glass 3: Wrong Hand"], (await Said(lib, "Artists"))[..3]);
        await Sql("DROP TRIGGER stop");

        // The page and all of its books.
        Assert.Equal(3, (int)(await s.Post($"api/admin/series/{glass}/people/change", Ask("books", true)))!["books"]!);
        Assert.Equal(["Glass 1: Mo Reed", "Glass 2: Mo Reed", "Glass 3: -", "Stone 1: Wrong Hand", "Stone 2: Wrong Hand"], await Said(lib, "Artists"));
        // Whoever it was is still there for the other series; the search and the pages of people follow.
        await Credited("Wrong Hand", "Stone 1", "Stone 2");
        await Credited("Mo Reed", "Glass 1", "Glass 2");
        var found = (await s.Get("api/search?q=wrong%20hand"))!;
        Assert.Equal(["Stone"], found["series"]!.AsArray().Select(x => (string)x!["card"]!["name"]!));
        Assert.Single(found["people"]!.AsArray());

        // A scan that reads every file again does not bring them back; and the same for an author.
        await s.Post($"api/admin/libraries/{lib}/scan?force=true"); await s.Scan(lib);
        Assert.Equal("Glass 3: -", (await Said(lib, "Artists"))[2]);
        await s.Post($"api/admin/series/{glass}/people/change", Ask("books", true, "Vera Moss", "authors"));
        Assert.Equal(["Glass 1: -", "Glass 2: -", "Glass 3: -", "Stone 1: Vera Moss", "Stone 2: Vera Moss"], await Said(lib, "Authors"));
        await Credited("Vera Moss", "Stone 1", "Stone 2");
    }

    [Fact]
    public async Task Somebody_is_replaced_in_a_collection_and_not_in_the_one_next_to_it()
    {
        foreach (var c in new[] { "East", "West" }) foreach (var n in new[] { 1, 2 }) { s.Cbz($"Two/{c} Collection/{c}er/{c}er 0{n}.cbz", "Bad Name", "Mo Reed"); s.Cbz($"Two/{c} Collection/{c}ing/{c}ing 0{n}.cbz", "Bad Name"); }
        var lib = await s.Library("Two", "comic");
        var east = int.Parse((await s.Rows("SELECT Id FROM Groups WHERE Name = 'East Collection'")).Single());
        await s.Post($"api/admin/groups/{east}/people/change", new { @do = "replace", name = "bad name", by = "Good Name", fields = new[] { "authors", "artists" }, sure = true });
        Assert.Equal(["Easter|Good Name|Mo Reed", "Easting|Good Name|", "Wester|Bad Name|Mo Reed", "Westing|Bad Name|"], await s.Rows("SELECT Name, Authors, Artists FROM Series WHERE LibraryId = $id ORDER BY Name", lib));
    }

    [Fact]
    public async Task Chosen_fields_are_forgotten_and_what_was_written_by_hand_stays_unless_it_is_asked_for()
    {
        s.Epub("Forget/Ivy Stone/Mist/Fog.epub", "Fog", "Ivy Stone"); s.Epub("Forget/Ivy Stone/Mist/Haze.epub", "Haze", "Ivy Stone");
        var lib = await s.Library("Forget", "book"); var fog = await s.ItemId("Forget/Ivy Stone/Mist/Fog.epub"); var mist = await s.SeriesId(lib, "Mist");
        await s.Put($"api/items/{fog}/progress", new { locator = "here", percent = .5 });
        // As a source leaves it: a wrong summary, a wrong publisher, a wrong author, and its number there.
        await Sql($"UPDATE Items SET Summary = 'Of another book', Publisher = 'Nowhere', Authors = 'Somebody Else', ProviderIds = '{{\"openlibrary\":\"X\"}}', Sources = '{{\"summary\":\"openlibrary\",\"publisher\":\"openlibrary\",\"authors\":\"openlibrary\"}}', MetadataFetchedAt = '2026-01-01' WHERE Id = {fog}");
        await s.Put($"api/admin/items/{fog}", new { genres = "Weather" });

        var trial = (await s.Post($"api/admin/items/{fog}/metadata/forget", new { fields = new[] { "summary", "authors", "genres" } }))!;
        Assert.Equal((1, 1), ((int)trial["books"]!, (int)trial["kept"]!));
        Assert.Equal(["Of another book|Nowhere|Somebody Else|Weather"], await s.Rows("SELECT Summary, Publisher, Authors, Genres FROM Items WHERE Id = $id", fog));

        await s.Post($"api/admin/items/{fog}/metadata/forget", new { fields = new[] { "summary", "authors", "genres" }, sure = true });
        // The file knows its author; the publisher was not asked about.
        Assert.Equal(["|Nowhere|Ivy Stone|Weather"], await s.Rows("SELECT Summary, Publisher, Authors, Genres FROM Items WHERE Id = $id", fog));
        await s.Post($"api/admin/series/{mist}/metadata/forget", new { fields = new[] { "genres", "publisher", "ids" }, books = true, hand = true, sure = true });
        Assert.Equal(["||{}||0.5"], await s.Rows("SELECT i.Genres, i.Publisher, i.ProviderIds, i.MetadataFetchedAt, p.Percent FROM Items i JOIN Progress p ON p.ItemId = i.Id WHERE i.Id = $id", fog));
        Assert.True(File.Exists(s.At("Forget/Ivy Stone/Mist/Fog.epub")));
    }

    [Fact]
    public async Task All_of_a_library_only_with_its_name()
    {
        s.Epub("Whole/Fog.epub", "Fog", "Ivy Stone"); s.Epub("Whole/Rain.epub", "Rain", "Ivy Stone");
        var lib = await s.Library("Whole", "book");
        await Sql($"UPDATE Items SET Summary = 'Wrong', Sources = '{{\"summary\":\"openlibrary\"}}' WHERE LibraryId = {lib}");
        object Ask(string? confirm) => new Dictionary<string, object?> { ["among"] = new { library = lib }, ["do"] = "forget", ["fields"] = new[] { "summary" }, ["sure"] = true, ["confirm"] = confirm };
        Assert.Equal(HttpStatusCode.BadRequest, (await Assert.ThrowsAsync<HttpRequestException>(() => s.Post("api/admin/metadata/bulk", Ask(null)))).StatusCode);
        Assert.Equal(["Fog: Wrong", "Rain: Wrong"], await Said(lib, "Summary"));
        await s.Post("api/admin/metadata/bulk", Ask("whole"));
        Assert.Equal(["Fog: -", "Rain: -"], await Said(lib, "Summary"));
        var review = (await s.Get($"api/admin/libraries/{lib}/metadata/review?what=unknown"))!;
        Assert.Equal((2, 0), ((int)review["counts"]!["unknown"]!, (int)review["counts"]!["nobody"]!));
    }

    [Fact]
    public async Task Another_identification_replaces_the_one_before_field_by_field()
    {
        using var source = new Source();
        await s.Put("api/admin/settings", new Dictionary<string, string> { ["metadata.custom"] = JsonSerializer.Serialize(new[] { new { key = "stub", name = "Stub", url = source.Url } }), ["metadata.aggregate"] = "false", ["people.search"] = "false" });
        s.Epub("Again/Glass.epub", "Glass", null);
        var lib = await s.Library("Again", "book", new { metadataProviders = new[] { "custom-stub" } }); var id = await s.ItemId("Again/Glass.epub");
        async Task<JsonNode> Find(string author) => (await s.Post($"api/admin/items/{id}/identify", new { name = "Glass", provider = "custom-stub" }))!.AsArray().Single(c => (string?)c!["author"] == author)!;
        object Choice(JsonNode c, string[]? fields = null, bool hand = false) => new { provider = (string)c["provider"]!, externalId = (string)c["externalId"]!, fields, hand };
        async Task<string> Now() => (await s.Rows("SELECT Authors, Summary, Publisher, Genres FROM Items WHERE Id = $id", id)).Single();

        await s.Post($"api/admin/items/{id}/metadata/apply", Choice(await Find("Wrong Writer")));
        Assert.Equal("Wrong Writer|The wrong text.|Wrong House|Wrong", await Now());

        // Looked at first, side by side.
        var right = await Find("Ana King");
        var lines = (await s.Post($"api/admin/items/{id}/metadata/compare", Choice(right)))!["lines"]!.AsArray();
        Assert.Equal(("Wrong Writer", "Ana King"), ((string)lines.Single(l => (string)l!["field"]! == "authors")!["now"]!, (string)lines.Single(l => (string)l!["field"]! == "authors")!["next"]!));

        // Only the author: the rest stays.
        await s.Post($"api/admin/items/{id}/metadata/apply", Choice(right, ["authors"]));
        Assert.Equal("Ana King|The wrong text.|Wrong House|Wrong", await Now());
        // All of it: what the right one does not know does not stay from the wrong one.
        await s.Post($"api/admin/items/{id}/metadata/apply", Choice(right));
        Assert.Equal("Ana King|The right text.||", await Now());

        // Written by hand: it stays, unless one says so.
        await s.Put($"api/admin/items/{id}", new { summary = "Mine." });
        await s.Post($"api/admin/items/{id}/metadata/apply", Choice(await Find("Wrong Writer")));
        Assert.Equal("Wrong Writer|Mine.|Wrong House|Wrong", await Now());
        await s.Post($"api/admin/items/{id}/metadata/apply", Choice(right, ["summary", "authors", "publisher", "genres"], true));
        Assert.Equal("Ana King|The right text.||", await Now());
    }

    private async Task Sql(string sql)
    {
        await using var c = new SqliteConnection($"Data Source={s.Db};Pooling=False");
        await c.OpenAsync();
        await using var q = c.CreateCommand(); q.CommandText = "PRAGMA busy_timeout = 5000; " + sql;
        await q.ExecuteNonQueryAsync();
    }

    /// <summary>A source of metadata that knows two books of one name.</summary>
    private sealed class Source : IDisposable
    {
        private readonly HttpListener _http = new();
        public string Url { get; }
        public Source()
        {
            var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); Url = $"http://127.0.0.1:{((IPEndPoint)l.LocalEndpoint).Port}"; l.Stop();
            _http.Prefixes.Add(Url + "/"); _http.Start();
            _ = Task.Run(async () =>
            {
                while (_http.IsListening)
                    try
                    {
                        var c = await _http.GetContextAsync();
                        var body = Encoding.UTF8.GetBytes("""{"matches":[{"title":"Glass","author":"Wrong Writer","description":"The wrong text.","publisher":"Wrong House","genres":["Wrong"]},{"title":"Glass","author":"Ana King","description":"The right text."}]}""");
                        c.Response.ContentType = "application/json"; await c.Response.OutputStream.WriteAsync(body); c.Response.Close();
                    }
                    catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
            });
        }
        public void Dispose() => _http.Close();
    }
}
