namespace Athenaeum.Discord;

/// <summary>The three texts of a card, with words in braces: "{name}", "{place}[ · {percent}]".</summary>
public record Lines(string One = "", string Two = "", string Big = "");

/// <summary>What a person wants on their profile. Everything has an answer from the start: linking the account is enough.</summary>
public record Choices
{
    public bool On { get; init; } = true;
    /// <summary>classic, detailed, minimal, playful, stats, mystery, custom.</summary>
    public string Preset { get; init; } = "classic";
    /// <summary>Language of the card; empty: that of the interface.</summary>
    public string Lang { get; init; } = "";
    /// <summary>Word before the name: auto, playing, watching, listening, competing.</summary>
    public string Verb { get; init; } = "auto";
    /// <summary>What the list of friends shows after that word: title, app, line.</summary>
    public string List { get; init; } = "title";
    /// <summary>The name at the top of the card.</summary>
    public string App { get; init; } = "Athenaeum";
    public Lines Read { get; init; } = new("{name}", "{place}", "{by}");
    public Lines Listen { get; init; } = new("{name}", "{by}", "{place}");
    /// <summary>auto (a bar for sound, a clock for pages), clock, bar, none.</summary>
    public string Time { get; init; } = "auto";
    /// <summary>soft (the cover on its own blur), full, frame, owl.</summary>
    public string Cover { get; init; } = "soft";
    public bool Badge { get; init; } = true;
    /// <summary>about, open, project, own, none.</summary>
    public string Button1 { get; init; } = "about";
    public string Button2 { get; init; } = "none";
    public string OwnLabel { get; init; } = "";
    public string OwnUrl { get; init; } = "";
    /// <summary>Kinds not to show: comic, manga, book, audiobook, podcast.</summary>
    public IReadOnlyList<string> NoKinds { get; init; } = [];
    public IReadOnlyList<int> NoLibraries { get; init; } = [];
    public IReadOnlyList<int> NoSeries { get; init; } = [];
    /// <summary>18+: hide, or secret (a card that names nothing).</summary>
    public string Adult { get; init; } = "hide";
    public bool Paused { get; init; } = true;
    /// <summary>Minutes without a sign of reading before the card goes.</summary>
    public int Idle { get; init; } = 15;
    /// <summary>Minutes that "just finished" stays; 0: not said.</summary>
    public int Done { get; init; } = 10;
    /// <summary>Apps that do not count: web, koreader, mihon.</summary>
    public IReadOnlyList<string> NoSources { get; init; } = [];

    private static string One(string? v, string first, params string[] others) => v != null && (v == first || others.Contains(v)) ? v : first;
    private static string Cut(string? v, int max) => (v ?? "").Trim() is var t && t.Length > max ? t[..max] : t;
    private static Lines Tidy(Lines? l) => new(Cut(l?.One, 200), Cut(l?.Two, 200), Cut(l?.Big, 200));

    /// <summary>Comes from a browser: only what is known, and of a reasonable size.</summary>
    public Choices Tidy() => this with
    {
        Preset = One(Preset, "classic", "detailed", "minimal", "playful", "stats", "mystery", "custom"),
        Lang = Texts.Has(Lang) ? Lang : "",
        Verb = One(Verb, "auto", "playing", "watching", "listening", "competing"),
        List = One(List, "title", "app", "line"),
        App = Cut(App, 60) is { Length: > 1 } a ? a : "Athenaeum",
        Read = Tidy(Read), Listen = Tidy(Listen),
        Time = One(Time, "auto", "clock", "bar", "none"),
        Cover = One(Cover, "soft", "full", "frame", "owl"),
        Button1 = One(Button1, "none", "about", "open", "project", "own"), Button2 = One(Button2, "none", "about", "open", "project", "own"),
        OwnLabel = Cut(OwnLabel, 32), OwnUrl = Uri.TryCreate(OwnUrl?.Trim(), UriKind.Absolute, out var u) && u.Scheme == "https" && u.AbsoluteUri.Length <= 256 ? u.AbsoluteUri : "",
        NoKinds = [.. (NoKinds ?? []).Where(k => Card.Kinds.Contains(k)).Distinct()], NoLibraries = [.. (NoLibraries ?? []).Distinct().Take(500)], NoSeries = [.. (NoSeries ?? []).Distinct().Take(5000)],
        NoSources = [.. (NoSources ?? []).Where(s => s is "web" or "koreader" or "mihon").Distinct()],
        Adult = One(Adult, "hide", "secret"), Idle = Math.Clamp(Idle, 2, 120), Done = Math.Clamp(Done, 0, 120),
    };
}
