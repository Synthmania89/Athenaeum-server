using System.Net;
using AthenaeumServer.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>What changes something with the session of somebody has to come from a page of this server, and not from that of its neighbour.</summary>
[Collection("server")]
public class OwnPagesTests(Server s)
{
    private static bool Goes(string method, string host, params (string Name, string Value)[] headers)
    {
        var r = new DefaultHttpContext().Request; r.Method = method; r.Host = new HostString(host);
        foreach (var (n, v) in headers) r.Headers[n] = v;
        return Guards.FromOwnPage(r);
    }

    [Fact]
    public void Its_own_pages_and_programs_go_through_and_the_neighbours_do_not()
    {
        // At home, without https: the browser only says where the page is.
        Assert.True(Goes("POST", "192.168.0.20:8100", ("Origin", "http://192.168.0.20:8100")));
        Assert.False(Goes("POST", "192.168.0.20:8100", ("Origin", "http://192.168.0.20:8096")));
        Assert.False(Goes("PUT", "192.168.0.20:8100", ("Origin", "http://192.168.0.21:8100")));
        Assert.False(Goes("DELETE", "nas:8100", ("Origin", "null")));
        // With https it says how near the page is.
        Assert.True(Goes("POST", "books.example.com", ("Origin", "https://books.example.com"), ("Sec-Fetch-Site", "same-origin")));
        Assert.False(Goes("POST", "books.example.com", ("Origin", "https://films.example.com"), ("Sec-Fetch-Site", "same-site")));
        Assert.False(Goes("POST", "books.example.com", ("Origin", "https://elsewhere.net"), ("Sec-Fetch-Site", "cross-site")));
        // Behind a proxy that calls the server by another name.
        Assert.True(Goes("POST", "127.0.0.1:8100", ("Origin", "http://books.home"), ("X-Forwarded-Host", "books.home")));
        Assert.False(Goes("POST", "127.0.0.1:8100", ("Origin", "http://films.home"), ("X-Forwarded-Host", "books.home")));
        Assert.True(Goes("POST", "127.0.0.1:8100", ("Origin", "http://books.home"), ("X-Forwarded-For", "192.168.0.7")));
        // Apps and scripts have no page. Reading is not changing.
        Assert.True(Goes("POST", "nas:8100"));
        Assert.True(Goes("GET", "nas:8100", ("Origin", "http://elsewhere.net"), ("Sec-Fetch-Site", "cross-site")));
    }

    [Fact]
    public async Task A_neighbour_cannot_scan_nor_send_a_plugin()
    {
        async Task<HttpStatusCode> Send(string url, HttpContent? body, params (string, string)[] headers)
        {
            using var m = new HttpRequestMessage(HttpMethod.Post, url) { Content = body };
            foreach (var (n, v) in headers) m.Headers.TryAddWithoutValidation(n, v);
            using var r = await s.Http.SendAsync(m); return r.StatusCode;
        }
        MultipartFormDataContent Zip() => new() { { new ByteArrayContent([1, 2, 3]), "file", "neighbour.zip" } };
        var neighbour = ("Origin", "http://127.0.0.1:1"); var home = ("Origin", s.Http.BaseAddress!.GetLeftPart(UriPartial.Authority));
        Assert.Equal(HttpStatusCode.Forbidden, await Send("api/admin/scan", null, neighbour));
        Assert.Equal(HttpStatusCode.Forbidden, await Send("api/admin/plugins/upload", Zip(), neighbour));
        Assert.Equal(HttpStatusCode.Forbidden, await Send("api/admin/plugins/upload", Zip(), home, ("Sec-Fetch-Site", "same-site")));
        // From a page of its own, that zip is read, and refused for what it is.
        Assert.Equal(HttpStatusCode.BadRequest, await Send("api/admin/plugins/upload", Zip(), home));
        Assert.Equal(HttpStatusCode.Accepted, await Send("api/admin/scan", null, home));
        Assert.Equal(HttpStatusCode.Accepted, await Send("api/admin/scan", null));
    }
}
