using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using AthenaeumServer.Media;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>The words of a book: the letter that a place stands for, and the page of paper whose words are found again.</summary>
[Collection("server")]
public class PaperTests(Server s)
{
    private static readonly string[] Words = "harbour lantern sailor winter bridge copper whisper garden mountain letter silver window thunder candle market river shadow feather island compass violin stranger orchard stone kettle meadow signal captain drawer ribbon engine ladder mirror saddle tunnel voyage walnut yellow anchor barrel cellar dagger café naïve Jeanne d'Arc été".Split(' ');
    private static List<List<string>> Made(int seed) { var r = new Random(seed); return [.. Enumerable.Range(0, 9).Select(_ => Enumerable.Range(0, 12).Select(_ => string.Join(' ', Enumerable.Range(0, r.Next(30, 70)).Select(_ => Words[r.Next(Words.Length)])) + ".").ToList())]; }

    private static void Epub(string path, List<List<string>> book, string isbn = "")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!); using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        void Add(string name, string text) { using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)); w.Write(text); }
        Add("META-INF/container.xml", """<?xml version="1.0"?><container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container"><rootfiles><rootfile full-path="OPS/b.opf" media-type="application/oebps-package+xml"/></rootfiles></container>""");
        Add("OPS/b.opf", $"""<?xml version="1.0"?><package xmlns="http://www.idpf.org/2007/opf" version="3.0"><metadata xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:title>The Copper Letters</dc:title><dc:creator>Ida Brook</dc:creator><dc:identifier>{isbn}</dc:identifier></metadata><manifest>{string.Concat(book.Select((_, i) => $"<item id=\"c{i}\" href=\"t/c{i}.xhtml\" media-type=\"application/xhtml+xml\"/>"))}</manifest><spine>{string.Concat(book.Select((_, i) => $"<itemref idref=\"c{i}\"/>"))}</spine></package>""");
        // Spaces and tags as they come in real files: they count in the file, and not in what is read.
        for (var i = 0; i < book.Count; i++) Add($"OPS/t/c{i}.xhtml", $"<!DOCTYPE html><html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>x</title><style>p {{ }}</style></head><body>\n  <h2>Letter {i + 1}</h2>\n  <div>\n" + string.Concat(book[i].Select((p, n) => $"    <p>\n      {(n % 3 == 0 ? "<i>" + p[..20] + "</i>" + p[20..] : p.Replace(" ", "\n   "))}&nbsp;\n    </p>\n")) + "  </div></body></html>");
    }

    [Fact]
    public void A_letter_and_its_place_say_the_same_thing()
    {
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".epub"); Epub(file, Made(1));
        try
        {
            var parts = BookText.Epub(file); Assert.Equal(9, parts.Count); Assert.Equal("Letter 3", parts[2].Title); Assert.DoesNotContain("  ", parts[2].Text); Assert.DoesNotContain("&", parts[2].Text);
            for (var p = 0; p < parts.Count; p++) for (var at = 0; at < parts[p].Text.Length - 1; at += 37)
                { var place = BookText.Pointer(parts, p, at); var back = BookText.Locate(parts, place); Assert.NotNull(back); Assert.Equal(p, back.Value.Part); Assert.True(Math.Abs(back.Value.Letter - at) <= 1, $"{place}: {at} became {back.Value.Letter}"); }
            // A paragraph as other programs write it, and places that are nowhere.
            var (part, letter) = BookText.Locate(parts, "/body/DocFragment[4]/body/div/p[2]/text()[1].0")!.Value; Assert.Equal(3, part); Assert.StartsWith(Made(1)[3][1][..12], parts[3].Text[letter..].TrimStart());
            Assert.Null(BookText.Locate(parts, "/body/DocFragment[44]/body/p[1]")); Assert.Null(BookText.Locate(parts, "epubcfi(/6/2)")); Assert.Null(BookText.Locate(parts, null)); Assert.Equal((0, 0), BookText.Locate(parts, "/body/DocFragment[1]/body"));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public async Task A_photo_full_of_mistakes_is_found_again_and_only_by_who_may_open_the_book()
    {
        var book = Made(2); Epub(s.At("Paperworks/Ida Brook/The Copper Letters/The Copper Letters.epub"), book, "9780141439761"); var lib = await s.Library("Paperworks", "book"); var id = await s.ItemId("Paperworks/Ida Brook/The Copper Letters/The Copper Letters.epub"); var r = new Random(5);
        string Spoilt(string t) => string.Join(' ', t.Split(' ').Select(w => r.NextDouble() < .2 ? w[..^1] + "l1"[r.Next(2)] : w));
        for (var n = 0; n < 6; n++)
        {
            var (c, p) = (r.Next(9), r.Next(9)); var photo = "THE COPPER LETTERS  " + (c * 12 + p) + "\n" + string.Join('\n', book[c].Skip(p).Take(4).Select(Spoilt)); var found = (await s.Post($"api/items/{id}/paper", new { text = photo }))!;
            Assert.StartsWith($"/body/DocFragment[{c + 1}]/", (string?)found["pointer"]); var said = (string)found["said"]!; Assert.Contains(string.Join(' ', said.Split(' ').Skip(1).Take(3)), book[c][p]);
        }
        Assert.Null((await s.Post($"api/items/{id}/paper", new { text = "nothing of this was ever written in that book at all" }))!["percent"]);
        // By its bars: the same number, the old one of ten digits, and a number that is none.
        Assert.Equal(id, (int)(await s.Get("api/isbn/978-0-14-143976-1"))!["same"]![0]!["id"]!); Assert.Equal(id, (int)(await s.Get("api/isbn/0141439769"))!["same"]![0]!["id"]!);
        using (var bad = await s.Http.GetAsync("api/isbn/1234567890123")) Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        // Somebody whose libraries leave it out: no place, and no "you have it".
        using var leo = await s.Reader("Paperleo"); var leoId = int.Parse((await s.Rows("SELECT Id FROM Users WHERE Username = 'Paperleo'")).Single()); await s.Put($"api/admin/users/{leoId}/access", new Dictionary<string, bool?> { [$"{lib}"] = false });
        using (var hidden = await leo.PostAsync($"api/items/{id}/paper", new StringContent(new JsonObject { ["text"] = book[0][0] }.ToJsonString(), Encoding.UTF8, "application/json"))) Assert.Null(JsonNode.Parse(await hidden.Content.ReadAsStringAsync())!["percent"]);
        Assert.Empty(JsonNode.Parse(await leo.GetStringAsync("api/isbn/9780141439761"))!["same"]!.AsArray());
        using (var letters = await leo.GetAsync("api/letters/..%2f..%2fathenaeum.traineddata")) Assert.Equal(HttpStatusCode.NotFound, letters.StatusCode);
    }
}
