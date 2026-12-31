using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;

namespace AthenaeumServer.Plugins;

/// <summary>
/// The words of the plugins, for one language at a time. A plugin embeds <c>words.ru.json</c> (the French text of its page, then its
/// translation) and asks for them with <c>A.words(name)</c>. The browser receives a single file with the words of all plugins, in the language
/// of the person and no other: nobody downloads eight languages to read one.
/// </summary>
public sealed partial class PluginWords(PluginManager plugins, ILogger<PluginWords> log)
{
    [GeneratedRegex(@"^words\.([a-z]{2})\.json$")] private static partial Regex Named();
    private readonly ConcurrentDictionary<string, byte[]> _made = new();
    private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private string? _version; private List<string>? _spoken;

    /// <summary>What the page is told: where the words are. Null without any.</summary>
    public ClientAsset? Asset => Version is { Length: > 0 } v ? new("words", $"api/plugins/words/{{lang}}?v={v}") : null;

    private IEnumerable<(string Name, System.Reflection.Assembly From)> Sources => plugins.Plugins.Where(p => p.Error == null)
        .Select(p => p.Plugin.GetType().Assembly).Distinct().Select(a => (a.GetName().Name!, a)).OrderBy(x => x.Item1, StringComparer.Ordinal);

    private string Version
    {
        get
        {
            if (_version != null) return _version;
            using var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); var any = false;
            foreach (var (name, from) in Sources)
                foreach (var file in from.GetManifestResourceNames().Where(n => Named().IsMatch(n)).Order(StringComparer.Ordinal))
                { any = true; sum.AppendData(Encoding.UTF8.GetBytes($"{name}/{file}")); sum.AppendData(Read(from, file)); }
            return _version = any ? Convert.ToHexStringLower(sum.GetHashAndReset())[..12] : "";
        }
    }

    private static byte[] Read(System.Reflection.Assembly from, string file)
    {
        using var s = from.GetManifestResourceStream(file)!; using var m = new MemoryStream(); s.CopyTo(m);
        var b = m.ToArray(); return b.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? b[Encoding.UTF8.Preamble.Length..] : b;
    }

    /// <summary>{ "The.Assembly": { "Texte": "Text" } }. A language that no plugin knows is an empty object.</summary>
    public byte[] Of(string lang) => Spoken.FirstOrDefault(l => l == lang) is { } known ? _made.GetOrAdd(known, Make) : "{}"u8.ToArray();

    /// <summary>The languages that at least one plugin brings.</summary>
    private List<string> Spoken => _spoken ??= [.. Sources.SelectMany(s => s.From.GetManifestResourceNames()).Select(n => Named().Match(n)).Where(m => m.Success).Select(m => m.Groups[1].Value).Distinct()];

    private byte[] Make(string lang)
    {
        using var m = new MemoryStream();
        using (var w = new Utf8JsonWriter(m, new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            foreach (var (name, from) in Sources)
                if (from.GetManifestResourceNames().Contains($"words.{lang}.json"))
                    // A plugin whose file is not right loses its words, never those of the others.
                    try { var words = JsonSerializer.Deserialize<Dictionary<string, string>>(Read(from, $"words.{lang}.json"))!; w.WritePropertyName(name); JsonSerializer.Serialize(w, words, Plain); }
                    catch (JsonException e) { log.LogWarning("Plugin {Name}: the words in {Lang} cannot be read ({Why})", name, lang, e.Message); }
            w.WriteEndObject();
        }
        return m.ToArray();
    }
}
