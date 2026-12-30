using AthenaeumServer.Data;
using AthenaeumServer.Plugins;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Api;

/// <summary>The house in one picture: where the books come from, where they stand, and where they are read. Only numbers; nobody's name, and no title.</summary>
public static class HouseEndpoints
{
    public static void Map(WebApplication app) => app.MapGet("/api/admin/map", async (AppDb db, SettingsService settings, PluginManager plugins, CancellationToken ct) =>
    {
        var month = DateTime.UtcNow.AddDays(-30); var libs = await db.Libraries.AsNoTracking().OrderBy(l => l.SortOrder).ThenBy(l => l.Id).ToListAsync(ct); var counts = await db.Items.GroupBy(i => i.LibraryId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.N, ct);
        // How people read these last thirty days: by the way in, and how many they are.
        var ways = (await db.ReadingSessions.Where(s => s.EndedAt >= month && s.Via != "hand" && s.Via != "file").Select(s => new { s.Via, s.UserId }).Distinct().ToListAsync(ct)).GroupBy(s => s.Via).ToDictionary(g => g.Key, g => g.Count());
        // A disk that sleeps, or a network that is away, is not waited for.
        async Task<bool> There(string path) { var look = Task.Run(() => Directory.Exists(path), ct); return await Task.WhenAny(look, Task.Delay(2500, ct)) == look && look.IsCompletedSuccessfully && look.Result; }
        var folders = await Task.WhenAll(libs.SelectMany(l => l.PathList.Select(p => (Lib: l, Path: p))).Select(async x => new { library = x.Lib.Id, path = x.Path, there = await There(x.Path) }));
        return Results.Ok(new
        {
            folders, libraries = libs.Select(l => new { l.Id, l.Name, l.Kind, count = counts.GetValueOrDefault(l.Id) }),
            feeds = await db.PodcastFeeds.CountAsync(ct), quay = await db.Arrivals.CountAsync(a => a.State == "waiting", ct), brought = await db.Arrivals.CountAsync(a => a.At >= month, ct),
            browsers = await db.Devices.CountAsync(d => d.OutAt == null && d.SeenAt >= month, ct), keys = await db.ApiKeys.CountAsync(k => k.LastUsedAt >= month, ct), ways, people = await db.Users.CountAsync(ct),
            mail = settings.Get("mail.host").Trim().Length > 0, plugins = plugins.Plugins.Count(p => p.Error == null),
        });
    }).RequireAuthorization("admin");
}
