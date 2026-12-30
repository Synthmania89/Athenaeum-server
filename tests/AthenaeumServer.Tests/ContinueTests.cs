using System.Net.Http.Json;
using System.Text.Json.Nodes;
using AthenaeumServer.Data;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>What is taken out of "Continue" stays out, on every device, until it is read further; and a device that was left open puts none of its old choices back.</summary>
[Collection("server")]
public class ContinueTests(Server s)
{
    [Fact]
    public async Task What_is_taken_out_of_continue_stays_out_until_it_is_read_further()
    {
        for (var n = 1; n <= 2; n++) s.Cbz($"Shelf/Lanterns/Lanterns 0{n}.cbz");
        var lib = await s.Library("Shelf", "comic"); var one = await s.ItemId("Shelf/Lanterns/Lanterns 01.cbz");
        async Task<int[]> Row() => (await s.Get("api/home"))!["continueItems"]!.AsArray().Select(c => (int)c!["item"]!["id"]!).Where(i => i == one).ToArray();
        // The library has a row of its own for what was begun: it says the same.
        async Task<int[]> Begun() => ((await s.Get($"api/libraries/{lib}/shelves"))!["top"]?.AsArray() ?? []).Where(p => (string?)p!["key"] == "continue").SelectMany(p => p!["cards"]!.AsArray()).Select(c => (int)c!["book"]!["item"]!["id"]!).ToArray();
        async Task<int[]> Aside() => (await s.Get("api/me/aside"))!.AsArray().Select(c => (int)c!["item"]!["id"]!).ToArray();

        // Two pages each: the first one is half of it.
        await s.Put($"api/items/{one}/progress", new { page = 0, percent = .4 });
        Assert.Equal([one], await Row()); Assert.Equal([one], await Begun());
        await s.Put($"api/items/{one}/aside", new { });
        Assert.Empty(await Row()); Assert.Empty(await Begun()); Assert.Equal([one], await Aside());
        // Opened and closed again at the same place, or told once more by another device: it is not read further.
        await s.Put($"api/items/{one}/progress", new { page = 0, percent = .4 });
        await s.Put($"api/items/{one}/progress", new { page = 0, percent = .4, ago = .5 });
        Assert.Empty(await Row());
        // Its place is not lost.
        Assert.Equal(.4, (double)(await s.Get($"api/items/{one}/progress"))!["percent"]!);
        // Nobody else sees what is in this list.
        using (var ben = await s.Reader("Ben of the lanterns")) Assert.Equal("[]", await ben.GetStringAsync("api/me/aside"));

        await s.Put($"api/items/{one}/progress", new { page = 1, percent = .6, finished = false });
        Assert.Equal([one], await Row()); Assert.Equal([one], await Begun()); Assert.Empty(await Aside());
        // And back by hand.
        await s.Put($"api/items/{one}/aside", new { }); Assert.Empty(await Row());
        await s.Delete($"api/items/{one}/aside"); Assert.Equal([one], await Row());
    }

    [Fact]
    public void Read_further_is_another_place_and_not_only_another_save()
    {
        static bool Out(Progress was, Action<Progress> save) { was.AsideAt = DateTime.UtcNow; var before = was.Place(); save(was); was.Back(before); return was.AsideAt != null; }
        // The player says where it is every fifteen seconds; when it stops and starts, it says the same place again.
        Assert.False(Out(new() { Position = 300 }, p => p.Position = 312)); Assert.True(Out(new() { Position = 300 }, p => p.Position = 301.5));
        Assert.False(Out(new() { Page = 4 }, p => p.Page = 5)); Assert.True(Out(new() { Page = 4, Percent = .2 }, p => p.Percent = .21));
        // A place that KOReader wrote, and that the reader here writes its own way when it opens the book, is the same one.
        Assert.True(Out(new() { Pointer = "/body/p[1]" }, p => { p.Locator = "epubcfi(/6/2)"; p.Pointer = null; }));
        Assert.False(Out(new() { Locator = "epubcfi(/6/2)" }, p => p.Locator = "epubcfi(/6/4)")); Assert.False(Out(new() { Pointer = "/body/p[1]" }, p => p.Pointer = "/body/p[9]"));
        Assert.False(Out(new(), p => p.Finished = true));
    }

    [Fact]
    public async Task A_choice_is_put_among_the_others_and_erases_none()
    {
        using var cat = await s.Reader("Cat of the choices");
        async Task Choose(object c) => (await cat.PutAsJsonAsync("api/me/preferences/changes", c)).EnsureSuccessStatusCode();
        async Task<JsonNode> Mine() => (await cat.GetFromJsonAsync<JsonNode>("api/me"))!["preferences"]!;
        await Choose(new { theme = "ocean", reader = new Dictionary<string, object> { ["ath.rate"] = "1.2", ["ath.plugin.x.list"] = "[1]" } });
        // Another device, open since before that, says only what is chosen there.
        await Choose(new { reader = new Dictionary<string, object> { ["ath.volume"] = "0.5" } });
        var p = await Mine();
        Assert.Equal("ocean", (string?)p["theme"]); Assert.Equal("1.2", (string?)p["reader"]!["ath.rate"]); Assert.Equal("[1]", (string?)p["reader"]!["ath.plugin.x.list"]); Assert.Equal("0.5", (string?)p["reader"]!["ath.volume"]);
        // Many at once: each one is there at the end.
        await Task.WhenAll(Enumerable.Range(0, 12).Select(n => Choose(new { reader = new Dictionary<string, object> { [$"k{n}"] = $"{n}" } })));
        var all = (await Mine())["reader"]!.AsObject(); Assert.Equal(12, all.Count(k => k.Key.StartsWith('k')));
        await Choose(new { reader = new Dictionary<string, object?> { ["ath.rate"] = null } });
        Assert.Null((await Mine())["reader"]!["ath.rate"]);
    }
}
