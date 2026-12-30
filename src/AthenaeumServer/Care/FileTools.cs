using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AthenaeumServer.Auth;
using AthenaeumServer.Background;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Care;

public record FilesInput(int LibraryId, List<int>? Items, string? Model, string? Seal);

/// <summary>
/// The only place where the server touches the files of the libraries: renaming them after a model, writing in them what is known of them. Off until an administrator
/// turns it on; always seen before it is done; each step written down first, and undone from there. A file is never replaced by another, nor deleted.
/// </summary>
public class FileTools(IDbContextFactory<AppDb> dbf, AppOptions options, SettingsService settings, ILogger<FileTools> log)
{
    public sealed record Step(int ItemId, string Title, string From, string To, string? Problem, List<string> Beside);
    private static readonly HashSet<string> Follow = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp", ".opf", ".json", ".nfo", ".cue", ".xml", ".txt", ".lrc", ".srt", ".vtt" };
    public bool On => settings.GetBool("tools.files");
    private string Kept => Path.Combine(options.DataDir, "undo");

    // ================================================================== names

    /// <summary>What would move, and where. Only what has another name than the one it should have.</summary>
    public async Task<(string? Error, List<Step> Steps, string Root)> LookAsync(FilesInput input, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct); if (await db.Libraries.AsNoTracking().FirstOrDefaultAsync(l => l.Id == input.LibraryId, ct) is not { } lib || lib.Kind == LibraryKind.Podcast) return ("Cette bibliothèque ne se range pas ainsi.", [], "");
        var model = input.Model is { Length: > 0 } m ? m : Names.Of(lib.Kind, settings); if (Names.Wrong(model) is { } wrong) return (wrong, [], "");
        var roots = lib.PathList.Select(Path.GetFullPath).ToList(); if (roots.Any(r => !Directory.Exists(r))) return ("Le dossier de la bibliothèque n'est pas accessible.", [], "");
        var q = db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library).Where(i => i.LibraryId == lib.Id); if (input.Items is { Count: > 0 } ids) q = q.Where(i => ids.Contains(i.Id));
        var items = await q.OrderBy(i => i.Series!.SortName).ThenBy(i => i.SortKey).Take(20_000).ToListAsync(ct); var steps = new List<Step>(); var cmp = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal; HashSet<string> taken = new(cmp);
        var leaving = items.Select(i => i.Path).ToHashSet(cmp);
        foreach (var i in items)
        {
            if (roots.FirstOrDefault(r => i.Path.StartsWith(r.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) is not { } root) continue;
            var folder = i.Format == ItemFormat.ImageFolder || i.Format == ItemFormat.Audio && Path.GetExtension(i.Path).Length == 0 || Directory.Exists(i.Path);
            var built = Names.Build(model, Names.Of(i), i.Series is { ItemCount: > 99 } ? 3 : 2); var to = Names.Under(root, built); string? problem = null;
            if (to == null) { steps.Add(new(i.Id, i.Title ?? i.FileName, i.Path, "", "Il manque un titre.", [])); continue; }
            // A recording in several files keeps their names: its folder is what is renamed.
            if (folder) { var up = Path.GetDirectoryName(to)!; if (Path.GetFileName(up).Equals(Path.GetFileName(to), StringComparison.OrdinalIgnoreCase) && Names.Under(root, Path.GetRelativePath(root, up)) != null) to = up; } else to += Path.GetExtension(i.Path);
            if (to == i.Path) { taken.Add(to); continue; }
            if (!taken.Add(to)) problem = "Deux livres auraient le même nom."; else if ((File.Exists(to) || Directory.Exists(to)) && !leaving.Contains(to) && !cmp.Equals(to, i.Path)) problem = "Cette place est déjà prise."; else if (to.Length > 245) problem = "Ce chemin est trop long pour Windows.";
            else if (!(folder ? Directory.Exists(i.Path) : File.Exists(i.Path))) problem = "Le fichier n'est plus là.";
            else if (folder && (to + Path.DirectorySeparatorChar).StartsWith(i.Path + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) problem = "Un dossier ne peut pas aller dans lui-même.";
            steps.Add(new(i.Id, i.Title ?? i.FileName, i.Path, to, problem, folder || problem != null ? [] : Around(i.Path, leaving)));
        }
        return (null, steps, roots.Count == 1 ? roots[0] : "");
    }

    /// <summary>What has the name of the book and goes with it: its picture, its notes. In a folder of its own, everything that is not a book.</summary>
    private static List<string> Around(string path, HashSet<string> books)
    {
        var dir = Path.GetDirectoryName(path)!; var stem = Path.GetFileNameWithoutExtension(path);
        try
        {
            var all = Directory.GetFiles(dir); var alone = all.Count(books.Contains) == 1 && Directory.GetDirectories(dir).Length == 0;
            return [.. all.Where(f => f != path && Follow.Contains(Path.GetExtension(f)) && !books.Contains(f) && (alone || Path.GetFileNameWithoutExtension(f).Equals(stem, StringComparison.OrdinalIgnoreCase)))];
        }
        catch (IOException) { return []; }
    }

    public static string Seal(IEnumerable<Step> steps) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', steps.Where(s => s.Problem == null).Select(s => $"{s.From}>{s.To}")))))[..24];

    public async Task<(string Batch, int Done, int Failed)> RenameAsync(List<Step> steps, string by)
    {
        var batch = DateTime.UtcNow.ToString("yyyyMMddHHmmss") + Guid.NewGuid().ToString("N")[..4]; int done = 0, failed = 0; await using var db = await dbf.CreateDbContextAsync();
        foreach (var s in steps.Where(s => s.Problem == null))
        {
            var dir = Path.GetDirectoryName(s.To)!; var one = Directory.Exists(s.From) ? [(s.From, s.To)] : new List<(string, string)> { (s.From, s.To) };
            foreach (var b in s.Beside) { var name = Path.GetFileNameWithoutExtension(b).Equals(Path.GetFileNameWithoutExtension(s.From), StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(s.To) + Path.GetExtension(b) : Path.GetFileName(b); one.Add((b, Path.Combine(dir, name))); }
            foreach (var (from, to) in one)
            {
                var line = new FileStep { Batch = batch, By = by, ItemId = s.ItemId, Kind = "move", From = from, To = to }; db.FileSteps.Add(line);
                try { Directory.CreateDirectory(dir); Move(from, to); if (from == s.From) done++; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { line.Error = ex.Message.OneLine(300); line.Undone = true; if (from == s.From) failed++; }
                // Written down one by one: a server that stops in the middle knows how to go back.
                await db.SaveChangesAsync(); if (line.Error != null && from == s.From) break;
            }
            Tidy(Path.GetDirectoryName(s.From)!, steps.Count > 0 ? await RootsAsync(db) : []);
        }
        log.LogInformation("{By} renamed {Done} books, {Failed} could not be", by, done, failed); return (batch, done, failed);
    }

    private static void Move(string from, string to)
    {
        if (Directory.Exists(from)) { if (Directory.Exists(to) || File.Exists(to)) { if (!from.Equals(to, StringComparison.OrdinalIgnoreCase)) throw new IOException("Cette place est déjà prise."); var by = from + ".tmp" + Guid.NewGuid().ToString("N")[..4]; Directory.Move(from, by); Directory.Move(by, to); } else Directory.Move(from, to); }
        // Only the capitals change: on Windows it is the same file.
        else if (from.Equals(to, StringComparison.OrdinalIgnoreCase) && OperatingSystem.IsWindows()) { var by = from + ".tmp"; File.Move(from, by, false); File.Move(by, to, false); }
        else File.Move(from, to, false);
    }

    private static async Task<List<string>> RootsAsync(AppDb db) => (await db.Libraries.AsNoTracking().ToListAsync()).SelectMany(l => l.PathList).Select(p => Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar)).ToList();
    /// <summary>A folder where nothing is left goes, and the one above it; never the folder of a library.</summary>
    private static void Tidy(string dir, List<string> roots)
    {
        try { while (dir.Length > 3 && !roots.Any(r => (r + Path.DirectorySeparatorChar).StartsWith(dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) && roots.Any(r => dir.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) && Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) { Directory.Delete(dir); dir = Path.GetDirectoryName(dir)!; } }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // ================================================================== inside the files

    public sealed record Writing(int ItemId, string Title, string File, string? Problem, Dictionary<string, string> Says);

    public async Task<List<Writing>> LookInsideAsync(FilesInput input, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct); var q = db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library).Include(i => i.Tracks).Where(i => i.LibraryId == input.LibraryId); if (input.Items is { Count: > 0 } ids) q = q.Where(i => ids.Contains(i.Id));
        return [.. (await q.OrderBy(i => i.Series!.SortName).ThenBy(i => i.SortKey).Take(5000).ToListAsync(ct)).Select(i => new Writing(i.Id, i.Title ?? i.FileName, i.Path, Can(i), Says(i)))];
    }
    private static string? Can(Item i) => Path.GetExtension(i.Path).ToLowerInvariant() switch { ".epub" or ".cbz" => File.Exists(i.Path) ? null : "Le fichier n'est plus là.", _ => i.Format == ItemFormat.Audio && i.Tracks.Count > 0 ? null : "On ne sait pas écrire dans ce type de fichier." };
    private static Dictionary<string, string> Says(Item i)
    {
        var p = Names.Of(i); var d = new Dictionary<string, string?> { ["title"] = p.Title, ["authors"] = p.Author, ["series"] = p.Series, ["number"] = p.Number?.ToString(System.Globalization.CultureInfo.InvariantCulture), ["narrators"] = i.Narrators ?? i.Series?.Narrators, ["genres"] = i.Genres ?? i.Series?.Genres, ["publisher"] = p.Publisher, ["year"] = p.Year?.ToString(), ["language"] = p.Language, ["isbn"] = i.Isbn, ["summary"] = i.Summary ?? (i.Series is { ItemCount: 1 } ? i.Series.Summary : null) };
        return d.Where(x => !string.IsNullOrWhiteSpace(x.Value)).ToDictionary(x => x.Key, x => x.Value!);
    }

    public async Task<(string Batch, int Done, int Failed)> WriteAsync(FilesInput input, string by)
    {
        var batch = DateTime.UtcNow.ToString("yyyyMMddHHmmss") + Guid.NewGuid().ToString("N")[..4]; int done = 0, failed = 0; await using var db = await dbf.CreateDbContextAsync(); Directory.CreateDirectory(Kept);
        foreach (var w in (await LookInsideAsync(input, CancellationToken.None)).Where(w => w.Problem == null))
        {
            var files = (await db.AudioTracks.AsNoTracking().Where(t => t.ItemId == w.ItemId).OrderBy(t => t.Index).Select(t => t.Path).ToListAsync()) is { Count: > 0 } tracks ? tracks : [w.File]; var ok = true;
            foreach (var file in files)
            {
                var line = new FileStep { Batch = batch, By = by, ItemId = w.ItemId, Kind = "write", From = file, To = Path.Combine(Kept, $"{batch}-{w.ItemId}-{files.IndexOf(file)}.bak") };
                try
                {
                    var changed = Path.GetExtension(file).ToLowerInvariant() switch { ".epub" => InZip(file, line.To, w.Says, true), ".cbz" => InZip(file, line.To, w.Says, false), _ => InAudio(file, line.To, w.Says, files.Count > 1) };
                    if (!changed) continue; db.FileSteps.Add(line);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Xml.XmlException or TagLib.CorruptFileException or TagLib.UnsupportedFormatException) { ok = false; line.Error = ex.Message.OneLine(300); line.Undone = true; db.FileSteps.Add(line); }
                await db.SaveChangesAsync();
            }
            if (ok) done++; else failed++; await Courtesy.GiveWayAsync(CancellationToken.None);
        }
        log.LogInformation("{By} wrote in {Done} books, {Failed} could not be", by, done, failed); return (batch, done, failed);
    }

    private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";
    /// <summary>In an EPUB, its page of information; in a CBZ, its ComicInfo.xml. The rest is copied as it is, looked at, and only then takes the place of the file.</summary>
    private static bool InZip(string file, string keep, Dictionary<string, string> says, bool epub)
    {
        byte[]? old; string name; byte[] now;
        using (var zip = ZipFile.OpenRead(file))
        {
            if (epub)
            {
                using var cs = (zip.GetEntry("META-INF/container.xml") ?? throw new InvalidDataException("container.xml")).Open(); name = Xml.Load(cs).Descendants().First(e => e.Name.LocalName == "rootfile").Attribute("full-path")!.Value;
                old = Read(zip.GetEntry(name) ?? throw new InvalidDataException(name)); using var ms = new MemoryStream(old); now = Opf(Xml.Load(ms), says);
            }
            else { var e = zip.Entries.FirstOrDefault(x => x.FullName.Equals("ComicInfo.xml", StringComparison.OrdinalIgnoreCase)); name = e?.FullName ?? "ComicInfo.xml"; old = e == null ? null : Read(e); now = Comic(old, says); }
        }
        if (old != null && old.AsSpan().SequenceEqual(now)) return false;
        using (var k = new BinaryWriter(File.Create(keep))) { k.Write(name); k.Write(old?.Length ?? -1); if (old != null) k.Write(old); }
        Swap(file, name, now); return true;
    }
    private static byte[] Read(ZipArchiveEntry e) { using var s = e.Open(); using var ms = new MemoryStream(); s.CopyTo(ms); return ms.ToArray(); }

    /// <summary>The same archive with one entry changed (null: without it), next to the file, then in its place.</summary>
    private static void Swap(string file, string name, byte[]? data)
    {
        var part = file + ".part"; int before, after = 0;
        try
        {
            using (var from = ZipFile.OpenRead(file)) using (var to = new ZipArchive(File.Create(part), ZipArchiveMode.Create))
            {
                before = from.Entries.Count; var had = false;
                void Put(string n, byte[] d) { using var s = to.CreateEntry(n, CompressionLevel.Optimal).Open(); s.Write(d); }
                foreach (var e in from.Entries)
                {
                    if (e.FullName == name) { had = true; if (data != null) Put(name, data); continue; }
                    // Pictures and the first entry of an EPUB stay as they are: not packed.
                    var raw = e.CompressedLength == e.Length; var n = to.CreateEntry(e.FullName, raw ? CompressionLevel.NoCompression : CompressionLevel.Optimal); n.LastWriteTime = e.LastWriteTime; if (e.FullName.EndsWith('/')) continue; using var a = e.Open(); using var b = n.Open(); a.CopyTo(b);
                }
                if (!had && data != null) { Put(name, data); before++; } else if (had && data == null) before--;
            }
            using (var check = ZipFile.OpenRead(part)) { after = check.Entries.Count; foreach (var e in check.Entries.Where(e => e.FullName == name)) Read(e); }
            if (after != before) throw new InvalidDataException("La copie n'est pas complète.");
            File.Replace(part, file, null);
        }
        finally { if (File.Exists(part)) File.Delete(part); }
    }

    private static byte[] Opf(XDocument doc, Dictionary<string, string> says)
    {
        var root = doc.Root!; var meta = root.Elements().First(e => e.Name.LocalName == "metadata"); var opf = root.Name.Namespace;
        void One(string n, string? v) { if (v == null) return; if (meta.Elements(Dc + n).FirstOrDefault() is { } e) e.Value = v; else meta.Add(new XElement(Dc + n, v)); }
        One("title", says.GetValueOrDefault("title")); One("description", says.GetValueOrDefault("summary")); One("publisher", says.GetValueOrDefault("publisher")); One("language", says.GetValueOrDefault("language"));
        if (says.TryGetValue("year", out var y) && Scanning.Opf.Year(meta.Element(Dc + "date")?.Value)?.ToString() != y) One("date", y);
        List<string> Split(string k) => [.. (says.GetValueOrDefault(k) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        var authors = Split("authors"); if (authors.Count > 0 && !Scanning.Opf.Authors(meta).SequenceEqual(authors))
        {
            // Those who are said to be something else (translator, artist) stay.
            var refined = meta.Elements(opf + "meta").Where(m => (string?)m.Attribute("property") == "role" && m.Value.Trim() != "aut").Select(m => ((string?)m.Attribute("refines"))?.TrimStart('#')).ToHashSet();
            var gone = meta.Elements(Dc + "creator").Where(c => ((string?)c.Attributes().FirstOrDefault(a => a.Name.LocalName == "role") ?? "aut") == "aut" && !refined.Contains((string?)c.Attribute("id") ?? "-")).ToList(); var ids = gone.Select(c => "#" + (string?)c.Attribute("id")).ToHashSet();
            foreach (var m in meta.Elements(opf + "meta").Where(m => ids.Contains((string?)m.Attribute("refines") ?? "")).ToList()) m.Remove(); foreach (var c in gone) c.Remove(); foreach (var a in authors) meta.Add(new XElement(Dc + "creator", a));
        }
        var genres = Split("genres"); if (genres.Count > 0) { meta.Elements(Dc + "subject").Remove(); foreach (var g in genres) meta.Add(new XElement(Dc + "subject", g)); }
        if (says.TryGetValue("isbn", out var isbn) && !meta.Elements(Dc + "identifier").Any(e => e.Value.Replace("-", "").Contains(isbn))) meta.Add(new XElement(Dc + "identifier", "urn:isbn:" + isbn));
        void Named(string n, string? v) { if (v == null) return; if (meta.Elements(opf + "meta").FirstOrDefault(m => (string?)m.Attribute("name") == n) is { } e) e.SetAttributeValue("content", v); else meta.Add(new XElement(opf + "meta", new XAttribute("name", n), new XAttribute("content", v))); }
        if (says.TryGetValue("series", out var s)) { Named("calibre:series", s); Named("calibre:series_index", says.GetValueOrDefault("number")); }
        using var ms = new MemoryStream(); using (var w = System.Xml.XmlWriter.Create(ms, new() { Encoding = new UTF8Encoding(false), Indent = true })) doc.Save(w); return ms.ToArray();
    }

    private static byte[] Comic(byte[]? old, Dictionary<string, string> says)
    {
        XDocument doc; if (old != null) { using var o = new MemoryStream(old); doc = Xml.Load(o); } else doc = new(new XElement("ComicInfo")); var root = doc.Root!;
        foreach (var (from, to) in new[] { ("title", "Title"), ("series", "Series"), ("number", "Number"), ("summary", "Summary"), ("authors", "Writer"), ("genres", "Genre"), ("publisher", "Publisher"), ("year", "Year"), ("language", "LanguageISO") })
            if (says.TryGetValue(from, out var v)) { if (root.Elements().FirstOrDefault(e => e.Name.LocalName == to) is { } e) e.Value = v; else root.Add(new XElement(to, v)); }
        using var ms = new MemoryStream(); using (var w = System.Xml.XmlWriter.Create(ms, new() { Encoding = new UTF8Encoding(false), Indent = true })) doc.Save(w); return ms.ToArray();
    }

    /// <summary>The labels of a recording: the sound is not touched. A copy of the labels as they were is kept.</summary>
    private static bool InAudio(string file, string keep, Dictionary<string, string> says, bool several)
    {
        using var f = TagLib.File.Create(file); var t = f.Tag; string? G(string k) => says.GetValueOrDefault(k); string[] L(string k) => (G(k) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var was = new Dictionary<string, string[]?> { ["title"] = [t.Title ?? ""], ["album"] = [t.Album ?? ""], ["performers"] = t.Performers, ["albumArtists"] = t.AlbumArtists, ["composers"] = t.Composers, ["genres"] = t.Genres, ["year"] = [t.Year.ToString()], ["comment"] = [t.Comment ?? ""] };
        // One file of a book in several is a chapter: it keeps its title.
        if (!several && G("title") is { } title) t.Title = title; if (G("title") is { } album) t.Album = album; if (L("authors") is { Length: > 0 } a) { t.AlbumArtists = a; t.Performers = a; } if (L("narrators") is { Length: > 0 } n) t.Composers = n; if (L("genres") is { Length: > 0 } g) t.Genres = g; if (uint.TryParse(G("year"), out var y)) t.Year = y; if (G("summary") is { } s) t.Comment = s;
        var now = new[] { t.Title ?? "", t.Album ?? "", string.Join("|", t.Performers), string.Join("|", t.AlbumArtists), string.Join("|", t.Composers), string.Join("|", t.Genres), t.Year.ToString(), t.Comment ?? "" };
        if (now.SequenceEqual(was.Values.Select(v => string.Join("|", v ?? [])))) return false;
        File.WriteAllText(keep, JsonSerializer.Serialize(was)); f.Save(); return true;
    }

    // ================================================================== back

    public async Task<(int Done, int Failed)> UndoAsync(string batch)
    {
        int done = 0, failed = 0; await using var db = await dbf.CreateDbContextAsync(); var roots = await RootsAsync(db);
        foreach (var s in await db.FileSteps.Where(s => s.Batch == batch && !s.Undone).OrderByDescending(s => s.Id).ToListAsync())
        {
            try
            {
                if (s.Kind == "move") { if (!File.Exists(s.To) && !Directory.Exists(s.To)) throw new IOException("Le fichier n'est plus là où on l'avait mis."); Directory.CreateDirectory(Path.GetDirectoryName(s.From)!); Move(s.To, s.From); Tidy(Path.GetDirectoryName(s.To)!, roots); }
                else if (Path.GetExtension(s.From).ToLowerInvariant() is ".epub" or ".cbz") { using var k = new BinaryReader(File.OpenRead(s.To)); var name = k.ReadString(); var n = k.ReadInt32(); Swap(s.From, name, n < 0 ? null : k.ReadBytes(n)); }
                else
                {
                    var was = JsonSerializer.Deserialize<Dictionary<string, string[]>>(await File.ReadAllTextAsync(s.To))!; using var f = TagLib.File.Create(s.From); var t = f.Tag; string? O(string k) => was[k][0] is { Length: > 0 } v ? v : null;
                    t.Title = O("title"); t.Album = O("album"); t.Performers = was["performers"]; t.AlbumArtists = was["albumArtists"]; t.Composers = was["composers"]; t.Genres = was["genres"]; t.Year = uint.Parse(was["year"][0]); t.Comment = O("comment"); f.Save();
                }
                s.Undone = true; s.Error = null; done++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or TagLib.CorruptFileException) { s.Error = ex.Message.OneLine(300); failed++; }
            await db.SaveChangesAsync();
        }
        return (done, failed);
    }
}

public static class FileToolEndpoints
{
    public static void MapFileTools(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin/files").RequireAuthorization("admin");
        IResult Off() => Results.Json(new { error = "Les outils de fichiers sont éteints. Allumez-les d'abord." }, statusCode: 409);
        admin.MapGet("/", async (AppDb db, FileTools tools, SettingsService settings, CancellationToken ct) => new
        {
            on = tools.On, words = Names.Words, models = Enum.GetValues<LibraryKind>().Where(k => k != LibraryKind.Podcast).ToDictionary(k => k.ToString().ToLowerInvariant(), k => new { now = Names.Of(k, settings), usual = Names.Default(k) }),
            batches = (await db.FileSteps.AsNoTracking().GroupBy(s => s.Batch).Select(g => new { batch = g.Key, at = g.Min(s => s.At), by = g.Max(s => s.By), kind = g.Max(s => s.Kind), files = g.Count(), undone = g.Count(s => s.Undone && s.Error == null), errors = g.Count(s => s.Error != null), first = g.Min(s => s.From) }).ToListAsync(ct)).OrderByDescending(b => b.at).Take(30),
        });
        admin.MapPost("/names/look", async (FilesInput input, FileTools tools, CancellationToken ct) =>
        {
            var (error, steps, root) = await tools.LookAsync(input, ct); if (error != null) return Results.BadRequest(new { error });
            return Results.Ok(new { root, total = steps.Count, ready = steps.Count(s => s.Problem == null), problems = steps.Count(s => s.Problem != null), steps = steps.OrderBy(s => s.Problem == null).Take(400), seal = FileTools.Seal(steps) });
        });
        // The seal is that of the list that was looked at: if anything changed since, it is looked at again.
        admin.MapPost("/names/do", async (FilesInput input, HttpContext ctx, FileTools tools, ScanQueue scans, CancellationToken ct) =>
        {
            if (!tools.On) return Off(); var (error, steps, _) = await tools.LookAsync(input, ct); if (error != null) return Results.BadRequest(new { error });
            if (FileTools.Seal(steps) != input.Seal) return Results.Json(new { error = "Quelque chose a changé depuis l'aperçu. Regardez de nouveau." }, statusCode: 409);
            var r = await tools.RenameAsync(steps, ctx.User.Identity?.Name ?? "?"); scans.Enqueue(input.LibraryId, false); return Results.Ok(new { r.Batch, r.Done, r.Failed });
        });
        admin.MapPost("/inside/look", async (FilesInput input, FileTools tools, CancellationToken ct) => { var all = await tools.LookInsideAsync(input, ct); return new { total = all.Count, ready = all.Count(w => w.Problem == null), some = all.Where(w => w.Problem == null).Take(60), others = all.Where(w => w.Problem != null).GroupBy(w => Path.GetExtension(w.File).ToLowerInvariant()).Select(g => new { ext = g.Key, n = g.Count() }) }; });
        admin.MapPost("/inside/do", async (FilesInput input, HttpContext ctx, FileTools tools, ScanQueue scans) =>
        {
            if (!tools.On) return Off(); if (input.Items is not { Count: > 0 and <= 2000 }) return Results.BadRequest(new { error = "Choisissez des livres, 2000 au plus." });
            var r = await tools.WriteAsync(input, ctx.User.Identity?.Name ?? "?"); scans.Enqueue(input.LibraryId, false); return Results.Ok(new { r.Batch, r.Done, r.Failed });
        });
        admin.MapPost("/undo/{batch}", async (string batch, FileTools tools, AppDb db, ScanQueue scans, CancellationToken ct) =>
        {
            var libs = await db.FileSteps.Where(s => s.Batch == batch && s.ItemId != null).Join(db.Items, s => s.ItemId, i => i.Id, (s, i) => i.LibraryId).Distinct().ToListAsync(ct); var r = await tools.UndoAsync(batch); foreach (var l in libs) scans.Enqueue(l, false); return Results.Ok(new { r.Done, r.Failed });
        });
    }
}
