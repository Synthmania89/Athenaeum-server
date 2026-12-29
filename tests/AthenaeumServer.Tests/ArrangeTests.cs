using System.Text.Json.Nodes;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>Folders, series, sagas and collections, on the real server: what is in the table, and what the interface is told.</summary>
[Collection("server")]
public class ArrangeTests(Server s)
{
    [Fact]
    public async Task Novels_by_author_collection_trilogy_and_book()
    {
        foreach (var (rel, title) in new[] { ("Realm of Ash/Ember Trilogy/01 - Spark", "Spark"), ("Realm of Ash/Ember Trilogy/02 - Flame", "Flame"), ("Realm of Ash/Ember Trilogy/03 - Smoke", "Smoke"), ("Realm of Ash/Frost Trilogy/01 - Rime", "Rime"), ("Realm of Ash/Frost Trilogy/02 - Ice", "Ice"), ("Mist/Fog", "Fog"), ("Mist/Haze", "Haze"), ("The Orphan", "The Orphan") })
            s.Epub($"Novels/Ivy Stone/{rel}.epub", title, "Ivy Stone");
        s.Epub("Novels/Ana King/Harbour.epub", "Harbour", "Ana King"); s.Epub("Novels/Ana King/Quay.epub", "Quay", "Ana King");
        s.Epub("Novels/Lone.epub", "Lone", "Leo Marsh");
        var lib = await s.Library("Novels", "book");

        Assert.Equal(["Ana King: Author", "Ivy Stone: Author", "Realm of Ash: Collection in Ivy Stone"], await s.Groups(lib));
        Assert.Equal(["Ember Trilogy (3) in Realm of Ash", "Frost Trilogy (2) in Realm of Ash", "Harbour in Ana King", "Lone", "Mist (2) in Ivy Stone", "Quay in Ana King", "The Orphan in Ivy Stone"], await s.Shelves(lib));

        // The interface: a trilogy has a page, a book alone has only its own.
        var cards = (await s.Get($"api/libraries/{lib}/series?limit=0"))!["items"]!.AsArray();
        JsonNode Card(string name) => cards.Single(c => (string)c!["name"]! == name)!;
        Assert.Equal("trilogy", (string?)Card("Ember Trilogy")["form"]);
        Assert.Null(Card("Ember Trilogy")["itemId"]);
        Assert.Equal(await s.ItemId("Novels/Lone.epub"), (int?)Card("Lone")["itemId"]);
        Assert.True((bool)(await s.Get($"api/items/{await s.ItemId("Novels/Lone.epub")}"))!["standalone"]!);
        Assert.False((bool)(await s.Get($"api/items/{await s.ItemId("Novels/Ivy Stone/Mist/Fog.epub")}"))!["standalone"]!);

        // By author: a face, then trilogies, series and books alone, each once.
        var shelves = (await s.Get($"api/libraries/{lib}/shelves"))!;
        Assert.Equal(["Ana King", "Leo Marsh", "Ivy Stone"], shelves["blocks"]!.AsArray().Select(b => (string)b!["name"]!));
        var ivy = shelves["blocks"]!.AsArray().Last()!;
        Assert.Equal(["trilogy:2", "series:1", "alone:1"], ivy["parts"]!.AsArray().Select(p => $"{p!["key"]}:{p["total"]}"));
        Assert.Equal(9 - 1, (int)ivy["books"]!);

        // The page of the collection holds its two trilogies with their volumes.
        var group = int.Parse((await s.Rows("SELECT Id FROM Groups WHERE Name = 'Realm of Ash'")).Single());
        var page = (await s.Get($"api/groups/{group}"))!;
        Assert.Equal(("Realm of Ash", 2, 5, "Ivy Stone"), ((string)page["name"]!, (int)page["series"]!, (int)page["books"]!, (string)page["within"]!["name"]!));
        Assert.Equal(["Spark", "Flame", "Smoke"], page["blocks"]!.AsArray().Single(b => (string)b!["name"]! == "Ember Trilogy")!["parts"]![0]!["cards"]!.AsArray().Select(c => (string)c!["book"]!["item"]!["title"]!));

        // Again and again: nothing twice, and the same numbers.
        var ids = await s.Rows("SELECT Id, SeriesId FROM Items WHERE LibraryId = $id ORDER BY Id", lib);
        await s.Scan(lib); await s.Scan(lib);
        Assert.Equal(ids, await s.Rows("SELECT Id, SeriesId FROM Items WHERE LibraryId = $id ORDER BY Id", lib));
        Assert.Equal(3, (await s.Groups(lib)).Length);
    }

    [Fact]
    public async Task Comics_by_collection_with_one_alone_in_it_and_one_alone_in_the_library()
    {
        for (var n = 1; n <= 3; n++) s.Cbz($"Comics/Lantern Collection/Lantern/Lantern - Volume 0{n}.cbz");
        s.Cbz("Comics/Lantern Collection/Night Watch/Night Watch - Volume 01.cbz"); s.Cbz("Comics/Lantern Collection/Night Watch/Night Watch - Volume 02.cbz");
        s.Cbz("Comics/Lantern Collection/The Last Lamp.cbz"); s.Cbz("Comics/Clockwork.cbz");
        s.Cbz("Comics/Tide/Tide T01.cbz"); s.Cbz("Comics/Tide/Tide T02.cbz");
        var lib = await s.Library("Comics", "comic");
        Assert.Equal(["Lantern Collection: Collection"], await s.Groups(lib));
        Assert.Equal(["Clockwork", "Lantern (3) in Lantern Collection", "Night Watch (2) in Lantern Collection", "The Last Lamp in Lantern Collection", "Tide (2)"], await s.Shelves(lib));
        // Comics are shown by series; the way of collections is there too, and not that of studios.
        var shelves = (await s.Get($"api/libraries/{lib}/shelves"))!;
        Assert.Equal(("series", 1), ((string)shelves["by"]!, shelves["blocks"]!.AsArray().Count(b => (string)b!["type"]! == "alone")));
        Assert.Equal(["series", "collection"], shelves["ways"]!.AsArray().Select(w => (string)w!));
        var by = (await s.Get($"api/libraries/{lib}/shelves?by=collection"))!["blocks"]!.AsArray();
        Assert.Equal(["collection:Lantern Collection", "series:Tide", "alone:"], by.Select(b => $"{b!["type"]}:{b["name"]}"));
    }

    [Fact]
    public async Task Audiobooks_have_their_own_folders_and_their_own_rules()
    {
        foreach (var f in new[] { "Ivy Stone/Ember Trilogy/01 - Spark/a.mp3", "Ivy Stone/Ember Trilogy/01 - Spark/b.mp3", "Ivy Stone/Ember Trilogy/02 - Flame/a.mp3", "Ivy Stone/The Orphan/1.mp3", "Glass Sea/Glass Sea.mp3", "Alone at Sea.mp3", "Leo Marsh/Rivers/Rivers 1/x.mp3", "Leo Marsh/Rivers/Rivers 2/x.mp3", "Leo Marsh/The Ford.mp3" }) s.Sound($"Audio/{f}");
        var lib = await s.Library("Audio", "audiobook");
        Assert.Equal(["Alone at Sea", "Ember Trilogy (2) in Ivy Stone", "Glass Sea", "Rivers (2) in Leo Marsh", "The Ford in Leo Marsh", "The Orphan in Ivy Stone"], await s.Shelves(lib));
        // A book that names nobody is by the author of its folder.
        Assert.Equal(["Ivy Stone"], await s.Rows("SELECT DISTINCT Authors FROM Items WHERE LibraryId = $id AND Path LIKE '%Ivy Stone%'", lib));
    }

    [Fact]
    public async Task Folders_and_files_that_move_keep_their_books()
    {
        foreach (var t in new[] { "One", "Two", "Three" }) s.Epub($"Moves/Ivy Stone/Mist/{t}.epub", t, "Ivy Stone");
        foreach (var t in new[] { "Four", "Five" }) s.Epub($"Moves/Ivy Stone/Dew/{t}.epub", t, "Ivy Stone");
        s.Epub("Moves/Ivy Stone/Six.epub", "Six", "Ivy Stone");
        var lib = await s.Library("Moves", "book");
        var two = await s.ItemId("Moves/Ivy Stone/Mist/Two.epub"); var mist = await s.SeriesId(lib, "Mist"); var ivy = (await s.Rows("SELECT Id FROM Groups WHERE LibraryId = $id", lib)).Single();
        await s.Put($"api/items/{two}/progress", new { locator = "x", percent = .4 });

        // The folder of the series and that of the author have another name.
        Directory.Move(s.At("Moves/Ivy Stone/Mist"), s.At("Moves/Ivy Stone/Grey Mist"));
        Directory.Move(s.At("Moves/Ivy Stone"), s.At("Moves/Stone, Ivy"));
        await s.Scan(lib);
        Assert.Equal(["Dew (2) in Ivy Stone", "Grey Mist (3) in Ivy Stone", "Six in Ivy Stone"], await s.Shelves(lib));
        Assert.Equal((mist, two, ivy), (await s.SeriesId(lib, "Grey Mist"), await s.ItemId("Moves/Stone, Ivy/Grey Mist/Two.epub"), (await s.Rows("SELECT Id FROM Groups WHERE LibraryId = $id", lib)).Single()));

        // From one series to the other, and one that is not there any more.
        File.Move(s.At("Moves/Stone, Ivy/Grey Mist/Two.epub"), s.At("Moves/Stone, Ivy/Dew/Two.epub"));
        File.Delete(s.At("Moves/Stone, Ivy/Grey Mist/One.epub"));
        await s.Scan(lib);
        Assert.Equal(["Dew (3) in Ivy Stone", "Six in Ivy Stone", "Three in Ivy Stone"], await s.Shelves(lib) is var now && now.Contains("Grey Mist in Ivy Stone") ? [.. now.Select(n => n == "Grey Mist in Ivy Stone" ? "Three in Ivy Stone" : n).Order()] : now);
        Assert.Equal(two, await s.ItemId("Moves/Stone, Ivy/Dew/Two.epub"));
        Assert.Equal([$"{two}|{await s.SeriesId(lib, "Dew")}|0.4"], await s.Rows("SELECT ItemId, SeriesId, Percent FROM Progress WHERE ItemId = " + two));
    }

    [Fact]
    public async Task Another_way_to_read_the_folders_is_tried_applied_and_taken_back()
    {
        for (var n = 1; n <= 2; n++) { s.Cbz($"Ways/Pine Studio/Cone/Cone 0{n}.cbz"); s.Cbz($"Ways/Pine Studio/Needle/Needle 0{n}.cbz"); s.Cbz($"Ways/Harbour/Quay/Quay 0{n}.cbz"); }
        var lib = await s.Library("Ways", "comic"); var other = await s.Library("Ways too", "comic");
        var cone = await s.SeriesId(lib, "Cone"); var item = await s.ItemId("Ways/Pine Studio/Cone/Cone 01.cbz");
        await s.Put($"api/admin/series/{cone}", new { summary = "Written by hand." });
        Assert.Equal(["Harbour: Collection", "Pine Studio: Collection"], await s.Groups(lib));
        var was = await s.Rows("SELECT Id, SeriesId FROM Items WHERE LibraryId = $id ORDER BY Id", lib);

        // One floor only: each folder at the top is a series. Trying it changes nothing.
        var layout = new { levels = new[] { "series" }, smart = false };
        var trial = (await s.Post($"api/admin/libraries/{lib}/layout/try", layout))!;
        // Three series go, and the two collections with them.
        Assert.Equal((6, 2, 5), ((int)trial["moves"]!, trial["made"]!.AsArray().Count, trial["gone"]!.AsArray().Count));
        Assert.Equal(was, await s.Rows("SELECT Id, SeriesId FROM Items WHERE LibraryId = $id ORDER BY Id", lib));

        Assert.Equal(6, (int)(await s.Put($"api/admin/libraries/{lib}/layout", layout))!["moved"]!);
        Assert.Equal(["Harbour (2)", "Pine Studio (4)"], await s.Shelves(lib));
        Assert.Empty(await s.Groups(lib));
        Assert.Equal(item, await s.ItemId("Ways/Pine Studio/Cone/Cone 01.cbz"));
        // The other library has its own.
        Assert.False((bool)(await s.Get($"api/admin/libraries/{other}/layout"))!["changed"]!);

        // Back: the same pages, with what was written on them.
        var before = (await s.Get($"api/admin/libraries/{lib}/layout"))!["before"]!.AsArray();
        await s.Post($"api/admin/libraries/{lib}/layout/back/{(int)before[0]!["id"]!}");
        Assert.Equal(was, await s.Rows("SELECT Id, SeriesId FROM Items WHERE LibraryId = $id ORDER BY Id", lib));
        Assert.Equal(["Written by hand."], await s.Rows("SELECT Summary FROM Series WHERE Id = $id", cone));
        Assert.Equal(["Harbour: Collection", "Pine Studio: Collection"], await s.Groups(lib));

        // One folder, by hand: no book moves, but its page is another one. And it stays so after a scan.
        trial = (await s.Post($"api/admin/libraries/{lib}/layout/try", new { folders = new Dictionary<string, string> { ["Pine Studio"] = "studio" } }))!;
        Assert.Equal((0, 0, 0, 1), ((int)trial["moves"]!, (int)trial["totals"]!["made"]!, (int)trial["totals"]!["gone"]!, (int)trial["totals"]!["changed"]!));
        Assert.Equal(("Pine Studio", "collection", "studio"), ((string)trial["changed"]![0]!["name"]!, (string)trial["changed"]![0]!["wasRole"]!, (string)trial["changed"]![0]!["role"]!));
        await s.Put($"api/admin/libraries/{lib}/layout/folder", new { path = "Pine Studio", role = "studio" });
        await s.Scan(lib);
        Assert.Equal(["Harbour: Collection", "Pine Studio: Studio"], await s.Groups(lib));
        Assert.Contains("studio", (await s.Get($"api/libraries/{lib}/shelves?by=studio"))!["ways"]!.AsArray().Select(w => (string)w!));
        Assert.Equal(["Pine Studio", ""], (await s.Get($"api/libraries/{lib}/shelves?by=studio"))!["blocks"]!.AsArray().Select(b => (string?)b!["name"] ?? ""));
    }

    [Fact]
    public async Task A_saga_made_by_the_server_and_one_made_by_hand_are_one()
    {
        // Each in a folder of its own, and the files say the saga: the server makes its page.
        for (var n = 1; n <= 3; n++) s.Epub($"Sagas/Volume of Glass {n}/Glass {n}.epub", $"Glass {n}", "Ana King", "Glass Sea", n);
        s.Epub("Sagas/Glass Coda/Glass Coda.epub", "Glass Coda", "Ana King");
        var lib = await s.Library("Sagas", "book");
        var page = await s.SeriesId(lib, "Glass Sea");
        Assert.Equal(["Glass Coda", "Glass Sea (3)"], await s.Shelves(lib));

        // Somebody makes it again, with another name and one book more: it is the same page.
        var books = new[] { "Volume of Glass 1/Glass 1", "Volume of Glass 2/Glass 2", "Volume of Glass 3/Glass 3", "Glass Coda/Glass Coda" };
        var ids = new List<object>(); foreach (var (b, n) in books.Select((b, n) => (b, n))) ids.Add(new { id = await s.ItemId($"Sagas/{b}.epub"), number = n + 1 });
        var made = (int)(await s.Post("api/admin/sagas/books", new { name = "The Sea of Glass", books = ids }))!["series"]!;
        Assert.Equal(page, made);
        Assert.Equal(["The Sea of Glass (4)"], await s.Shelves(lib));

        // Its type is what somebody says, and its name goes to its books.
        await s.Put($"api/admin/series/{page}", new { name = "Glass Quartet", form = "saga" });
        await s.Scan(lib);
        Assert.Equal(["Glass Quartet (4)"], await s.Shelves(lib));
        Assert.Equal(["Glass Quartet"], await s.Rows("SELECT DISTINCT Saga FROM Items WHERE LibraryId = $id", lib));
        var d = (await s.Get($"api/series/{page}"))!;
        Assert.Equal(("saga", "saga", false), ((string)d["form"]!, (string)d["formSaid"]!, (bool)d["alone"]!));
        await s.Put($"api/admin/series/{page}", new { form = "" });
        Assert.Equal("series", (string)(await s.Get($"api/series/{page}"))!["form"]!);
    }

    [Fact]
    public async Task Two_pages_of_one_saga_become_one()
    {
        for (var n = 1; n <= 2; n++) { s.Epub($"Merge/Ana King/Glass Sea/Glass {n}.epub", $"Glass {n}", "Ana King"); s.Epub($"Merge/Ana King/Sea of Glass/Deep {n}.epub", $"Deep {n}", "Ana King"); }
        var lib = await s.Library("Merge", "book");
        var from = await s.SeriesId(lib, "Sea of Glass"); var into = await s.SeriesId(lib, "Glass Sea");
        await s.Put($"api/admin/series/{from}", new { summary = "Written by hand." });
        var said = await s.Rows("SELECT Id, SeriesId, Saga, SagaNumber, LockedFields FROM Items WHERE LibraryId = $id ORDER BY Id", lib);
        Assert.Equal(into, (int)(await s.Post($"api/admin/series/{from}/merge", new { into }))!["series"]!);
        Assert.Equal(["Glass Sea (4) in Ana King"], await s.Shelves(lib));
        // What somebody put together stays together.
        await s.Scan(lib);
        Assert.Equal(["Glass Sea (4) in Ana King"], await s.Shelves(lib));
        // Unless they change their mind: two pages again, with what was written on each, and a scan leaves them so.
        var before = (await s.Get($"api/admin/libraries/{lib}/layout"))!["before"]!.AsArray();
        Assert.Equal("merge", (string)before[0]!["why"]!);
        await s.Post($"api/admin/libraries/{lib}/layout/back/{(int)before[0]!["id"]!}");
        Assert.Equal(said, await s.Rows("SELECT Id, SeriesId, Saga, SagaNumber, LockedFields FROM Items WHERE LibraryId = $id ORDER BY Id", lib));
        await s.Scan(lib);
        Assert.Equal(["Glass Sea (2) in Ana King", "Sea of Glass (2) in Ana King"], await s.Shelves(lib));
        Assert.Equal(["Written by hand."], await s.Rows("SELECT Summary FROM Series WHERE Id = $id", from));
    }

    [Fact]
    public async Task What_somebody_wrote_on_a_collection_and_on_a_series_is_there_again_in_a_library_that_is_added_again()
    {
        for (var n = 1; n <= 2; n++) { s.Cbz($"Again/Lamp Collection/Wick/Wick 0{n}.cbz"); s.Cbz($"Again/Lamp Collection/Oil/Oil 0{n}.cbz"); }
        var lib = await s.Library("Again", "comic", new { keepBeside = true });
        var lamp = int.Parse((await s.Rows("SELECT Id FROM Groups WHERE LibraryId = $id", lib)).Single());
        await s.Put($"api/admin/groups/{lamp}", new { name = "The Lamps", summary = "All of them." });
        await s.Put($"api/admin/series/{await s.SeriesId(lib, "Wick")}", new { form = "trilogy", studios = "Pine Studio" });
        var file = s.At("Again/Lamp Collection/folder.info"); var wick = s.At("Again/Lamp Collection/Wick/series.info");
        for (var n = 0; n < 120 && !(File.Exists(file) && File.Exists(wick) && File.ReadAllText(wick).Contains("trilogy")); n++) await Task.Delay(250);
        Assert.Contains("The Lamps", await File.ReadAllTextAsync(file));

        await s.Delete($"api/admin/libraries/{lib}");
        lib = await s.Library("Again", "comic", new { keepBeside = true });
        Assert.Equal(["The Lamps|All of them.|name,summary"], await s.Rows("SELECT Name, Summary, LockedFields FROM Groups WHERE LibraryId = $id", lib));
        Assert.Equal(["Oil||", "Wick|trilogy|Pine Studio"], await s.Rows("SELECT Name, Form, Studios FROM Series WHERE LibraryId = $id ORDER BY Name", lib));
        Assert.Equal(["Oil (2) in The Lamps", "Wick (2) in The Lamps"], await s.Shelves(lib));
    }

    [Fact]
    public async Task A_folder_comes_before_what_a_file_says_of_its_saga()
    {
        for (var n = 1; n <= 3; n++) s.Epub($"First/Ana King/Tide Trilogy/{n:00} - Tide {n}.epub", $"Tide {n}", "Ana King", "World of Water", n + 3);
        s.Epub("First/Ana King/Delta.epub", "Delta", "Ana King", "World of Water", 9);
        var lib = await s.Library("First", "book");
        Assert.Equal(["Delta in Ana King", "Tide Trilogy (3) in Ana King"], await s.Shelves(lib));
        Assert.Equal(["Tide Trilogy|1", "Tide Trilogy|2", "Tide Trilogy|3"], await s.Rows("SELECT Saga, SagaNumber FROM Items WHERE LibraryId = $id AND Title LIKE 'Tide%' ORDER BY SagaNumber", lib));
    }

    [Fact]
    public async Task How_a_library_is_shown_belongs_to_that_library_and_an_author_may_have_their_own()
    {
        for (var n = 1; n <= 2; n++) { s.Epub($"View/Ivy Stone/Mist/Mist {n}.epub", $"Mist {n}", "Ivy Stone"); s.Epub($"View/Ana King/Glass/Glass {n}.epub", $"Glass {n}", "Ana King"); }
        s.Epub("View/Ivy Stone/Orphan.epub", "Orphan", "Ivy Stone"); s.Epub("View/Ana King/Quay.epub", "Quay", "Ana King");
        var lib = await s.Library("View", "book"); var other = await s.Library("View too", "audiobook");
        string Parts(JsonNode shelves, string who) => string.Join(",", shelves["blocks"]!.AsArray().Single(b => (string?)b!["name"] == who)!["parts"]!.AsArray().Select(p => (string)p!["key"]!));
        Assert.Equal("series,alone", Parts((await s.Get($"api/libraries/{lib}/shelves"))!, "Ivy Stone"));

        await s.Put($"api/admin/libraries/{lib}/view/maker", new { key = "ivystone", rows = 2, parts = new object[] { new { key = "alone", on = true }, new { key = "series", on = true } } });
        var now = (await s.Get($"api/libraries/{lib}/shelves"))!;
        Assert.Equal(("alone,series", "series,alone"), (Parts(now, "Ivy Stone"), Parts(now, "Ana King")));
        Assert.Equal([1, 2], now["blocks"]!.AsArray().OrderBy(b => (string)b!["name"]!).Select(b => (int)b!["rows"]!));

        // The usual ones change for the others only; and only here.
        await s.Put($"api/admin/libraries/{lib}/view", new { mode = "grid", by = "series", rows = 3, backdrop = false, parts = new object[] { new { key = "alone", on = false } }, makers = new { ivystone = new { rows = 2, parts = new object[] { new { key = "alone", on = true } } } } });
        now = (await s.Get($"api/libraries/{lib}/shelves?by=author"))!;
        Assert.Equal(("grid", 3, "alone,series", "series"), ((string)now["mode"]!, (int)now["rows"]!, Parts(now, "Ivy Stone"), Parts(now, "Ana King")));
        Assert.Equal(("shelves", "author", 1), ((string)(await s.Get($"api/libraries/{other}/shelves"))!["mode"]!, (string)(await s.Get($"api/libraries/{other}/shelves"))!["by"]!, (int)(await s.Get($"api/libraries/{other}/shelves"))!["rows"]!));
    }
}
