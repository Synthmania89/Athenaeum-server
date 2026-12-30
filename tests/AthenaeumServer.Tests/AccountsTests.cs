using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>What each account, each invitation and each key may do, and no more.</summary>
[Collection("server")]
public class AccountsTests(Server s)
{
    private static HttpClient Nobody(Server s) => new(new HttpClientHandler { CookieContainer = new CookieContainer(), UseProxy = false }) { BaseAddress = s.Http.BaseAddress };
    private static async Task<int> Code(HttpClient c, HttpMethod m, string url, object? body = null) { using var ask = new HttpRequestMessage(m, url); if (body != null) ask.Content = JsonContent.Create(body); using var r = await c.SendAsync(ask); return (int)r.StatusCode; }
    private async Task<int> Who(string name) => int.Parse((await s.Rows($"SELECT Id FROM Users WHERE Username = '{name}'")).Single());

    [Fact]
    public async Task Each_right_opens_one_thing()
    {
        s.Cbz("Rights/Blue/Blue 01.cbz", "Ida Brook"); var lib = await s.Library("Rights", "comic"); var id = await s.ItemId("Rights/Blue/Blue 01.cbz"); var series = await s.SeriesId(lib, "Blue"); using var tom = await s.Reader("Tom"); var tomId = await Who("Tom");
        async Task Give(int rights) => await s.Put($"api/admin/accounts/{tomId}", new { rights });
        await Give(0); Assert.Equal(403, await Code(tom, HttpMethod.Get, $"api/items/{id}/file")); Assert.Equal(200, await Code(tom, HttpMethod.Get, $"api/items/{id}")); Assert.Equal(403, await Code(tom, HttpMethod.Put, $"api/admin/items/{id}", new { title = "Mine" })); Assert.Equal(403, await Code(tom, HttpMethod.Delete, $"api/admin/items/{id}"));
        foreach (var url in new[] { $"api/items/{id}/file?download=true", $"opds/file/{id}", $"api/v1/books/{id}/file" }) { var c = await Code(tom, HttpMethod.Get, url); Assert.True(c is 401 or 403, $"{url}: {c}"); }
        await Give(1); Assert.Equal(200, await Code(tom, HttpMethod.Get, $"api/items/{id}/file")); Assert.Equal(403, await Code(tom, HttpMethod.Put, $"api/admin/items/{id}", new { title = "Mine" }));
        // Whoever may edit does not become an administrator by it.
        await Give(16); Assert.Equal(204, await Code(tom, HttpMethod.Put, $"api/admin/series/{series}", new { summary = "Seen by Tom" })); Assert.Equal(403, await Code(tom, HttpMethod.Get, "api/admin/users")); Assert.Equal(403, await Code(tom, HttpMethod.Put, "api/admin/settings", new { })); Assert.Equal(403, await Code(tom, HttpMethod.Delete, $"api/admin/items/{id}")); Assert.Equal(403, await Code(tom, HttpMethod.Put, $"api/admin/accounts/{tomId}", new { rights = 255 })); Assert.Equal(403, await Code(tom, HttpMethod.Get, "api/admin/map"));
        // Turned off: the session that was open is over.
        await s.Put($"api/admin/accounts/{tomId}", new { disabled = true }); Assert.True(await Code(tom, HttpMethod.Get, "api/me") is 401 or 403);
    }

    [Fact]
    public async Task What_is_for_older_people_is_nowhere_for_a_child()
    {
        for (var n = 1; n <= 2; n++) { s.Cbz($"Ages/Soft/Soft 0{n}.cbz", "Una Ray"); s.Cbz($"Ages/Harsh/Harsh 0{n}.cbz", "Una Ray"); } var lib = await s.Library("Ages", "comic"); await s.Put($"api/admin/series/{await s.SeriesId(lib, "Harsh")}", new { ageRating = "16+", genres = "Quasar" }); await s.Put($"api/admin/series/{await s.SeriesId(lib, "Soft")}", new { ageRating = "7+", genres = "Quasar" });
        var una = int.Parse((await s.Rows("SELECT Id FROM People WHERE Name = 'Una Ray'")).Single()); using var kid = await s.Reader("Kid"); await s.Put($"api/admin/accounts/{await Who("Kid")}", new { maxAge = 12 }); var harsh = await s.ItemId("Ages/Harsh/Harsh 01.cbz"); var hs = await s.SeriesId(lib, "Harsh");
        foreach (var url in new[] { $"api/libraries/{lib}/series?limit=100", "api/home", "api/search?q=Harsh", "api/search?q=Una Ray", "api/search?q=Quasar", "api/find?genre=Quasar", $"api/libraries/{lib}/shelves?by=author", "api/me/wanted", $"opds/library/{lib}", "opds/new", "opds/search?q=Una Ray", "api/v1/series?size=200", "api/v1/genres", "api/people?role=author&q=Una", $"api/people/{una}", $"api/people/{una}/shelves" }) { using var r = await kid.GetAsync(url); var text = await r.Content.ReadAsStringAsync(); Assert.False(text.Contains("Harsh"), url + "\n" + text); }
        Assert.Contains("Soft", await kid.GetStringAsync($"api/libraries/{lib}/series?limit=100"));
        foreach (var url in new[] { $"api/items/{harsh}", $"api/series/{hs}", $"api/items/{harsh}/file", $"api/items/{harsh}/pages/0", $"api/peek/series/{hs}", $"api/items/{harsh}/journal", $"api/plugins/companion/books/{harsh}", $"opds/file/{harsh}", $"opds/page/{harsh}/0", $"opds/series/{hs}", $"api/v1/books/{harsh}", $"api/v1/books/{harsh}/file", $"api/v1/books/{harsh}/pages/1", $"api/v1/series/{hs}/books", $"koreader/athenaeum/books/{harsh}/file" }) { var c = await Code(kid, HttpMethod.Get, url); Assert.True(c is 401 or 403 or 404, $"{url}: {c}"); }
        Assert.True(await Code(kid, HttpMethod.Put, $"api/items/{harsh}/progress", new { page = 1, percent = .5 }) is 403 or 404); Assert.True(await Code(kid, HttpMethod.Post, $"api/items/{harsh}/cast") is 403 or 404);
    }

    [Fact]
    public async Task A_key_that_only_looks_touches_nothing_and_a_limited_one_sees_its_library()
    {
        s.Cbz("KeyA/Red/Red 01.cbz", "A"); s.Cbz("KeyB/Green/Green 01.cbz", "B"); var a = await s.Library("KeyA", "comic"); await s.Library("KeyB", "comic"); var red = await s.ItemId("KeyA/Red/Red 01.cbz"); var green = await s.ItemId("KeyB/Green/Green 01.cbz");
        async Task<HttpClient> With(object input) { var k = (string)(await s.Post("api/admin/apikeys", input))!["key"]!; var c = Nobody(s); c.DefaultRequestHeaders.Add("X-Api-Key", k); return c; }
        using var look = await With(new { name = "look", readOnly = true }); using var one = await With(new { name = "one", libraries = new[] { a } });
        Assert.Equal(200, await Code(look, HttpMethod.Get, $"api/items/{red}")); Assert.Equal(403, await Code(look, HttpMethod.Put, $"api/items/{red}/progress", new { page = 1, percent = .5 })); Assert.Equal(403, await Code(look, HttpMethod.Post, "api/admin/scan")); Assert.Equal(403, await Code(look, HttpMethod.Post, "api/admin/apikeys", new { name = "more" }));
        Assert.Equal(200, await Code(one, HttpMethod.Get, $"api/items/{red}")); Assert.True(await Code(one, HttpMethod.Get, $"api/items/{green}") is 403 or 404); Assert.DoesNotContain("Green", await one.GetStringAsync("api/search?q=Green")); Assert.True(await Code(one, HttpMethod.Get, "api/admin/settings") is 403); Assert.True(await Code(one, HttpMethod.Post, "api/admin/apikeys", new { name = "whole" }) is 403);
        using var none = Nobody(s); none.DefaultRequestHeaders.Add("X-Api-Key", "ath_0000000000000000000000000000000000000000"); Assert.Equal(401, await Code(none, HttpMethod.Get, "api/me"));
    }

    [Fact]
    public async Task An_invitation_serves_as_often_as_it_says_and_gives_what_it_says()
    {
        var made = (await s.Post("api/admin/invites", new { note = "Zoe", rights = 1, access = new Dictionary<string, bool>(), maxAge = 12, maxUses = 1, days = 3 }))!; var code = (string)(made["code"] ?? made["link"])!; code = code.Split('/', '=', '#')[^1];
        using var zoe = Nobody(s); Assert.Equal(200, await Code(zoe, HttpMethod.Get, $"api/auth/invite/{code}")); Assert.Equal(200, await Code(zoe, HttpMethod.Post, "api/auth/invite", new { code, username = "Zoe", password = "zoe-pass-1" })); Assert.Equal("1|12|user", (await s.Rows("SELECT Rights, MaxAge, Role FROM Users WHERE Username = 'Zoe'")).Single());
        using var again = Nobody(s); Assert.True(await Code(again, HttpMethod.Post, "api/auth/invite", new { code, username = "Zed", password = "zed-pass-1" }) >= 400); Assert.Empty(await s.Rows("SELECT Id FROM Users WHERE Username = 'Zed'")); Assert.True(await Code(again, HttpMethod.Get, "api/auth/invite/nothing") >= 400);
    }

    [Fact]
    public async Task The_house_in_one_picture_has_no_name_of_anybody_and_a_loudspeaker_hears_one_book()
    {
        s.Cbz("Pictured/Quiet Title/Quiet Title 01.cbz", "Veiled Writer"); await s.Library("Pictured", "comic"); using var mia = await s.Reader("Mianame"); var map = (await s.Get("api/admin/map"))!.ToJsonString(); Assert.DoesNotContain("Mianame", map); Assert.DoesNotContain("Quiet Title", map); Assert.DoesNotContain("Veiled Writer", map); Assert.Contains("Pictured", map);
        using var nobody = Nobody(s); foreach (var url in new[] { "cast/x/0", "cast/eyJhbGciOiJub25lIn0.e30./0", "cast/..%2f..%2fathenaeum/0" }) Assert.True(await Code(nobody, HttpMethod.Get, url) is 401 or 403 or 404, url);
    }

    [Fact]
    public async Task A_device_that_is_signed_out_from_elsewhere_is_out()
    {
        using var one = await s.Reader("Lena"); var two = Nobody(s); (await two.PostAsJsonAsync("api/auth/login", new { username = "Lena", password = "reader-pass" })).EnsureSuccessStatusCode(); Assert.Equal(200, await Code(two, HttpMethod.Get, "api/me"));
        await two.GetAsync("api/me/devices"); (await one.DeleteAsync("api/me/devices")).EnsureSuccessStatusCode(); Assert.Equal(200, await Code(one, HttpMethod.Get, "api/me")); Assert.Equal(401, await Code(two, HttpMethod.Get, "api/me")); two.Dispose();
    }
}
