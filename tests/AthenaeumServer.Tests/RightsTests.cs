using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>What an account may not open is nowhere: not on a shelf, not on the page of its folder or of its author, not in a number.</summary>
[Collection("server")]
public class RightsTests(Server s)
{
    [Fact]
    public async Task What_is_18_is_nowhere_for_an_account_without_the_right()
    {
        // A library for it, and one book of it among others.
        s.Cbz("Night/Moon Circle/Late/Late 01.cbz", "Una Night"); s.Cbz("Night/Moon Circle/Late/Late 02.cbz", "Una Night");
        var night = await s.Library("Night", "manga", new { category = "hentai" });
        for (var n = 1; n <= 2; n++) { s.Cbz($"Day/Sun Collection/Noon/Noon 0{n}.cbz", "Una Night"); s.Cbz($"Day/Sun Collection/Secret/Secret 0{n}.cbz", "Una Night"); s.Cbz($"Day/Dark Collection/Hidden/Hidden 0{n}.cbz", "Una Night"); }
        var day = await s.Library("Day", "comic");
        foreach (var name in new[] { "Secret", "Hidden" }) await s.Put($"api/admin/series/{await s.SeriesId(day, name)}", new { ageRating = "Adults Only 18+" });
        Assert.Equal(["Hidden", "Secret"], await s.Rows("SELECT Name FROM Series WHERE LibraryId = $id AND Adult = 1 ORDER BY Name", day));

        foreach (var name in new[] { "Secret", "Noon" }) await s.Put($"api/admin/series/{await s.SeriesId(day, name)}", new { genres = "Zodiac" });

        using var ben = await s.Reader("Ben");
        async Task<JsonNode?> Get(string url) { using var r = await ben.GetAsync(url); return r.StatusCode == HttpStatusCode.NotFound ? null : JsonNode.Parse(await r.Content.ReadAsStringAsync()); }
        async Task Hides(string url) { using var r = await ben.GetAsync(url); var text = await r.Content.ReadAsStringAsync(); foreach (var word in new[] { "Secret", "Hidden", "Late", "Dark Collection", "Moon Circle" }) Assert.False(text.Contains(word), $"{url} shows \"{word}\""); }
        async Task<int> Folder(int lib, string name) => int.Parse((await s.Rows($"SELECT Id FROM Groups WHERE LibraryId = $id AND Name = '{name}'", lib)).Single());

        Assert.Equal(["Day"], (await Get("api/libraries"))!.AsArray().Select(l => (string)(l!["library"] ?? l)["name"]!).Where(n => n is "Day" or "Night"));
        foreach (var by in new[] { "series", "author", "collection" }) await Hides($"api/libraries/{day}/shelves?by={by}");
        await Hides($"api/libraries/{day}/series?limit=100"); await Hides("api/home"); await Hides("api/search?q=Una Night"); await Hides("api/search?q=Secret"); await Hides("api/search?q=Dark"); await Hides("api/search?q=Collection"); await Hides("api/search?q=Zodiac");
        foreach (var url in new[] { $"api/libraries/{night}/shelves", $"api/libraries/{night}/series", $"api/groups/{await Folder(night, "Moon Circle")}", $"api/groups/{await Folder(day, "Dark Collection")}", $"api/series/{await s.SeriesId(day, "Secret")}", $"api/series/{await s.SeriesId(night, "Late")}", $"api/items/{await s.ItemId("Day/Sun Collection/Secret/Secret 01.cbz")}", $"api/peek/series/{await s.SeriesId(day, "Secret")}", $"api/peek/series/{await s.SeriesId(night, "Late")}", $"api/peek/item/{await s.ItemId("Day/Sun Collection/Secret/Secret 01.cbz")}" })
        { using var r = await ben.GetAsync(url); Assert.True((int)r.StatusCode is 403 or 404, $"{url} answers {(int)r.StatusCode}"); }
        // The collection that has both shows the one he may open, and counts only that one.
        var sun = await Folder(day, "Sun Collection"); var page = (await Get($"api/groups/{sun}"))!;
        Assert.Equal((1, 2), ((int)page["series"]!, (int)page["books"]!));
        await Hides($"api/groups/{sun}");
        var una = int.Parse((await s.Rows("SELECT Id FROM People WHERE Name = 'Una Night'")).Single());
        await Hides($"api/people/{una}"); await Hides($"api/people/{una}/shelves");

        Assert.NotNull(await Get($"api/peek/series/{await s.SeriesId(day, "Noon")}"));

        // A genre and a collection are found by everybody, with only what they may open.
        Assert.Equal(["Noon"], (await Get("api/search?q=Zodiac"))!["themes"]!.AsArray().Select(x => (string)x!["card"]!["name"]!));
        Assert.Contains("Sun Collection", (await Get("api/search?q=Collection"))!["groups"]!.AsArray().Select(x => (string)x!["name"]!));

        // With the right, all of it.
        await s.Put($"api/admin/accounts/{(await s.Rows("SELECT Id FROM Users WHERE Username = 'Ben'")).Single()}", new { allowAdult = true });
        Assert.Equal((2, 4), ((int)(page = (await Get($"api/groups/{sun}"))!)["series"]!, (int)page["books"]!));
        Assert.NotNull(await Get($"api/groups/{await Folder(night, "Moon Circle")}"));

        // A reader changes nothing.
        foreach (var url in new[] { $"api/admin/libraries/{day}/layout", $"api/admin/libraries/{day}/view", $"api/admin/groups/{sun}" })
        { using var r = await ben.PutAsJsonAsync(url, new { name = "x" }); Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode); }
        foreach (var url in new[] { $"api/admin/libraries/{day}/layout/try", $"api/admin/series/{await s.SeriesId(day, "Noon")}/merge", $"api/admin/series/{await s.SeriesId(day, "Noon")}/metadata/forget", $"api/admin/series/{await s.SeriesId(day, "Noon")}/people/change" })
        { using var r = await ben.PostAsJsonAsync(url, new { }); Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode); }
    }
}
