using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>Every address that this server answers, its plugins included: who may ask is said by the address itself, and a new one that forgets it does not pass.</summary>
[Collection("server")]
public class DoorsTests(Server s)
{
    private record Door(string Method, string Path, string Who);
    private List<Door> Doors() => [.. File.ReadAllLines(s.Routes).Select(l => l.Split('\t')).SelectMany(x => x[0].Split(',').Select(m => new Door(m, x[1], x[2])))];

    /// <summary>What answers somebody who is not signed in: how to sign in, how it looks, and what checks the person in its own way (a feed, a device, an app).</summary>
    private static readonly string[] Open =
    [
        "/api/auth/", "/api/health", "/api/branding", "/api/fonts", "/api/themes", "/api/plugins/client", "/api/plugins/logo", "/img/", "/opds", "/koreader", "/kobo", "/api/cast/", "/{*path:nonfile}", "/api/v1/", "/api/v2/", "/actuator", "/sse/",
        "/api/plugins/kobo/d/", "/api/users/{id", "/api/logos",
        // A loudspeaker with its own word for one book; a Kobo by the number of the device; pictures for Discord by a name that cannot be guessed; the programs that look for books, by their secret.
        "/cast/{token}/", "/api/v3/content/", "/api/plugins/discord/ping", "/api/plugins/discord/cover/", "/api/plugins/requests/hook/",
    ];
    private static bool Script(string path) => path.EndsWith(".js") || path.EndsWith(".css") || path.Contains("/art/") || path.EndsWith(".webp");

    [Fact]
    public void Nothing_is_open_by_mistake()
    {
        var doors = Doors(); Assert.True(doors.Count > 400, $"{doors.Count} doors"); Assert.Contains(doors, d => d.Path.StartsWith("/api/plugins/companion"));
        var wrong = doors.Where(d => d.Who is "open" or "" && !Open.Any(o => d.Path.StartsWith(o, StringComparison.OrdinalIgnoreCase)) && !Script(d.Path)).Select(d => $"{d.Method} {d.Path} [{d.Who}]").Distinct().ToList();
        Assert.True(wrong.Count == 0, "Open to everybody:\n" + string.Join('\n', wrong));
        // What an administrator does asks for one, or for the right to do that one thing.
        wrong = [.. doors.Where(d => d.Path.StartsWith("/api/admin/") && !d.Who.Contains("admin")).Select(d => $"{d.Method} {d.Path} [{d.Who}]").Distinct()];
        Assert.True(wrong.Count == 0, "Not only for administrators:\n" + string.Join('\n', wrong));
    }

    [Fact]
    public async Task Somebody_who_only_reads_goes_through_no_door_of_the_administration()
    {
        using var kid = await s.Reader("Doorkid"); using var nobody = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = s.Http.BaseAddress }; var through = new List<string>(); var seen = 0;
        await s.Put("api/admin/settings", new Dictionary<string, string> { ["quick.enabled"] = "true" });
        foreach (var d in Doors().Where(d => d.Path.StartsWith("/api/admin/") && d.Method is "GET" or "POST" or "PUT" or "DELETE" && d.Path.StartsWith("/api/admin/")).DistinctBy(d => (d.Method, d.Path)))
        {
            var url = System.Text.RegularExpressions.Regex.Replace(d.Path, @"\{([^}]*)\}", m => m.Value.Contains("guid") ? "7e40b9d2-5c1f-4b83-9a6e-d3f8126b0c95" : "999999").TrimStart('/'); seen++;
            foreach (var (who, c) in new[] { ("reader", kid), ("nobody", nobody) })
            {
                using var m = new HttpRequestMessage(new HttpMethod(d.Method), url); if (d.Method != "GET") m.Content = JsonContent.Create(new { });
                // Some take only a file: what is not one does not even find them.
                var r = await c.SendAsync(m); if (r.StatusCode == HttpStatusCode.NotFound && d.Method != "GET") { using var file = new HttpRequestMessage(new HttpMethod(d.Method), url) { Content = new MultipartFormDataContent { { new ByteArrayContent([1]), "file", "a.png" } } }; r = await c.SendAsync(file); }
                if (r.StatusCode is not (HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)) through.Add($"{who} {d.Method} {url}: {(int)r.StatusCode}");
            }
        }
        Assert.True(seen > 100, $"{seen} doors"); Assert.True(through.Count == 0, string.Join('\n', through));
    }
}
