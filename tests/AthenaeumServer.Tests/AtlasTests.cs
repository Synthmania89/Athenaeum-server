using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>The maps and the pictures that live beside the books: put in a folder, they are on the page, for those who may open the books and for nobody else.</summary>
[Collection("server")]
public class AtlasTests(Server s)
{
    // One black point.
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYGD4DwABBAEAX+XDSwAAAABJRU5ErkJggg==");
    private static byte[] Map(string world, string entry = "map.json")
    {
        using var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true)) { using var w = zip.CreateEntry(entry).Open(); w.Write(Encoding.UTF8.GetBytes($$"""{ "athenaeum": "atlas", "version": 2, "world": {{world}} }""")); }
        return file.ToArray();
    }
    private const string Tide = """
        { "id": "tide", "name": "The Tide", "category": "fantasy", "about": { "authors": ["Robin Salt"], "sagas": ["Salt Tide"], "books": [{ "title": "Ebb" }, { "title": { "en": "Flood", "fr": "Marée" } }] },
          "sheets": [{ "id": "one", "type": "map", "back": "drawn", "ratio": 1.5, "shapes": [{ "kind": "land", "points": [0.1, 0.1, 0.9, 0.1, 0.9, 0.9, 0.1, 0.9] }],
                       "places": [{ "id": "a", "name": "Quay", "x": 0.2, "y": 0.3, "kind": "port" }, { "id": "b", "name": "Far light", "x": 0.8, "y": 0.6, "kind": "tower", "when": { "book": -2, "at": 0.5, "chapter": 3, "of": 6 } }] }] }
        """;
    private async Task<JsonNode?> World(string name) { for (var n = 0; n < 40; n++) { if ((await s.Get("api/plugins/atlas/"))!["worlds"]!.AsArray().FirstOrDefault(w => (string)w!["name"]! == name) is { } w) return w; await Task.Delay(150); } return null; }

    [Fact]
    public async Task What_is_put_beside_the_books_is_on_their_page_and_only_for_those_who_may_open_them()
    {
        s.Epub("Salted/Robin Salt/Salt Tide/01 - Ebb.epub", "Ebb", "Robin Salt", "Salt Tide", 1); s.Epub("Salted/Robin Salt/Salt Tide/02 - Flood.epub", "Flood", "Robin Salt", "Salt Tide", 2);
        Directory.CreateDirectory(s.At("Salted/Robin Salt/Salt Tide/Maps")); Directory.CreateDirectory(s.At("Salted/Robin Salt/Salt Tide/Arts/Portraits"));
        await File.WriteAllBytesAsync(s.At("Salted/Robin Salt/Salt Tide/Maps/The Tide.atlas"), Map(Tide)); await File.WriteAllBytesAsync(s.At("Salted/Robin Salt/Salt Tide/Arts/Portraits/Mara Quill - Ada Brook.png"), Png);
        var library = await s.Library("Salted", "book", new { adult = true, keepBeside = true });
        // Neither folder is a book, nor the series of one.
        Assert.Equal(["Salt Tide (2) in Robin Salt"], await s.Shelves(library));

        var world = await World("The Tide"); Assert.NotNull(world); Assert.Equal(2, (int)world["books"]!); Assert.Equal("Salt Tide", (string)world["kept"]!); Assert.Null(world["file"]);
        var id = (string)world["id"]!; var whole = (await s.Get($"api/plugins/atlas/{id}"))!; Assert.Equal(["Ebb", "Flood"], whole["steps"]!.AsArray().Select(x => (string)x!["title"]!)); Assert.DoesNotContain(s.Books.Replace("\\", "\\\\"), whole.ToJsonString());
        var series = await s.SeriesId(library, "Salt Tide"); var arts = (await s.Get($"api/plugins/atlas/arts?series={series}"))!["arts"]!.AsArray(); var art = Assert.Single(arts)!;
        Assert.Equal(("Mara Quill", "Ada Brook", "Portraits"), ((string)art["name"]!, (string)art["by"]!, (string)art["shelf"]!)); Assert.Equal(HttpStatusCode.OK, (await s.Http.GetAsync($"api/plugins/atlas/arts/{art["id"]}?width=480")).StatusCode);

        using var other = await s.Reader("atlas-other");
        Assert.DoesNotContain("The Tide", await other.GetStringAsync("api/plugins/atlas/"));
        foreach (var url in new[] { id, $"{id}/chapters?need=1:6", $"{id}/export", $"arts?series={series}", $"arts/{art["id"]}", $"arts/{art["id"]}?width=480" }) Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"api/plugins/atlas/{url}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsync($"api/plugins/atlas/arts?series={series}&name=x.png", new ByteArrayContent(Png))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"api/plugins/atlas/{id}")).StatusCode); Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsync("api/plugins/atlas/look", null)).StatusCode);

        // A picture that is sent goes to that folder and to no other, whatever its name says; one that is there is not replaced.
        foreach (var name in new[] { "../../../evil.png", "Mara Quill - Ada Brook.png", "a:b*?.png" }) (await s.Http.PostAsync($"api/plugins/atlas/arts?series={series}&shelf=..%2F..%2FPortraits&name={Uri.EscapeDataString(name)}", new ByteArrayContent(Png))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Http.PostAsync($"api/plugins/atlas/arts?series={series}&name=x.png", new ByteArrayContent("<svg xmlns='http://www.w3.org/2000/svg' onload='alert(1)'/>"u8.ToArray()))).StatusCode);
        var written = Directory.EnumerateFiles(s.Books, "*.png", SearchOption.AllDirectories).Where(p => p.Contains("Salted")).ToList(); Assert.Equal(4, written.Count); Assert.All(written, p => Assert.StartsWith(s.At("Salted/Robin Salt/Salt Tide/Arts/Portraits"), p));

        // What is changed here is written there.
        whole["world"]!["sheets"]![0]!["places"]!.AsArray().Add(new JsonObject { ["id"] = "c", ["name"] = "New pier", ["x"] = .5, ["y"] = .5, ["kind"] = "port" });
        await s.Put($"api/plugins/atlas/{id}", new { sheets = whole["world"]!["sheets"], rev = (int)whole["world"]!["rev"]! });
        string Inside() { try { using var zip = ZipFile.OpenRead(s.At("Salted/Robin Salt/Salt Tide/Maps/The Tide.atlas")); using var r = new StreamReader(zip.GetEntry("map.json")!.Open()); return r.ReadToEnd(); } catch (IOException) { return ""; } }
        for (var n = 0; n < 200 && !Inside().Contains("New pier"); n++) await Task.Delay(150); Assert.Contains("New pier", Inside());
        // Writing the file is the business of the server: whoever goes on drawing saves again, and is not told that the map was changed elsewhere.
        await Task.Delay(600); Assert.Equal((int)whole["world"]!["rev"]! + 1, (int)(await World("The Tide"))!["rev"]!); await s.Put($"api/plugins/atlas/{id}", new { sheets = whole["world"]!["sheets"], rev = (int)whole["world"]!["rev"]! + 1 });
        // The moments are ranks in the story there, never the numbers of this server.
        Assert.Contains("\"book\":-2", Inside().Replace(" ", "")); Assert.DoesNotContain("owner\":1", Inside());
    }

    [Fact]
    public async Task What_is_not_a_map_is_refused_and_a_map_is_cut_to_a_size()
    {
        foreach (var bytes in new[] { "nothing"u8.ToArray(), Map("{}", "other.json"), Map("null"), "{ \"type\": \"FeatureCollection\", \"features\": [] }"u8.ToArray(), "PK\u0003\u0004 broken"u8.ToArray() })
            Assert.Equal(HttpStatusCode.BadRequest, (await s.Http.PostAsync("api/plugins/atlas/import?name=x", new ByteArrayContent(bytes))).StatusCode);
        var odd = """{ "id": "../../x", "name": "Odd", "file": "/etc/passwd", "outside": { "a.png": "/etc/passwd" }, "thumb": "../../athenaeum.db", "owner": 99, "sheets": [{ "type": "map", "back": "picture", "picture": "../../athenaeum.db", "ratio": 1e99, "credit": { "by": "x", "licence": "y", "home": "javascript:alert(1)" }, "places": [{ "name": "p", "x": 1e300, "y": -5, "kind": "city" }] }] }""";
        using var r = await s.Http.PostAsync("api/plugins/atlas/import?name=odd&shared=true", new ByteArrayContent(Map(odd))); r.EnsureSuccessStatusCode(); var id = (string)JsonNode.Parse(await r.Content.ReadAsStringAsync())!["id"]!;
        var text = (await s.Get($"api/plugins/atlas/{id}"))!.ToJsonString(); Assert.DoesNotContain("passwd", text); Assert.DoesNotContain("athenaeum.db", text); Assert.DoesNotContain("javascript", text); Assert.DoesNotContain("\"owner\":99", text);
        foreach (var name in new[] { "world.json", "..%2Fworld.json", "a.png" }) Assert.Equal(HttpStatusCode.NotFound, (await s.Http.GetAsync($"api/plugins/atlas/{id}/picture/{name}")).StatusCode);
        await s.Delete($"api/plugins/atlas/{id}");
    }

    [Fact]
    public async Task Every_ready_map_opens()
    {
        var all = (await s.Get("api/plugins/atlas/catalogue?lang=en"))!.AsArray().Where(e => (bool)e!["ready"]!).ToList(); Assert.True(all.Count >= 31);
        foreach (var e in all)
        {
            var key = (string)e!["id"]!; Assert.True((bool)e["thumb"]!, key); Assert.NotEqual("", (string)e["text"]!);
            var id = (string)(await s.Post($"api/plugins/atlas/catalogue/{key}", new { personal = true, lang = "en" }))!["id"]!; var sheets = (await s.Get($"api/plugins/atlas/{id}"))!["world"]!["sheets"]!.AsArray();
            Assert.All(sheets, x => Assert.True(x!["places"]!.AsArray().Count > 0 || (string)x["back"]! == "solar", key));
            Assert.All(sheets.SelectMany(x => x!["places"]!.AsArray()).Where(_ => (string)sheets[0]!["type"]! == "map"), p => Assert.InRange((double)p!["x"]!, -.02, 1.02));
            await s.Delete($"api/plugins/atlas/{id}");
        }
    }

    /// <summary>A site of maps, busy so many times before it answers.</summary>
    private sealed class Busy(int times, int seconds) : HttpMessageHandler, Athenaeum.Plugins.IOutsideHost
    {
        public int Asked;
        public HttpClient Guarded => new(this, false);
        public HttpClient Open => throw new InvalidOperationException("The maps never go out by this door.");
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            var a = new HttpResponseMessage(++Asked <= times ? HttpStatusCode.TooManyRequests : HttpStatusCode.OK) { RequestMessage = r, Content = new ByteArrayContent(Png) };
            if (Asked <= times) a.Headers.RetryAfter = new(TimeSpan.FromSeconds(seconds)); return Task.FromResult(a);
        }
    }

    [Fact]
    public async Task A_busy_site_is_waited_for_a_moment_and_an_address_from_elsewhere_is_never_asked()
    {
        static Athenaeum.Atlas.Catalogue From(Busy b) => new(b, Microsoft.Extensions.Logging.Abstractions.NullLogger<Athenaeum.Atlas.Catalogue>.Instance);
        var brief = new Busy(1, 0); Assert.Equal(Png, await From(brief).PictureAsync("A map.png", 1920, default)); Assert.Equal(2, brief.Asked);
        var closed = new Busy(9, 0); await Assert.ThrowsAnyAsync<Exception>(() => From(closed).PictureAsync("A map.png", 1920, default)); Assert.Equal(3, closed.Asked);
        var later = new Busy(9, 600); await Assert.ThrowsAnyAsync<Exception>(() => From(later).PictureAsync("A map.png", 1920, default)); Assert.Equal(1, later.Asked);
        var none = new Busy(0, 0); foreach (var a in new[] { "https://example.org/a.png", "http://upload.wikimedia.org/a.png", "https://wikimedia.org.example.org/a.png", "file:///etc/passwd" }) await Assert.ThrowsAnyAsync<Exception>(() => From(none).GetAsync(a, 1000, 5, default));
        Assert.Equal(0, none.Asked);
    }

    [Fact]
    public void A_volume_of_several_books_is_known_and_one_book_that_names_its_trilogy_is_not_taken_for_it()
    {
        JsonNode Title(string en, string fr) => new JsonObject { ["en"] = en, ["fr"] = fr };
        var tide = new Athenaeum.Atlas.About { Authors = ["Robin Salt"], Books = [new(Title("Low Ebb", "Reflux")), new(Title("High Water", "Haute mer"), ["Le large", "Salt Tide Trilogy"]), new(Title("Slack", "Étale"))], Volumes = [new(["Salt Tide Trilogy"], 1, 3, [.25, .5, 1]), new(["Marée de sel - Intégrale 1"], 1, 2), new(["Haute mer"], 2, 2, null, null, .5), new(["Le large"], 2, 2, null, .5)] };
        (int, int?) Of(string title) { var i = new Athenaeum.Plugins.ShelfItem(1, 1, 1, Athenaeum.Plugins.MediaKind.Book, "", title) { Authors = "Robin Salt", Card = null! }; return (Athenaeum.Atlas.Catalogue.PartOf(tide, i), Athenaeum.Atlas.Catalogue.VolumeOf(tide, i)?.To); }
        Assert.Equal((1, 3), Of("The complete Salt Tide Trilogy")); Assert.Equal((1, 3), Of("The Salt Tide Trilogy: Low Ebb, High Water, Slack")); Assert.Equal((1, 2), Of("Marée de sel – intégrale 1"));
        Assert.Equal((2, 2), Of("Haute mer")); Assert.Equal((2, 2), Of("Marée de sel, tome 2 : Haute mer")); Assert.Equal((2, 2), Of("Le large (Marée de sel, 3)")); Assert.Equal((2, null), Of("High Water (The Salt Tide Trilogy, 2)")); Assert.Equal((3, null), Of("Étale")); Assert.Equal((0, null), Of("Another tide"));
    }

    [Fact]
    public async Task What_is_taken_away_waits_in_the_bin_and_comes_back_whole()
    {
        const string home = "Binned/Robin Salt/Bin Tide"; s.Epub($"{home}/01 - Low.epub", "Low", "Robin Salt", "Bin Tide", 1); s.Epub($"{home}/02 - High.epub", "High", "Robin Salt", "Bin Tide", 2);
        Directory.CreateDirectory(s.At($"{home}/Maps")); Directory.CreateDirectory(s.At($"{home}/Arts/Portraits")); var file = s.At($"{home}/Maps/Bin world.atlas"); var one = s.At($"{home}/Arts/Portraits/Ann.png"); var two = s.At($"{home}/Arts/Pier.png");
        await File.WriteAllBytesAsync(file, Map("""{ "id": "bintide", "name": "Bin world", "sheets": [{ "id": "one", "type": "map", "back": "drawn", "ratio": 1.5, "places": [{ "id": "a", "name": "Quay", "x": 0.2, "y": 0.3, "kind": "port" }] }, { "id": "two", "type": "cast", "people": [{ "id": "m", "name": "Mara" }] }] }"""));
        await File.WriteAllBytesAsync(one, Png); await File.WriteAllBytesAsync(two, Png); var library = await s.Library("Binned", "book", new { adult = true, keepBeside = true }); var world = await World("Bin world"); Assert.NotNull(world); var id = (string)world["id"]!; var series = await s.SeriesId(library, "Bin Tide");
        async Task<List<string>> Arts() => [.. (await s.Get($"api/plugins/atlas/arts?series={series}"))!["arts"]!.AsArray().Select(a => (string)a!["name"]!).Order()];
        async Task<List<JsonNode>> Bin() => [.. (await s.Get("api/plugins/atlas/bin"))!["gone"]!.AsArray().Select(g => g!)];
        Assert.Equal(["Ann", "Pier"], await Arts());

        // Nobody takes away what is not theirs, nor looks at what waits.
        using var other = await s.Reader("bin-other"); var ids = (await s.Get($"api/plugins/atlas/arts?series={series}"))!["arts"]!.AsArray().Select(a => (string)a!["id"]!).ToList();
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsJsonAsync("api/plugins/atlas/arts/remove", new { ids })).StatusCode); Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"api/plugins/atlas/{id}")).StatusCode); Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"api/plugins/atlas/{id}/sheets/two")).StatusCode);

        // Pictures: gone from the page and from the folder, and each comes back to its own shelf.
        var gone = (await s.Post("api/plugins/atlas/arts/remove", new { ids }))!["bin"]!.AsArray().Select(x => (string)x!).ToList(); Assert.Equal(2, gone.Count); Assert.False(File.Exists(one)); Assert.False(File.Exists(two)); Assert.Empty(await Arts());
        Assert.Equal(HttpStatusCode.OK, (await s.Http.GetAsync($"api/plugins/atlas/bin/{gone[0]}/picture")).StatusCode); Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"api/plugins/atlas/bin/{gone[0]}/picture")).StatusCode); Assert.Empty(JsonNode.Parse(await other.GetStringAsync("api/plugins/atlas/bin"))!["gone"]!.AsArray());
        Assert.Equal(HttpStatusCode.OK, (await other.PostAsJsonAsync("api/plugins/atlas/bin/empty", new { ids = gone })).StatusCode); Assert.Equal(2, (await Bin()).Count(g => gone.Contains((string)g["id"]!))); Assert.DoesNotContain(s.Books.Replace("\\", "\\\\"), (await s.Get("api/plugins/atlas/bin"))!.ToJsonString());
        // Another one took its name since: both are there.
        await File.WriteAllBytesAsync(two, Png); await s.Post("api/plugins/atlas/bin/back", new { ids = gone }); Assert.True(File.Exists(one)); Assert.True(File.Exists(two)); Assert.Equal(["Ann", "Pier", "Pier 2"], await Arts()); Assert.False(Directory.Exists(s.At($"{home}/Arts/.removed")));

        // A sheet, then the whole map with its file; the folder is looked at in between, and nothing comes back by itself.
        var sheet = (string)(await s.Delete($"api/plugins/atlas/{id}/sheets/two"))!["bin"]!; Assert.Single((await s.Get($"api/plugins/atlas/{id}"))!["world"]!["sheets"]!.AsArray());
        await s.Post("api/plugins/atlas/bin/back", new { ids = new[] { sheet } }); Assert.Equal(["one", "two"], (await s.Get($"api/plugins/atlas/{id}"))!["world"]!["sheets"]!.AsArray().Select(x => (string)x!["id"]!));
        var bin = (string)(await s.Delete($"api/plugins/atlas/{id}"))!["bin"]!; Assert.False(File.Exists(file)); await s.Post("api/plugins/atlas/look"); Assert.DoesNotContain("Bin world", (await s.Get("api/plugins/atlas/"))!["worlds"]!.ToJsonString());
        await s.Post("api/plugins/atlas/bin/back", new { ids = new[] { bin } }); Assert.True(File.Exists(file)); await s.Post("api/plugins/atlas/look"); var back = (await s.Get($"api/plugins/atlas/{id}"))!; Assert.Equal("Mara", (string)back["world"]!["sheets"]![1]!["people"]![0]!["name"]!); Assert.DoesNotContain(await Bin(), g => (string)g["id"]! == bin);

        // The file may stay: it is not opened any more, until the map is put back.
        bin = (string)(await s.Delete($"api/plugins/atlas/{id}?leave=true"))!["bin"]!; Assert.True(File.Exists(file)); await s.Post("api/plugins/atlas/look"); Assert.DoesNotContain("Bin world", (await s.Get("api/plugins/atlas/"))!["worlds"]!.ToJsonString());
        await s.Post("api/plugins/atlas/bin/back", new { ids = new[] { bin } }); Assert.NotNull(await World("Bin world"));
        // For good.
        bin = (string)(await s.Delete($"api/plugins/atlas/{id}"))!["bin"]!; await s.Post("api/plugins/atlas/bin/empty", new { ids = new[] { bin } }); Assert.DoesNotContain(await Bin(), g => (string)g["id"]! == bin); Assert.False(Directory.Exists(s.At($"{home}/Maps/.removed"))); Assert.Equal(HttpStatusCode.OK, (await s.Http.PostAsJsonAsync("api/plugins/atlas/bin/back", new { ids = new[] { bin, "../../x" } })).StatusCode); Assert.False(File.Exists(file));
    }

    [Fact]
    public async Task A_ready_map_is_read_in_the_language_of_who_reads()
    {
        // Taken by somebody who reads French, and read by somebody who reads German: the places, what is said of them, and the words about the world.
        var id = (string)(await s.Post("api/plugins/atlas/catalogue/ancient-egypt", new { personal = true, lang = "fr" }))!["id"]!; var world = (await s.Get($"api/plugins/atlas/{id}"))!["world"]!;
        Assert.StartsWith("L", (string)world["name"]!); Assert.Equal("Das Ägypten der Pharaonen", (string)world["names"]!["de"]!); Assert.NotEqual((string)world["text"]!, (string)world["texts"]!["en"]!); Assert.True(world["texts"]!.AsObject().Count >= 8);
        var memphis = world["sheets"]![0]!["places"]!.AsArray().Single(p => (string)p!["name"]! == "Memphis")!; Assert.Equal("メンフィス", (string)memphis["names"]!["ja"]!); Assert.Equal("Die weißen Mauern.", (string)memphis["notes"]!["de"]!);
        // Words of one's own are said to everybody as they are.
        await s.Put($"api/plugins/atlas/{id}", new { name = "My Nile", text = "Mine.", rev = (int)world["rev"]! }); world = (await s.Get($"api/plugins/atlas/{id}"))!["world"]!;
        Assert.Equal(("My Nile", "Mine."), ((string)world["name"]!, (string)world["text"]!)); Assert.Null(world["names"]); Assert.Null(world["texts"]);
        await s.Delete($"api/plugins/atlas/{id}");
    }

    [Fact]
    public async Task Everything_the_ready_maps_say_is_known_in_the_nine_languages()
    {
        var lacks = new List<string>();
        void Look(JsonNode? n)
        {
            if (n is JsonArray a) foreach (var x in a) Look(x);
            if (n is not JsonObject o) return;
            foreach (var key in new[] { "name", "note", "text" }) if (o[key] is JsonValue v && v.TryGetValue<string>(out var text) && text.Length > 0 && Athenaeum.Atlas.Spoken.In(text, "ru") == text && text.Any(char.IsLetter) && !text.StartsWith("O.K.")) lacks.Add(text);
            foreach (var x in o) if (x.Key is not ("names" or "notes" or "texts" or "credit" or "sky")) Look(x.Value);
        }
        foreach (var e in (await s.Get("api/plugins/atlas/catalogue?lang=en"))!.AsArray().Where(e => (bool)e!["ready"]!))
        {
            var id = (string)(await s.Post($"api/plugins/atlas/catalogue/{(string)e!["id"]!}", new { personal = true, lang = "en" }))!["id"]!; Look((await s.Get($"api/plugins/atlas/{id}"))!["world"]); await s.Delete($"api/plugins/atlas/{id}");
        }
        Assert.Empty(lacks.Distinct());
    }

    private sealed class Kept(string at) : Athenaeum.Plugins.IPluginStorage { public string Folder(Guid pluginId) { Directory.CreateDirectory(at); return at; } }

    [Fact]
    public void The_bin_forgets_after_thirty_days_and_not_before()
    {
        var home = Directory.CreateTempSubdirectory("bin").FullName;
        try
        {
            var arts = Path.Combine(home, "Arts"); Directory.CreateDirectory(arts); var bin = new Athenaeum.Atlas.Bin(new Kept(Path.Combine(home, "data")), Microsoft.Extensions.Logging.Abstractions.NullLogger<Athenaeum.Atlas.Bin>.Instance); var now = new DateTime(2027, 3, 1, 12, 0, 0, DateTimeKind.Utc);
            foreach (var (name, days) in new[] { ("old", 31), ("young", 29) })
            {
                var file = Path.Combine(arts, name + ".png"); File.WriteAllBytes(file, Png); var id = Athenaeum.Atlas.Store.New();
                bin.Put(new(id, "art", name, null, now.AddDays(-days), 1, "Maya", 1) { Files = Athenaeum.Atlas.Bin.Take([file], arts, id) }); Assert.False(File.Exists(file));
            }
            Assert.Equal(1, bin.Purge(now)); var left = Assert.Single(bin.All); Assert.Equal("young", left.Name); Assert.Single(Directory.GetFiles(Path.Combine(arts, ".removed")));
            Athenaeum.Atlas.Bin.Return(left.Files); Assert.True(File.Exists(Path.Combine(arts, "young.png"))); Assert.False(Directory.Exists(Path.Combine(arts, ".removed")));
        }
        finally { Directory.Delete(home, true); }
    }
}
