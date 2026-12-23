using Athenaeum.Plugins;
using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Plugins;

/// <summary>Tells the plugins that listen where people are in their books (<see cref="IReadingHost"/>).</summary>
public class ReadingHost(IDbContextFactory<AppDb> dbf, ILogger<ReadingHost> log) : IReadingHost
{
    public event Action<HostPlace>? PlaceSaved;

    public void Saved(Progress p, string source, string? device = null)
    {
        if (PlaceSaved is not { } all) return;
        var place = Place(p, source, device);
        foreach (var one in all.GetInvocationList().Cast<Action<HostPlace>>())
        {
            // A plugin in trouble must not cost anybody their page.
            try { one(place); } catch (Exception ex) { log.LogWarning(ex, "A plugin failed on a saved place"); }
        }
    }

    public async Task<HostPlace?> PlaceAsync(int userId, int itemId, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var p = await db.Progress.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId && x.ItemId == itemId, ct);
        return p == null ? null : Place(p, "web", null);
    }

    public async Task<HostReadingStats> StatsAsync(int userId, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var now = DateTime.UtcNow;
        var year = new DateTime(now.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var month = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var done = db.Progress.AsNoTracking().Where(p => p.UserId == userId && p.Finished);
        return new HostReadingStats(await done.CountAsync(p => p.FinishedAt >= month, ct), await done.CountAsync(p => p.FinishedAt >= year, ct), await done.CountAsync(ct));
    }

    private static HostPlace Place(Progress p, string source, string? device) => new(p.UserId, p.ItemId, p.Percent, p.Page, p.Position, p.Finished, p.UpdatedAt, source, device);
}
