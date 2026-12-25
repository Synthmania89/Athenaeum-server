using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace AthenaeumServer.Podcasts;

/// <summary>
/// The picture of each episode, wherever a feed puts it: the tag of Apple, those of Podcasting 2.0, those of Yahoo (media:thumbnail) that many
/// sites write by themselves, or a picture in the notes.
/// </summary>
public static partial class FeedPictures
{
    private static readonly XNamespace It = "http://www.itunes.com/dtds/podcast-1.0.dtd", Pod = "https://podcastindex.org/namespace/1.0", Media = "http://search.yahoo.com/mrss/", Play = "http://www.google.com/schemas/play-podcasts/1.0";
    private static readonly XNamespace Content = "http://purl.org/rss/1.0/modules/content/", Atom = "http://www.w3.org/2005/Atom";

    /// <summary>What a feed says of one episode.</summary>
    public sealed record Said(string? Tagged, List<string> Noted, List<string> Videos);

    public static Said Read(XElement item)
    {
        var notes = string.Concat(new[] { item.Element(Content + "encoded")?.Value, item.Element("description")?.Value, item.Element(Atom + "content")?.Value, item.Element(Atom + "summary")?.Value, item.Element(It + "summary")?.Value }.OfType<string>().Select(n => n + "\n"));
        return new(Tagged(item), Pictures(notes), Videos(notes + "\n" + item.Element("link")?.Value));
    }

    private static string? Tagged(XElement e)
    {
        static string? Href(XElement? x) => x?.Attribute("href")?.Value ?? x?.Attribute("url")?.Value;
        var thumbs = e.Elements(Media + "group").SelectMany(g => g.Elements()).Concat(e.Elements()).ToList();
        IEnumerable<string?> all =
        [
            Href(e.Element(It + "image")),
            // "…/600.jpg 600w, …/1200.jpg 1200w": the largest.
            e.Element(Pod + "images")?.Attribute("srcset")?.Value.Split(',').Select(x => x.Trim().Split(' ')).Where(x => x[0].Length > 0).OrderByDescending(x => x.Length > 1 && int.TryParse(x[1].TrimEnd('w', 'x'), out var w) ? w : 0).Select(x => x[0]).FirstOrDefault(),
            Href(e.Elements(Pod + "image").FirstOrDefault(x => x.Attribute("type")?.Value.StartsWith("video") != true)),
            Href(e.Element(Play + "image")),
            Href(thumbs.Where(x => x.Name == Media + "content" && (x.Attribute("medium")?.Value == "image" || x.Attribute("type")?.Value.StartsWith("image/") == true)).OrderByDescending(Width).FirstOrDefault()),
            Href(thumbs.Where(x => x.Name == Media + "thumbnail").OrderByDescending(Width).FirstOrDefault()),
            e.Element("image")?.Element("url")?.Value ?? Href(e.Element("image")),
            Href(e.Elements("enclosure").FirstOrDefault(x => x.Attribute("type")?.Value.StartsWith("image/") == true)),
            Href(e.Elements(Atom + "link").FirstOrDefault(x => x.Attribute("rel")?.Value == "enclosure" && x.Attribute("type")?.Value.StartsWith("image/") == true)),
        ];
        return all.Select(Web).FirstOrDefault(x => x != null);
    }

    private static int Width(XElement x) => int.TryParse(x.Attribute("width")?.Value, out var w) ? w : 0;
    private static string? Web(string? url) => url?.Trim() is { } u && Uri.TryCreate(u.StartsWith("//") ? "https:" + u : u, UriKind.Absolute, out var a) && a.Scheme is "http" or "https" ? (u.StartsWith("//") ? "https:" + u : u) : null;

    [GeneratedRegex(@"<img\b[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex Images();
    [GeneratedRegex(@"\b(src|width|height)\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase)] private static partial Regex Attributes();
    [GeneratedRegex(@"pixel|track|beacon|spacer|emoji|smil(?:ey|ies)|gravatar|badge|button|logo|feedburner|/stats?[/.?]|doubleclick|\.gif(?:\?|$)|\.svg(?:\?|$)", RegexOptions.IgnoreCase)] private static partial Regex NotAPicture();

    /// <summary>The pictures of a text, without what counts readers and what decorates.</summary>
    public static List<string> Pictures(string html)
    {
        var list = new List<string>();
        foreach (Match m in Images().Matches(html))
        {
            var at = Attributes().Matches(m.Value).GroupBy(x => x.Groups[1].Value.ToLowerInvariant()).ToDictionary(g => g.Key, g => WebUtility.HtmlDecode(g.First().Groups.Cast<Group>().Skip(2).First(x => x.Success).Value));
            if (at.GetValueOrDefault("src") is not { } src || Web(src) is not { } url || NotAPicture().IsMatch(url)) continue;
            if ((int.TryParse(at.GetValueOrDefault("width"), out var w) && w < 200) || (int.TryParse(at.GetValueOrDefault("height"), out var h) && h < 200)) continue;
            list.Add(url);
        }
        return list.Distinct().ToList();
    }

    [GeneratedRegex(@"(?:youtu\.be/|youtube(?:-nocookie)?\.com/(?:watch\?(?:[^\s""'<>]*?&(?:amp;)?)?v=|embed/|live/|v/))([A-Za-z0-9_-]{11})(?![A-Za-z0-9_-])", RegexOptions.IgnoreCase)] private static partial Regex Video();
    /// <summary>The videos a text leads to.</summary>
    public static List<string> Videos(string text) => Video().Matches(text).Select(m => m.Groups[1].Value).Where(v => v != "videoseries").Distinct().ToList();

    /// <summary>
    /// The picture and the video of each episode, in order. What is the same as the picture of the show is not that of an episode; and what comes back
    /// under several of them (a sponsor, the last video of the channel) belongs to none.
    /// </summary>
    public static List<(string? Image, string? Video)> Choose(IReadOnlyList<Said> all, string? show)
    {
        var bare = Bare(show);
        var seen = all.SelectMany(s => s.Noted.Select(Bare)).GroupBy(x => x!).ToDictionary(g => g.Key, g => g.Count());
        var videos = all.SelectMany(s => s.Videos).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        return all.Select(s => (s.Tagged != null && Bare(s.Tagged) != bare ? s.Tagged : s.Noted.FirstOrDefault(n => Bare(n) != bare && seen[Bare(n)!] == 1), s.Videos.Where(v => videos[v] == 1).ToList() is [var one] ? one : null)).ToList();
    }

    /// <summary>Without what only asks for a size or counts the visits.</summary>
    private static string? Bare(string? url) => url?.Split('?')[0].Replace("http://", "https://");
}
