using AthenaeumServer.Data;
using AthenaeumServer.Media;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Metadata;

/// <summary>
/// Where each manga comes from, for those that were in the library before anybody asked: from their genres and folders, else from the
/// source that already knows them. New ones get it with the rest of their metadata.
/// </summary>
public class OriginService(IDbContextFactory<AppDb> dbf, MetadataService meta, ILogger<OriginService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(20), ct);
        while (!ct.IsCancellationRequested)
        {
            var worked = false;
            try { worked = await PassAsync(ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) { log.LogWarning(ex, "Origin pass failed"); }
            await Task.Delay(worked ? TimeSpan.FromMilliseconds(200) : TimeSpan.FromMinutes(2), ct);
        }
    }

    private async Task<bool> PassAsync(CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var some = await db.Series.Include(s => s.Library).Where(s => s.Origin == null && (s.Library!.Kind == LibraryKind.Manga || s.Library.Kind == LibraryKind.Comic))
            .OrderBy(s => s.Id).Take(40).ToListAsync(ct);
        foreach (var s in some)
        {
            var (origin, strip) = Reading.Guess(s, s.Library!);
            s.LongStrip ??= strip;
            if (origin == null && s.Library!.Kind == LibraryKind.Manga)
                foreach (var p in meta.ProvidersFor(s.Library).Where(p => p.Key is "mangadex" or "anilist" or "mangaupdates" or "mal" or "mangabaka" or "kitsu"))
                {
                    if (!MetadataService.ParseIds(s.ProviderIds).TryGetValue(p.Key, out var id)) continue;
                    try
                    {
                        if (await p.GetAsync(id, ct) is not { Origin: { Length: 2 } from } r) continue;
                        origin = from.ToLowerInvariant();
                        s.LongStrip = r.LongStrip ?? s.LongStrip;
                        break;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException) { log.LogDebug(ex, "No origin for {Series} at {Provider}", s.Name, p.Key); }
                }
            // Empty: not to be looked for again before its metadata change.
            s.Origin = origin ?? "";
            await db.SaveChangesAsync(ct);
        }
        return some.Count > 0;
    }
}
