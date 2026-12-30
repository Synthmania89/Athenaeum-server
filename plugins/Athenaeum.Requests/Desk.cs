using System.Globalization;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Athenaeum.Plugins;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Athenaeum.Requests;

/// <summary>One way to get a found book in one form.</summary>
public record Offer(string Id, string Service);
/// <summary>A search result as the interface shows it: the same book from two services is one card.</summary>
public record Result(string Key, string Title, string? Author, int? Year, string? Cover, string? Series, string? Source, Dictionary<string, Offer> Offers, Dictionary<string, object> Have)
{
    /// <summary>A whole series: its number of volumes or chapters, when it is known.</summary>
    public int? Parts { get; init; }
}

/// <summary>Everything the plugin does: search, requests, follow-up, scans when a book arrives.</summary>
public class RequestDesk(RequestStore store, LinkStore links, Fetcher fetcher, IPluginSettings settings, ILibraryHost library, INoticeHost news, IHttpClientFactory http, IMemoryCache cache, IServiceProvider services, ILogger<RequestDesk> log)
{
    /// <summary>One line, for the log: a title comes from outside.</summary>
    private static string Line(string? text) => (text ?? "").Replace("\r", " ").Replace("\n", " ");

    private string Get(string key) => settings.Get(RequestsPlugin.PluginId, key)?.Trim() ?? "";
    public ILibraryHost Library => library;
    public RequestStore Store => store;
    public LinkStore Links => links;
    public Fetcher Fetcher => fetcher;
    /// <summary>Set by a webhook or a new request: look at the services now rather than at the next round.</summary>
    public SemaphoreSlim Wake { get; } = new(0, 1);
    public void Nudge() { try { Wake.Release(); } catch (SemaphoreFullException) { } }

    // ------------------------------------------------------------------ settings

    public bool HasShelfarr => Get("shelfarr.url").Length > 0 && Get("shelfarr.key").Length > 0;
    public bool HasReadarr => Get("readarr.url").Length > 0 && Get("readarr.key").Length > 0;
    public bool HasReadarrAudio => Get("readarrAudio.url").Length > 0 && Get("readarrAudio.key").Length > 0;
    public bool NeedsApproval => Get("approve") != "false";
    public bool AdminsOnly => Get("who") == "Administrateurs";
    /// <summary>May this account ask? The administrators of the server can take that right from one of them (server 4.1).</summary>
    public bool MayAsk(int user, bool admin) => admin || !AdminsOnly && library.May(user, "ask");
    public string? Language => Get("language") is { Length: > 0 } l ? l : null;

    public ShelfarrClient Shelfarr() => new(http, Get("shelfarr.url"), Get("shelfarr.key"), Get("shelfarr.user"));
    public ReadarrClient Readarr(string service) => service == "readarrAudio"
        ? new(http, service, Get("readarrAudio.url"), Get("readarrAudio.key"), null, null, null)
        : new(http, "readarr", Get("readarr.url"), Get("readarr.key"), Get("readarr.root"), Get("readarr.quality"), Get("readarr.metadata"));

    /// <summary>Which service looks for each form; null = nobody.</summary>
    public string? ServiceFor(string type)
    {
        var readarr = type == Types.Audiobook && HasReadarrAudio ? "readarrAudio" : HasReadarr && (type == Types.Ebook || !HasReadarrAudio) ? "readarr" : null;
        // Comics and manga: Readarr does not know them, and the applications that do are connected on the page itself.
        if (type is Types.Comic or Types.Manga)
        {
            var able = LinkStore.Known.Where(a => a.Type == type && links.Book.Apps.ContainsKey(a.Id)).Select(a => a.Id).ToList();
            if (type == Types.Comic && HasShelfarr) able.Add("shelfarr");
            return links.Book.Use.GetValueOrDefault(type) is { } chosen && (chosen == "none" || able.Contains(chosen)) ? chosen == "none" ? null : chosen : able.FirstOrDefault();
        }
        return Get(type == Types.Audiobook ? "use.audiobook" : "use.ebook") switch
        {
            "Shelfarr" => HasShelfarr ? "shelfarr" : null,
            "Readarr" => readarr,
            "Aucun" => null,
            _ => HasShelfarr ? "shelfarr" : readarr,
        };
    }

    /// <summary>The books that belong to everybody come on top of the service of their kind.</summary>
    public string[] TypesOffered => Types.All.Where(t => ServiceFor(t) != null || (links.Book.Free && t is (Types.Ebook or Types.Audiobook))).ToArray();
    private bool Serves(string service, string type) => ServiceFor(type) == service || service == "free" && links.Book.Free;
    private SeriesClient? Series(string service) => links.Client(service, http);
    private SeriesClient SeriesOr(string service) => Series(service) ?? throw new ServiceException("Cette application n'est plus reliée.");

    // ------------------------------------------------------------------ search

    public async Task<List<Result>> SearchAsync(string q, int userId, bool admin, CancellationToken ct)
    {
        var by = Types.All.Select(t => (Type: t, Service: ServiceFor(t))).Where(x => x.Service != null).GroupBy(x => x.Service!, x => x.Type).ToList();
        var free = links.Book.Free ? fetcher.SearchFreeAsync(q, [Types.Ebook, Types.Audiobook], ct) : Task.FromResult(new List<Found>());
        var asked = await Task.WhenAll(by.Select(async g =>
        {
            var types = g.ToArray();
            try
            {
                var found = g.Key == "shelfarr" ? await Shelfarr().SearchAsync(q, ct) : Series(g.Key) is { } app ? await app.SearchAsync(q, ct) : await Readarr(g.Key).SearchAsync(q, types, ct);
                return (Found: found.Select(f => f with { Types = f.Types.Intersect(types).ToArray() }).Where(f => f.Types.Length > 0).ToList(), Error: (ServiceException?)null);
            }
            catch (Exception e) when (e is ServiceException or InvalidOperationException or FormatException) { log.LogWarning("Search in {Service}: {Message} {Detail}", g.Key, e.Message, (e as ServiceException)?.Detail); return (Found: new List<Found>(), Error: e as ServiceException ?? new ServiceException("Cette application a répondu autre chose que prévu.", e.Message)); }
        }));
        // One service down does not hide what the other found; both down is an error.
        var given = await free;
        if (asked.Length > 0 && given.Count == 0 && asked.All(a => a.Error != null)) throw asked[0].Error!;

        var results = new List<Result>();
        // What can be had at once and for nothing comes first.
        foreach (var f in Interleave(asked.Select(a => a.Found).Prepend(given).ToList()))
        {
            // Two series of comics often share a name: the year, or the source, tells them apart.
            var whole = f.Types.Any(t => t is Types.Comic or Types.Manga) && f.Service != "shelfarr";
            var key = whole ? $"{f.Service}|{f.Work}" : $"{Fold(f.Title)}|{Surname(f.Author)}";
            var there = results.FirstOrDefault(r => r.Key == key);
            if (there == null) results.Add(there = new Result(key, f.Title, f.Author, f.Year, f.Cover, f.Series, f.Source, [], []) { Parts = f.Parts });
            else if (there.Cover == null && f.Cover != null) results[results.IndexOf(there)] = there = there with { Cover = f.Cover };
            foreach (var t in f.Types)
            {
                if (there.Offers.ContainsKey(t)) continue;
                // Same search, same id: asking twice does not fill the memory.
                var id = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{f.Service}|{f.Work}")))[..16];
                cache.Set("requests:" + id, f, TimeSpan.FromHours(3));
                there.Offers[t] = new Offer(id, f.Service);
            }
        }
        var open = store.All().Where(r => Steps.Open(r.Status)).ToList();
        var mine = library.AllowedLibraries(userId);
        foreach (var r in results.Take(40))
            foreach (var t in r.Offers.Keys)
            {
                if (t is Types.Comic or Types.Manga && await SeriesAsync(r.Title, ct) is { Adult: false } series && mine.Contains(series.LibraryId)) { r.Have[t] = new { seriesId = series.SeriesId }; continue; }
                if (await library.FindBookAsync(r.Title, r.Author, Types.Kind(t), userId, ct) is { } have) r.Have[t] = new { itemId = have.Id };
                else if (open.FirstOrDefault(x => x.Type == t && Same(x, r.Title, r.Author)) is { } asking) r.Have[t] = new { status = asking.Status, by = admin ? asking.UserName : null };
            }
        return results.Take(40).ToList();
    }

    /// <summary>A series of comics or manga by its name, wherever it is. The list is kept for three minutes.</summary>
    private async Task<HostBook?> SeriesAsync(string title, CancellationToken ct)
    {
        if (!cache.TryGetValue<Dictionary<string, HostBook>>("requests:series", out var names) || names == null)
        {
            names = [];
            foreach (var l in library.Libraries().Where(l => l.Kind is MediaKind.Comic or MediaKind.Manga))
                for (int skip = 0, total = 1; skip < total; skip += 500)
                {
                    var page = await library.BooksAsync(l.Id, skip, 500, ct);
                    total = page.Total;
                    foreach (var b in page.Books) names.TryAdd(Fold(b.SeriesName), b);
                }
            cache.Set("requests:series", names, TimeSpan.FromMinutes(3));
        }
        return names.GetValueOrDefault(Fold(title));
    }

    private static IEnumerable<Found> Interleave(List<List<Found>> lists)
    {
        for (var i = 0; lists.Any(l => i < l.Count); i++)
            foreach (var l in lists) if (i < l.Count) yield return l[i];
    }

    private static string Fold(string? s)
    {
        var sb = new StringBuilder();
        foreach (var ch in (s ?? "").Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : ' ');
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
    private static string Surname(string? author) => Fold((author ?? "").Split(',', '&', ';')[0]).Split(' ').LastOrDefault() ?? "";
    private static bool Same(BookRequest r, string title, string? author) => Fold(r.Title) == Fold(title) && (r.Author == null || author == null || Surname(r.Author) == Surname(author));

    // ------------------------------------------------------------------ requests

    public async Task<BookRequest> CreateAsync(string offer, string type, int userId, string userName, bool admin, CancellationToken ct)
    {
        if (AdminsOnly && !admin) throw new ServiceException("Les demandes sont réservées aux administrateurs.");
        if (!MayAsk(userId, admin)) throw new ServiceException("Votre compte ne peut pas faire de demandes.");
        if (!cache.TryGetValue<Found>("requests:" + offer, out var f) || f == null) throw new ServiceException("Cette recherche a expiré : cherchez le livre à nouveau.");
        if (!f.Types.Contains(type) || !Serves(f.Service, type)) throw new ServiceException("Cette recherche a expiré : cherchez le livre à nouveau.");
        if (type is not (Types.Comic or Types.Manga) && await library.FindBookAsync(f.Title, f.Author, Types.Kind(type), userId, ct) != null) throw new ServiceException("Ce livre est déjà dans la bibliothèque.");
        var (r, added) = store.Add(new BookRequest
        {
            Id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6)), UserId = userId, UserName = userName, Type = type, Title = f.Title, Author = f.Author, Year = f.Year,
            Cover = f.Cover, Service = f.Service, Work = f.Work, Language = f.Service == "shelfarr" ? Language : null, Payload = f.Payload,
        }, x => x.Type == type && (x.Work == f.Work && x.Service == f.Service || f.Parts == null && x.Type != Types.Manga && Same(x, f.Title, f.Author)));
        if (!added) throw new ServiceException("Ce livre est déjà demandé.", admin ? r.UserName : null);   // who reads what is not for everyone
        if (NeedsApproval && !admin) { news.Say(new HostNotice("asked", r.Title) { Detail = userName, Path = "/p/requests/list" }); return r; }
        try { return await SendAsync(r, ct); }
        catch
        {
            // Nothing was asked for: the person sees why and can try again.
            store.Remove(r.Id);
            throw;
        }
    }

    /// <summary>Hands a request to its service (at once for administrators, after approval for the others).</summary>
    public async Task<BookRequest> SendAsync(BookRequest r, CancellationToken ct)
    {
        if (r.Service == "free")
        {
            var on = store.Update(r.Id, x => x with { Status = Steps.Downloading, Detail = null })!;
            fetcher.Nudge();
            return on;
        }
        if (LinkStore.Known.Any(a => a.Id == r.Service))
        {
            var (key, first) = await SeriesOr(r.Service).AddAsync(r, ct);
            log.LogInformation("{Title} ({Type}) asked by {User} sent to {Service}", Line(r.Title), Line(r.Type), Line(r.UserName), Line(r.Service));
            var sent = store.Update(r.Id, x => x with { RemoteKey = key, Status = first.Status, Detail = first.Detail })!;
            if (sent.Status == Steps.Arrived) Arrive(sent);
            Nudge();
            return sent;
        }
        var (id, progress) = r.Service == "shelfarr" ? await Shelfarr().CreateAsync(r, ct) : await Readarr(r.Service).CreateAsync(r, ct);
        log.LogInformation("{Title} ({Type}) asked by {User} sent to {Service}", Line(r.Title), Line(r.Type), Line(r.UserName), Line(r.Service));
        var after = store.Update(r.Id, x => x with { RemoteId = id, Status = progress.Status, Detail = progress.Detail })!;
        if (after.Status == Steps.Arrived) Arrive(after);
        Nudge();
        return after;
    }

    public async Task<BookRequest> RetryAsync(BookRequest r, CancellationToken ct)
    {
        if (r.RemoteKey is { } key)
            try { await SeriesOr(r.Service).AgainAsync(key, ct); return store.Update(r.Id, x => x with { Status = Steps.Searching, Detail = null })!; }
            catch (NotFoundException) { return await SendAsync(r with { RemoteKey = null }, ct); }
        if (r.RemoteId is not { } id) return await SendAsync(r, ct);
        try
        {
            if (r.Service == "shelfarr") { var p = await Shelfarr().RetryAsync(id, ct); return store.Update(r.Id, x => x with { Status = p.Status, Detail = p.Detail })!; }
            await Readarr(r.Service).SearchNow(id, ct);
            return store.Update(r.Id, x => x with { Status = Steps.Searching, Detail = null })!;
        }
        catch (NotFoundException) { return await SendAsync(r with { RemoteId = null }, ct); }
    }

    public async Task CancelAsync(BookRequest r, CancellationToken ct)
    {
        if (r.RemoteKey is { } key && Steps.Followed(r.Status) && Series(r.Service) is { } app)
        {
            try { await app.StopAsync(key, ct); } catch (NotFoundException) { }
        }
        if (r.RemoteId is { } id && Steps.Followed(r.Status))
        {
            try { if (r.Service == "shelfarr") await Shelfarr().CancelAsync(id, ct); else await Readarr(r.Service).CancelAsync(id, ct); }
            catch (NotFoundException) { }
        }
        store.Update(r.Id, x => x with { Status = Steps.Cancelled, Detail = null });
    }

    // ------------------------------------------------------------------ follow-up

    /// <summary>Asks the services where the open requests stand, then looks for the ones that arrived in the libraries.</summary>
    public async Task RefreshAsync(CancellationToken ct)
    {
        foreach (var g in store.All().Where(r => Steps.Followed(r.Status)).GroupBy(r => r.Service).ToList())
        {
            try
            {
                if (g.Key == "free") continue;
                if (LinkStore.Known.Any(a => a.Id == g.Key)) { if (Series(g.Key) is { } app) await FollowSeries(app, g.ToList(), ct); }
                else if (g.Key == "shelfarr") { if (HasShelfarr) await FollowShelfarr(g.ToList(), ct); }
                else if (g.Key == "readarrAudio" ? HasReadarrAudio : HasReadarr) await FollowReadarr(g.Key, g.ToList(), ct);
            }
            catch (Exception e) when (e is ServiceException or InvalidOperationException or FormatException) { log.LogWarning("Requests in {Service}: {Message} {Detail}", g.Key, e.Message, (e as ServiceException)?.Detail); }
        }
        foreach (var r in store.All().Where(r => r is { Status: Steps.Arrived, ItemId: null } && r.ArrivedAt > DateTime.UtcNow.AddDays(-2)).ToList()) await Locate(r, ct);
    }

    private async Task FollowShelfarr(List<BookRequest> mine, CancellationToken ct)
    {
        var api = Shelfarr();
        var latest = await api.LatestAsync(ct);
        foreach (var r in mine)
        {
            if (r.RemoteId is { } id)
            {
                var there = latest.FirstOrDefault(x => x.Id == id);
                try { Move(r, there.Progress ?? await api.GetAsync(id, ct)); }
                catch (NotFoundException) { Move(r, new Progress(Steps.Failed, "deleted")); }
            }
            // Accepted "in a moment" by Shelfarr: find the request it made since.
            else if (latest.FirstOrDefault(x => x.Work == r.Work && x.Type == r.Type) is { Progress: not null } made)
            {
                store.Update(r.Id, x => x with { RemoteId = made.Id });
                Move(r, made.Progress);
            }
        }
    }

    private async Task FollowReadarr(string service, List<BookRequest> mine, CancellationToken ct)
    {
        var api = Readarr(service);
        var queue = await api.QueueAsync(ct);
        foreach (var r in mine.Where(r => r.RemoteId != null))
        {
            try { Move(r, await api.GetAsync(r.RemoteId!.Value, queue, ct)); }
            catch (NotFoundException) { Move(r, new Progress(Steps.Failed, "deleted")); }
        }
    }

    private async Task FollowSeries(SeriesClient app, List<BookRequest> mine, CancellationToken ct)
    {
        foreach (var r in mine.Where(r => r.RemoteKey != null))
        {
            try { Move(r, await app.FollowAsync(r.RemoteKey!, ct)); }
            catch (NotFoundException) { Move(r, new Progress(Steps.Failed, "deleted")); }
        }
    }

    /// <summary>A book that the plugin fetches itself.</summary>
    public async Task FetchAsync(BookRequest r, CancellationToken ct)
    {
        try { await fetcher.FetchAsync(r, ct); Move(r with { Status = Steps.Downloading }, new Progress(Steps.Arrived)); }
        catch (ServiceException e) { log.LogWarning("{Title}: {Message} {Detail}", Line(r.Title), e.Message, Line(e.Detail)); Move(r, new Progress(Steps.Failed, e.Message)); }
    }

    /// <summary>A book picked in a catalogue by an administrator.</summary>
    public BookRequest Take(FeedEntry e, Fetcher.Errand errand, HostLibrary into, int userId, string userName)
    {
        var type = into.Kind switch { MediaKind.Comic => Types.Comic, MediaKind.Manga => Types.Manga, MediaKind.Audiobook => Types.Audiobook, _ => Types.Ebook };
        var (r, added) = store.Add(new BookRequest
        {
            Id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6)), UserId = userId, UserName = userName, Type = type, Title = e.Title, Author = e.Author, Cover = e.Cover?.StartsWith("https:") == true ? e.Cover : null,
            Service = "free", Work = e.Key, Status = Steps.Downloading, Into = into.Id, Payload = System.Text.Json.JsonSerializer.SerializeToElement(errand),
        }, x => x.Service == "free" && x.Work == e.Key);
        if (added) fetcher.Nudge();
        return r;
    }

    private void Move(BookRequest r, Progress p)
    {
        if (r.Status == p.Status && r.Detail == p.Detail) return;
        var after = store.Update(r.Id, x => Steps.Followed(x.Status) ? x with { Status = p.Status, Detail = p.Detail } : x);
        if (after?.Status == Steps.Arrived && r.Status != Steps.Arrived) Arrive(after);
    }

    private void Arrive(BookRequest r)
    {
        log.LogInformation("{Title} ({Type}) arrived for {User}", Line(r.Title), Line(r.Type), Line(r.UserName));
        store.Update(r.Id, x => x with { ArrivedAt = DateTime.UtcNow, Seen = false, Payload = null });
        news.Say(new HostNotice("arrived", r.Title) { UserId = r.UserId, Path = "/p/requests/list" });
        // What the plugin put there itself has its scan already.
        if (r.Service != "free") ScanFor(r.Type);
    }

    private async Task Locate(BookRequest r, CancellationToken ct)
    {
        var book = r.Type is Types.Comic or Types.Manga ? await SeriesAsync(r.Title, ct) : null;
        if ((book ?? await library.FindBookAsync(r.Title, r.Author, Types.Kind(r.Type), null, ct)) is { } found)
            store.Update(r.Id, x => x with { ItemId = found.Id, LibraryId = found.LibraryId });
    }

    // ------------------------------------------------------------------ scans

    public void ScanFor(string? type)
    {
        var kinds = type == null ? null : type is Types.Comic or Types.Manga ? new[] { MediaKind.Comic, MediaKind.Manga } : [Types.Kind(type)];
        foreach (var l in library.Libraries().Where(l => l.Kind != MediaKind.Podcast && (kinds == null || kinds.Contains(l.Kind)))) library.Scan(l.Id);
    }

    /// <summary>The library that holds this path, as Shelfarr or Readarr writes it; every library of books when none does.</summary>
    public void ScanPaths(IEnumerable<string> paths)
    {
        var all = library.Libraries();
        var ids = new HashSet<int>();
        foreach (var path in paths.Select(FromTheirs))
            foreach (var l in all) if (l.Folders.Any(f => Inside(path, f))) ids.Add(l.Id);
        if (ids.Count == 0) { ScanFor(null); return; }
        foreach (var id in ids) library.Scan(id);
    }

    private static string Slash(string p) => p.Replace('\\', '/').TrimEnd('/');
    private static bool Inside(string path, string folder) => (Slash(path) + "/").StartsWith(Slash(folder) + "/", StringComparison.OrdinalIgnoreCase);

    /// <summary>"their folder = folder here", one per line, for services in Docker or on another machine.</summary>
    private List<(string Theirs, string Ours)> PathMap => Get("paths.map").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(l => l.Split('=', 2, StringSplitOptions.TrimEntries)).Where(p => p.Length == 2 && p[0].Length > 0 && p[1].Length > 0).Select(p => (p[0], p[1]))
        .OrderByDescending(p => p.Item1.Length).ToList();

    private string FromTheirs(string path)
    {
        foreach (var (theirs, ours) in PathMap) if (Inside(path, theirs)) return Slash(ours) + Slash(path)[Slash(theirs).Length..];
        return path;
    }

    public string ToTheirs(string path)
    {
        foreach (var (theirs, ours) in PathMap.OrderByDescending(p => p.Ours.Length)) if (Inside(path, ours)) return Slash(theirs) + Slash(path)[Slash(ours).Length..];
        return path;
    }

    // ------------------------------------------------------------------ this server's address

    /// <summary>What Shelfarr and Readarr can reach: the setting, else this machine on the local network.</summary>
    public string Address
    {
        get
        {
            if (Get("address") is { Length: > 0 } set) return set.TrimEnd('/');
            var port = 8100;
            var bound = services.GetService<IServer>()?.Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault(a => a.StartsWith("http:"));
            if (bound != null && int.TryParse(bound.TrimEnd('/').Split(':').Last(), out var p)) port = p;
            var ip = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .Select(n => n.GetIPProperties()).OrderByDescending(n => n.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(System.Net.IPAddress.Any)))
                .SelectMany(n => n.UnicastAddresses).FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "127.0.0.1";
            return $"http://{ip}:{port}";
        }
    }
}

/// <summary>Looks at the open requests every 45 seconds, or at once after a webhook; sleeps when there are none.</summary>
public class RequestWorker(RequestDesk desk, ILogger<RequestWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(12), ct);
        while (!ct.IsCancellationRequested)
        {
            try { await desk.RefreshAsync(ct); }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "Follow-up of requests failed"); }
            var woken = await desk.Wake.WaitAsync(TimeSpan.FromSeconds(45), ct);
            // Webhooks come in bursts, and the service saves its own state just after calling.
            if (woken) await Task.Delay(TimeSpan.FromSeconds(3), ct);
        }
    }
}
