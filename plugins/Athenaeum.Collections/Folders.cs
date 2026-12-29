using System.Security.Cryptography;
using Athenaeum.Plugins;

namespace Athenaeum.Collections;

/// <summary>
/// The folders of the libraries that are collections have one here by themselves: "Comics/Lantern Collection" and its series. The series in it are never
/// written down: they are those of the folder, whenever somebody looks. What is added here, a cover, a text, other books, is that of the collection, and stays
/// when the folder is gone.
/// </summary>
public class Folders
{
    private readonly IGroupHost _host;
    private readonly Store _store;
    private readonly SemaphoreSlim _one = new(1, 1);
    private volatile bool _stale = true;
    private DateTime _at;
    private Dictionary<int, HostGroup> _groups = [];
    public Folders(IGroupHost host, Store store) { (_host, _store) = (host, store); host.Changed += () => _stale = true; }

    public IEnumerable<int> Series(Collection c) => c.Folders.SelectMany(f => _groups.GetValueOrDefault(f.Id)?.Series ?? []);
    public HostGroup? Group(int id) => _groups.GetValueOrDefault(id);

    /// <summary>Before the collections are shown. It asks the server only when something changed, or once in a while. True: they may be others now.</summary>
    public async Task<bool> SyncAsync(CancellationToken ct)
    {
        if (!_stale && DateTime.UtcNow - _at < TimeSpan.FromMinutes(5)) return false;
        await _one.WaitAsync(ct);
        try
        {
            if (!_stale && DateTime.UtcNow - _at < TimeSpan.FromMinutes(5)) return false;
            _stale = false;
            try { _groups = (await _host.GroupsAsync(ct)).ToDictionary(g => g.Id); }
            catch { _stale = true; throw; }
            _at = DateTime.UtcNow;
            var next = Follow(_store.All, [.. _groups.Values]);
            if (next != null) await _store.ChangeAsync(all => { all.Clear(); all.AddRange(Follow(next, [.. _groups.Values]) ?? next); return true; });
            return true;
        }
        finally { _one.Release(); }
    }

    /// <summary>The collections, with those of the folders as they are now. Null: nothing to write.</summary>
    internal static List<Collection>? Follow(IReadOnlyList<Collection> now, List<HostGroup> groups)
    {
        // The largest one: a collection inside another is a part of it.
        var byId = groups.ToDictionary(g => g.Id);
        bool Top(HostGroup g) { for (var up = g.ParentId; up is { } id && byId.TryGetValue(id, out var p); up = p.ParentId) if (p.Role == "collection") return false; return true; }
        var made = groups.Where(g => g.Role == "collection" && g.Kind != MediaKind.Podcast && Top(g)).ToList();
        var list = now.ToList(); var changed = false; var seen = new HashSet<int>();
        for (var n = 0; n < list.Count; n++)
        {
            var c = list[n];
            if (c.Folders.Count == 0) continue;
            var folders = new List<FolderOf>(); var name = c.Name;
            foreach (var f in c.Folders)
            {
                // A library that was added again has other numbers for the same folders.
                var g = made.FirstOrDefault(g => g.Id == f.Id && g.LibraryId == f.Library) ?? made.FirstOrDefault(g => g.LibraryId == f.Library && g.Folder == f.Folder);
                if (g == null || !seen.Add(g.Id)) continue;
                // Another name in Athenaeum is another name here, unless this one was chosen here.
                if (g.Name != f.Name && c.Name == f.Name) name = g.Name;
                folders.Add(new(g.Id, g.LibraryId, g.Folder, g.Name));
            }
            // Its folder is gone: nothing is left of it, unless somebody put something in.
            if (folders.Count == 0 && c is { Members.Count: 0, Rules: not { On: true }, Text: null, Cover: null, Banner: null }) { list.RemoveAt(n--); changed = true; continue; }
            if (folders.SequenceEqual(c.Folders) && name == c.Name) continue;
            list[n] = c with { Folders = folders, Name = name }; changed = true;
        }
        foreach (var g in made.Where(g => !seen.Contains(g.Id)))
        {
            var mine = new FolderOf(g.Id, g.LibraryId, g.Folder, g.Name); var key = Shelves.Fold(g.Name);
            // One of that name is there: made from the folder of another library, or by an administrator before the folders said anything.
            var at = list.FindIndex(c => !c.Personal && !c.Listen && Shelves.Fold(c.Name) == key && (c.Folders.Count == 0 || c.Folders.All(f => f.Library != g.LibraryId)));
            if (at >= 0) list[at] = list[at] with { Folders = [.. list[at].Folders, mine], Adult = list[at].Adult && g.Adult };
            else list.Add(new Collection(Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{g.LibraryId}/{g.Folder}")))[..10], "read", g.Name) { Folders = [mine], Adult = g.Adult, Place = list.Count, Text = null });
            changed = true;
        }
        return changed ? list : null;
    }

    /// <summary>The name and the text of the collection are those of its folders in Athenaeum too: one name, wherever it is changed.</summary>
    public async Task TellAsync(Collection c, string? name, CancellationToken ct)
    {
        if (name == null) return;
        foreach (var f in c.Folders) await _host.EditAsync(f.Id, name, null, ct);
        await _store.UpdateAsync(c.Id, x => x with { Folders = [.. x.Folders.Select(f => f with { Name = name })] }, touch: false);
    }
}
