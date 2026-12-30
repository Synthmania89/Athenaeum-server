using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>What each person reads is kept for that person: moments, readings, the list of what they want to read, and what they marked.</summary>
[Collection("server")]
public class JournalTests(Server s)
{
    private static async Task<JsonNode> Ask(HttpClient c, string url) => JsonNode.Parse(await c.GetStringAsync(url))!;
    private static async Task<JsonNode> Say(HttpClient c, HttpMethod how, string url, object? body = null)
    {
        using var r = await c.SendAsync(new HttpRequestMessage(how, url) { Content = body == null ? null : JsonContent.Create(body) });
        var text = await r.Content.ReadAsStringAsync(); Assert.True(r.IsSuccessStatusCode, $"{how} {url}: {(int)r.StatusCode} {text}");
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }
    private static Task Turn(HttpClient c, int item, object place) => Say(c, HttpMethod.Put, $"api/items/{item}/progress", place);

    [Fact]
    public async Task Reading_is_followed_by_itself_and_belongs_to_whoever_reads()
    {
        s.Epub("Diary/The Harbour.epub", "The Harbour", "Ivy Stone"); await s.Library("Diary", "book"); var id = await s.ItemId("Diary/The Harbour.epub");
        using var dot = await s.Reader("Dot of the diary"); using var eli = await s.Reader("Eli of the diary");
        // Opened and closed: nothing to tell.
        await Turn(dot, id, new { percent = .01, locator = "epubcfi(/6/2)", spent = 2, ago = 900 });
        Assert.Equal(0, (int)(await Ask(dot, "api/me/sessions"))["total"]!);
        await Turn(dot, id, new { percent = .2, locator = "epubcfi(/6/4)", spent = 90, ago = 800 });
        await Turn(dot, id, new { percent = .4, locator = "epubcfi(/6/6)", spent = 9999, ago = 400 });
        var all = await Ask(dot, "api/me/sessions"); var one = all["sessions"]!.AsArray().Single()!;
        // The seconds that the browser says are believed only as far as the clock allows.
        Assert.InRange((int)one["seconds"]!, 480, 510); Assert.Equal(.4, (double)one["to"]!, 3); Assert.Equal("web", (string?)one["via"]);
        var about = await Ask(dot, $"api/items/{id}/journal"); Assert.Equal("reading", (string?)about["state"]); Assert.Single(about["reads"]!.AsArray());
        // Finished, then read again from the start: two readings.
        await Turn(dot, id, new { percent = 1.0, locator = "epubcfi(/6/8)" });
        Assert.Equal("finished", (string?)(await Ask(dot, $"api/items/{id}/journal"))["state"]);
        await Turn(dot, id, new { percent = .97, locator = "epubcfi(/6/7)" }); Assert.Single((await Ask(dot, $"api/items/{id}/journal"))["reads"]!.AsArray());
        await Turn(dot, id, new { percent = .05, locator = "epubcfi(/6/2)" });
        var reads = (await Ask(dot, $"api/me/reads?item={id}"))["reads"]!.AsArray(); Assert.Equal([2, 1], reads.Select(r => (int)r!["nth"]!));
        // Nobody else, administrator included, has an address for it.
        Assert.Equal(0, (int)(await Ask(eli, "api/me/reads"))["total"]!);
        var hers = (int)reads[0]!["id"]!;
        Assert.Equal(HttpStatusCode.NotFound, (await eli.DeleteAsync($"api/me/reads/{hers}")).StatusCode); Assert.Equal(HttpStatusCode.NotFound, (await s.Http.PutAsJsonAsync($"api/me/reads/{hers}", new { note = "x" })).StatusCode);
        // Her own note and stars, and a date that cannot be.
        var told = await Say(dot, HttpMethod.Put, $"api/me/reads/{hers}", new { note = "Better the second time", rating = 4.3 }); Assert.Equal(4.5, (double)told["rating"]!);
        Assert.Equal(HttpStatusCode.BadRequest, (await dot.PutAsJsonAsync($"api/me/reads/{hers}", new { state = 1, startedAt = "2025-05-02", endedAt = "2025-05-01" })).StatusCode);
    }

    [Fact]
    public async Task Off_means_off_and_erased_means_erased()
    {
        s.Epub("Quiet/The Shut Door.epub", "The Shut Door", "Ivy Stone"); await s.Library("Quiet", "book"); var id = await s.ItemId("Quiet/The Shut Door.epub");
        using var fay = await s.Reader("Fay who keeps nothing");
        await Turn(fay, id, new { percent = .3, locator = "epubcfi(/6/4)", spent = 60 });
        Assert.Equal(1, (int)(await Ask(fay, "api/me/journal"))["sessions"]!);
        await Say(fay, HttpMethod.Delete, "api/me/journal"); await Say(fay, HttpMethod.Put, "api/me/journal", new { on = false });
        await Turn(fay, id, new { percent = .6, locator = "epubcfi(/6/6)", spent = 60 });
        var now = await Ask(fay, "api/me/journal"); Assert.False((bool)now["on"]!); Assert.Equal(0, (int)now["reads"]!); Assert.Equal(0, (int)now["sessions"]!);
        // The place in the book is something else: it is there.
        Assert.Equal(.6, (double)(await Ask(fay, $"api/items/{id}/progress"))["percent"]!, 3);
    }

    [Fact]
    public async Task To_read_paused_given_up_and_taken_up_again()
    {
        for (var n = 1; n <= 3; n++) s.Cbz($"States/Kites/Kites 0{n}.cbz");
        var lib = await s.Library("States", "comic"); var a = await s.ItemId("States/Kites/Kites 01.cbz"); var b = await s.ItemId("States/Kites/Kites 02.cbz");
        using var gus = await s.Reader("Gus of the kites");
        async Task<int[]> Wanted() => [.. (await Ask(gus, "api/me/wanted")).AsArray().Select(c => (int)c!["item"]!["id"]!)];
        async Task<int[]> Row() => [.. (await Ask(gus, "api/home"))["continueItems"]!.AsArray().Select(c => (int)c!["item"]!["id"]!)];
        await Say(gus, HttpMethod.Put, $"api/items/{a}/state", new { state = "want" }); await Say(gus, HttpMethod.Put, $"api/items/{b}/state", new { state = "want" });
        Assert.Equal([b, a], await Wanted());
        // Begun: it is not on the list of what is to be read any more.
        await Turn(gus, a, new { page = 0, percent = .5, spent = 20 }); Assert.Equal([b], await Wanted()); Assert.Equal([a], await Row());
        Assert.Equal("paused", (string?)(await Say(gus, HttpMethod.Put, $"api/items/{a}/state", new { state = "paused" }))["state"]); Assert.Empty(await Row());
        await Say(gus, HttpMethod.Put, $"api/items/{a}/state", new { state = "dropped" });
        Assert.NotNull((await Ask(gus, $"api/me/reads?item={a}"))["reads"]![0]!["endedAt"]);
        await Turn(gus, a, new { page = 1, percent = .8, finished = false, spent = 20 });
        Assert.Equal("reading", (string?)(await Ask(gus, $"api/items/{a}/journal"))["state"]); Assert.Equal([a], await Row());
        // A whole series marked as read has no day: nobody read it in one second.
        var series = (int)(await Ask(gus, $"api/items/{a}"))["card"]!["seriesId"]!;
        await Say(gus, HttpMethod.Post, $"api/series/{series}/read-state?finished=true");
        var done = (await Ask(gus, "api/me/reads?state=finished"))["reads"]!.AsArray(); Assert.Equal(3, done.Count); Assert.Equal(2, done.Count(r => r!["endedAt"] == null));
        await Say(gus, HttpMethod.Post, $"api/series/{series}/read-state?finished=false");
        // What was only marked is gone, what was really read is still told.
        Assert.Equal([a], (await Ask(gus, "api/me/reads"))["reads"]!.AsArray().Select(r => (int)r!["itemId"]!));
        Assert.Equal(HttpStatusCode.BadRequest, (await gus.PutAsJsonAsync($"api/items/{a}/state", new { state = "burnt" })).StatusCode);
    }

    [Fact]
    public async Task Passages_are_marked_found_moved_out_and_back_in()
    {
        s.Epub("Marks/The Lamp.epub", "The Lamp", "Ana King"); await s.Library("Marks", "book"); var id = await s.ItemId("Marks/The Lamp.epub");
        using var hal = await s.Reader("Hal of the lamp"); using var ira = await s.Reader("Ira of the lamp");
        var m = await Say(hal, HttpMethod.Post, $"api/items/{id}/marks", new { cfi = "epubcfi(/6/4!/4/2,/1:0,/1:9)", percent = .2, text = "=The light went out.", chapter = "One", color = "green", style = "wave", note = "Why?" });
        Assert.Equal("green", (string?)m["color"]);
        await Say(hal, HttpMethod.Post, $"api/items/{id}/marks", new { cfi = "epubcfi(/6/2!/4/2,/1:0,/1:4)", percent = .1, text = "First", color = "burgundy" });
        Assert.Equal(["First", "=The light went out."], (await Ask(hal, $"api/items/{id}/marks")).AsArray().Select(x => (string?)x!["text"]));
        Assert.Empty((await Ask(ira, $"api/items/{id}/marks")).AsArray()); Assert.Equal(HttpStatusCode.NotFound, (await ira.DeleteAsync($"api/me/marks/{m["id"]}")).StatusCode);
        Assert.Equal(1, (int)(await Ask(hal, "api/me/marks?q=light"))["total"]!); Assert.Equal(1, (int)(await Ask(hal, "api/me/marks?color=yellow"))["total"]!);
        // A spreadsheet does not run what was written in a book.
        Assert.Contains("\"'=The light went out.\"", await hal.GetStringAsync("api/me/marks/export?format=csv"));
        Assert.Contains("> First", await hal.GetStringAsync("api/me/marks/export?format=md"));
        var file = await Ask(hal, "api/me/marks/export?format=json");
        // Put aside, then back.
        await Say(hal, HttpMethod.Delete, $"api/me/marks/{m["id"]}"); Assert.Equal(1, (int)(await Ask(hal, "api/me/marks?trash=true"))["total"]!);
        Assert.Equal(1, (int)(await Say(hal, HttpMethod.Post, "api/me/marks/many", new { ids = new[] { (int)m["id"]! }, @do = "restore" }))["count"]!);
        // Somebody else brings the same file: matched by title, added once.
        foreach (var l in file.AsArray()) l!.AsObject().Remove("itemId");
        file.AsArray().Add(new JsonObject { ["title"] = "Nowhere", ["text"] = "x" });
        var came = await Say(ira, HttpMethod.Post, "api/me/marks/import", file); Assert.Equal(2, (int)came["added"]!); Assert.Equal("Nowhere", (string?)came["lost"]![0]!["title"]);
        Assert.Equal(2, (int)(await Say(ira, HttpMethod.Post, "api/me/marks/import", file))["known"]!);
        Assert.Equal(HttpStatusCode.BadRequest, (await hal.PostAsJsonAsync($"api/items/{id}/marks", new { text = "nowhere in the book" })).StatusCode);
    }

    [Fact]
    public async Task A_font_is_a_font_and_stays_with_its_owner()
    {
        using var jo = await s.Reader("Jo of the letters"); using var kim = await s.Reader("Kim of the letters");
        async Task<HttpResponseMessage> Send(HttpClient c, byte[] data, string name, string more = "") { using var f = new MultipartFormDataContent { { new ByteArrayContent(data), "file", name } }; return await c.PostAsync("api/fonts" + more, f); }
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(jo, Encoding.UTF8.GetBytes(new string('x', 200)), "evil.ttf")).StatusCode);
        var font = new byte[128]; "wOF2"u8.CopyTo(font);
        using var r = await Send(jo, font, "../My_Letter-BoldItalic.woff2"); var f = JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
        Assert.Equal("My Letter", (string?)f["name"]); Assert.Equal(700, (int)f["weight"]!); Assert.Equal("italic", (string?)f["style"]);
        Assert.Equal(font, await jo.GetByteArrayAsync((string)f["url"]!)); Assert.Equal(HttpStatusCode.NotFound, (await kim.GetAsync((string)f["url"]!)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(jo, font, "a.woff2", "?everybody=true")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await jo.GetAsync("api/fonts/mine/..%2f..%2fathenaeum.db")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await jo.DeleteAsync((string)f["url"]!)).StatusCode); Assert.Empty((await Ask(jo, "api/fonts")).AsArray());
    }
}
