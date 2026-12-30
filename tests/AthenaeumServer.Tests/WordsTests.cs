using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>What the plugins say: one language at a time, and the same texts in all of them.</summary>
[Collection("server")]
public class WordsTests(Server s)
{
    private static readonly string[] Languages = ["en", "es", "it", "pt", "de", "ru", "ja", "ar"];
    private static string Root { get { var d = AppContext.BaseDirectory; while (!File.Exists(Path.Combine(d, "AGENTS.md"))) d = Path.GetDirectoryName(d)!; return d; } }
    public static TheoryData<string> Plugins => [.. Directory.GetDirectories(Path.Combine(Root, "plugins")).Where(d => Directory.Exists(Path.Combine(d, "web", "words"))).Select(d => Path.GetFileName(d))];

    [Theory, MemberData(nameof(Plugins))]
    public void Every_language_has_every_text_with_its_values(string plugin)
    {
        var all = Languages.ToDictionary(l => l, l => JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(Root, "plugins", plugin, "web", "words", $"{l}.json")))!);
        static string Marks(string s) => string.Join(",", Regex.Matches(s, @"\{\w+\}").Select(m => m.Value).Order());
        foreach (var (language, words) in all)
            foreach (var text in all["en"].Keys.Where(k => !Regex.IsMatch(k, @"\|(few|two)$")))
            {
                Assert.True(words.TryGetValue(text, out var said), $"{plugin}, {language}: {text}");
                // Arabic says one and two without a number.
                if (language != "ar") Assert.Equal(Marks(text), Marks(said!));
            }
    }

    [Fact]
    public async Task The_page_receives_its_own_language_only()
    {
        var words = (string)(await s.Get("api/plugins/client"))!.AsArray().Single(a => (string)a!["type"]! == "words")!["url"]!;
        var russian = (await s.Get(words.Replace("{lang}", "ru")))!;
        Assert.Equal("Отзывы", (string)russian["Athenaeum.Enhanced"]!["Avis"]!); Assert.DoesNotContain("Bibliothek", russian.ToJsonString());
        Assert.Empty((await s.Get(words.Replace("{lang}", "xx")))!.AsObject()); Assert.Empty((await s.Get(words.Replace("{lang}", "ruru")))!.AsObject());
    }
}
