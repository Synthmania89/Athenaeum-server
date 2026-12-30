using System.Text.Json;
using Athenaeum.Plugins;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Metadata;

/// <summary>
/// A banner for every series. Manga have theirs at the usual sources; books, audiobooks and most comics have none anywhere. So:
/// first a window of glass in the colours of the cover, drawn here in half a second, then a real picture when there is one: the film
/// or the series made from the book, found through Wikidata (which also gives the ids of the book everywhere else). Works in the
/// background, slowly, and looks again every month.
/// </summary>
public class BannerService(IDbContextFactory<AppDb> dbf, SettingsService settings, MetadataService meta, WikidataProvider wiki, TmdbProvider tmdb, TvMazeProvider maze, CommunityArtProvider community, FanartTvProvider fanart,
    IEnumerable<IMetadataProvider> providers, ImageService images, ILogger<BannerService> log) : BackgroundService
{
    private readonly SemaphoreSlim _bell = new(0, 1);
    /// <summary>The series a banner is being looked for, for the administration page.</summary>
    public string? Current { get; private set; }
    public void Nudge() { try { _bell.Release(); } catch (SemaphoreFullException) { } }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await AddNewSourcesAsync();
        // The server starts first; then the libraries are looked at.
        await Task.Delay(TimeSpan.FromSeconds(Environment.GetEnvironmentVariable("ATHENAEUM_BANNERS_DELAY") is { } d && int.TryParse(d, out var s) ? s : 40), ct);
        while (!ct.IsCancellationRequested)
        {
            var worked = false; await Background.Desk.TurnAsync(Background.Desk.Pictures, ct);
            try { worked = await DrawAsync(ct) | await SearchAsync(ct); if (worked) Background.Desk.Did(Background.Desk.Pictures); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) { log.LogWarning(ex, "Banner pass failed"); Background.Desk.Fail(Background.Desk.Pictures, Current ?? "", ex.Message); }
            Current = null;
            if (!worked) await _bell.WaitAsync(TimeSpan.FromMinutes(1), ct);
        }
    }

    /// <summary>The orders of the sources somebody saved do not know the sources of this version: they go to the end, where they only fill what is missing.</summary>
    private async Task AddNewSourcesAsync()
    {
        string[] fresh = ["inventaire", "wikidata", "audiosilo", "librivox", "musicbrainz", "podchaser", "bookbrainz", "audiobookdb", "gutenberg", "archive"];
        var known = settings.Get("metadata.sourcesKnown").Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var add = fresh.Where(k => !known.Contains(k)).ToList();
        if (add.Count == 0) return;
        // Only where a new server has them too.
        List<string> For(LibraryKind kind) { var ours = SettingsService.Defaults[MetadataService.OrderKey(kind)].Split(','); return add.Where(ours.Contains).ToList(); }
        static string With(string order, List<string> more) => string.Join(',', order.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Concat(more).Distinct());
        var changes = new Dictionary<string, string> { ["metadata.sourcesKnown"] = string.Join(',', known.Concat(add)) };
        foreach (var kind in Enum.GetValues<LibraryKind>())
        {
            // Nothing at all: somebody wants no source for this kind.
            var now = settings.Get(MetadataService.OrderKey(kind));
            if (now.Length > 0) changes[MetadataService.OrderKey(kind)] = With(now, For(kind));
        }
        settings.Save(changes);
        await using var db = await dbf.CreateDbContextAsync();
        foreach (var lib in await db.Libraries.Where(l => l.MetadataProviders != null && l.MetadataProviders != "").ToListAsync()) lib.MetadataProviders = With(lib.MetadataProviders!, For(lib.Kind));
        await db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ the window of glass

    private async Task<bool> DrawAsync(CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (!settings.GetBool("banners.glass"))
        {
            await db.Series.Where(s => s.BackdropSource != null && s.BackdropSource.StartsWith("glass"))
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.BackdropKey, (string?)null).SetProperty(s => s.BackdropBlurhash, (string?)null).SetProperty(s => s.BackdropSource, (string?)null), ct);
            return false;
        }
        // Without one, or with the window of a cover, or of a blur, that has changed since. A cover that cannot be read keeps the mark without a
        // picture: it is not tried at every turn.
        var mark = Mark;
        var ids = await db.Series.Where(s => s.CoverKey != null && ((s.BackdropKey == null && s.BackdropSource == null)
                || (s.BackdropSource != null && s.BackdropSource.StartsWith("glass") && s.BackdropSource != mark + s.CoverKey)))
            .OrderByDescending(s => s.AddedAt).Select(s => s.Id).Take(25).ToListAsync(ct);
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            var s = await db.Series.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s?.CoverKey == null) continue;
            await DrawAsync(db, s, ct);
            await db.SaveChangesAsync(ct);
            // The reader has the processor first.
            await Background.Courtesy.GiveWayAsync(ct);
            await Task.Delay(250, ct);
        }
        return ids.Count > 0;
    }

    private int Blur => Math.Clamp(settings.GetInt("banners.glassBlur"), 0, 100);
    private bool Cinema => settings.Get("banners.style") == "cinema";
    /// <summary>What was drawn, and how: another style or another blur, and it is drawn again. Both begin with "glass": drawn here.</summary>
    private string Mark => Cinema ? "glassCinema:" : $"glass{Blur}:";

    /// <summary>The window of glass of one series. Nothing is saved here.</summary>
    public async Task DrawAsync(AppDb db, Series s, CancellationToken ct)
    {
        if (s.CoverKey is not { } cover) { (s.BackdropKey, s.BackdropBlurhash, s.BackdropSource) = (null, null, null); return; }
        var (blur, mark, cinema) = (Blur, Mark, Cinema);
        var made = await Task.Run(() => images.Resolve(cover, cinema ? 800 : 400) is { } file && (cinema ? CinemaBanner.Compose(File.ReadAllBytes(file)) : GlassBanner.Compose(File.ReadAllBytes(file), cover, blur)) is { } picture
            ? images.Generate(picture, ImageService.KeyFor(cinema ? $"cinema:1:{cover}" : $"glass:2:{blur}:{cover}"), true, ImageService.BackdropWidths) : null, ct);
        (s.BackdropKey, s.BackdropBlurhash, s.BackdropSource) = (made?.Key, made?.Blurhash, mark + cover);
        // Whoever looks at the credits reads that the server drew it, from which cover; never that it is a picture of the publisher.
        if (made != null) await MetadataService.CreditAsync(db, made.Key, "athenaeum", new RemoteImage("", ImageKind.Backdrop), ct, generated: true);
    }

    // ------------------------------------------------------------------ a real one

    private async Task<bool> SearchAsync(CancellationToken ct)
    {
        if (!settings.GetBool("banners.search")) return false;
        await using var db = await dbf.CreateDbContextAsync(ct);
        var month = DateTime.UtcNow.AddDays(-30);
        var ids = await db.Series.Where(s => (s.BackdropKey == null || (s.BackdropSource != null && s.BackdropSource.StartsWith("glass"))) && (s.BackdropCheckedAt == null || s.BackdropCheckedAt < month) && s.Library!.Kind != LibraryKind.Podcast)
            .OrderBy(s => s.BackdropCheckedAt).ThenByDescending(s => s.AddedAt).Select(s => s.Id).Take(10).ToListAsync(ct);
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            var s = await db.Series.Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s?.Library == null) continue;
            Current = s.Name;
            var item = MetadataService.PerItem(s.Library.Kind) && s.ItemCount == 1 ? await db.Items.FirstOrDefaultAsync(i => i.SeriesId == id, ct) : null;
            MetadataContext.Language.Value = s.Library.MetadataLanguage;
            try
            {
                var found = await FindAsync(db, s, item, ct);
                // Asked to wait: this one comes back later, and the others wait as well.
                if (!found && (wiki.Paused || maze.Paused || tmdb.Paused)) { await db.SaveChangesAsync(ct); await Task.Delay(TimeSpan.FromMinutes(3), ct); return true; }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogDebug(ex, "No banner for {Series}", s.Name); }
            s.BackdropCheckedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
        return ids.Count > 0;
    }

    private async Task<bool> FindAsync(AppDb db, Series s, Item? only, CancellationToken ct)
    {
        var kind = MetadataService.KindOf(s.Library!.Kind);
        var ids = MetadataService.ParseIds(s.ProviderIds);
        if (only != null) foreach (var (k, v) in MetadataService.ParseIds(only.ProviderIds)) ids.TryAdd(k, v);

        // Somebody made one for this very book, and gives it: nothing fits better.
        if (meta.Takes(s.Library.Kind, community.Key)) foreach (var gift in await community.FindAsync(ids, Isbn.Clean(only?.Isbn), only?.Title ?? s.Name, (only?.Authors ?? s.Authors)?.Split(',')[0], ct))
            if (gift.Kind == ImageKind.Backdrop && await meta.TakeBannerAsync(db, s, gift, community.Key, ct)) return true;

        if (await meta.ChosenBannerAsync(db, s, only, ct)) return true;

        // Manga: a second source of banners when the first has none.
        if (kind == MediaKind.Manga && meta.Takes(s.Library.Kind, "kitsu") && providers.FirstOrDefault(p => p.Key == "kitsu") is { } kitsu)
        {
            var id = ids.GetValueOrDefault("kitsu");
            var best = id != null ? null : (await kitsu.SearchAsync(meta.SeriesQuery(s, s.Library), ct)).OrderByDescending(c => c.Score).FirstOrDefault();
            if ((id ?? (best?.Score >= .95 ? best.ExternalId : null)) is { } known && await kitsu.GetAsync(known, ct) is { } r)
            {
                if (r.Images.FirstOrDefault(x => x.Kind == ImageKind.Backdrop) is { } wide && await meta.TakeBannerAsync(db, s, wide, "kitsu", ct)) return true;
            }
        }

        if (!ids.TryGetValue("wikidata", out var q))
        {
            var query = only != null ? meta.ItemQuery(only, s, s.Library) with { Isbn = null } : meta.SeriesQuery(s, s.Library);
            var sure = (await wiki.SearchAsync(query, ct)).Where(c => c.Score >= .9).Select(c => (c, Same: MetadataService.SamePerson(query.Author, c.Author))).Where(x => x.Same != false).ToList();
            // With the author it is this one. Without, only when nothing else has that name.
            q = sure.FirstOrDefault(x => x.Same == true).c?.ExternalId ?? (query.Author == null && sure.Count == 1 ? sure[0].c.ExternalId : null);
            if (q == null || await wiki.GetAsync(q, ct) is not { } entry) return false;
            // Its ids everywhere else, for the links of the page and for the next searches.
            s.ProviderIds = MetadataService.AddIds(s.ProviderIds, entry);
            if (only != null) only.ProviderIds = MetadataService.AddIds(only.ProviderIds, entry);
        }

        var films = await wiki.AdaptationsAsync(q, ct);
        if (films.Count == 0) return false;
        var imdb = films.Select(f => f.Imdb).Distinct().ToList();
        // Which of them, in the order that was chosen, or else in this one.
        var order = meta.PictureOrder(s.Library.Kind);
        var film = tmdb.IsConfigured && meta.Allowed(tmdb) ? await tmdb.BestAsync(imdb, ct) : null; var show = await maze.BestAsync(imdb, ct);
        // Kept even without a picture that fits: the "Images" window of the administration shows the others.
        var now = MetadataService.ParseIds(s.ProviderIds);
        if (film != null) now["tmdb"] = film;
        if (show != null) now["tvmaze"] = show;
        s.ProviderIds = JsonSerializer.Serialize(now);
        foreach (var key in new[] { "tmdb", "tvmaze", "fanarttv" }.Where(k => meta.Takes(s.Library.Kind, k)).OrderBy(order.IndexOf))
        {
            if (key switch { "tmdb" => film == null, "tvmaze" => show == null, _ => !fanart.IsConfigured || !meta.Allowed(fanart) }) continue;
            var all = key switch { "tmdb" => await tmdb.GetImagesAsync(film!, ct), "tvmaze" => await maze.GetImagesAsync(show!, ct), _ => await fanart.OfAsync(show, film, ct) };
            foreach (var picture in all.Where(i => i.Kind == ImageKind.Backdrop).Take(3))
                if (await meta.TakeBannerAsync(db, s, picture, key, ct)) { log.LogInformation("Banner for {Series} from {Source}", s.Name, key); return true; }
        }
        return false;
    }
}
