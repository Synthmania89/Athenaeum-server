using Athenaeum.Plugins;
using AthenaeumServer.Data;
using AthenaeumServer.Podcasts;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Plugins;

/// <summary>Passes the news on (<see cref="INoticeHost"/>).</summary>
public class NoticeHost(IDbContextFactory<AppDb> dbf, SettingsService settings, ILogger<NoticeHost> log) : INoticeHost
{
    public string Address => settings.Get("site.url").Trim().TrimEnd('/');
    public event Action<HostNotice>? Said;
    public event Action<IReadOnlyList<int>>? Arrived;
    public void Say(HostNotice notice) => Each(Said, f => f(notice));

    private void Each<T>(T? all, Action<T> run) where T : Delegate
    {
        foreach (var one in (all?.GetInvocationList() ?? []).Cast<T>())
            try { run(one); } catch (Exception ex) { log.LogWarning(ex, "A plugin failed on a piece of news"); }
    }

    /// <summary>After a scan: what came since it began, and what it could not read.</summary>
    public async Task ScannedAsync(int library, string name, DateTime since, int errors, CancellationToken ct)
    {
        if (errors > 0) Say(new("scan", name) { Count = errors, Path = "/admin/tasks" });
        if (Arrived == null) return;
        await using var db = await dbf.CreateDbContextAsync(ct);
        var series = await db.Items.Where(i => i.LibraryId == library && i.AddedAt >= since).Select(i => i.SeriesId).Distinct().OrderBy(x => x).Take(2000).ToListAsync(ct);
        if (series.Count > 0) Each(Arrived, f => f(series));
    }
}

/// <summary>Two ways out, one that never comes back to the house (<see cref="IOutsideHost"/>).</summary>
public class OutsideHost : IOutsideHost
{
    public HttpClient Guarded { get; } = FeedReader.Client(false);
    public HttpClient Open { get; } = FeedReader.Client(true);
}
