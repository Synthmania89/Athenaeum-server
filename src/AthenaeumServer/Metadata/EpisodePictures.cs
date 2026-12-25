using Athenaeum.Plugins;
using AthenaeumServer.Data;
using AthenaeumServer.Podcasts;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Metadata;

/// <summary>The pictures of the episodes whose feed has none: from the site of the show, from its channel, then from the directories.</summary>
public partial class MetadataService
{
    /// <summary>One episode that needs a picture.</summary>
    public sealed record Undrawn(int Id, string Title, DateTime? At, double Length, string? Guid);
    public sealed record Drawn(string Provider, string Url, string? Page);

    /// <summary>The entries of a list that look like the episode that is asked for, the best first.</summary>
    public static IEnumerable<EpisodeResult> Alike(IReadOnlyList<EpisodeResult> all, EpisodeQuery q)
    {
        var file = EpisodeText.Read(q.Title, q.Show);
        return all.Select(e => (E: e, Score: EpisodeText.Score(file, EpisodeText.Read(e.Title, q.Show), q.PublishedAt, e.PublishedAt, q.Duration, e.Duration))).Where(x => x.Score > .3).OrderByDescending(x => x.Score).ThenBy(x => x.E.Image == null)
            .Select(x => x.E with { Show = q.Show, Feed = q.Feed });
    }

    /// <summary>
    /// Goes through the lists of the show, one source after the other, and gives each episode the picture of the entry that is surely the same. An entry
    /// serves once. <paramref name="opened"/>: how many pages may be opened for entries listed without their picture.
    /// </summary>
    public async Task<Dictionary<int, Drawn>> PicturesOfAsync(string name, string? feed, Dictionary<string, string> ids, IReadOnlyList<Undrawn> wanted, CancellationToken ct, int opened = 40)
    {
        var got = new Dictionary<int, Drawn>();
        if (wanted.Count == 0) return got;
        var show = new ShowQuery(name, feed, ids) { Newest = wanted.Max(w => w.At) };
        foreach (var p in providers.Where(p => p is IEpisodeCatalogue && p.IsConfigured && Allowed(p) && Takes(LibraryKind.Podcast, p.Key)))
        {
            var left = wanted.Where(w => !got.ContainsKey(w.Id)).ToList();
            if (left.Count == 0) break;
            IReadOnlyList<EpisodeResult> list;
            try { list = await ((IEpisodeCatalogue)p).EpisodesAsync(show, ct); }
            catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogInformation(ex, "Episodes of {Show} at {Provider}", name, p.Key); continue; }
            if (list.Count == 0) continue;

            EpisodeText.Side Of(string title, DateTime? at, double length, string? guid) => new([EpisodeText.Read(title, name)], at, length, guid);
            var pairs = EpisodeText.Pair(left.Select(w => Of(w.Title, w.At, w.Length, w.Guid)).ToList(), list.Select(e => Of(e.Title, e.PublishedAt, e.Duration ?? 0, e.Guid)).ToList(), SureEpisode, ct, n => list[n].Image == null ? 1 : 0);
            foreach (var (w, n) in pairs)
            {
                var image = list[n].Image;
                if (image == null && opened-- > 0)
                    try { image = await ((IEpisodeCatalogue)p).PictureAsync(list[n], show, ct); }
                    catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogDebug(ex, "Page of an episode"); }
                if (image != null) got[left[w].Id] = new(p.Key, image, list[n].Url);
            }
        }
        return got;
    }

    /// <summary>
    /// The episodes of a subscription, downloaded or not, that have no picture. True: some were found, and the show of the library may want them.
    /// </summary>
    public async Task<bool> DrawFeedAsync(int feedId, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var feed = await db.PodcastFeeds.AsNoTracking().FirstOrDefaultAsync(f => f.Id == feedId, ct);
        if (feed == null) return false;
        var now = DateTime.UtcNow;
        // The page of an episode often comes a day after it; an old one that nobody had is looked for once a month.
        var (day, fresh, month) = (now.AddHours(-8), now.AddDays(-10), now.AddDays(-30));
        var bare = await db.PodcastEpisodes.Where(e => e.FeedId == feedId && e.Image == null && (e.ImageCheckedAt == null || e.ImageCheckedAt < month || (e.PublishedAt > fresh && e.ImageCheckedAt < day))).OrderByDescending(e => e.PublishedAt).ToListAsync(ct);
        if (bare.Count == 0) return false;
        var ids = feed.SeriesId == null ? [] : ParseIds(await db.Series.Where(s => s.Id == feed.SeriesId).Select(s => s.ProviderIds).FirstOrDefaultAsync(ct));
        var got = await PicturesOfAsync(feed.Title, feed.Url, ids, bare.Select(e => new Undrawn(e.Id, e.Title, e.PublishedAt, e.Duration ?? 0, e.Guid)).ToList(), ct);
        foreach (var e in bare)
        {
            e.ImageCheckedAt = now;
            if (got.TryGetValue(e.Id, out var d)) (e.Image, e.ImageFrom, e.Page) = (d.Url, d.Provider, e.Page ?? d.Page);
        }
        await db.SaveChangesAsync(ct);
        log.LogInformation("Podcast {Show}: {Found} pictures found for {Count} episodes without one", feed.Title, got.Count, bare.Count);
        if (feed.SeriesId is { } series && bare.Any(e => e.ItemId != null && e.Image != null)) CompleteEpisodes(series);
        return got.Count > 0;
    }
}
