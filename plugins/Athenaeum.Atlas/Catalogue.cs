using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Athenaeum.Plugins;
using Microsoft.Extensions.Logging;

namespace Athenaeum.Atlas;

/// <summary>What a person can be told: a sentence in French, as in the code, which words/*.json has in the other languages.</summary>
public class AtlasException(string message) : Exception(message);

// What stands in catalogue.json. A text is one string for everybody, or one for each language: { "en": "The Shire", "fr": "La Comté" }.

public record CatalogueFile { public int Atlas { get; init; } public string At { get; init; } = ""; public List<Entry> Worlds { get; init; } = []; }
/// <summary>A universe: which books it is about, and how each of its sheets is made from what somebody gave to everybody.</summary>
public record Entry : About
{
    public string Id { get; init; } = "";
    public JsonNode? Name { get; init; }
    /// <summary>A few words about it.</summary>
    public JsonNode? Text { get; init; }
    /// <summary>"fantasy", "scifi", "comics", "adventure", "real".</summary>
    public string Category { get; init; } = "fantasy";
    public List<Recipe> Sheets { get; init; } = [];
    /// <summary>Maps of it that live on the site of who made them, and stay there: they are opened, not brought.</summary>
    public List<Online> Online { get; init; } = [];
    /// <summary>The language of the words that come with it.</summary>
    public string? Language { get; init; }
    /// <summary>The first and the last book that it tells of, when not all.</summary>
    public int[]? Covers { get; init; }
}
public record Online(string By, string Url);
/// <param name="Names">What it is called in other languages and editions.</param>
/// <param name="Number">Its number in the saga, when it is not its place in the list. 0: it has none.</param>
public record BookOf(JsonNode? Title, string[]? Names = null, double? Number = null);
public record Recipe
{
    /// <summary>"picture", "geojson", "stars", "bobiverse", "dune", "expanse". One that this version does not know is left out.</summary>
    public string Reader { get; init; } = "";
    public string Type { get; init; } = "map";
    public JsonNode? Name { get; init; }
    /// <summary>The picture on Wikimedia Commons, or the folder of the files, at one moment of their history: what is read tomorrow is what was looked at when it was put here.</summary>
    public string From { get; init; } = "";
    public string[] Files { get; init; } = [];
    public double Ratio { get; init; } = 1.5;
    public int Width { get; init; } = 1920;
    public Credit Credit { get; init; } = new("", "");
    /// <summary>For a map: left, bottom, right, top, in the units of its files.</summary>
    public double[]? Box { get; init; }
    /// <summary>For a map drawn from outlines: the colour of its ground, and where its winter begins and ends, as in <see cref="Sheet"/>.</summary>
    public string? Tone { get; init; }
    public double[]? Cold { get; init; }
    public double? Wide { get; init; }
    public List<Layer> Layers { get; init; } = [];
    public List<Spot> Places { get; init; } = [];
    public List<Way> Lines { get; init; } = [];
    /// <summary>What we say of something that its files name: another name, a few words, the moment it is known. An empty "when" is from the first page.</summary>
    public Dictionary<string, Said> Words { get; init; } = [];
}
/// <param name="As">"land", "lake", "river", "road", "wall", "forest", "area", "place", "label"; "by": as <paramref name="Kinds"/> says of the field <paramref name="Kind"/>.</param>
public record Layer(string File, string As, string? Name = null, string? Kind = null, Dictionary<string, string>? Kinds = null, string? Rank = null, Dictionary<string, int>? Ranks = null);
/// <param name="When">The book, 1 for the first, and how far in it, 0 to 1.</param>
public record Spot(JsonNode? Name, string Kind, double X, double Y, JsonNode? Note = null, double[]? When = null, int? Rank = null);
public record Way(JsonNode? Name, string Kind, double[] Points, double[]? When = null, double[]? Until = null, string? Color = null, JsonNode? Note = null);
public record Said(JsonNode? Name = null, JsonNode? Note = null, double[]? When = null, string? Color = null, string? Look = null);

/// <summary>
/// The universes that somebody drew and gave to everybody: a list in our repository, which grows without a new version of the plugin, and a copy of it here for a
/// server that cannot reach it. It holds names and addresses, not the maps: those are fetched from the people who made them, when somebody asks for one, and only from two places.
/// </summary>
public class Catalogue(IOutsideHost outside, ILogger<Catalogue> log)
{
    private static string At(string name, string real) => Environment.GetEnvironmentVariable("ATHENAEUM_" + name) is { Length: > 0 } other ? other.TrimEnd('/') : real;
    // A test server can take their place, as for the sources of the server.
    private static readonly string Code = At("ATLAS_CODE", "https://raw.githubusercontent.com"), Commons = At("COMMONS", "https://commons.wikimedia.org");
    private static readonly string Home = Code + "/Synthmania89/Athenaeum-server/main/plugins/Athenaeum.Atlas/catalogue.json";
    private readonly SemaphoreSlim _one = new(1, 1); private CatalogueFile? _all; private DateTime _until;

    private static readonly CatalogueFile Inside = Read(Resource("catalogue.json"));
    /// <summary>The maps that come with the plugin: worlds that belong to everybody, drawn for it, and the real one.</summary>
    public static byte[] Ready(string name) => Bytes($"ready.{name}.atlas") ?? throw new AtlasException("Cette carte n'est plus là où elle était.");
    /// <summary>The worlds that came with the plugin.</summary>
    public static IReadOnlyList<Entry> Built => Inside.Worlds;
    public static byte[]? Thumb(string entry) => Bytes($"ready.{entry}.webp");
    private static readonly HashSet<string> Held = [.. Assembly.GetExecutingAssembly().GetManifestResourceNames()];
    public static bool HasThumb(string entry) => Held.Contains($"ready.{entry}.webp");
    private static byte[]? Bytes(string name) => Held.Contains(name) ? Asset.Raw(name) : null;
    public static Names? All(JsonNode? text) { if (text is not JsonObject o) return null; var n = new Names(); foreach (var (k, v) in o) if (v is JsonValue x && x.TryGetValue<string>(out var s)) n[k] = s; return n; }
    private static string Resource(string name) { using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!; using var r = new StreamReader(s); return r.ReadToEnd(); }
    private static CatalogueFile Read(string json) => JsonSerializer.Deserialize<CatalogueFile>(json, Store.Json) is { Atlas: 1, Worlds.Count: > 0 } f ? f : throw new JsonException("Not a catalogue");

    public async Task<CatalogueFile> AllAsync(bool ask, CancellationToken ct)
    {
        // Nothing goes out when the administrators turned it off.
        if (!ask) return _all ?? Inside;
        if (_all != null && DateTime.UtcNow < _until) return _all;
        await _one.WaitAsync(ct);
        try
        {
            if (_all != null && DateTime.UtcNow < _until) return _all;
            try
            {
                var got = Read(Encoding.UTF8.GetString(await GetAsync(Home, 4_000_000, 10, ct)));
                _all = string.CompareOrdinal(got.At, Inside.At) >= 0 ? got : Inside; _until = DateTime.UtcNow.AddHours(12);
            }
            catch (Exception e) when (e is AtlasException or JsonException && !ct.IsCancellationRequested) { log.LogInformation("The list of maps was not reached, the one that came with the plugin serves: {Why}", e.Message); _all ??= Inside; _until = DateTime.UtcNow.AddMinutes(20); }
            return _all;
        }
        finally { _one.Release(); }
    }
    public Task<Entry?> FindAsync(string? id, CancellationToken ct) => Task.FromResult(id == null ? null : (_all ?? Inside).Worlds.FirstOrDefault(w => w.Id == id));

    /// <summary>Only from where the maps are, wherever an address leads, and never more than this.</summary>
    private static bool Known(Uri? u) => u != null && (u.Scheme == "https" && (u.Host == "raw.githubusercontent.com" || u.Host.EndsWith(".wikimedia.org", StringComparison.Ordinal)) || new[] { Code, Commons }.Any(x => u.AbsoluteUri.StartsWith(x + "/", StringComparison.Ordinal)));
    public async Task<byte[]> GetAsync(string address, long most, int seconds, CancellationToken ct)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var u) || !Known(u)) throw new AtlasException("Cette adresse n'est pas une de celles où l'Atlas va chercher.");
        using var end = CancellationTokenSource.CreateLinkedTokenSource(ct); end.CancelAfter(TimeSpan.FromSeconds(seconds));
        try
        {
            // A busy place says how long to wait: a few seconds are waited, twice at most.
            async Task<HttpResponseMessage> AskPolitely()
            {
                for (var go = 0; ; go++)
                {
                    var one = await outside.Guarded.GetAsync(u, HttpCompletionOption.ResponseHeadersRead, end.Token);
                    if ((int)one.StatusCode != 429 || go == 2 || one.Headers.RetryAfter?.Delta is not { TotalSeconds: <= 5 } wait) return one;
                    one.Dispose(); await Task.Delay(wait + TimeSpan.FromSeconds(1 + go), end.Token);
                }
            }
            using var r = await AskPolitely();
            if (!Known(r.RequestMessage?.RequestUri)) throw new AtlasException("Cette adresse n'est pas une de celles où l'Atlas va chercher.");
            if ((int)r.StatusCode == 429) throw new AtlasException("Il y a trop de demandes en ce moment : réessayez dans quelques minutes.");
            if (!r.IsSuccessStatusCode) throw new AtlasException("Cette carte n'est plus là où elle était.");
            if (r.Content.Headers.ContentLength > most) throw new AtlasException("Cette carte est trop lourde.");
            await using var s = await r.Content.ReadAsStreamAsync(end.Token); using var all = new MemoryStream(); var part = new byte[81920]; int n;
            while ((n = await s.ReadAsync(part, end.Token)) > 0) { if (all.Length + n > most) throw new AtlasException("Cette carte est trop lourde."); all.Write(part, 0, n); }
            return all.ToArray();
        }
        catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !ct.IsCancellationRequested) { throw new AtlasException("Le site de cette carte ne répond pas."); }
    }
    /// <summary>The files of a sheet, by their names.</summary>
    public async Task<Dictionary<string, string>> FilesAsync(Recipe r, CancellationToken ct)
    {
        if (!r.From.StartsWith("https://raw.githubusercontent.com/", StringComparison.Ordinal)) throw new AtlasException("Cette adresse n'est pas une de celles où l'Atlas va chercher.");
        var got = await Task.WhenAll(r.Files.Take(30).Select(async f => (f, text: Encoding.UTF8.GetString(await GetAsync(Code + r.From["https://raw.githubusercontent.com".Length..] + Uri.EscapeDataString(f), 20_000_000, 60, ct)))));
        return got.ToDictionary(x => x.f, x => x.text);
    }

    // ---------------------------------------------------------------- Wikimedia Commons: pictures that anybody may use, each with its author and its terms

    /// <summary>As wide as this, or as it is when it is not that wide. A drawing with outlines comes as a picture.</summary>
    public Task<byte[]> PictureAsync(string file, int width, CancellationToken ct) => GetAsync($"{Commons}/wiki/Special:FilePath/{Uri.EscapeDataString(file)}?width={width.ToString(CultureInfo.InvariantCulture)}", 40_000_000, 90, ct);

    public record Found(string File, int Width, int Height, string By, string Licence, string? Terms, string? Home, string? Text);
    public Task<List<Found>> SearchAsync(string words, CancellationToken ct) => AskAsync($"generator=search&gsrnamespace=6&gsrlimit=30&gsrsearch={Uri.EscapeDataString(words + " filetype:bitmap|drawing")}", ct);
    public async Task<Found?> OneAsync(string file, CancellationToken ct) => (await AskAsync($"titles={Uri.EscapeDataString("File:" + file)}", ct)).FirstOrDefault();
    private async Task<List<Found>> AskAsync(string what, CancellationToken ct)
    {
        var bytes = await GetAsync($"{Commons}/w/api.php?action=query&format=json&formatversion=2&prop=imageinfo&iiprop=url|size|mime|extmetadata&iiextmetadatafilter=Artist|LicenseShortName|LicenseUrl|ImageDescription&{what}", 4_000_000, 20, ct);
        JsonNode? all; try { all = JsonNode.Parse(bytes); } catch (JsonException) { return []; }
        var list = new List<(double rank, Found f)>();
        foreach (var p in (all?["query"] as JsonObject).List("pages"))
        {
            if (p.List("imageinfo").FirstOrDefault() is not JsonObject i || p.Text("title") is not { } title || i.Text("mime") is not ("image/jpeg" or "image/png" or "image/webp" or "image/svg+xml" or "image/gif")) continue;
            string? Meta(string n) => (i["extmetadata"] as JsonObject)?[n].Text("value") is { } v ? Plain(v) : null;
            // One without terms is not one that anybody may use.
            if (Meta("LicenseShortName") is not { Length: > 0 } licence || i.Value("width") is not { } w || i.Value("height") is not { } h || w < 300 || h < 200) continue;
            list.Add((p.Value("index") ?? 0, new(title[(title.IndexOf(':') + 1)..], (int)w, (int)h, Meta("Artist") is { Length: > 0 } by ? by : "Wikimedia Commons", licence, Meta("LicenseUrl"), i.Text("descriptionurl"), Meta("ImageDescription"))));
        }
        return [.. list.OrderBy(x => x.rank).Select(x => x.f)];
    }
    /// <summary>The words of a small piece of a page.</summary>
    private static string Plain(string html) { var t = System.Text.RegularExpressions.Regex.Replace(html, "<[^>]*>", " ", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)); t = string.Join(' ', System.Net.WebUtility.HtmlDecode(t).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)); return t.Length > 200 ? t[..200] + "…" : t; }

    // ---------------------------------------------------------------- which books of a library they are

    public static string Say(JsonNode? text, string lang) => text switch
    {
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        JsonObject o => o.Text(lang) ?? (o.Text("en") is { } en ? Spoken.In(en, lang) : null) ?? o.Select(x => x.Value is JsonValue v && v.TryGetValue<string>(out var s) ? s : null).FirstOrDefault(s => s != null) ?? "",
        _ => "",
    };
    private static IEnumerable<string> Every(JsonNode? text) => text is JsonObject o ? o.Select(x => Say(x.Value, "")) : [Say(text, "")];
    private static string Bare(string? s)
    {
        var b = new StringBuilder(); foreach (var c in (s ?? "").Normalize(NormalizationForm.FormD)) if (char.IsLetterOrDigit(c)) b.Append(char.ToLowerInvariant(c)); else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && b.Length > 0 && b[^1] != ' ') b.Append(' ');
        return b.ToString().Trim();
    }
    private static readonly char[] Ends = [':', '(', '[', ',', ';', '–', '—'];

    /// <summary>Which book of the story this one is, 1 for the first: for a volume that holds several, the first of them. 0: none.</summary>
    public static int PartOf(About e, ShelfItem i) => Match(e, i).Part;
    /// <summary>The volume of several books, or of half of one, that this one is.</summary>
    public static Volume? VolumeOf(About? e, ShelfItem i) => e?.Volumes is { Count: > 0 } ? Match(e, i).Volume : null;
    private static (int Part, Volume? Volume) Match(About e, ShelfItem i)
    {
        if (i.Kind is not (MediaKind.Book or MediaKind.Audiobook)) return (0, null);
        var by = " " + Bare(i.Authors) + " "; if (by.Length > 2 && e.Authors.Length > 0 && !e.Authors.Any(a => by.Contains(" " + Bare(a).Split(' ')[^1] + " "))) return (0, null);
        // The whole title; the longest name that is in it; its beginning, before a subtitle; else its number in the saga.
        int best = 0, score = 0; Volume? of = null; var named = new HashSet<int>();
        var bare = Bare(i.Title); var cut = i.Title.IndexOfAny(Ends); var head = cut > 0 ? Bare(i.Title[..cut]) : bare;
        int Worth(string name) => bare == name ? 1000 : name.Contains(' ') && $" {bare} ".Contains($" {name} ") ? 100 + name.Length : head == name ? 90 : 0;
        var volumes = (e.Volumes ?? []).Where(v => v.Holds(e.Books.Count)).Select(v => (v, names: (v.Names ?? []).Select(Bare).Where(x => x.Length > 1).ToArray())).ToList(); var theirs = volumes.SelectMany(v => v.names).ToHashSet();
        for (var n = 0; n < e.Books.Count; n++)
            foreach (var name in Every(e.Books[n].Title).Select(Bare).Concat((e.Books[n].Names ?? []).Select(Bare).Where(x => !theirs.Contains(x))).Where(x => x.Length > 1))
                if (Worth(name) is var s && s > 0) { named.Add(n); if (s > score) (best, score) = (n + 1, s); }
        // "Royal Assassin (The Farseer Trilogy, 2)" is one book, although the name of its trilogy is there.
        foreach (var (v, names) in volumes)
            foreach (var name in names)
                if (Worth(name) is var s && s > 0 && (s > 999 ? score <= 999 || of == null && v.From == v.To : (v.From == v.To ? named.All(n => n == v.From - 1) : named.Count != 1) && score <= 999 && (of == null || s > score))) (best, score, of) = (v.From, s, v);
        if (score > 0) return (best, of);
        if (i is { Saga: { Length: > 0 } saga, SagaNumber: { } at } && e.Sagas.Any(x => Bare(saga) == Bare(x))) { var n = e.Books.FindIndex(b => (b.Number ?? e.Books.IndexOf(b) + 1) == at && at > 0); return (n + 1, null); }
        return (0, null);
    }
    /// <summary>All that this person may open and that was written by one of these.</summary>
    public static async Task<List<ShelfItem>> ByAsync(IShelfHost host, IReadOnlyList<string> authors, int uid, CancellationToken ct)
    {
        if (authors.Count == 0) return [];
        var found = await host.FindAsync(new ShelfQuery { People = authors, Kinds = [MediaKind.Book, MediaKind.Audiobook] }, uid, ct);
        var series = await host.SeriesAsync(found.Series, uid, 400, ct); var items = await host.ItemsAsync(found.Items, uid, ct);
        return [.. series.SelectMany(s => s.Items).Concat(items).DistinctBy(i => i.Id)];
    }
    /// <summary>The comics and the manga of a universe: they have its name. The map is on their page too, whole, because their volumes are not cut as the books are.</summary>
    public static bool Drawn(About e, ShelfSeries s) => s.Kind is MediaKind.Comic or MediaKind.Manga && Bare(s.Name) is { Length: > 2 } name && e.Sagas.Concat(e.Books.SelectMany(b => Every(b.Title).Concat(b.Names ?? []))).Select(Bare).Any(x => x.Length > 2 && (x == name || x.Contains(' ') && $" {name} ".Contains($" {x} ")));
    public static async Task<List<Link>> LinksAsync(About e, IShelfHost host, int uid, CancellationToken ct)
    {
        var books = (await ByAsync(host, e.Authors, uid, ct)).Select(i => new Link("item", i.Id, PartOf(e, i))).Where(l => l.Part > 0).OrderBy(l => l.Part).Take(300).ToList();
        var words = e.Sagas.Concat(e.Books.SelectMany(b => Every(b.Title))).Where(x => x.Length > 2).Distinct().Take(60).ToList(); if (words.Count == 0) return books;
        var found = await host.FindAsync(new ShelfQuery { Words = words, Kinds = [MediaKind.Comic, MediaKind.Manga] }, uid, ct);
        return [.. books, .. (await host.SeriesAsync([.. found.Series.Take(200)], uid, 1, ct)).Where(s => Drawn(e, s)).Take(60).Select(s => new Link("series", s.Id, 0))];
    }
}
