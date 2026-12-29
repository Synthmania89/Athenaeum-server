using Athenaeum.Plugins;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Plugins;

/// <summary>The folders that hold several series, for plugins (<see cref="IGroupHost"/>), and what changes one of them.</summary>
public class GroupHost : IGroupHost
{
    private readonly IDbContextFactory<AppDb> dbf;
    private readonly ILogger<GroupHost> log;
    public GroupHost(IDbContextFactory<AppDb> dbf, LibraryScanner scanner, ILogger<GroupHost> log) { (this.dbf, this.log) = (dbf, log); scanner.Settled += Tell; }

    public event Action? Changed;
    /// <summary>A plugin that fails keeps nobody else from hearing it.</summary>
    public void Tell()
    {
        Beside.RingFolders();
        foreach (var one in Changed?.GetInvocationList() ?? [])
            try { ((Action)one)(); } catch (Exception e) { log.LogWarning(e, "A plugin that listens to the collections failed"); }
    }

    public async Task<IReadOnlyList<HostGroup>> GroupsAsync(CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var groups = await db.Groups.AsNoTracking().ToDictionaryAsync(g => g.Id, ct);
        if (groups.Count == 0) return [];
        var libraries = await db.Libraries.AsNoTracking().ToDictionaryAsync(l => l.Id, ct);
        var inside = groups.Keys.ToDictionary(id => id, _ => new List<int>());
        foreach (var s in await db.Series.AsNoTracking().Where(s => s.GroupId != null).OrderBy(s => s.SortName).Select(s => new { s.Id, s.GroupId }).ToListAsync(ct))
            foreach (var g in Api.ShelvesEndpoints.Chain(s.GroupId, groups)) inside[g.Id].Add(s.Id);
        return [.. groups.Values.Where(g => inside[g.Id].Count > 0 && libraries.ContainsKey(g.LibraryId)).OrderBy(g => g.SortName, StringComparer.Ordinal).Select(g => new HostGroup(g.Id, g.LibraryId, (MediaKind)(int)libraries[g.LibraryId].Kind, g.Role.ToString().ToLowerInvariant(), g.Name)
        {
            Folder = g.Key, ParentId = g.ParentId, Summary = g.Summary, Cover = g.CoverKey, Backdrop = g.BackdropKey, Adult = libraries[g.LibraryId].Adult, Series = inside[g.Id],
        })];
    }

    public Task<bool> EditAsync(int id, string? name, string? summary, CancellationToken ct) => EditAsync(id, name, summary, false, ct);

    /// <param name="folder">The name is that of the folder again.</param>
    public async Task<bool> EditAsync(int id, string? name, string? summary, bool folder, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.Groups.FindAsync([id], ct) is not { } g) return false;
        var locks = ByHand.Locks(g.LockedFields);
        if (folder) { locks.Remove("name"); if (NameParser.CleanSeriesName(Path.GetFileName(g.Key)) is { Length: > 0 } own) g.Name = own; }
        else if (!string.IsNullOrWhiteSpace(name) && name.Trim() != g.Name) { g.Name = name.Trim() is { Length: > 200 } l ? l[..200] : name.Trim(); locks.Add("name"); }
        if (summary != null) { g.Summary = string.IsNullOrWhiteSpace(summary) ? null : summary.Trim(); locks.Add("summary"); }
        g.SortName = NameParser.SortName(g.Name); g.LockedFields = string.Join(',', locks); g.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        Tell();
        return true;
    }
}
