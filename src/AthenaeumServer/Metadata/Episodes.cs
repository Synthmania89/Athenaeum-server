using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;
using AthenaeumServer.Data;
using AthenaeumServer.Podcasts;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Metadata;

/// <summary>
/// Episodes of podcasts: each has its own title, notes, date, picture and guests. The feed of the show has them; what it no longer lists is asked to
/// the directories, episode by episode.
/// </summary>
public partial class MetadataService
{
    /// <summary>Surer than this, an episode is taken without asking.</summary>
    private const double SureEpisode = .72;
    /// <summary>The directories count what is asked of them: the rest of a big show comes with the next pass.</summary>
    private const int AskedPerPass = 40;

    /// <summary>Episodes that were shown in "Identify", to have them again when one is chosen.</summary>
    private readonly ConcurrentDictionary<string, (DateTime At, EpisodeResult Episode)> _shown = new();

    /// <summary>Reads the feed of a show in the background, for the episodes that are here.</summary>
    public void CompleteEpisodes(int seriesId, RefreshMode mode = RefreshMode.Missing) => Later(seriesId, async ct =>
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.Series.Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == seriesId, ct) is { Library: not null } s) { UseLanguageOf(s.Library); await RefreshEpisodes(db, s, mode, false, ct); }
    });

    /// <summary>The address of the feed: known, or given by Apple for the show that was identified there.</summary>
    private async Task<string?> FeedOfAsync(Series s, CancellationToken ct)
    {
        var ids = ParseIds(s.ProviderIds);
        if (ids.GetValueOrDefault("rss") is { } feed) return feed;
        foreach (var key in new[] { "itunes", "podcastindex", "fyyd", "taddy" })
            if (ids.GetValueOrDefault(key) is { } id && providers.FirstOrDefault(p => p.Key == key && p.IsConfigured && Allowed(p)) is { } p && await SafeGet(p, id, ct) is { } r && r.OtherIds.GetValueOrDefault("rss") is { } found)
            {
                ids["rss"] = found; s.ProviderIds = JsonSerializer.Serialize(ids);
                return found;
            }
        return null;
    }

    /// <summary>What a file may be called: its title, unless that is the name of the show, and its name on the disk.</summary>
    private static List<string> NamesOf(Item i, Series s, bool file = false) => new[] { file || (i.Title != null && EpisodeText.Cut(i.Title, NameParser.SplitDate(Path.GetFileNameWithoutExtension(i.FileName)).Name, s.Name)) ? null : i.Title, NameParser.SplitDate(Path.GetFileNameWithoutExtension(i.FileName)).Name, Path.GetFileNameWithoutExtension(i.FileName) }
        .OfType<string>().Where(n => n.Length > 0 && NameParser.Normalize(n) != NameParser.Normalize(s.Name)).Distinct().ToList();

    private async Task<int> RefreshEpisodes(AppDb db, Series s, RefreshMode mode, bool images, CancellationToken ct, int? only = null)
    {
        var items = await db.Items.Where(x => x.SeriesId == s.Id && (only == null || x.Id == only)).OrderByDescending(x => x.PublishedAt).ToListAsync(ct);
        if (items.Count == 0) return 0;
        var feed = await FeedOfAsync(s, ct);
        var show = feed == null ? null : await rss.ShowAsync(feed, ct);
        var hosts = show?.Hosts ?? Names.Split(s.Authors, false);
        var guests = EpisodeText.GuestsOf(s.Name, hosts, show?.Episodes.Select(e => (e.Title, e.Summary)) ?? []);
        // The picture most of the files carry is that of the show: it gives way to that of the episode.
        var common = (await db.Items.Where(x => x.SeriesId == s.Id && x.CoverBlurhash != null).GroupBy(x => x.CoverBlurhash).Where(g => g.Count() > 1).Select(g => g.Key!).ToListAsync(ct)).Append(s.CoverBlurhash ?? "").ToHashSet();

        var found = new Dictionary<int, EpisodeResult>(); var mistaken = new HashSet<int>();
        if (show != null)
        {
            var byGuid = show.Episodes.Where(e => e.Guid != null).GroupBy(e => e.Guid!).ToDictionary(g => g.Key, g => g.First());
            var taken = new HashSet<FeedEpisode>();
            foreach (var i in items)
            {
                if (ParseIds(i.ProviderIds).GetValueOrDefault("guid") is not { } guid || !byGuid.TryGetValue(guid, out var known)) continue;
                // Until 2.2 a name in common was enough: "1666 Duncan Trussell" could have the page of another of his visits. The name of the file decides.
                if (i.Sources is "{}" or "" && EpisodeText.Read(known.Title, s.Name) is var p && NamesOf(i, s, true).All(n => EpisodeText.Score(EpisodeText.Read(n, s.Name), p, i.PublishedAt, known.PublishedAt, i.Duration, known.Duration) < .3)) { mistaken.Add(i.Id); continue; }
                if (taken.Add(known)) found[i.Id] = RssPodcastProvider.Of(known, show, feed!);
            }
            var parts = show.Episodes.Select(e => (E: e, P: EpisodeText.Read(e.Title, s.Name))).ToList();
            // The surest pairs first: an episode has one file.
            var pairs = new List<(double Score, Item Item, FeedEpisode Episode)>();
            foreach (var i in items.Where(i => !found.ContainsKey(i.Id)))
            {
                ct.ThrowIfCancellationRequested();
                var names = NamesOf(i, s, mistaken.Contains(i.Id)).Select(n => EpisodeText.Read(n, s.Name)).ToList();
                pairs.AddRange(parts.Select(p => (Score: names.Select(n => EpisodeText.Score(n, p.P, i.PublishedAt, p.E.PublishedAt, i.Duration, p.E.Duration)).DefaultIfEmpty(0).Max(), i, p.E)).Where(x => x.Score >= SureEpisode).OrderByDescending(x => x.Score).Take(3));
            }
            foreach (var (_, i, e) in pairs.OrderByDescending(x => x.Score).ThenBy(x => Math.Abs(((x.Item.PublishedAt ?? default) - (x.Episode.PublishedAt ?? default)).TotalHours)))
                if (!found.ContainsKey(i.Id) && taken.Add(e)) found[i.Id] = RssPodcastProvider.Of(e, show, feed!);
        }

        int done = 0, asked = 0;
        foreach (var i in items)
        {
            ct.ThrowIfCancellationRequested();
            if (!found.TryGetValue(i.Id, out var e) && (only != null || asked < AskedPerPass) && ParseIds(i.ProviderIds).GetValueOrDefault("guid") == null)
            {
                asked++;
                e = await AskEpisodeAsync(i, s, feed, ct);
            }
            // The feed could not be read this time: again with the next pass, and not in a week.
            i.MetadataCheckedAt = e == null && feed != null && show == null ? DateTime.UtcNow.AddDays(-400) : DateTime.UtcNow;
            if (e != null)
            {
                await ApplyEpisodeAsync(db, i, s, e, mode == RefreshMode.Missing && ParseIds(i.ProviderIds).ContainsKey("guid") && !mistaken.Contains(i.Id), images, common, guests, ct);
                done++;
            }
            // One by one when there are pictures to download, so that the page fills up.
            if (done % 10 == 0 || only != null) { await SaveAroundAsync(db, ct); if (done > 0 && done % 50 == 0) Changed?.Invoke(s.Id); }
        }
        await SaveAroundAsync(db, ct);
        await SortEpisodesAsync(db, s.Id, ct);
        log.LogInformation("Podcast {Show}: {Done} of {All} episodes known", s.Name, done, items.Count);
        return done;
    }

    /// <summary>One episode the feed does not have, at the directories.</summary>
    private async Task<EpisodeResult?> AskEpisodeAsync(Item i, Series s, string? feed, CancellationToken ct)
    {
        foreach (var name in NamesOf(i, s).Take(2))
        {
            var file = EpisodeText.Read(name, s.Name);
            var best = (await FindEpisodesAsync(Query(i, s, feed, name), ct)).Where(e => SameShow(e, s, feed))
                .Select(e => (E: e, Score: EpisodeText.Score(file, EpisodeText.Read(e.Title, s.Name), i.PublishedAt, e.PublishedAt, i.Duration, e.Duration))).OrderByDescending(x => x.Score).FirstOrDefault();
            if (best.E != null && best.Score >= SureEpisode) return best.E;
        }
        return null;
    }

    private static EpisodeQuery Query(Item i, Series s, string? feed, string title) => new(s.Name, EpisodeText.Bare(title, s.Name)) { Feed = feed, ShowIds = ParseIds(s.ProviderIds), PublishedAt = i.PublishedAt, Duration = i.Duration };
    private static bool SameShow(EpisodeResult e, Series s, string? feed) => (feed != null && e.Feed == feed) || (e.Show != null && ProviderBase.TitleScore(e.Show, s.Name) >= .85);

    /// <summary>Every source that knows episodes, together.</summary>
    private async Task<List<EpisodeResult>> FindEpisodesAsync(EpisodeQuery q, CancellationToken ct, string? provider = null)
    {
        var all = await Task.WhenAll(providers.Where(p => p.IsConfigured && Allowed(p) && (provider == null || p.Key == provider)).OfType<IEpisodeProvider>().Select(async p =>
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(25));
            try { return await p.FindEpisodesAsync(q, limit.Token); }
            catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogDebug(ex, "Episodes at {Provider}", ((IMetadataProvider)p).Key); return []; }
        }));
        return all.SelectMany(x => x).ToList();
    }

    private async Task ApplyEpisodeAsync(AppDb db, Item i, Series s, EpisodeResult e, bool fill, bool images, HashSet<string> common, Func<string, string?, List<string>> guests, CancellationToken ct)
    {
        var locked = Locks(i.LockedFields);
        var origins = new Origins(i.Sources, e.Provider);
        // What "Identify" used to copy from the show is not the text of an episode.
        if (!locked.Contains("summary") && i.Summary != null && i.Summary == s.Summary) i.Summary = null;
        if (!locked.Contains("title") && i.Title == s.Name) i.Title = null;
        bool Can(string f, object? cur) { if (locked.Contains(f) || (fill && !Empty(cur))) return false; origins.From(f); return true; }

        if (Can("title", i.Title)) i.Title = e.Title;
        if (e.Summary != null && Can("summary", i.Summary)) i.Summary = e.Summary;
        if (e.PublishedAt != null) (i.PublishedAt, i.Year) = (e.PublishedAt, e.PublishedAt.Value.Year);
        var invited = e.Guests.Count > 0 ? e.Guests.ToList() : guests(e.Title, e.Summary);
        if (invited.Count > 0 && Can("guests", i.Guests)) i.Guests = Join(invited);
        // Said for this episode, and not only what is said of the show.
        if (e.Hosts.Count > 0 && !Names.Split(s.Authors, false).Select(Names.KeyOf).ToHashSet().SetEquals(e.Hosts.Select(Names.KeyOf)) && Can("authors", i.Authors)) i.Authors = Join(e.Hosts);
        if (e.Image != null && !locked.Contains("cover") && (images || i.CoverKey == null || (!i.CoverLocked && !fill) || common.Contains(i.CoverBlurhash ?? "")))
            if (await DownloadAsync(Smaller(e.Image), $"episode:{e.Guid ?? e.ExternalId}", null, ct) is { } t && !common.Contains(t.Blurhash ?? "-"))
            {
                await CreditAsync(db, t.Key, e.Provider, new RemoteImage(e.Image) { Page = e.Url }, ct);
                (i.CoverKey, i.CoverBlurhash, i.CoverAspect, i.CoverLocked) = (t.Key, t.Blurhash, t.Aspect, true);
            }
        var ids = ParseIds(i.ProviderIds);
        // Numbers of the show, from when "Identify" knew nothing smaller.
        foreach (var k in new[] { "rss", "itunes", "podcastindex", "fyyd", "taddy", "listennotes", "podchaser" }) ids.Remove(k);
        if (e.Guid != null) ids["guid"] = e.Guid;
        if (e.Url != null) ids["episode"] = e.Url;
        i.ProviderIds = JsonSerializer.Serialize(ids);
        i.Sources = origins.ToString();
        i.SearchText = NameParser.Normalize($"{i.Title} {i.FileName} {i.Authors} {i.Guests}");
        i.MetadataFetchedAt = DateTime.UtcNow;
    }

    /// <summary>Some feeds give the address of a server that makes the picture of the size it is asked for: three thousand pixels is a lot for a cover.</summary>
    private static string Smaller(string url, int size = 1200) => Regex.Replace(url, @"(?<=[?&]max-[wh]=)\d{4,}", size.ToString());

    /// <summary>Newest first, as in the scanner: the dates may have changed.</summary>
    private static async Task SortEpisodesAsync(AppDb db, int series, CancellationToken ct)
    {
        var n = 0;
        foreach (var i in (await db.Items.Where(i => i.SeriesId == series).ToListAsync(ct)).OrderByDescending(i => i.PublishedAt).ThenBy(i => i.FileName, NaturalComparer.Instance)) i.SortKey = n++;
        await db.SaveChangesAsync(ct);
    }

    // ------------------------------------------------------------------ by hand

    private async Task<List<MetadataCandidate>> IdentifyEpisodeAsync(Item i, IdentifyInput input, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var s = i.Series!;
        var before = s.ProviderIds;
        var feed = await FeedOfAsync(s, ct);
        if (s.ProviderIds != before) await db.Series.Where(x => x.Id == s.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.ProviderIds, s.ProviderIds), ct);
        var name = !string.IsNullOrWhiteSpace(input.Name) && NameParser.Normalize(input.Name) != NameParser.Normalize(s.Name) ? input.Name.Trim() : NamesOf(i, s).FirstOrDefault() ?? s.Name;
        var file = EpisodeText.Read(name, s.Name);
        var q = Query(i, s, feed, name);
        if (input.Year != null) q = q with { PublishedAt = null };
        var all = await FindEpisodesAsync(q, ct, input.Provider);
        foreach (var old in _shown.Where(x => x.Value.At < DateTime.UtcNow.AddMinutes(-30)).Select(x => x.Key).ToList()) _shown.TryRemove(old, out _);
        var guests = EpisodeText.GuestsOf(s.Name, Names.Split(s.Authors, false), all.Where(e => SameShow(e, s, feed)).Select(e => (e.Title, e.Summary)));
        var list = new List<MetadataCandidate>();
        // The same episode at two sources: once, with a picture when one of them has it.
        foreach (var g in all.OrderBy(e => e.Provider switch { "rss" => 0, "podcastindex" => 1, _ => 2 }).GroupBy(e => e.Guid is { Length: > 5 } id ? id : $"{e.Provider}:{e.ExternalId}"))
        {
            var e = g.First() with { Image = g.Select(x => x.Image).FirstOrDefault(x => x != null), Url = g.Select(x => x.Url).FirstOrDefault(x => x != null), Summary = g.Select(x => x.Summary).OfType<string>().OrderByDescending(x => x.Length).FirstOrDefault() };
            _shown[$"{e.Provider}:{e.ExternalId}"] = (DateTime.UtcNow, e);
            var mine = SameShow(e, s, feed);
            var score = Math.Round(Math.Clamp(EpisodeText.Score(file, EpisodeText.Read(e.Title, s.Name), input.Year == null ? i.PublishedAt : null, e.PublishedAt, i.Duration, e.Duration) * (mine ? 1 : .7) + (input.Year != null && e.PublishedAt?.Year == input.Year ? .05 : 0), 0, 1), 3);
            var who = e.Guests.Count > 0 ? e.Guests.ToList() : mine ? guests(e.Title, e.Summary) : [];
            list.Add(new MetadataCandidate(e.Provider, e.ExternalId, e.Title, e.PublishedAt?.Year, mine ? Join(who) ?? e.Show : e.Show, e.Image == null ? null : Regex.Replace(Smaller(e.Image, 300), @"\d{3,4}x\d{3,4}bb(?=\.)", "300x300bb"), e.Summary is { Length: > 400 } t ? t[..400] + "…" : e.Summary, e.Url, score));
        }
        list = list.Where(c => c.Score > .1).OrderByDescending(c => c.Score).Take(40).ToList();
        // Nothing alike: the last episodes of the show, to choose from.
        if (list.Count == 0 && feed != null && (input.Provider is null or "rss") && await rss.ShowAsync(feed, ct) is { } show)
            foreach (var e in show.Episodes.OrderByDescending(e => i.PublishedAt == null || input.Year != null ? 0 : -Math.Abs(((e.PublishedAt ?? default) - i.PublishedAt.Value).TotalDays)).ThenByDescending(e => e.PublishedAt).Take(24).Select(e => RssPodcastProvider.Of(e, show, feed)))
            {
                _shown[$"{e.Provider}:{e.ExternalId}"] = (DateTime.UtcNow, e);
                list.Add(new MetadataCandidate(e.Provider, e.ExternalId, e.Title, e.PublishedAt?.Year, Join(e.Guests) ?? show.Title, e.Image == null ? null : Smaller(e.Image, 300), e.Summary is { Length: > 400 } t ? t[..400] + "…" : e.Summary, e.Url, 0));
            }
        return list;
    }

    private async Task<bool> ChooseEpisodeAsync(AppDb db, Item i, string provider, string externalId, CancellationToken ct)
    {
        var s = i.Series!;
        var feed = await FeedOfAsync(s, ct);
        var e = _shown.TryGetValue($"{provider}:{externalId}", out var shown) ? shown.Episode : null;
        // The server was started again since the list was shown.
        if (e == null && provider == "rss" && feed != null && await rss.ShowAsync(feed, ct) is { } again && again.Episodes.FirstOrDefault(x => (x.Guid ?? x.AudioUrl ?? x.Title) == externalId) is { } same) e = RssPodcastProvider.Of(same, again, feed);
        if (e == null) return false;
        var show = feed == null ? null : await rss.ShowAsync(feed, ct);
        var guests = EpisodeText.GuestsOf(s.Name, show?.Hosts ?? Names.Split(s.Authors, false), show?.Episodes.Select(x => (x.Title, x.Summary)) ?? []);
        if (!Locks(i.LockedFields).Contains("guests")) i.Guests = null;
        if (!Locks(i.LockedFields).Contains("authors")) i.Authors = null;
        i.ProviderIds = "{}"; i.Sources = "{}";
        await ApplyEpisodeAsync(db, i, s, e, fill: false, images: true, [s.CoverBlurhash ?? ""], guests, ct);
        await db.SaveChangesAsync(ct);
        await SortEpisodesAsync(db, s.Id, ct);
        return true;
    }
}
