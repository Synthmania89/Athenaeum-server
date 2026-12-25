using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;

namespace Athenaeum.Enhanced;

/// <summary>What a browser says of itself every now and then. Client: one tab, for as long as it is open.</summary>
public record HereInput(string? Client, int? Item, string? Doing, double? Percent, int? Page, double? Left, bool Leaving = false);
public record HereShow(string? Show);

/// <summary>
/// Who is connected, and what each one reads or listens to, as another person may know it. Kept in memory only: nothing of it is written, there is no
/// history. Somebody who may not open a book (18+, a closed library) is told "personal reading" and not a word more, not even why.
/// </summary>
public sealed partial class Here : IDisposable
{
    private sealed class One
    {
        public required int User; public required string Name, Client, Device; public required DateTime Since;
        public DateTime Heard, Started, Changed; public int? Item; public MediaKind Kind; public bool Adult; public string Doing = ""; public double Percent, Left; public int Page; public bool App;
    }

    public static readonly string[] Shows = ["all", "here", "none"];
    private static readonly TimeSpan Tab = TimeSpan.FromSeconds(140), App = TimeSpan.FromMinutes(8), Pause = TimeSpan.FromMinutes(20);
    private readonly ConcurrentDictionary<string, One> _ones = new();
    private readonly IShelfHost _shelf; private readonly IReadingHost _reading; private readonly IPluginSettings _settings; private readonly EnhancedStore _store;
    /// <summary>The name of an account that reads with an app: it was signed in here before, or it has none to show.</summary>
    private readonly ConcurrentDictionary<int, string> _names = new();
    private readonly SemaphoreSlim _modes = new(1, 1);
    private Dictionary<int, string>? _show;

    public Here(IShelfHost shelf, IReadingHost reading, IPluginSettings settings, EnhancedStore store)
    {
        (_shelf, _reading, _settings, _store) = (shelf, reading, settings, store);
        _reading.PlaceSaved += Saved;
    }
    public void Dispose() => _reading.PlaceSaved -= Saved;

    public bool On => _settings.Get(EnhancedPlugin.PluginId, "here.enabled") != "false";
    public bool Sees(bool admin) => On && (admin || _settings.Get(EnhancedPlugin.PluginId, "here.who") != "admins");
    private bool AdultIsPersonal => _settings.Get(EnhancedPlugin.PluginId, "here.adult") == "true";

    // ---------------------------------------------------------------- what comes in

    public async Task HearAsync(int user, string name, string? agent, HereInput b, CancellationToken ct)
    {
        if (b.Client is not { } client || !ClientId().IsMatch(client)) return;
        var key = $"{user}:{client}"; var now = DateTime.UtcNow;
        _names[user] = name;
        if (b.Leaving) { _ones.TryRemove(key, out _); return; }
        if (!_ones.TryGetValue(key, out var one))
        {
            // More tabs than anybody has: the one that was quiet the longest goes.
            var mine = _ones.Where(x => x.Value.User == user).OrderBy(x => x.Value.Heard).ToList();
            if (mine.Count >= 12) _ones.TryRemove(mine[0].Key, out _);
            one = _ones[key] = new One { User = user, Name = name, Client = client, Device = DeviceOf(agent), Since = now };
        }
        var doing = b.Item is > 0 && b.Doing is "read" or "listen" or "paused" ? b.Doing! : "";
        if (doing.Length > 0 && one.Item != b.Item)
        {
            // Only what this person may open: the page of somebody else is not a way to ask for a title.
            var book = (await _shelf.ItemsAsync([b.Item!.Value], user, ct)).FirstOrDefault();
            if (book == null) doing = ""; else (one.Item, one.Kind, one.Adult, one.Started) = (book.Id, book.Kind, book.Adult, now);
        }
        if (doing.Length == 0) one.Item = null;
        if (one.Doing != doing) one.Changed = now;
        (one.Name, one.Doing, one.Heard) = (name, doing, now);
        one.Percent = b.Percent is { } p && double.IsFinite(p) ? Math.Clamp(p, 0, 1) : 0; one.Page = Math.Max(0, b.Page ?? 0); one.Left = b.Left is { } l && double.IsFinite(l) ? Math.Clamp(l, 0, 1e6) : 0;
    }

    /// <summary>KOReader, Mihon and the other apps do not open a page here: they are seen when they save a place.</summary>
    private void Saved(HostPlace p)
    {
        if (p.Source == "web" || !_names.TryGetValue(p.UserId, out var name)) return;
        _ = Task.Run(async () =>
        {
            try
            {
                var book = (await _shelf.ItemsAsync([p.ItemId], p.UserId, default)).FirstOrDefault();
                if (book == null) return;
                var now = DateTime.UtcNow; var key = $"{p.UserId}:app:{p.Source}";
                var one = _ones.GetOrAdd(key, _ => new One { User = p.UserId, Name = name, Client = p.Source, App = true, Since = now, Device = p.Source == "koreader" ? "KOReader" : p.Source == "mihon" ? "Mihon" : "OPDS" });
                if (one.Item != book.Id) one.Started = now;
                (one.Item, one.Kind, one.Adult, one.Doing, one.Percent, one.Page, one.Heard) = (book.Id, book.Kind, book.Adult, "read", p.Percent, p.Page, now);
            }
            catch (Exception) { /* somebody reads on, whatever happens here */ }
        });
    }

    // ---------------------------------------------------------------- what goes out

    public async Task<object> TellAsync(int viewer, bool admin, CancellationToken ct)
    {
        var show = await Modes();
        var mine = show.GetValueOrDefault(viewer, "all");
        if (!Sees(admin)) return new { on = false, count = 0, show = mine, people = Array.Empty<object>() };
        var now = DateTime.UtcNow;
        foreach (var (k, o) in _ones) if (now - o.Heard > (o.App ? App : Tab)) _ones.TryRemove(k, out _);
        var all = _ones.Values.Where(o => o.User == viewer || show.GetValueOrDefault(o.User, "all") != "none").ToList();
        var asked = all.Where(o => o.Item != null).Select(o => o.Item!.Value).Distinct().ToList();
        // The rights are those of the person who looks.
        var seen = asked.Count == 0 ? [] : (await _shelf.ItemsAsync(asked, viewer, ct)).ToDictionary(b => b.Id);
        var people = all.GroupBy(o => o.User).Select(g =>
        {
            var me = g.Key == viewer; var quiet = !me && show.GetValueOrDefault(g.Key, "all") == "here";
            var busy = quiet ? [] : g.Where(o => o.Item != null && !(o.Doing == "paused" && now - o.Changed > Pause))
                .GroupBy(o => o.Item).Select(x => x.OrderBy(o => o.Doing == "paused").ThenByDescending(o => o.Heard).First()).OrderBy(o => o.Doing == "paused").ThenByDescending(o => o.Started).Take(3).ToList();
            return new
            {
                id = g.Key, name = g.First().Name, me, since = g.Min(o => o.Since), devices = g.Select(o => o.Device).Where(d => d.Length > 0).Distinct().Take(3),
                now = busy.Select(o =>
                {
                    var book = seen.GetValueOrDefault(o.Item!.Value);
                    if (book != null && o.Adult && !me && AdultIsPersonal) book = null;
                    var sound = o.Kind is MediaKind.Audiobook or MediaKind.Podcast;
                    return book == null
                        // Nothing that would tell what it is: not the place in it, not since when.
                        ? (object)new { doing = o.Doing, sound, podcast = o.Kind == MediaKind.Podcast, personal = true }
                        : new
                        {
                            doing = o.Doing, sound, podcast = o.Kind == MediaKind.Podcast, personal = false, percent = Math.Round(o.Percent, 3), page = o.Page, pages = book.Pages, left = Math.Round(o.Left), started = o.Started, device = o.Device,
                            item = new { book.Id, book.SeriesId, book.Title, series = book.Alone ? null : book.SeriesName, book.Authors, cover = book.Cover ?? book.SeriesCover, adult = book.Adult, kind = book.Kind.ToString().ToLowerInvariant() },
                        };
                }).ToList(),
            };
        }).OrderByDescending(p => p.now.Count > 0).ThenBy(p => p.me).ThenBy(p => p.name, StringComparer.CurrentCultureIgnoreCase).ToList();
        return new { on = true, count = people.Count, show = mine, people };
    }

    // ---------------------------------------------------------------- what each person lets the others see

    private async Task<Dictionary<int, string>> Modes()
    {
        if (_show is { } known) return known;
        await _modes.WaitAsync();
        try { return _show ??= await _store.HereShows(); } finally { _modes.Release(); }
    }

    public async Task<bool> ShowAsync(int user, string? show)
    {
        if (!Shows.Contains(show)) return false;
        await Modes();
        await _modes.WaitAsync();
        try
        {
            var next = new Dictionary<int, string>(_show!);
            if (show == "all") next.Remove(user); else next[user] = show!;
            await _store.SaveHereShows(next);
            _show = next;
            return true;
        }
        finally { _modes.Release(); }
    }

    private static string DeviceOf(string? agent)
    {
        var a = agent ?? "";
        bool Has(string s) => a.Contains(s, StringComparison.OrdinalIgnoreCase);
        return Has("iPhone") ? "iPhone" : Has("iPad") ? "iPad" : Has("Android") ? (Has("TV") ? "Android TV" : "Android") : Has("Windows") ? "Windows" : Has("Mac OS") ? "Mac" : Has("CrOS") ? "Chromebook" : Has("Linux") ? "Linux" : "";
    }

    [GeneratedRegex("^[a-z0-9]{6,24}$")] private static partial Regex ClientId();
}
