using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Athenaeum.Plugins;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Athenaeum.Atlas;

/// <summary>
/// The folder "Maps" in that of a series, of a book, of an author or of a collection. The maps that are in it are worlds of the Atlas, for whoever may open the books, and what
/// an administrator changes in one is written there again: maps travel with the books, and a library that moves to another server brings its own.
/// </summary>
public sealed class MapFolders(IFolderHost folders, Store store, ILibraryHost library, IShelfHost shelf, IPluginSettings settings, IPluginStorage storage, Bin bin, ILogger<MapFolders> log) : BackgroundService
{
    public const string Folder = "Maps";
    private static readonly string[] Drawn = [".jpg", ".jpeg", ".png", ".webp", ".gif"], Maps = [".atlas", ".geojson"];
    private readonly SemaphoreSlim _one = new(1, 1); private readonly ConcurrentDictionary<string, DateTime> _due = new(); private volatile bool _look = true; private DateTime _last;
    private bool Writes => settings.Get(AtlasPlugin.PluginId, "beside") != "false";

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        folders.Changed += Ring;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(8), stop);
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    if (_look || DateTime.UtcNow - _last > TimeSpan.FromHours(6)) { _look = false; await LookAsync(stop); }
                    foreach (var (id, at) in _due) if (at < DateTime.UtcNow && _due.TryRemove(id, out _)) await WriteAsync(id, stop);
                }
                catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "The folders of maps were not looked at"); }
                await Task.Delay(TimeSpan.FromSeconds(4), stop);
            }
        }
        catch (OperationCanceledException) { /* the server stops */ }
        finally { folders.Changed -= Ring; }
    }
    private void Ring() => _look = true;
    /// <summary>A world was changed here: it is written in its folder when nobody has touched it for a while.</summary>
    public void Changed(World w) { if (!w.Personal && Writes) _due[w.Id] = DateTime.UtcNow.AddSeconds(w.File == null ? 5 : 15); }

    private static string Mark(string path) { var f = new FileInfo(path); return $"{f.Length}:{f.LastWriteTimeUtc.Ticks}"; }
    /// <summary>A number for what is always at the same place: the world keeps it from one look to the next.</summary>
    private static string IdOf(string path) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToLowerInvariant())))[..16];
    private static List<Link> LinksOf(HostFolder f) => f.Items.Count > 0 ? [.. f.Items.Take(200).Select(i => new Link("item", i))] : [.. f.Series.Take(200).Select(s => new Link("series", s))];

    /// <summary>Looks in all of them now. How many maps came or changed.</summary>
    public async Task<int> LookAsync(CancellationToken ct)
    {
        await _one.WaitAsync(ct);
        try
        {
            _last = DateTime.UtcNow; var found = await folders.FindAsync(Folder, ct); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var came = 0; var uid = (await library.PeopleAsync(ct)).FirstOrDefault(p => p.Admin)?.Id ?? 0;
            foreach (var f in found)
            {
                string[] files; try { files = [.. Directory.EnumerateFiles(f.Path).Where(p => !Path.GetFileName(p).StartsWith('.')).Order(StringComparer.OrdinalIgnoreCase).Take(400)]; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
                foreach (var path in files.Where(p => Maps.Contains(Path.GetExtension(p).ToLowerInvariant()) || p.EndsWith(".atlas.json", StringComparison.OrdinalIgnoreCase)))
                {
                    seen.Add(path);
                    try { if (await TakeAsync(path, f, uid, ct)) came++; }
                    catch (AtlasException e) { log.LogInformation("{Path}: {Why}", path, e.Message); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log.LogInformation("{Path} could not be read: {Why}", path, e.Message); }
                }
                var pictures = files.Where(p => Drawn.Contains(Path.GetExtension(p).ToLowerInvariant())).Take(40).ToList();
                if (pictures.Count > 0) { var all = Path.Combine(f.Path, "*"); seen.Add(all); if (Pictures(all, pictures, f)) came++; }
            }
            // A map that somebody took out of its folder goes from here too, unless it was changed here since: then it stays, and it is written again.
            foreach (var w in store.All.Where(w => w.File != null && !seen.Contains(w.File)))
                if (Path.GetDirectoryName(Path.GetDirectoryName(w.File)) is { } home && Directory.Exists(home)) { if (w.Rev > w.FileRev && w.Outside == null) { if (store.Save(w with { File = null, FileMark = null, FileRev = 0 }, null) is { } kept) Changed(kept); } else store.Delete(w.Id); }
            bin.Purge(DateTime.UtcNow); return came;
        }
        finally { _one.Release(); }
    }

    private async Task<bool> TakeAsync(string path, HostFolder f, int uid, CancellationToken ct)
    {
        var mark = Mark(path); var had = store.All.FirstOrDefault(w => string.Equals(w.File, path, StringComparison.OrdinalIgnoreCase));
        if (had != null && had.FileMark == mark && (had.FileRead >= World.Reading || had.Rev > had.FileRev) || Left().Contains($"{path}|{mark}")) return false;
        if (new FileInfo(path).Length > Pack.FileMax) return false;
        var name = Path.GetFileNameWithoutExtension(path); if (name.EndsWith(".atlas", StringComparison.OrdinalIgnoreCase)) name = Path.GetFileNameWithoutExtension(name);
        var (world, pictures) = Pack.Read(await File.ReadAllBytesAsync(path, ct), name);
        // The file of a world that is here already, put there by hand or brought back with its books: it takes its place.
        had ??= Store.Good(world.Id) ? store.All.FirstOrDefault(w => w.Id == world.Id && !w.Personal && (w.File == null || !File.Exists(w.File))) : null;
        var id = had?.Id ?? (Store.Good(world.Id) && store.Find(world.Id) == null ? world.Id : IdOf(path));
        var w = await Pack.TakeAsync(world, pictures, store.Folder(id), ct);
        var links = LinksOf(f); if (w.About is { } about && uid > 0) { var known = await Catalogue.LinksAsync(about, shelf, uid, ct); links = [.. known, .. await RestAsync(links, known, uid, ct)]; }
        // The books that somebody chose for it here stay as they are.
        if (had is { Links.Count: > 0 }) links = [.. had.Links, .. links.Where(l => had.Links.All(x => x.Type != l.Type || x.Id != l.Id) && had.Left?.Contains(l.Id) != true)];
        var made = store.Save(w with { Id = id, Owner = 0, Personal = false, Links = links, Left = had?.Left, File = path, FileMark = mark, Ours = had?.Ours == true && had.FileMark == mark }, null)!; store.Note(made.Id, x => x with { FileRev = x.Rev, FileRead = World.Reading });
        return true;
    }
    /// <summary>The series of the folder whose books the world does not count: the map is on their page, and tells nothing of the moments.</summary>
    private async Task<List<Link>> RestAsync(List<Link> links, List<Link> known, int uid, CancellationToken ct)
    {
        if (known.Count == 0) return links; var items = known.Where(l => l.Type == "item").Select(l => l.Id).ToHashSet(); var rest = new List<Link>();
        foreach (var l in links.Where(l => known.All(k => k.Type != l.Type || k.Id != l.Id)))
            if (l.Type == "item" ? !items.Contains(l.Id) : (await shelf.SeriesAsync([l.Id], uid, 400, ct)).FirstOrDefault() is not { } s || s.Items.All(i => !items.Contains(i.Id))) rest.Add(l with { Part = 0 });
        return rest;
    }

    /// <summary>Pictures in the folder: a world with a sheet for each. They stay where they are.</summary>
    private bool Pictures(string all, List<string> files, HostFolder f)
    {
        var mark = IdOf(string.Join('|', files.Select(p => $"{Path.GetFileName(p)}:{Mark(p)}"))); var had = store.All.FirstOrDefault(w => string.Equals(w.File, all, StringComparison.OrdinalIgnoreCase));
        if (had?.FileMark == mark || Left().Contains($"{all}|{mark}")) return false;
        var outside = new Dictionary<string, string>(); var sheets = new List<Sheet>();
        foreach (var p in files)
        {
            var head = new byte[262_144]; int n; using (var s = File.OpenRead(p)) n = s.ReadAtLeast(head, head.Length, false);
            if (Pack.Kind(head.AsSpan(0, n)) is not { } ext || new FileInfo(p).Length > Pack.PictureMax * 2) continue;
            var name = $"{IdOf(p)[..12]}.{ext}"; outside[name] = p; var size = Sizes.Of(head.AsSpan(0, n)); var before = had?.Sheets.FirstOrDefault(s => s.Picture == name);
            // The places that somebody put on it stay.
            sheets.Add(before ?? Store.Clean(new Sheet { Id = IdOf(p)[..12], Name = Titled(p), Back = "picture", Picture = name, Ratio = size is { } z ? Math.Round((double)z.Width / z.Height, 4) : 1.5 }));
        }
        if (sheets.Count == 0) return false;
        var w = (had ?? new World { Id = IdOf(all), Name = f.Name, Links = LinksOf(f) }) with { Sheets = [.. sheets, .. (had?.Sheets ?? []).Where(s => s.Picture == null || !had!.Outside!.ContainsKey(s.Picture))], File = all, FileMark = mark, Outside = outside };
        var made = store.Save(w, null)!; store.Note(made.Id, x => x with { FileRev = x.Rev });
        return true;
    }
    internal static string Titled(string path) => Path.GetFileNameWithoutExtension(path).Replace('_', ' ').Trim();

    /// <summary>Where a world lives beside the books, in words: "Maps" of this series. Null: only here.</summary>
    public static string? Home(World w) => w.File == null ? null : Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(w.File)));

    private async Task WriteAsync(string id, CancellationToken ct)
    {
        if (!Writes || store.Find(id) is not { Personal: false, Sheets.Count: > 0 } w || w.Outside != null) return;
        var ranks = await RanksAsync(w, ct); var bytes = Pack.Write(w, b => b < 0 ? b : ranks.GetValueOrDefault(b), n => store.Picture(w, n) is { } p && File.Exists(p) ? File.ReadAllBytes(p) : null);
        string? path = null;
        if (w.File is { } there && there.EndsWith(".atlas", StringComparison.OrdinalIgnoreCase) && Directory.Exists(Path.GetDirectoryName(there)))
        {
            try { await File.WriteAllBytesAsync(there + ".part", bytes, ct); File.Move(there + ".part", there, true); path = there; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log.LogInformation("{Path} could not be written: {Why}", there, e.Message); return; }
        }
        else
        {
            var name = new string([.. w.Name.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '\'' or '_' ? c : ' ')]).Trim() is { Length: > 0 } s ? s : "Atlas"; if (name.Length > 100) name = name[..100].Trim();
            foreach (var l in w.Links.OrderBy(l => l.Part == 0)) { var series = l.Type == "series" ? l.Id : (await library.BookAsync(l.Id, null, ct))?.Book.SeriesId; if (series is { } to && (path = await folders.KeepAsync(to, Folder, name + ".atlas", bytes, ct)) != null) break; }
            if (path == null) return;
        }
        // What was just written is not read again as if it were new.
        if (store.Note(id, now => now with { File = path, FileMark = Mark(path), Ours = now.Ours || now.File == null, FileRev = w.Rev, FileRead = World.Reading }) is { } made && made.Rev > w.Rev) Changed(made);
        log.LogInformation("{World} is written beside its books", w.Name);
    }
    /// <summary>Each book by its rank in the story, below zero.</summary>
    private async Task<Dictionary<int, int>> RanksAsync(World w, CancellationToken ct)
    {
        var uid = (await library.PeopleAsync(ct)).FirstOrDefault(p => p.Admin)?.Id ?? 0; var ranks = new Dictionary<int, int>(); if (uid == 0) return ranks;
        var steps = (await Books.OfAsync([w], shelf, uid, ct)).Of(w).Steps; for (var i = 0; i < steps.Count; i++) foreach (var b in steps[i].Books) ranks.TryAdd(b.Id, -i - 1);
        return ranks;
    }
    // Files that somebody put there, of worlds that were taken away here: they are left alone, as long as they do not change.
    private string Away => Path.Combine(storage.Folder(AtlasPlugin.PluginId), "left.txt");
    private HashSet<string> Left() => File.Exists(Away) ? [.. File.ReadAllLines(Away)] : [];
    private void Leave(string file, string? mark) => File.AppendAllLines(Away, [$"{file}|{mark}"]);
    private void Open(string file) { if (File.Exists(Away)) File.WriteAllLines(Away, File.ReadAllLines(Away).Where(l => !l.StartsWith(file + "|", StringComparison.OrdinalIgnoreCase))); }

    // ---------------------------------------------------------------- taken away, and put back

    /// <summary>The world goes to the bin with its file. <paramref name="leave"/>: a file that somebody put in the folder stays there, and is only not opened any more.</summary>
    public async Task<Gone> RemoveAsync(string world, bool leave, int uid, string who, CancellationToken ct)
    {
        // Nobody looks in the folders while the file goes and the world is still here.
        await _one.WaitAsync(ct);
        try
        {
            if (store.Find(world) is not { } w) throw new AtlasException("Cette carte n'est plus là."); _due.TryRemove(world, out _);
            var id = Store.New(); var files = new List<Moved>(); var stays = leave && !w.Ours && w.File != null; long size = 0;
            if (w.File is { } f && !stays) { var here = (w.Outside?.Values.ToList() ?? [f]).Where(File.Exists).ToList(); size = here.Sum(p => new FileInfo(p).Length); files = Bin.Take(here, Path.GetDirectoryName(f)!, id); }
            try { store.Give(world, bin.Folder(id)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Bin.Return(files); log.LogWarning(e, "{World} could not be taken away", w.Name); throw new AtlasException("Cette carte ne peut pas être enlevée maintenant : réessayez dans un instant."); }
            if (stays) Leave(w.File!, w.FileMark);
            var gone = new Gone(id, "world", w.Name, Home(w), DateTime.UtcNow, uid, who, size) { Files = files, World = world, Names = Spoken.Head(w).Names, Personal = w.Personal, Pictures = w.Outside != null, Look = w.Thumb ?? w.Sheets.Select(s => s.Picture).FirstOrDefault(p => p != null && w.Outside?.ContainsKey(p) != true), Left = stays ? w.File : null };
            bin.Put(gone); return gone;
        }
        finally { _one.Release(); }
    }
    /// <summary>One sheet of a world, with its picture.</summary>
    public async Task<Gone> RemoveSheetAsync(string world, string sheet, int uid, string who, CancellationToken ct)
    {
        await _one.WaitAsync(ct);
        try
        {
            if (store.Find(world) is not { } w || w.Sheets.FindIndex(s => s.Id == sheet) is not (>= 0 and var at)) throw new AtlasException("Cette feuille n'est plus là.");
            var s = w.Sheets[at]; var id = Store.New(); var files = new List<Moved>(); string? look = null; long size = 0; var outside = w.Outside;
            if (s.Picture is { } p && w.Sheets.Count(x => x.Picture == p) == 1 && store.Picture(w, p) is { } path && File.Exists(path))
            {
                size = new FileInfo(path).Length;
                if (outside?.ContainsKey(p) == true) { files = Bin.Take([path], Path.GetDirectoryName(w.File!)!, id); outside = outside.Where(x => x.Key != p).ToDictionary(); }
                else { Directory.CreateDirectory(bin.Folder(id)); File.Copy(path, Path.Combine(bin.Folder(id), p), true); look = p; }
            }
            var head = Spoken.Head(w);
            var gone = new Gone(id, "sheet", s.Name, Home(w), DateTime.UtcNow, uid, who, size) { Files = files, World = world, Names = head.Sheets[at].Names, Of = w.Name, OfNames = head.Names, Personal = w.Personal, Sheet = s, Place = at, Look = look };
            bin.Put(gone); if (store.Save(w with { Sheets = [.. w.Sheets.Where(x => x.Id != sheet)], Outside = outside }, null) is { } left) Changed(left); return gone;
        }
        finally { _one.Release(); }
    }
    public async Task ReturnAsync(Gone g, CancellationToken ct)
    {
        await _one.WaitAsync(ct);
        try
        {
            if (g.Kind == "sheet")
            {
                if (g.Sheet is not { } s || g.World == null || store.Find(g.World) is not { } w) throw new AtlasException("La carte de cette feuille n'est plus là : remettez-la d'abord."); if (w.Sheets.Any(x => x.Id == s.Id)) { bin.Back(g); return; }
                var outside = w.Outside; var back = Bin.Return(g.Files);
                if (g.Look is { } p && File.Exists(Path.Combine(bin.Folder(g.Id), p))) { Directory.CreateDirectory(store.Folder(w.Id)); File.Copy(Path.Combine(bin.Folder(g.Id), p), Path.Combine(store.Folder(w.Id), p), true); }
                else if (back.Count > 0 && s.Picture is { } q) outside = new(outside ?? []) { [q] = back[0].From };
                var sheets = w.Sheets.ToList(); sheets.Insert(Math.Min(g.Place, sheets.Count), s); if (store.Save(w with { Sheets = sheets, Outside = outside }, null) is { } whole) Changed(whole); bin.Back(g); return;
            }
            if (g.World is not { } id || store.Find(id) != null) throw new AtlasException("Cette carte est déjà là."); var files = new List<Moved>(); var lost = false;
            // Its file went away since, with its series or by hand: the world comes back all the same, and is written beside its books where they are now.
            if (g.Files.Count > 0 && !g.Pictures && g.Files.All(m => !File.Exists(m.Now))) lost = true; else files = Bin.Return(g.Files);
            if (!store.Take(id, bin.Folder(g.Id))) { if (files.Count > 0) Bin.Take(files.Select(m => m.From), Path.GetDirectoryName(Path.GetDirectoryName(g.Files[0].Now)!)!, g.Id); throw new AtlasException("Cette carte ne peut pas être remise."); }
            if (g.Left is { } stays) Open(stays);
            if (store.Find(id) is { } home && (lost || files.Count > 0 && home.Outside == null && files[0].From != home.File)) { var made = store.Save(home with { File = lost ? null : files[0].From, FileMark = lost ? null : home.FileMark }, null)!; if (lost) Changed(made); else store.Note(made.Id, x => x with { FileRev = x.Rev }); }
            bin.Back(g);
        }
        finally { _one.Release(); }
    }
}
