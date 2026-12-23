using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;

namespace Athenaeum.Discord;

/// <summary>What somebody is doing with a book at this moment.</summary>
public record Moment
{
    public required HostBookDetails Book { get; init; }
    /// <summary>read, listen, paused, done.</summary>
    public string Doing { get; init; } = "read";
    public int Page { get; init; }
    public double Percent { get; init; }
    /// <summary>Seconds, for sound.</summary>
    public double Position { get; init; }
    public double Rate { get; init; } = 1;
    public string? Chapter { get; init; }
    public DateTime Since { get; init; } = DateTime.UtcNow;
    /// <summary>When the sound was at 0, were it never paused.</summary>
    public DateTime Zero { get; init; } = DateTime.UtcNow;
    /// <summary>When the place was last seen to change: the card counts from there, and stays the same in between.</summary>
    public DateTime At { get; init; } = DateTime.UtcNow;
    public int TimeZone { get; init; }
    public HostReadingStats? Stats { get; init; }
}

public record CardButton(string Label, string Url);

/// <summary>A card ready to be sent, or drawn in the page of the settings.</summary>
public partial record Card
{
    public static readonly string[] Kinds = ["comic", "manga", "book", "audiobook", "podcast"];
    /// <summary>0 playing, 2 listening, 3 watching, 5 competing: Discord has no word for reading.</summary>
    public int Verb { get; init; }
    public string App { get; init; } = "Athenaeum";
    public string One { get; init; } = "";
    public string Two { get; init; } = "";
    public string Big { get; init; } = "";
    public string Small { get; init; } = "";
    /// <summary>soft-…, full-…, frame-… of the cover, or the name of a drawing.</summary>
    public string Style { get; init; } = "owl";
    public string Drawing { get; init; } = "book";
    public string? Icon { get; init; }
    public DateTime? Start { get; init; }
    public DateTime? End { get; init; }
    public string List { get; init; } = "title";
    public IReadOnlyList<CardButton> Buttons { get; init; } = [];
    public string? Link { get; init; }

    private static readonly Dictionary<string, (Lines Read, Lines Listen)> Presets = new()
    {
        ["classic"] = (new("{name}", "{place}", "{by}"), new("{name}", "{by}", "{place}")),
        ["detailed"] = (new("{name}", "{by}[ · {place}]", "{genre}[ · {year}][ · {left}]"), new("{name}", "{by}[ · {readby}]", "{chapter}[ · {left}]")),
        ["minimal"] = (new("{name}"), new("{name}")),
        ["playful"] = (new("{name}", "{mood}", "{by}[ · {place}]"), new("{name}", "{mood}", "{by}[ · {place}]")),
        ["stats"] = (new("{name}", "{month}", "{year_count}"), new("{name}", "{month}", "{year_count}")),
        ["mystery"] = (new("{secret}", "{percent}"), new("{secret}", "{percent}")),
    };
    public static IEnumerable<string> PresetNames => Presets.Keys;

    public static string KindOf(MediaKind k) => Kinds[(int)k switch { 0 => 0, 1 => 1, 2 => 2, 3 => 3, _ => 4 }];
    private static bool Sound(MediaKind k) => k is MediaKind.Audiobook or MediaKind.Podcast;

    /// <summary>The card of this moment, as the person wants it. The caller has already checked that it may be shown.</summary>
    public static Card Of(Moment m, Choices c, string? lang, string? address, Func<HostBookDetails, string?> about)
    {
        var t = Texts.In(c.Lang.Length > 0 ? c.Lang : lang);
        var b = m.Book.Book;
        var kind = KindOf(b.Kind);
        var secret = b.Adult || c.Preset == "mystery";
        var (read, listen) = c.Preset == "custom" ? (c.Read, c.Listen) : Presets.GetValueOrDefault(c.Preset, Presets["classic"]);
        if (b.Adult) (read, listen) = Presets["mystery"];
        var lines = Sound(b.Kind) ? listen : read;
        var words = Words(m, t);
        string Fill(string text) => Line(text, words);

        var (one, two, big) = (Fill(lines.One), Fill(lines.Two), Fill(lines.Big));
        if (one.Length == 0) one = secret ? words["secret"] : words["name"];
        if (m.Doing == "done") two = t["done"];
        else if (m.Doing == "paused") two = two.Length > 0 && two != t["paused"] ? $"{t["paused"]} · {two}" : t["paused"];

        // The bar needs both ends; Discord draws it, and counts by itself.
        DateTime? start = null, end = null;
        var time = c.Time == "auto" ? Sound(b.Kind) ? "bar" : "clock" : c.Time;
        if (m.Doing == "listen" && time == "bar" && m.Book.Duration > 0)
            (start, end) = (m.Zero, m.Zero.AddSeconds(m.Book.Duration / Math.Max(0.25, m.Rate)));
        else if (m.Doing == "read" && time == "bar")
        {
            // Where one is in the book, on the time such a book usually takes: a drawing more than a measure.
            var whole = TimeSpan.FromMinutes(kind switch { "comic" => Math.Clamp(m.Book.Pages * 0.6, 10, 300), "manga" => Math.Clamp(m.Book.Pages * 0.3, 5, 300), _ => 360 });
            (start, end) = (m.At - whole * Math.Clamp(m.Percent, 0, 1), m.At + whole * (1 - Math.Clamp(m.Percent, 0, 1)));
        }
        else if (m.Doing is "read" or "listen" && time != "none") start = m.Since;

        var link = secret ? null : about(m.Book);
        CardButton? Button(string what) => what switch
        {
            "about" when link != null => new(t[b.Kind == MediaKind.Podcast ? "aboutshow" : "about"], link),
            "open" when address != null && !secret => new(t["open"], $"{address}item/{b.Id}"),
            "project" => new(t["project"], "https://github.com/Synthmania89/athenaeum-server"),
            "own" when c.OwnUrl.Length > 0 => new(Clip(c.OwnLabel.Length > 0 ? c.OwnLabel : new Uri(c.OwnUrl).Host, 32), c.OwnUrl),
            _ => null,
        };
        var buttons = new[] { Button(c.Button1), Button(c.Button2) }.OfType<CardButton>().DistinctBy(x => x.Url).ToList();

        return new Card
        {
            Verb = c.Verb switch { "playing" => 0, "listening" => 2, "watching" => 3, "competing" => 5, _ => Sound(b.Kind) ? 2 : 3 },
            App = c.App, One = Clip(one, 128), Two = Clip(two, 128), Big = Clip(big, 128),
            Small = m.Doing switch { "paused" => t["paused"], "done" => t["done"], _ => t[$"kind.{kind}"] },
            Style = secret ? "owl" : c.Cover, Drawing = m.Doing == "done" && (secret || c.Cover == "owl") ? "finished" : secret ? "secret" : kind,
            Icon = c.Badge ? m.Doing : null, Start = start, End = end, List = c.List, Buttons = buttons, Link = link,
        };
    }

    /// <summary>The words that can be used in a text, with their value now. Empty when the book does not have it.</summary>
    public static Dictionary<string, string> Words(Moment m, Texts t)
    {
        var d = m.Book; var b = d.Book;
        var kind = KindOf(b.Kind);
        var sound = Sound(b.Kind);
        var percent = m.Percent > 0 ? $"{Math.Clamp((int)Math.Round(m.Percent * 100), 1, 100)} %" : "";
        var n = b.Number is { } x ? x.ToString("0.##", CultureInfo.InvariantCulture) : "";
        // "Clockwork Harbour" and not "Clockwork Harbour v01": the volume has a word of its own.
        var several = d.BooksInSeries > 1;
        var number = !several || n.Length == 0 ? "" : t.With(b.Kind switch
        {
            MediaKind.Podcast => "episode",
            MediaKind.Manga when d.NumberLabel?.StartsWith("ch", StringComparison.OrdinalIgnoreCase) == true || d.NumberLabel == null && b.Path.Contains("ch", StringComparison.OrdinalIgnoreCase) && Chapter().IsMatch(b.Path) => "chapter",
            _ => "volume",
        }, n);
        var own = b.Title.Trim();
        var plain = own.Length == 0 || own.Equals(b.SeriesName, StringComparison.OrdinalIgnoreCase);
        var name = b.Kind switch
        {
            // Pages: the series, then the volume. A book has a title of its own; its series comes along when it is one.
            MediaKind.Comic or MediaKind.Manga => several && number.Length > 0 ? $"{b.SeriesName} · {number}" : b.SeriesName,
            _ => plain ? b.SeriesName : own,
        };
        var pages = b.Kind is MediaKind.Comic or MediaKind.Manga && d.Pages > 0;
        var page = pages ? t.With("pageof", (m.Page + 1).ToString(CultureInfo.InvariantCulture), d.Pages.ToString(CultureInfo.InvariantCulture)) : "";
        var chapter = m.Chapter?.Trim() ?? "";
        if (chapter.Equals(name, StringComparison.OrdinalIgnoreCase)) chapter = "";
        var left = sound && d.Duration > 0 ? Math.Max(0, d.Duration - m.Position) / Math.Max(0.25, m.Rate) : 0;
        var local = DateTime.UtcNow.AddMinutes(-m.TimeZone);
        var seed = b.Id * 31 + local.DayOfYear;
        var mood = m.Doing == "done" ? t["done"] : t.Mood(
            m.Percent is > 0 and < .04 ? "start" : m.Percent > .92 ? "end" : DateTime.UtcNow - m.Since > TimeSpan.FromHours(2) ? "long"
            : local.Hour < 5 || local.Hour == 23 ? "night" : local.Hour < 8 ? "early" : sound ? "listen" : "any", seed);
        return new(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = name, ["title"] = plain ? b.SeriesName : own, ["series"] = b.SeriesName, ["number"] = number,
            ["author"] = First(b.Authors), ["by"] = t.With("by", First(b.Authors)), ["narrator"] = First(b.Narrators), ["readby"] = t.With("readby", First(b.Narrators)),
            ["place"] = page.Length > 0 ? page : chapter.Length > 0 ? percent.Length > 0 && !sound ? $"{chapter} · {percent}" : chapter : percent, ["page"] = pages ? $"{m.Page + 1}" : "", ["pages"] = pages ? $"{d.Pages}" : "",
            ["percent"] = percent, ["chapter"] = chapter, ["left"] = left > 60 ? t.With("left", t.Span(left)) : "", ["length"] = sound && d.Duration > 60 ? t.Span(d.Duration) : "",
            ["speed"] = sound && Math.Abs(m.Rate - 1) > .01 ? t.With("speed", m.Rate.ToString("0.##", CultureInfo.InvariantCulture)) : "",
            ["genre"] = d.Genres.FirstOrDefault() ?? "", ["year"] = b.Year is > 0 ? $"{b.Year}" : "", ["publisher"] = b.Publisher ?? "", ["rating"] = d.Rating is > 0 ? $"★ {d.Rating.Value.ToString("0.#", CultureInfo.InvariantCulture)}" : "",
            ["kind"] = t[$"kind.{kind}"], ["secret"] = t[$"secret.{kind}"], ["mood"] = mood,
            ["month"] = m.Stats is { FinishedThisMonth: > 0 } s ? t.With("month", $"{s.FinishedThisMonth}") : "", ["year_count"] = m.Stats is { FinishedThisYear: > 0 } y ? t.With("year", $"{y.FinishedThisYear}") : "",
        };
    }

    private static string First(string? people)
    {
        var all = (people ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return all.Length switch { 0 => "", 1 => all[0], 2 => $"{all[0]}, {all[1]}", _ => $"{all[0]} +{all.Length - 1}" };
    }

    /// <summary>"[ · {left}]" goes away whole when there is nothing to put in it; so does a word that is not known.</summary>
    public static string Line(string text, IReadOnlyDictionary<string, string> words)
    {
        string Put(string s, out bool empty)
        {
            var missing = false;
            var r = Word().Replace(s, m => { var v = words.GetValueOrDefault(m.Groups[1].Value) ?? ""; if (v.Length == 0) missing = true; return v; });
            empty = missing;
            return r;
        }
        text = Optional().Replace(text, m => { var r = Put(m.Groups[1].Value, out var empty); return empty ? "" : r; });
        text = Put(text, out _);
        return Spaces().Replace(text, " ").Trim().Trim('·', '-', '|', ',').Trim();
    }

    private static string Clip(string s, int max) => s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";
    /// <summary>Discord wants two letters at least.</summary>
    private static string Long(string s) => s.Length == 1 ? s + "\u200b" : s;
    private static string Ms(DateTime d) => new DateTimeOffset(d).ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);

    /// <summary>As Discord wants it. <paramref name="image"/> gives the address of a cover, a drawing or an icon.</summary>
    public JsonObject ToJson(string app, string? big, string? small)
    {
        var o = new JsonObject
        {
            ["name"] = App, ["type"] = Verb, ["application_id"] = app, ["platform"] = "desktop", ["details"] = Long(One),
            ["status_display_type"] = List switch { "app" => 0, "line" => Two.Length > 0 ? 1 : 2, _ => 2 },
        };
        if (Two.Length > 0) o["state"] = Long(Two);
        if (Link is { Length: <= 256 }) o["details_url"] = Link;
        if (Start != null || End != null)
        {
            var ts = new JsonObject();
            if (Start is { } s) ts["start"] = Ms(s);
            if (End is { } e) ts["end"] = Ms(e);
            o["timestamps"] = ts;
        }
        var assets = new JsonObject();
        if (big is { Length: <= 313 }) { assets["large_image"] = big; if (Big.Length > 0) assets["large_text"] = Long(Big); }
        if (small is { Length: <= 313 }) { assets["small_image"] = small; if (Small.Length > 0) assets["small_text"] = Long(Small); }
        if (assets.Count > 0) o["assets"] = assets;
        var buttons = Buttons.Where(b => b.Url.Length <= 256).Take(2).ToList();
        if (buttons.Count > 0)
        {
            o["buttons"] = new JsonArray([.. buttons.Select(b => (JsonNode)JsonValue.Create(b.Label))]);
            o["metadata"] = new JsonObject { ["button_urls"] = new JsonArray([.. buttons.Select(b => (JsonNode)JsonValue.Create(b.Url))]) };
        }
        return o;
    }

    [GeneratedRegex(@"\{(\w+)\}")] private static partial Regex Word();
    [GeneratedRegex(@"\[([^\[\]]*)\]")] private static partial Regex Optional();
    [GeneratedRegex(@"\s{2,}")] private static partial Regex Spaces();
    [GeneratedRegex(@"\b(ch|chap|chapter|chapitre|c)[ ._]?\d+[^\\/]*$", RegexOptions.IgnoreCase)] private static partial Regex Chapter();
}
