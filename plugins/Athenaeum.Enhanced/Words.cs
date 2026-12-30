using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;

namespace Athenaeum.Enhanced;

public record Sense(string Text, string? Example = null);
public record Part(string? Name, List<Sense> Senses);
public record Entry(string Word, string Source, string? Url, List<Part> Parts, string? See = null);
public record WordInput(string Word, string? Language = null, string? Sentence = null, string? Meaning = null, int? ItemId = null, string? Book = null);
/// <summary>A word that somebody keeps. Box: how well it is known, from 0 to 5; it comes back less and less often.</summary>
public record KeptWord(string Id, string Word, string? Language, string? Sentence, string? Meaning, int? ItemId, string? Book, DateTime At, int Box = 0, DateTime? Due = null);
public record TranslateInput(string Text, string To, string? From = null);
public record KnownInput(bool Known);

/// <summary>
/// What a word means, and what a passage says in another language. The words are looked for in the dictionaries that an administrator put here, then
/// in the free dictionary of the language of whoever reads. The server asks, not the reader: the dictionary does not know who reads what.
/// </summary>
public partial class Words(IPluginStorage storage, IPluginSettings settings, IHttpClientFactory http)
{
    private static readonly string[] Languages = ["fr", "en", "es", "it", "pt", "de", "ru", "ja", "ar"];
    private readonly ConcurrentDictionary<string, (Entry? Entry, DateTime At)> _seen = new();
    private readonly SemaphoreSlim _one = new(2, 2);
    private string Folder { get { var d = Path.Combine(storage.Folder(EnhancedPlugin.PluginId), "dictionaries"); Directory.CreateDirectory(d); return d; } }
    private string? Set(string key) => settings.Get(EnhancedPlugin.PluginId, key) is { Length: > 0 } v ? v : null;

    private HttpClient Client()
    {
        var c = http.CreateClient("enhanced-words"); c.Timeout = TimeSpan.FromSeconds(12);
        if (c.DefaultRequestHeaders.UserAgent.Count == 0) c.DefaultRequestHeaders.UserAgent.ParseAdd("AthenaeumServer/4.1 (+https://github.com/Synthmania89/Athenaeum-server)");
        return c;
    }

    // ---------------------------------------------------------------- the free dictionary

    public async Task<Entry?> DefineAsync(string word, string ui, string? section, CancellationToken ct)
    {
        word = word.Trim().Trim('.', ',', ';', ':', '!', '?', '"', '«', '»', '“', '”', '…', '(', ')', '\'', '’', '-', '—').Replace('’', '\'').Trim();
        if (word.Length is 0 or > 60 || Set("words.online") == "false") return null;
        if (!Languages.Contains(ui)) ui = "en";
        // The word as it is, then without its capital, then without what French or Italian put before it (l', qu').
        var tries = new List<string> { word, word.ToLowerInvariant() };
        if (word.IndexOf('\'') is > 0 and < 5 and var cut) { tries.Add(word[(cut + 1)..]); tries.Add(word[(cut + 1)..].ToLowerInvariant()); }
        foreach (var w in tries.Distinct())
        {
            var key = $"{ui}|{section}|{w}";
            if (_seen.TryGetValue(key, out var had) && DateTime.UtcNow - had.At < TimeSpan.FromHours(12)) { if (had.Entry != null) return had.Entry; continue; }
            await _one.WaitAsync(ct);
            try
            {
                using var res = await Client().GetAsync($"https://{ui}.wiktionary.org/w/api.php?action=parse&prop=text&format=json&formatversion=2&redirects=1&disableeditsection=1&disabletoc=1&page={Uri.EscapeDataString(w)}", ct);
                if (!res.IsSuccessStatusCode) return null;
                var json = await res.Content.ReadFromJsonAsync<JsonNode>(ct); var html = (string?)json?["parse"]?["text"];
                var e = html == null ? null : Read(html, w, ui, section);
                if (_seen.Count > 2000) _seen.Clear();
                _seen[key] = (e, DateTime.UtcNow);
                if (e != null) return e;
            }
            finally { _one.Release(); }
        }
        return null;
    }

    [GeneratedRegex(@"<(?<c>/)?(?<t>h[1-5]|ol|ul|dl|dd|li|p|table|style|script|sup|div|span)\b(?<a>[^>]*)>", RegexOptions.IgnoreCase)] private static partial Regex Tags();
    [GeneratedRegex("<[^>]+>")] private static partial Regex Any();
    [GeneratedRegex(@"\s+")] private static partial Regex Space();
    [GeneratedRegex(@"<(style|script|table|sup)\b[^>]*>.*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex Noise();
    /// <summary>Lists that are not senses: words that mean the same, notes, sources.</summary>
    [GeneratedRegex("^(sin[oó]n|synon|antón|contrari|r[ée]f|rifer|fuentes|quellen|note|nota|tradu|übers|anagram|d[eé]riv|abgel|voir aussi|see also|further|синон|антон|этимол|примеч)", RegexOptions.IgnoreCase)] private static partial Regex Aside();
    private static string Clean(string html) => Space().Replace(WebUtility.HtmlDecode(Any().Replace(html, "")), " ").Trim();

    /// <summary>The senses are in numbered lists under the kind of word, in every one of these dictionaries; the German one numbers them by hand, after "Bedeutungen".</summary>
    internal static Entry? Read(string html, string word, string ui, string? section)
    {
        html = Noise().Replace(html, "");
        List<(string Language, Part Part)> all = []; string language = "", name = ""; int at = 0; string? last = null;
        while (at < html.Length)
        {
            var m = Tags().Match(html, at); if (!m.Success) break;
            at = m.Index + m.Length; var tag = m.Groups["t"].Value.ToLowerInvariant();
            if (m.Groups["c"].Success) continue;
            if (tag[0] == 'h')
            {
                var end = html.IndexOf($"</{tag}>", at, StringComparison.OrdinalIgnoreCase); if (end < 0) break;
                var said = Clean(html[at..end]); at = end;
                // The highest headings are the languages; the others, the kinds of words.
                if (tag is "h1" or "h2") { language = said; name = ""; } else name = said;
            }
            else if (tag == "p") { var end = html.IndexOf("</p>", at, StringComparison.OrdinalIgnoreCase); if (end > 0) last = Clean(html[at..end]); }
            else if (tag == "ol" || tag == "dl" && ui == "de" && last?.StartsWith("Bedeutung", StringComparison.Ordinal) == true)
            {
                var end = Close(html, at, tag); var senses = Senses(html[at..end], tag == "ol" ? "li" : "dd"); at = end; last = null;
                if (senses.Count > 0 && !senses[0].Text.StartsWith('↑') && !Aside().IsMatch(name)) all.Add((language, new(name.Length > 0 ? name : null, senses)));
            }
        }
        if (all.Count == 0) return null;
        // The language of the book, when the word exists in several.
        var mine = section is { Length: > 1 } ? all.Where(x => x.Language.Contains(section, StringComparison.OrdinalIgnoreCase)).ToList() : [];
        var from = mine.Count > 0 ? mine : all.Where(x => x.Language == all[0].Language).ToList();
        var parts = from.Select(x => x.Part).Take(4).Select(p => p with { Senses = p.Senses.Take(5).ToList() }).ToList();
        return new(word, ui switch { "fr" => "Wiktionnaire", "es" => "Wikcionario", "it" => "Wikizionario", "pt" => "Wikcionário", "ru" => "Викисловарь", "ja" => "ウィクショナリー", "ar" => "ويكاموس", _ => "Wiktionary" },
            $"https://{ui}.wiktionary.org/wiki/{Uri.EscapeDataString(word.Replace(' ', '_'))}", parts);
    }

    /// <summary>Where an element that is open ends, whatever is inside it.</summary>
    private static int Close(string html, int at, string tag)
    {
        var depth = 1;
        while (at < html.Length)
        {
            var open = html.IndexOf("<" + tag, at, StringComparison.OrdinalIgnoreCase); var close = html.IndexOf("</" + tag, at, StringComparison.OrdinalIgnoreCase);
            if (close < 0) return html.Length;
            if (open >= 0 && open < close) { depth++; at = open + 2; continue; }
            if (--depth == 0) return close;
            at = close + 2;
        }
        return html.Length;
    }

    private static List<Sense> Senses(string html, string item)
    {
        List<Sense> all = []; var at = 0;
        while (all.Count < 8 && at < html.Length)
        {
            var open = html.IndexOf("<" + item, at, StringComparison.OrdinalIgnoreCase); if (open < 0) break;
            var start = html.IndexOf('>', open); if (start < 0) break;
            var end = Close(html, start + 1, item); var inside = html[(start + 1)..end]; at = end + item.Length + 3;
            // What is under a sense is an example, or a quotation: the first short one is worth showing.
            var under = new[] { "<ul", "<dl", "<ol" }.Select(t => inside.IndexOf(t, StringComparison.OrdinalIgnoreCase)).Where(i => i >= 0).DefaultIfEmpty(inside.Length).Min();
            var text = Clean(inside[..under]).TrimEnd(':', ' ');
            string? example = null;
            if (under < inside.Length) { var x = Clean(inside[under..].Split("<span class=\"sources\"")[0].Split("</li>")[0].Split("</dd>")[0]); if (x.Length is > 8 and < 220) example = x; }
            if (item == "dd") text = Regex.Replace(text, @"^\[[^\]]*\]\s*", "");
            if (text.Length > 1) all.Add(new(text.Length > 420 ? text[..420] + "…" : text, example));
        }
        return all;
    }

    // ---------------------------------------------------------------- dictionaries of one's own

    /// <summary>One that is in use: its words, and where each one is in its file.</summary>
    private sealed class Own(string file, string name) { public string File = file, Name = name; public required Dictionary<string, List<(long At, int Length)>> Index; public string Type = "m"; public Encoding Text = Encoding.UTF8; }
    private readonly ConcurrentDictionary<string, Lazy<Own?>> _own = new();
    private static string Fold(string s) => s.Trim().Replace('’', '\'').ToLowerInvariant();

    public IEnumerable<object> Dictionaries() => Directory.EnumerateDirectories(Folder).Order().Select(d => Load(d) is { } o ? new { id = Path.GetFileName(d), name = o.Name, words = o.Index.Count } : null).Where(x => x != null)!;

    public List<Entry> InOwn(string word)
    {
        var w = Fold(word); List<Entry> all = [];
        foreach (var d in Directory.EnumerateDirectories(Folder).Order())
        {
            if (Load(d) is not { } o) continue;
            var hit = o.Index.GetValueOrDefault(w) ?? (w.IndexOf('\'') is > 0 and < 5 and var cut ? o.Index.GetValueOrDefault(w[(cut + 1)..]) : null) ?? (w.EndsWith('s') && w.Length > 3 ? o.Index.GetValueOrDefault(w[..^1]) : null);
            if (hit == null) continue;
            using var f = File.OpenRead(o.File); List<Sense> senses = [];
            foreach (var (at, length) in hit.Take(4))
            {
                var b = new byte[Math.Min(length, 20_000)]; f.Position = at; var n = f.ReadAtLeast(b, b.Length, false); var t = o.Text.GetString(b, 0, n);
                var lines = (o.Type is "h" or "x" or "g" ? WebUtility.HtmlDecode(Any().Replace(Regex.Replace(t, @"<(br|p|div|li|tr|/k|def)\b[^>]*>", "\n", RegexOptions.IgnoreCase), "")) : t).Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).Take(24);
                var said = string.Join('\n', lines); if (said.Length > 0) senses.Add(new(said.Length > 1600 ? said[..1600] + "…" : said));
            }
            if (senses.Count > 0) all.Add(new(word, o.Name, null, [new(null, senses)]));
        }
        return all;
    }

    private Own? Load(string dir) => _own.GetOrAdd(dir, d => new(() =>
    {
        try
        {
            var ifo = Directory.EnumerateFiles(d, "*.ifo").FirstOrDefault(); Dictionary<string, List<(long, int)>> index = [];
            void Put(string word, long at, int length) { var k = Fold(word); if (k.Length == 0) return; if (!index.TryGetValue(k, out var l)) index[k] = l = []; if (l.Count < 8) l.Add((at, length)); }
            if (ifo != null)
            {
                var about = File.ReadLines(ifo).Select(l => l.Split('=', 2)).Where(p => p.Length == 2).GroupBy(p => p[0].Trim()).ToDictionary(g => g.Key, g => g.First()[1].Trim());
                var idx = File.ReadAllBytes(Directory.EnumerateFiles(d, "*.idx").First()); var wide = about.GetValueOrDefault("idxoffsetbits") == "64"; List<(string, long, int)> all = [];
                for (var i = 0; i < idx.Length;)
                {
                    var end = Array.IndexOf(idx, (byte)0, i); if (end < 0 || end + (wide ? 12 : 8) >= idx.Length + 1) break;
                    var word = Encoding.UTF8.GetString(idx, i, end - i); var p = end + 1;
                    var at = wide ? System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(idx.AsSpan(p)) : System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(idx.AsSpan(p)); p += wide ? 8 : 4;
                    var length = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(idx.AsSpan(p)); i = p + 4;
                    if (length <= 0) continue;
                    Put(word, at, length); all.Add((word, at, length));
                }
                // Other ways to write a word lead to the same place.
                if (Directory.EnumerateFiles(d, "*.syn").FirstOrDefault() is { } synonyms)
                {
                    var syn = File.ReadAllBytes(synonyms);
                    for (var i = 0; i < syn.Length;) { var end = Array.IndexOf(syn, (byte)0, i); if (end < 0 || end + 5 > syn.Length) break; var to = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(syn.AsSpan(end + 1)); if (to >= 0 && to < all.Count) Put(Encoding.UTF8.GetString(syn, i, end - i), all[to].Item2, all[to].Item3); i = end + 5; }
                }
                var type = about.GetValueOrDefault("sametypesequence"); return new Own(Directory.EnumerateFiles(d, "*.dict").First(), about.GetValueOrDefault("bookname") is { Length: > 0 } n ? n : Path.GetFileName(d)) { Index = index, Type = type is { Length: > 0 } ? type[..1] : "h" };
            }
            var list = Directory.EnumerateFiles(d, "*.tsv").First(); long pos = 0;
            using var s = new BufferedStream(File.OpenRead(list), 1 << 16); var line = new List<byte>();
            // One word on each line, a tab, and what it means.
            for (int c; (c = s.ReadByte()) >= 0;) { if (c == '\n') { Take(); line.Clear(); } else line.Add((byte)c); }
            Take();
            return new Own(list, Path.GetFileNameWithoutExtension(list)) { Index = index };
            void Take() { var all = line.ToArray(); var tab = Array.IndexOf(all, (byte)'\t'); if (tab > 0 && tab < all.Length - 1) Put(Encoding.UTF8.GetString(all, 0, tab).TrimStart('\ufeff'), pos + tab + 1, all.Length - tab - 1); pos += all.Length + 1; }
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or ArgumentException or OverflowException or UnauthorizedAccessException) { return null; }
    })).Value;

    /// <summary>A StarDict dictionary in a zip, or a text file with a word, a tab and its meaning on each line.</summary>
    public async Task<string?> AddAsync(string name, Stream data, CancellationToken ct)
    {
        var id = new string([.. Path.GetFileNameWithoutExtension(name).Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_').Take(60)]).Trim(); if (id.Length == 0) id = "dictionary";
        var dir = Path.Combine(Folder, id); for (var n = 2; Directory.Exists(dir); n++) dir = Path.Combine(Folder, $"{id} {n}");
        var tmp = Path.Combine(storage.Folder(EnhancedPlugin.PluginId), $"dictionary-{Guid.NewGuid():N}.tmp"); const long most = 1L << 30;
        try
        {
            await using (var f = File.Create(tmp)) await data.CopyToAsync(f, ct);
            Directory.CreateDirectory(dir);
            if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) File.Move(tmp, Path.Combine(dir, id + ".tsv"));
            else
            {
                using var zip = ZipFile.OpenRead(tmp); long total = 0;
                foreach (var e in zip.Entries)
                {
                    // Only the files of a dictionary, by their kind, under a name of our own.
                    var ext = e.Name.EndsWith(".dict.dz", StringComparison.OrdinalIgnoreCase) ? ".dict.dz" : e.Name.EndsWith(".idx.gz", StringComparison.OrdinalIgnoreCase) ? ".idx.gz" : Path.GetExtension(e.Name).ToLowerInvariant();
                    if (ext is not (".ifo" or ".idx" or ".dict" or ".dict.dz" or ".syn" or ".idx.gz") || (total += e.Length) > most) continue;
                    await using var from = e.Open(); await using Stream plain = ext is ".dict.dz" or ".idx.gz" ? new GZipStream(from, CompressionMode.Decompress) : from;
                    await using var to = File.Create(Path.Combine(dir, "dictionary" + (ext == ".dict.dz" ? ".dict" : ext == ".idx.gz" ? ".idx" : ext))); var b = new byte[1 << 16];
                    for (int n; (n = await plain.ReadAsync(b, ct)) > 0;) { if (to.Length + n > most) throw new InvalidDataException(); await to.WriteAsync(b.AsMemory(0, n), ct); }
                }
            }
            if (Load(dir) is { Index.Count: > 0 }) return null;
            throw new InvalidDataException();
        }
        catch (Exception e) when (e is InvalidDataException or IOException or InvalidOperationException) { _own.TryRemove(dir, out _); if (Directory.Exists(dir)) Directory.Delete(dir, true); return "Ce n'est pas un dictionnaire StarDict (zip), ni un fichier de mots avec des tabulations."; }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    public bool Remove(string id)
    {
        var dir = Directory.EnumerateDirectories(Folder).FirstOrDefault(d => Path.GetFileName(d) == id); if (dir == null) return false;
        _own.TryRemove(dir, out _); Directory.Delete(dir, true); return true;
    }

    // ---------------------------------------------------------------- another language

    public string Engine => Set("translate.engine") ?? "mymemory";

    public async Task<(string? Text, string? Error)> TranslateAsync(TranslateInput x, CancellationToken ct)
    {
        var text = x.Text.Trim(); if (text.Length is 0 or > 5000 || !CodeRx().IsMatch(x.To)) return (null, "Ce passage ne peut pas être traduit.");
        var from = x.From is { } f && CodeRx().IsMatch(f) ? f[..2].ToLowerInvariant() : null; var to = x.To[..2].ToLowerInvariant();
        try
        {
            switch (Engine)
            {
                case "libre":
                {
                    if (Set("translate.url") is not { } url || !Uri.TryCreate(url.TrimEnd('/') + "/translate", UriKind.Absolute, out var at) || at.Scheme is not ("http" or "https")) return (null, "Aucun traducteur n'est réglé.");
                    using var res = await Client().PostAsJsonAsync(at, new { q = text, source = from ?? "auto", target = to, format = "text", api_key = Set("translate.key") }, ct);
                    return res.IsSuccessStatusCode ? ((string?)(await res.Content.ReadFromJsonAsync<JsonNode>(ct))?["translatedText"], null) : (null, "Le traducteur a refusé.");
                }
                case "deepl":
                {
                    if (Set("translate.key") is not { } key) return (null, "Aucun traducteur n'est réglé.");
                    using var ask = new HttpRequestMessage(HttpMethod.Post, key.EndsWith(":fx", StringComparison.Ordinal) ? "https://api-free.deepl.com/v2/translate" : "https://api.deepl.com/v2/translate") { Content = JsonContent.Create(new { text = new[] { text }, target_lang = to.ToUpperInvariant() }) };
                    ask.Headers.TryAddWithoutValidation("Authorization", "DeepL-Auth-Key " + key);
                    using var res = await Client().SendAsync(ask, ct);
                    return res.IsSuccessStatusCode ? ((string?)(await res.Content.ReadFromJsonAsync<JsonNode>(ct))?["translations"]?[0]?["text"], null) : (null, "Le traducteur a refusé.");
                }
                case "mymemory":
                {
                    if (from == null) return (null, "La langue de ce livre n'est pas connue.");
                    if (text.Length > 1800) return (null, "Ce passage est trop long pour ce traducteur.");
                    var b = new StringBuilder();
                    foreach (var piece in Pieces(text, 440))
                    {
                        using var res = await Client().GetAsync($"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(piece)}&langpair={from}|{to}", ct);
                        var json = res.StatusCode == HttpStatusCode.TooManyRequests ? null : await res.Content.ReadFromJsonAsync<JsonNode>(ct);
                        if (json?["responseStatus"]?.ToString() != "200" || (string?)json["responseData"]?["translatedText"] is not { } said) return (null, "Le traducteur a atteint sa limite pour aujourd'hui.");
                        b.Append(b.Length > 0 ? " " : "").Append(WebUtility.HtmlDecode(said));
                    }
                    return (b.ToString(), null);
                }
                default: return (null, "Aucun traducteur n'est réglé.");
            }
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested) { return (null, "Le traducteur ne répond pas."); }
    }
    [GeneratedRegex("^[a-zA-Z]{2}([-_][a-zA-Z]{2,4})?$")] private static partial Regex CodeRx();

    /// <summary>Whole sentences, no longer than what is asked in bytes.</summary>
    internal static IEnumerable<string> Pieces(string text, int most)
    {
        var b = new StringBuilder();
        foreach (var s in Regex.Split(text, @"(?<=[.!?…。！？])\s+"))
            foreach (var w in Encoding.UTF8.GetByteCount(s) > most ? s.Split(' ') : [s])
            {
                if (b.Length > 0 && Encoding.UTF8.GetByteCount(b.ToString()) + Encoding.UTF8.GetByteCount(w) + 1 > most) { yield return b.ToString(); b.Clear(); }
                b.Append(b.Length > 0 ? " " : "").Append(w);
            }
        if (b.Length > 0) yield return b.ToString();
    }
}
