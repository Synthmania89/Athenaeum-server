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

    /// <summary>What Administration › Plugins shows of a plugin (its description, the names of its settings, the help under them) is known in every language: by the words of the plugin, or by ours.</summary>
    [Fact]
    public async Task What_a_plugin_says_of_itself_is_in_every_language()
    {
        var plugins = (await s.Get("api/admin/plugins"))!.AsArray().ToList(); Assert.Contains(plugins, p => (string)p!["name"]! == "Athenaeum Atlas"); var lacks = new List<string>();
        foreach (var language in Languages)
        {
            var ours = File.ReadAllText(Path.Combine(Root, "web", "src", "i18n", $"{language}.ts")); var theirs = (await s.Get($"api/plugins/words/{language}"))!.AsObject().SelectMany(p => p.Value!.AsObject()).Select(x => x.Key).ToHashSet();
            foreach (var p in plugins)
                foreach (var text in p!["settings"]!.AsArray().SelectMany(x => new[] { (string?)x!["label"], (string?)x["help"] }).Append((string?)p["description"]).Where(x => x is { Length: > 0 }))
                    // One plugin, the example to start from, is written in English.
                    if (!theirs.Contains(text!) && !ours.Contains($"'{text!.Replace("\\", "\\\\").Replace("'", "\\'")}':") && !ours.Contains($"\"{text}\":") && !(language == "en" && ((string)p["name"]!).EndsWith("of the Day"))) lacks.Add($"{language}, {p["name"]}: {text}");
        }
        Assert.True(lacks.Count == 0, string.Join("\n", lacks));
    }

    /// <summary>The catalogue is read before a plugin is there: its line comes with the manifest, in each language.</summary>
    [Fact]
    public void The_catalogue_tells_of_each_plugin_in_every_language()
    {
        foreach (var file in Directory.GetDirectories(Path.Combine(Root, "plugins")).Select(d => Path.Combine(d, "plugin.json")).Where(File.Exists))
        {
            var info = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!;
            foreach (var language in Languages.Where(l => l != "en").Append("fr")) Assert.False(string.IsNullOrWhiteSpace((string?)info["texts"]?[language]?["overview"]), $"{file}: {language}");
            // What is new is told in other languages for this version, or not at all: never that of the version before.
            var version = Regex.Match(File.ReadAllText(Directory.GetFiles(Path.GetDirectoryName(file)!, "*.csproj").Single()), "<Version>([^<]+)<").Groups[1].Value;
            foreach (var (language, texts) in info["texts"]!.AsObject()) if ((string?)texts!["changelog"] is { } news) Assert.True(news.StartsWith(version) && ((string)info["changelog"]!).StartsWith(version), $"{file}: the changelog in {language} is not that of {version}");
        }
    }
}
