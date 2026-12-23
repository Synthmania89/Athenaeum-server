using System.Reflection;
using System.Text.Json;

namespace Athenaeum.Discord;

/// <summary>The words of the cards (texts.json): friends on Discord read them, so they are written by the server, in the language of the person.</summary>
public class Texts
{
    private record Language(Dictionary<string, string> Words, Dictionary<string, string[]> Moods);
    private static readonly Dictionary<string, Language> All = Load();
    private readonly Language _here;

    private Texts(Language here) => _here = here;
    public static Texts In(string? lang) => new(All.GetValueOrDefault(lang ?? "") ?? All["en"]);
    public static bool Has(string? lang) => lang != null && All.ContainsKey(lang);

    public string this[string key] => _here.Words.GetValueOrDefault(key) ?? All["en"].Words[key];
    /// <summary>Empty when there is nothing to put in it.</summary>
    public string With(string key, string? value, string? second = null) => string.IsNullOrWhiteSpace(value) ? "" : this[key].Replace("{0}", value).Replace("{1}", second);
    /// <summary>The same one as long as the book and the day are the same: a card that changes its mind every minute is tiring.</summary>
    public string Mood(string mood, int seed) => (_here.Moods.GetValueOrDefault(mood) ?? All["en"].Moods[mood]) is var list ? list[(int)((uint)seed % list.Length)] : "";
    public string Span(double seconds)
    {
        var m = (int)Math.Round(seconds / 60);
        return m >= 60 ? $"{m / 60} {this["h"]} {m % 60:00}" : $"{Math.Max(1, m)} {this["min"]}";
    }

    private static Dictionary<string, Language> Load()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("texts.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, Language>>(s, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }
}
