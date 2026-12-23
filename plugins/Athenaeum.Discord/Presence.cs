using System.Collections.Concurrent;
using Athenaeum.Plugins;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Athenaeum.Discord;

/// <summary>What the page of a person says of what they do, while it is open. <see cref="Doing"/>: read, listen, paused, close.</summary>
public record Beat(int Item, string? Doing, int? Page = null, double? Percent = null, double? Position = null, double? Rate = null, string? Chapter = null, string? Lang = null, int? TimeZone = null, string? Address = null);

/// <summary>
/// Follows what linked people read and listen to, and keeps the card of their Discord profile right: it appears when they start, changes with
/// the page or the chapter, goes a while after they stop, and never says what they asked not to say.
/// </summary>
public class Presence(Store store, DiscordApi discord, Pictures pictures, ILibraryHost library, IReadingHost reading, IEnumerable<IMetadataProvider> sources, ILogger<Presence> log) : BackgroundService
{
    private sealed class Now
    {
        public required HostBookDetails Book;
        public string Source = "web", Doing = "read";
        public int Page; public double Percent, Position, Rate = 1; public string? Chapter;
        public DateTime Since = DateTime.UtcNow, Zero = DateTime.UtcNow, Moved = DateTime.UtcNow, Heard = DateTime.UtcNow;
        public DateTime? DoneAt; public bool WasDone, Closed;
        public HostReadingStats? Stats; public DateTime StatsAt;
    }

    /// <summary>What goes to Discord, and what came back.</summary>
    private sealed class Wire { public string? Shown; public DateTime SentAt, NotBefore; public int Less; public string? Problem; public int Busy; }

    private sealed class Linking { public required DeviceCode Code; public string State = "wait"; public required CancellationTokenSource Stop; }

    private readonly ConcurrentDictionary<int, Now> _now = new();
    private readonly ConcurrentDictionary<int, Wire> _wires = new();
    private readonly ConcurrentDictionary<int, Linking> _linking = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private void Wake() { try { _wake.Release(); } catch (SemaphoreFullException) { /* already awake */ } }

    // ---------------------------------------------------------------- what people do

    public async Task HearAsync(int user, Beat b, CancellationToken ct)
    {
        if (store.Of(user).Link == null) return;
        if (Texts.Has(b.Lang) && b.Lang != store.Of(user).Lang || b.TimeZone is { } z && z != store.Of(user).TimeZone)
            store.Change(user, p => p with { Lang = Texts.Has(b.Lang) ? b.Lang! : p.Lang, TimeZone = Math.Clamp(b.TimeZone ?? p.TimeZone, -900, 900) });
        _now.TryGetValue(user, out var now);
        if (b.Doing == "close")
        {
            if (now?.Book.Book.Id == b.Item) { now.Closed = true; Wake(); }
            return;
        }
        if (b.Doing is not ("read" or "listen" or "paused")) return;
        if (now == null || now.Book.Book.Id != b.Item || DateTime.UtcNow - now.Heard > TimeSpan.FromMinutes(30))
        {
            if (await library.BookAsync(b.Item, user, ct) is not { } book) return;
            var place = await reading.PlaceAsync(user, b.Item, ct);
            _now[user] = now = new Now { Book = book, WasDone = place?.Finished == true, Page = place?.Page ?? 0, Percent = place?.Percent ?? 0, Position = place?.Position ?? 0 };
        }
        lock (now)
        {
            var before = (now.Doing, now.Page, Math.Round(now.Percent, 3), now.Chapter);
            now.Source = "web"; now.Closed = false; now.Heard = DateTime.UtcNow;
            now.Page = Math.Max(0, b.Page ?? now.Page); now.Percent = Math.Clamp(b.Percent ?? now.Percent, 0, 1);
            now.Chapter = b.Chapter is { Length: > 0 } c ? c[..Math.Min(c.Length, 200)] : null;
            now.Position = Math.Max(0, b.Position ?? now.Position); var rate = Math.Clamp(b.Rate ?? 1, .25, 5);
            var zero = DateTime.UtcNow.AddSeconds(-now.Position / rate);
            // A few seconds of difference are only the time that a message takes.
            if (Math.Abs((zero - now.Zero).TotalSeconds) > 4 || Math.Abs(rate - now.Rate) > .01 || now.Doing != b.Doing) now.Zero = zero;
            now.Rate = rate;
            if (now.DoneAt == null || now.Percent < .97) { now.Doing = b.Doing!; now.DoneAt = null; }
            if (before != (now.Doing, now.Page, Math.Round(now.Percent, 3), now.Chapter) || now.Doing == "listen") now.Moved = DateTime.UtcNow;
        }
        Wake();
    }

    /// <summary>Called while a reader waits: only notes it.</summary>
    private void Saved(HostPlace p)
    {
        if (store.Of(p.UserId).Link == null || DateTime.UtcNow - p.At > TimeSpan.FromMinutes(2)) return;
        _now.TryGetValue(p.UserId, out var now);
        if (now != null && now.Book.Book.Id == p.ItemId && !(now.Closed && p.Source != "web"))
        {
            lock (now)
            {
                if (now.Page != p.Page || Math.Abs(now.Percent - p.Percent) > .0005) now.Moved = DateTime.UtcNow;
                if (p.Source != "web") { now.Source = p.Source; now.Heard = DateTime.UtcNow; now.Closed = false; if (!p.Finished) { now.Doing = "read"; now.DoneAt = null; } }
                (now.Page, now.Percent) = (p.Page, p.Percent);
                if (p.Finished && !now.WasDone) { now.WasDone = true; now.Doing = "done"; now.DoneAt = DateTime.UtcNow; now.StatsAt = default; }
            }
            Wake();
        }
        // KOReader and Mihon only speak when a page is turned: the first one begins. Marked as read from a list: nobody is reading.
        else if (p is { Source: not "web", Finished: false }) _ = Task.Run(async () =>
        {
            try
            {
                if (await library.BookAsync(p.ItemId, p.UserId, CancellationToken.None) is not { } book) return;
                _now[p.UserId] = new Now { Book = book, Source = p.Source, Page = p.Page, Percent = p.Percent };
                Wake();
            }
            catch (Exception ex) { log.LogDebug(ex, "Discord: a place of {Source}", p.Source); }
        });
    }

    /// <summary>Null when the card may be shown, else why not: nothing, off, idle, paused, kind, library, series, adult, source.</summary>
    private static string? Why(Person p, Now? n)
    {
        if (n == null) return "nothing";
        var (c, b, t) = (p.Choices, n.Book.Book, DateTime.UtcNow);
        if (!c.On) return "off";
        if (n.Doing == "done") { if (n.DoneAt is not { } d || t - d > TimeSpan.FromMinutes(c.Done)) return "nothing"; }
        else if (n.Closed || n.Source == "web" && t - n.Heard > TimeSpan.FromMinutes(3)) return "nothing";
        else if (n.Doing == "paused" && !c.Paused) return "paused";
        else if (n.Doing != "listen" && t - n.Moved > TimeSpan.FromMinutes(c.Idle)) return "idle";
        if (c.NoSources.Contains(n.Source)) return "source";
        if (c.NoKinds.Contains(Card.KindOf(b.Kind))) return "kind";
        if (c.NoLibraries.Contains(b.LibraryId)) return "library";
        if (c.NoSeries.Contains(b.SeriesId)) return "series";
        return b.Adult && c.Adult == "hide" ? "adult" : null;
    }

    private async Task<Moment> MomentAsync(int user, Person p, Now n, CancellationToken ct)
    {
        if (DateTime.UtcNow - n.StatsAt > TimeSpan.FromMinutes(10)) (n.Stats, n.StatsAt) = (await reading.StatsAsync(user, ct), DateTime.UtcNow);
        lock (n) return new Moment { Book = n.Book, Doing = n.Doing, Page = n.Page, Percent = n.Percent, Position = n.Position, Rate = n.Rate, Chapter = n.Chapter, Since = n.Since, Zero = n.Zero, At = n.Moved, TimeZone = p.TimeZone, Stats = n.Stats };
    }

    public string? ButtonAddress => store.Setup.Open ? pictures.Address : null;

    // ---------------------------------------------------------------- a page about the book

    private static readonly (string Key, string Url)[] Sites =
    [
        ("anilist", "https://anilist.co/manga/{0}"), ("mangadex", "https://mangadex.org/title/{0}"), ("mal", "https://myanimelist.net/manga/{0}"), ("kitsu", ""), ("comicvine", ""), ("metron", ""), ("gcd", ""),
        ("goodreads", "https://www.goodreads.com/work/editions/{0}"), ("hardcover", ""), ("audible", ""), ("openlibrary", ""), ("googlebooks", ""), ("itunes", ""), ("podcastindex", ""), ("fyyd", ""),
        ("isbn", "https://openlibrary.org/isbn/{0}"), ("librarything", "https://www.librarything.com/work/{0}"), ("inventaire", ""), ("musicbrainz", ""), ("wikidata", "https://www.wikidata.org/wiki/{0}"),
    ];
    public string? About(HostBookDetails d)
    {
        foreach (var (key, url) in Sites)
        {
            var id = d.Ids.GetValueOrDefault(key) ?? d.SeriesIds.GetValueOrDefault(key) ?? (key == "isbn" ? d.Book.Isbn : null);
            if (string.IsNullOrWhiteSpace(id)) continue;
            string? known = null;
            try { known = sources.FirstOrDefault(s => s.Key == key)?.UrlFor(id); } catch (Exception ex) { log.LogDebug(ex, "No address for {Key}", key); }
            known ??= url.Length > 0 ? string.Format(System.Globalization.CultureInfo.InvariantCulture, url, Uri.EscapeDataString(id)) : null;
            if (known != null && Uri.TryCreate(known, UriKind.Absolute, out var u) && u.Scheme == "https" && u.AbsoluteUri.Length <= 256) return u.AbsoluteUri;
        }
        return null;
    }

    // ---------------------------------------------------------------- sending

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        reading.PlaceSaved += Saved;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                foreach (var (user, _) in store.Linked)
                {
                    var wire = _wires.GetOrAdd(user, _ => new Wire());
                    if (Interlocked.Exchange(ref wire.Busy, 1) == 1) continue;
                    _ = Task.Run(async () =>
                    {
                        try { await StepAsync(user, wire, ct); }
                        catch (OperationCanceledException) { /* stopping */ }
                        catch (Exception ex) { log.LogWarning(ex, "The Discord card of account {User}", user); wire.NotBefore = DateTime.UtcNow.AddMinutes(1); }
                        finally { Volatile.Write(ref wire.Busy, 0); }
                    }, ct);
                }
                // Several changes in a row (pages turned quickly) make one card.
                if (await _wake.WaitAsync(TimeSpan.FromSeconds(4), ct)) await Task.Delay(1200, ct);
            }
        }
        catch (OperationCanceledException) { /* stopping */ }
        finally { reading.PlaceSaved -= Saved; }
        await FarewellAsync();
    }

    /// <summary>The server stops: nobody is reading here any more.</summary>
    private async Task FarewellAsync()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        await Task.WhenAll(store.Linked.Where(x => x.Person.Link!.Session != null).ToList().Select(async x =>
        {
            await discord.HideAsync(x.Person.Link!.Access, x.Person.Link.Session!, stop.Token);
            store.Change(x.User, p => p with { Link = p.Link == null ? null : p.Link with { Session = null } });
        }));
    }

    private async Task<Link?> FreshAsync(int user, bool force, CancellationToken ct)
    {
        var link = store.Of(user).Link;
        if (link == null || !force && link.ExpiresAt - DateTime.UtcNow > TimeSpan.FromHours(1)) return link;
        var (tokens, state) = await discord.RefreshAsync(store.Setup.App, link.Refresh, ct);
        if (tokens != null)
            return store.Change(user, p => p.Link == null ? p : p with { Link = p.Link with { Access = tokens.Access, Refresh = tokens.Refresh, ExpiresAt = tokens.ExpiresAt } }).Link;
        log.LogInformation("The Discord link of account {User} could not be renewed: {State}", user, state);
        if (state == "gone") store.Change(user, p => p with { Link = null, Lost = true });
        return null;
    }

    private async Task StepAsync(int user, Wire wire, CancellationToken ct)
    {
        var p = store.Of(user);
        if (p.Link == null || store.Setup.App.Length == 0) return;
        _now.TryGetValue(user, out var now);
        if (Why(p, now) != null)
        {
            if (p.Link.Session is { } session)
            {
                if (await FreshAsync(user, false, ct) is { } l) await discord.HideAsync(l.Access, session, ct);
                store.Change(user, x => x with { Link = x.Link == null ? null : x.Link with { Session = null } });
            }
            (wire.Shown, wire.Less) = (null, 0);
            return;
        }
        if (DateTime.UtcNow < wire.NotBefore) return;

        var moment = await MomentAsync(user, p, now!, ct);
        var card = Card.Of(moment, p.Choices, p.Lang, ButtonAddress, About);
        var (big, small) = await pictures.ForAsync(card, moment.Book, ct);
        var json = (wire.Less > 0 ? card with { Buttons = [] } : card).ToJson(store.Setup.App, wire.Less > 1 ? null : big, wire.Less > 1 ? null : small);
        var text = json.ToJsonString();
        // A card goes away after twenty minutes: said again before that.
        if (text == wire.Shown && DateTime.UtcNow - wire.SentAt < TimeSpan.FromMinutes(8)) return;
        if (await FreshAsync(user, false, ct) is not { } link) return;

        var sent = await discord.ShowAsync(link.Access, json, link.Session, ct);
        if (sent.Status == 401)
        {
            if (await FreshAsync(user, true, ct) is not { } again) { (wire.Problem, wire.NotBefore) = ("down", DateTime.UtcNow.AddSeconds(30)); return; }
            link = again;
            sent = await discord.ShowAsync(link.Access, json, link.Session, ct);
        }
        // The card before was forgotten there: a new one.
        if (sent.Status is >= 400 and < 500 and not (401 or 403 or 429) && link.Session != null) sent = await discord.ShowAsync(link.Access, json, null, ct);

        wire.SentAt = DateTime.UtcNow;
        if (sent.Ok)
        {
            (wire.Shown, wire.Problem, wire.NotBefore) = (text, null, DateTime.UtcNow.AddSeconds(12));
            if (sent.Session != store.Of(user).Link?.Session) store.Change(user, x => x with { Link = x.Link == null ? null : x.Link with { Session = sent.Session } });
            return;
        }
        if (sent.Wait is { } wait) { wire.NotBefore = DateTime.UtcNow + wait; if (sent.Status == 0) wire.Problem = "down"; return; }
        if (sent.Status == 400 && wire.Less < 2) { wire.Less++; wire.NotBefore = DateTime.UtcNow.AddSeconds(2); log.LogInformation("Discord refused a card, tried again with less in it: {Problem}", sent.Problem); return; }
        wire.Problem = sent.Status is 401 or 403 ? "app" : sent.Status >= 500 ? "down" : "refused";
        wire.NotBefore = DateTime.UtcNow.AddMinutes(sent.Status >= 500 ? 1 : 10);
        log.LogWarning("Discord did not take the card of account {User}: {Status} {Problem}", user, sent.Status, sent.Problem);
    }

    // ---------------------------------------------------------------- for the page of the plugin

    public (bool Showing, string? Why, string? Problem, int? Item, string? Doing) State(int user)
    {
        var p = store.Of(user);
        _now.TryGetValue(user, out var n);
        var why = Why(p, n);
        return (p.Link?.Session != null && why == null, why, _wires.GetValueOrDefault(user)?.Problem, n?.Book.Book.Id, n?.Doing);
    }

    /// <summary>The real moment when there is one, for the preview.</summary>
    public async Task<Moment?> CurrentAsync(int user, CancellationToken ct) => _now.TryGetValue(user, out var n) && !n.Closed ? await MomentAsync(user, store.Of(user), n, ct) : null;

    /// <summary>Choices changed: the card follows at once.</summary>
    public void Changed(int user) { if (_wires.TryGetValue(user, out var w)) { w.Less = 0; if (w.Problem == null) w.NotBefore = default; } Wake(); }
    public void SetupChanged() { foreach (var w in _wires.Values) (w.Less, w.NotBefore, w.Problem) = (0, default, null); Wake(); }

    // ---------------------------------------------------------------- linking

    public async Task<(DeviceCode? Code, string? Problem)> LinkAsync(int user, CancellationToken ct)
    {
        var app = store.Setup.App;
        if (app.Length == 0) return (null, "noapp");
        Cancel(user);
        var (code, problem) = await discord.StartAsync(app, ct);
        if (code == null) return (null, problem);
        var linking = _linking[user] = new Linking { Code = code, Stop = new CancellationTokenSource(code.ExpiresAt - DateTime.UtcNow + TimeSpan.FromSeconds(5)) };
        _ = Task.Run(() => FollowAsync(user, app, linking));
        return (code, null);
    }

    private async Task FollowAsync(int user, string app, Linking l)
    {
        var every = TimeSpan.FromSeconds(l.Code.Interval);
        try
        {
            while (l.State == "wait")
            {
                await Task.Delay(every, l.Stop.Token);
                var (tokens, state) = await discord.PollAsync(app, l.Code.Code, l.Stop.Token);
                if (state == "slow") { every += TimeSpan.FromSeconds(5); continue; }
                if (tokens == null) { if (state != "wait") l.State = state; continue; }
                var me = await discord.MeAsync(tokens.Access, l.Stop.Token);
                store.Change(user, p => p with { Lost = false, Link = new Link(tokens.Access, tokens.Refresh, tokens.ExpiresAt, me?.Name, me?.Avatar, DateTime.UtcNow) });
                _wires.TryRemove(user, out _);
                l.State = "ok";
                Wake();
            }
        }
        catch (OperationCanceledException) { l.State = "expired"; }
        catch (Exception ex) { log.LogWarning(ex, "Linking a Discord account"); l.State = "down"; }
    }

    public (string State, DeviceCode? Code) LinkState(int user) => store.Of(user).Link != null ? ("ok", null) : _linking.TryGetValue(user, out var l) ? (l.State, l.State == "wait" ? l.Code : null) : ("none", null);
    public void Cancel(int user) { if (_linking.TryRemove(user, out var l)) l.Stop.Cancel(); }

    public async Task UnlinkAsync(int user, CancellationToken ct)
    {
        Cancel(user);
        if (store.Of(user).Link is not { } link) { store.Change(user, p => p with { Lost = false }); return; }
        store.Change(user, p => p with { Link = null, Lost = false });
        _now.TryRemove(user, out _);
        if (link.Session != null) await discord.HideAsync(link.Access, link.Session, ct);
        await discord.RevokeAsync(store.Setup.App, link.Refresh, ct);
    }
}
