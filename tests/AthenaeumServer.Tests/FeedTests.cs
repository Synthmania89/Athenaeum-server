using System.Net;
using System.Text;
using AthenaeumServer.Podcasts;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>Where the address of a feed may lead.</summary>
public class FeedTests
{
    [Theory]
    [InlineData("127.0.0.1", true)] [InlineData("10.1.2.3", true)] [InlineData("172.20.0.1", true)] [InlineData("192.168.1.1", true)] [InlineData("169.254.169.254", true)] [InlineData("100.64.0.1", true)]
    [InlineData("::1", true)] [InlineData("fd00::1", true)] [InlineData("fe80::1", true)] [InlineData("::ffff:192.168.1.1", true)] [InlineData("0.0.0.0", true)]
    [InlineData("93.184.216.34", false)] [InlineData("172.32.0.1", false)] [InlineData("2606:4700::1111", false)]
    public void The_devices_of_the_house_are_known(string address, bool home) => Assert.Equal(home, FeedReader.IsHome(IPAddress.Parse(address)));

    /// <summary>A feed at home is read, wherever it leads to at home: that is where its administrator put it.</summary>
    [Fact]
    public async Task A_feed_of_the_house_is_read()
    {
        using var web = new HttpListener(); var port = Random.Shared.Next(20000, 40000); web.Prefixes.Add($"http://127.0.0.1:{port}/"); web.Start();
        var serving = Task.Run(async () =>
        {
            for (var n = 0; n < 2; n++)
            {
                var c = await web.GetContextAsync();
                if (c.Request.Url!.AbsolutePath == "/moved") { c.Response.Redirect($"http://127.0.0.1:{port}/feed"); c.Response.Close(); continue; }
                c.Response.Close(Encoding.UTF8.GetBytes("<rss version=\"2.0\"><channel><title>At home</title></channel></rss>"), false);
            }
        });
        var (channel, _, _) = await new FeedReader().ChannelAsync($"http://127.0.0.1:{port}/moved", null, null, CancellationToken.None);
        Assert.Equal("At home", (string?)channel!.Element("title"));
        await serving;
    }
}
