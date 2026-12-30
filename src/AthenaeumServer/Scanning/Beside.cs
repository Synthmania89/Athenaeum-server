using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Athenaeum.Plugins;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using Microsoft.EntityFrameworkCore;
using Group = AthenaeumServer.Data.Group;

namespace AthenaeumServer.Scanning;

/// <summary>A picture that is next to a book, and where it came from.</summary>
public sealed record BesidePicture
{
    public string File { get; init; } = "";
    public string? Key { get; init; }
    public long Size { get; init; }
    public string? Blurhash { get; init; }
    public float? Aspect { get; init; }
    public string? Provider { get; init; }
    public string? Url { get; init; }
    public string? Page { get; init; }
    public string? Author { get; init; }
    public string? License { get; init; }
    public string? LicenseUrl { get; init; }
}

/// <summary>What the server knows of a series or of a book, as it is written in the ".info" file next to it. JSON, in plain words, so that anybody can read it.</summary>
public sealed record BesideInfo
{
    /// <summary>Version of the format. It also says that the file is ours: others use the same extension.</summary>
    public int Athenaeum { get; init; }
    /// <summary>"series", "book", or "folder" for a collection or an author that has a folder.</summary>
    public string Kind { get; init; } = "";
    /// <summary>"comic", "manga", "book", "audiobook" or "podcast".</summary>
    public string Library { get; init; } = "";
    /// <summary>Name of the file, or of the folder, it speaks of.</summary>
    public string? File { get; init; }
    public string? Title { get; init; }
    public string? OriginalTitle { get; init; }
    public string? Saga { get; init; }
    public double? SagaNumber { get; init; }
    public double? Number { get; init; }
    public string? NumberLabel { get; init; }
    public string? NumberKind { get; init; }
    public bool? Special { get; init; }
    public string? Summary { get; init; }
    public string[]? Authors { get; init; }
    public string[]? Artists { get; init; }
    public string[]? Narrators { get; init; }
    public string[]? Studios { get; init; }
    public string[]? Guests { get; init; }
    public string[]? Genres { get; init; }
    public string[]? Tags { get; init; }
    public string? Publisher { get; init; }
    public string? Language { get; init; }
    public string? Isbn { get; init; }
    public int? Year { get; init; }
    public DateTime? Published { get; init; }
    public string? Status { get; init; }
    public string? AgeRating { get; init; }
    public double? Rating { get; init; }
    public string? Origin { get; init; }
    public bool? LongStrip { get; init; }
    public string? ReadingMode { get; init; }
    /// <summary>"series", "saga" or "trilogy", when somebody said so.</summary>
    public string? Form { get; init; }
    public Dictionary<string, string>? Ids { get; init; }
    /// <summary>Field to the source it was taken from.</summary>
    public Dictionary<string, string>? Sources { get; init; }
    public string[]? Locked { get; init; }
    public bool? Custom { get; init; }
    public DateTime? Found { get; init; }
    public DateTime? Added { get; init; }
    /// <summary>"cover", "backdrop", "banner", "poster".</summary>
    public Dictionary<string, BesidePicture>? Pictures { get; init; }
}

/// <summary>
/// What is known of a book is also kept next to it: a ".info" file, and the pictures that were chosen. A library that is added again, on this server or on
/// another one, finds everything there without asking any source. The files of the collection itself are never changed.
/// </summary>
public static partial class Beside
{
    public const string Extension = ".info";
    public static readonly string[] Kinds = ["cover", "backdrop", "banner", "poster"];
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip };

    // ------------------------------------------------------------------ names

    /// <summary>Where the files of one entry go: "…/Dune/" and "series." make "series.info" and "series.cover.webp".</summary>
    public sealed record Place(string Folder, string Prefix)
    {
        public string Info => Path.Combine(Folder, Prefix.TrimEnd('.') + Extension);
        public string Picture(string kind) => Path.Combine(Folder, $"{Prefix}{kind}.webp");
    }

    [GeneratedRegex(@"^(?<of>.+)\.(?:cover|backdrop|banner|poster)\.webp$", RegexOptions.IgnoreCase)] private static partial Regex Named();
    /// <summary>One of the pictures written here: it is neither a page nor the cover that somebody put in the folder.</summary>
    public static bool IsPicture(string path) => Named().Match(Path.GetFileName(path)) is { Success: true } m && File.Exists(Path.Combine(Path.GetDirectoryName(path) ?? "", m.Groups["of"].Value + Extension));
    public static bool Is(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) || path.EndsWith(".beside-tmp", StringComparison.OrdinalIgnoreCase) || Named().IsMatch(Path.GetFileName(path));

    private static bool IsAudioFolder(ItemFormat format, string path) => format == ItemFormat.Audio && !AudioProbe.AudioExtensions.Contains(Path.GetExtension(path));

    /// <summary><paramref name="twin"/>: another book has the same name with another extension ("Dune.epub", "Dune.pdf").</summary>
    public static Place OfItem(ItemFormat format, string path, bool twin = false)
    {
        if (IsAudioFolder(format, path)) return new(path, "book.");
        var folder = Path.GetDirectoryName(path)!;
        return new(folder, (twin || format == ItemFormat.ImageFolder ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path)) + ".");
    }

    /// <summary><paramref name="book"/>: the path of its first book, for a series that has no folder of its own.</summary>
    public static Place OfSeries(string groupKey, string folder, ItemFormat format, string book)
    {
        static string Name(string key) => Podcasts.FeedReader.FileName(key[(key.IndexOf(':') + 1)..].Replace('/', ' '));
        // Loose files at the top of the library, grouped by their names or alone; or grouped by what is written inside them.
        if (groupKey.StartsWith("file:")) return new(Path.GetDirectoryName(book)!, Path.GetFileNameWithoutExtension(book) + ".series.");
        if (groupKey.StartsWith("name:")) return new(Path.GetDirectoryName(book)!, Name(groupKey) + ".series.");
        // The page of a saga whose books are each in their own folder is written in the one that holds them all.
        if (groupKey.StartsWith("meta:") || groupKey.StartsWith(LibraryScanner.SagaPrefix)) return new(folder, Name(groupKey) + ".series.");
        // A folder of pictures holds pages, and nothing else.
        return format == ItemFormat.ImageFolder && Same(folder, book) ? new(Path.GetDirectoryName(folder)!, Path.GetFileName(folder) + ".series.") : new(folder, "series.");
    }
    /// <summary>A collection, or the folder of an author: "folder.info" in it.</summary>
    public static Place OfFolder(string folder) => new(folder, "folder.");
    private static bool Same(string a, string b) => string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);

    // ------------------------------------------------------------------ reading

    public static BesideInfo? Read(string path)
    {
        try
        {
            var f = new FileInfo(path);
            if (!f.Exists || f.Length > 4_000_000) return null;
            return JsonSerializer.Deserialize<BesideInfo>(File.ReadAllBytes(path), Json) is { Athenaeum: > 0 } i ? i : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException) { return null; }
    }

    public static (BesideInfo Info, string Folder)? ForItem(Candidate c, LibraryKind kind)
    {
        foreach (var twin in new[] { true, false })
        {
            var place = OfItem(c.Format, c.Path, twin);
            if (Read(place.Info) is not { Kind: "book" } i || !i.Library.Equals(kind.ToString(), StringComparison.OrdinalIgnoreCase)) continue;
            // "Dune.info" speaks of "Dune.epub", which is there too: not of this "Dune.pdf".
            if (c.Format is not (ItemFormat.Audio or ItemFormat.ImageFolder) && i.File != null && !Path.GetExtension(i.File).Equals(Path.GetExtension(c.Path), StringComparison.OrdinalIgnoreCase)
                && File.Exists(Path.Combine(place.Folder, Path.GetFileNameWithoutExtension(c.Path) + Path.GetExtension(i.File)))) continue;
            return (i, place.Folder);
        }
        return null;
    }

    public static (BesideInfo Info, string Folder)? ForSeries(string groupKey, Candidate c, LibraryKind kind)
    {
        var place = OfSeries(groupKey, c.SeriesFolder, c.Format, c.Path);
        return Read(place.Info) is { Kind: "series" } i && i.Library.Equals(kind.ToString(), StringComparison.OrdinalIgnoreCase) ? (i, place.Folder) : null;
    }

    /// <summary>What somebody wrote on a collection, or on the folder of an author, that is new here.</summary>
    public static void Fill(Group g, ImageService images)
    {
        var place = OfFolder(g.FolderPath);
        if (Read(place.Info) is not { Kind: "folder", Locked: { } locked } i) return;
        if (locked.Contains("name") && i.Title is { Length: > 0 and <= 200 } name) g.Name = name; else locked = [.. locked.Where(l => l != "name")];
        g.Summary = i.Summary;
        g.CoverKey = Take(i, place.Folder, "cover", images)?.Key; g.BackdropKey = Take(i, place.Folder, "backdrop", images)?.Key;
        g.LockedFields = string.Join(',', locked.Where(l => l is "name" or "summary" || (l == "cover" && g.CoverKey != null) || (l == "backdrop" && g.BackdropKey != null)));
    }

    private static string? Join(string[]? list) => list is { Length: > 0 } ? string.Join(", ", list) : null;
    private static string Text(Dictionary<string, string>? map) => map is { Count: > 0 } ? JsonSerializer.Serialize(map) : "{}";
    private static double? Fair(double? rating) => rating is >= 0 and <= 10 ? rating : null;

    /// <summary>A picture that is next to a book goes where the server serves its pictures from. Null: it is not there, or not a picture.</summary>
    public static ThumbResult? Take(BesideInfo info, string folder, string kind, ImageService images)
    {
        if (info.Pictures?.GetValueOrDefault(kind) is not { } p || p.File.Length == 0) return null;
        try
        {
            var f = new FileInfo(Path.Combine(folder, Path.GetFileName(p.File)));
            if (!f.Exists || f.Length > 60_000_000) return null;
            // Replaced by hand: it is another picture, with another address.
            var same = p.Size == f.Length && p.Key is { Length: 20 } k && k.All(char.IsAsciiHexDigitLower);
            var key = same ? p.Key! : ImageService.KeyFor($"{f.FullName}|{f.Length}:{f.LastWriteTimeUtc.Ticks}|beside");
            if (same && p.Blurhash != null && p.Aspect is > 0 and var aspect && images.Resolve(key, 1) != null) return new(key, p.Blurhash, aspect);
            return images.Generate(File.ReadAllBytes(f.FullName), key, sizes: Metadata.MetadataService.Sizes(KindOf(kind)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
    public static ImageKind KindOf(string kind) => kind switch { "backdrop" => ImageKind.Backdrop, "banner" => ImageKind.Banner, "poster" => ImageKind.Poster, _ => ImageKind.Cover };

    /// <summary>Gives a book that is new here what was known of it.</summary>
    public static void Fill(Item i, BesideInfo info, ThumbResult? cover)
    {
        (i.Title, i.Saga, i.SagaNumber, i.Summary) = (info.Title ?? i.Title, info.Saga, info.SagaNumber, info.Summary);
        (i.Number, i.NumberLabel, i.NumberKind) = (info.Number, info.NumberLabel, Enum.TryParse<NumberKind>(info.NumberKind, true, out var nk) ? nk : NumberKind.None);
        i.IsSpecial = info.Special ?? false;
        (i.Authors, i.Artists, i.Narrators, i.Guests) = (Join(info.Authors), Join(info.Artists), Join(info.Narrators), Join(info.Guests));
        (i.Genres, i.Tags, i.Publisher, i.Language, i.Isbn, i.Year) = (Join(info.Genres), Join(info.Tags), info.Publisher, info.Language, info.Isbn ?? i.Isbn, info.Year);
        (i.AgeRating, i.Rating, i.PublishedAt) = (info.AgeRating, Fair(info.Rating), info.Published ?? i.PublishedAt);
        (i.ProviderIds, i.Sources, i.LockedFields, i.Custom) = (Text(info.Ids), Text(info.Sources), string.Join(',', info.Locked ?? []), info.Custom ?? false);
        (i.MetadataFetchedAt, i.MetadataCheckedAt) = (info.Found, info.Found == null ? null : DateTime.UtcNow);
        if (i.Rating != null) i.RatingCheckedAt = DateTime.UtcNow;
        if (cover != null) (i.CoverKey, i.CoverBlurhash, i.CoverAspect, i.CoverLocked) = (cover.Key, cover.Blurhash, cover.Aspect, true);
    }

    public static void Fill(Series s, BesideInfo info, Func<string, ThumbResult?> picture)
    {
        if (info.Title is { Length: > 0 } name) (s.Name, s.SortName) = (name, NameParser.SortName(name));
        (s.OriginalName, s.Summary) = (info.OriginalTitle, info.Summary);
        (s.Authors, s.Artists, s.Narrators) = (Join(info.Authors), Join(info.Artists), Join(info.Narrators));
        (s.Genres, s.Tags, s.Publisher, s.Language, s.Year, s.Status) = (Join(info.Genres), Join(info.Tags), info.Publisher, info.Language, info.Year, info.Status);
        (s.AgeRating, s.Rating, s.Origin, s.LongStrip, s.ReadingMode) = (info.AgeRating, Fair(info.Rating), info.Origin, info.LongStrip, info.ReadingMode);
        (s.Studios, s.Form) = (Join(info.Studios) ?? s.Studios, info.Form is "series" or "saga" or "trilogy" ? info.Form : null);
        (s.ProviderIds, s.Sources, s.LockedFields, s.Custom) = (Text(info.Ids), Text(info.Sources), string.Join(',', info.Locked ?? []), info.Custom ?? false);
        (s.MetadataFetchedAt, s.MetadataCheckedAt) = (info.Found, info.Found == null ? null : DateTime.UtcNow);
        if (s.Rating != null) s.RatingCheckedAt = DateTime.UtcNow;
        if (picture("cover") is { } c) (s.CoverKey, s.CoverBlurhash, s.CoverAspect, s.CoverLocked) = (c.Key, c.Blurhash, c.Aspect, true);
        if (picture("backdrop") is { } b) (s.BackdropKey, s.BackdropBlurhash, s.BackdropSource, s.BackdropCheckedAt) = (b.Key, b.Blurhash, info.Pictures!["backdrop"].Provider is { } p and not "upload" and not "link" && info.Custom != true ? p : "chosen", DateTime.UtcNow);
        if (picture("banner") is { } strip) s.BannerKey = strip.Key;
        if (picture("poster") is { } tall) s.PosterKey = tall.Key;
    }

    // ------------------------------------------------------------------ writing

    private static string[]? List(string? names) => string.IsNullOrWhiteSpace(names) ? null : names.Split(", ", StringSplitOptions.RemoveEmptyEntries);
    private static Dictionary<string, string>? Map(string json) => Metadata.MetadataService.ParseIds(json) is { Count: > 0 } m ? m.OrderBy(x => x.Key).ToDictionary() : null;
    private static string[]? Locks(string locked) => locked.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is { Length: > 0 } l ? l : null;

    public static BesideInfo Of(Item i, LibraryKind kind, Dictionary<string, BesidePicture>? pictures) => new()
    {
        Athenaeum = 1, Kind = "book", Library = kind.ToString().ToLowerInvariant(), File = Path.GetFileName(i.Path), Title = i.Title, Saga = i.Saga, SagaNumber = i.SagaNumber,
        Number = i.Number, NumberLabel = i.NumberLabel, NumberKind = i.NumberKind == Data.NumberKind.None ? null : i.NumberKind.ToString().ToLowerInvariant(), Special = i.IsSpecial ? true : null, Summary = i.Summary,
        Authors = List(i.Authors), Artists = List(i.Artists), Narrators = List(i.Narrators), Guests = List(i.Guests), Genres = List(i.Genres), Tags = List(i.Tags), Publisher = i.Publisher, Language = i.Language, Isbn = i.Isbn, Year = i.Year,
        Published = i.PublishedAt, AgeRating = i.AgeRating, Rating = i.Rating, Ids = Map(i.ProviderIds), Sources = Map(i.Sources), Locked = Locks(i.LockedFields), Custom = i.Custom ? true : null, Found = i.MetadataFetchedAt, Added = i.AddedAt, Pictures = pictures,
    };

    public static BesideInfo Of(Series s, LibraryKind kind, Dictionary<string, BesidePicture>? pictures) => new()
    {
        Athenaeum = 1, Kind = "series", Library = kind.ToString().ToLowerInvariant(), Title = s.Name, OriginalTitle = s.OriginalName, Summary = s.Summary, Authors = List(s.Authors), Artists = List(s.Artists), Narrators = List(s.Narrators), Studios = List(s.Studios), Form = s.Form,
        Genres = List(s.Genres), Tags = List(s.Tags), Publisher = s.Publisher, Language = s.Language, Year = s.Year, Status = s.Status, AgeRating = s.AgeRating, Rating = s.Rating, Origin = s.Origin, LongStrip = s.LongStrip, ReadingMode = s.ReadingMode,
        Ids = Map(s.ProviderIds), Sources = Map(s.Sources), Locked = Locks(s.LockedFields), Custom = s.Custom ? true : null, Found = s.MetadataFetchedAt, Added = s.AddedAt, Pictures = pictures,
    };

    public static BesideInfo Of(Group g, LibraryKind kind, Dictionary<string, BesidePicture>? pictures) => new()
    {
        Athenaeum = 1, Kind = "folder", Library = kind.ToString().ToLowerInvariant(), Title = g.Name, Summary = g.Summary, Locked = Locks(g.LockedFields), Added = g.AddedAt, Pictures = pictures,
    };

    public static byte[] Bytes(BesideInfo info) => JsonSerializer.SerializeToUtf8Bytes(info, Json);

    // Series where something changed, for the service that writes.
    internal static readonly ConcurrentDictionary<int, byte> Changed = new();
    internal static readonly SemaphoreSlim Bell = new(0);
    internal static volatile bool Whole, Folders;
    public static void Ring(IEnumerable<int> series) { var any = false; foreach (var s in series) { Changed[s] = 0; any = true; } if (any && Bell.CurrentCount == 0) Bell.Release(); }
    /// <summary>The collections and the folders of authors are gone over: there are few of them.</summary>
    public static void RingFolders() { Folders = true; if (Bell.CurrentCount == 0) Bell.Release(); }
    /// <summary>Every library is gone over: after a scan, or when the choice of a library changed.</summary>
    public static void RingAll() { Whole = true; if (Bell.CurrentCount == 0) Bell.Release(); }
}

/// <summary>Writes the ".info" files and the pictures, a few seconds after something changed. Only what is different is written.</summary>
public class BesideService(IDbContextFactory<AppDb> dbf, ImageService images, ScanStatus scan, ILogger<BesideService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(Environment.GetEnvironmentVariable("ATHENAEUM_BESIDE_DELAY") is { } d && int.TryParse(d, out var s) ? s : 90), ct);
            Beside.Whole = true;
            while (true)
            {
                try
                {
                    // Until it is quiet: a search for metadata writes the same series several times.
                    for (var n = 0; n < 12 && await Beside.Bell.WaitAsync(TimeSpan.FromSeconds(3), ct); n++) { }
                    while (scan.LibraryId != null) await Task.Delay(TimeSpan.FromSeconds(3), ct);
                    await Background.Desk.TurnAsync(Background.Desk.Beside, ct);
                    if (Beside.Whole) { Beside.Whole = false; Beside.Folders = true; Beside.Changed.Clear(); await AllAsync(ct); }
                    else if (!Beside.Changed.IsEmpty)
                    {
                        var ids = Beside.Changed.Keys.ToArray();
                        foreach (var id in ids) Beside.Changed.TryRemove(id, out _);
                        await WriteAsync(ids, ct);
                    }
                    if (Beside.Folders) { Beside.Folders = false; await FoldersAsync(ct); }
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "Writing next to the books failed"); Background.Desk.Fail(Background.Desk.Beside, "", ex.Message); }
                if (!Beside.Whole && !Beside.Folders && Beside.Changed.IsEmpty && !await Beside.Bell.WaitAsync(TimeSpan.FromHours(24), ct)) Beside.Whole = true;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    public async Task AllAsync(CancellationToken ct)
    {
        List<int> ids;
        await using (var db = await dbf.CreateDbContextAsync(ct))
        {
            ids = await db.Series.Where(s => s.Library!.KeepBeside).OrderBy(s => s.LibraryId).ThenBy(s => s.Id).Select(s => s.Id).ToListAsync(ct);
            // The library was taken off the server, or the book off the disk. Its file may only be away for a moment: a month before what was written of it goes too.
            var month = DateTime.UtcNow.AddDays(-30);
            foreach (var n in await db.BesideNotes.Where(n => n.At < month && ((n.Owner.StartsWith("i") && !db.Items.Any(i => "i" + i.Id == n.Owner)) || (n.Owner.StartsWith("s") && !db.Series.Any(s => "s" + s.Id == n.Owner)))).ToListAsync(ct))
            {
                var info = n.Files.Split('\n').FirstOrDefault(f => f.EndsWith(Beside.Extension));
                if (n.Owner[0] == 'i' && info != null && Beside.Read(info)?.File is { } file && Directory.Exists(Path.GetDirectoryName(info)) && !File.Exists(Path.Combine(Path.GetDirectoryName(info)!, file)) && !Directory.Exists(Path.Combine(Path.GetDirectoryName(info)!, file))) Remove(n.Files.Split('\n'));
                db.BesideNotes.Remove(n);
            }
            await db.SaveChangesAsync(ct);
        }
        await WriteAsync(ids, ct);
    }

    private async Task WriteAsync(IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var closed = new Dictionary<int, string>(); var open = new HashSet<int>(); var written = 0;
        foreach (var some in ids.Chunk(60))
        {
            await using var db = await dbf.CreateDbContextAsync(ct);
            var all = await db.Series.AsNoTracking().Include(s => s.Library).Include(s => s.Items).Where(s => some.Contains(s.Id) && s.Library!.KeepBeside).ToListAsync(ct);
            var owners = all.SelectMany(s => s.Items.Select(i => $"i{i.Id}").Append($"s{s.Id}")).ToList(); var notes = new Dictionary<string, BesideNote>();
            foreach (var part in owners.Chunk(500)) foreach (var n in await db.BesideNotes.Where(n => part.Contains(n.Owner)).ToListAsync(ct)) notes[n.Owner] = n;
            var keys = all.SelectMany(s => s.Items.Select(i => i.CoverLocked ? i.CoverKey : null).Concat([s.CoverKey, s.BackdropKey, s.BannerKey, s.PosterKey])).OfType<string>().Distinct().ToList(); var credits = new Dictionary<string, Artwork>();
            foreach (var part in keys.Chunk(500)) foreach (var a in await db.Artworks.AsNoTracking().Where(a => part.Contains(a.Key)).ToListAsync(ct)) credits[a.Key] = a;

            foreach (var s in all)
            {
                ct.ThrowIfCancellationRequested();
                if (closed.ContainsKey(s.LibraryId) || s.Items.Count == 0) continue;
                await Background.Courtesy.GiveWayAsync(ct);
                try
                {
                    var kind = s.Library!.Kind; var books = s.Items.OrderBy(i => i.SortKey).ToList();
                    var twins = books.Where(i => i.Format is ItemFormat.Archive or ItemFormat.Pdf or ItemFormat.Epub).GroupBy(i => Path.ChangeExtension(i.Path, null), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).SelectMany(g => g.Skip(1)).Select(i => i.Id).ToHashSet();
                    var any = false;
                    foreach (var i in books)
                    {
                        // What the file itself says is in the file.
                        var cover = i.CoverLocked && i.CoverKey != null ? new Dictionary<string, (string Key, string? Hash, float? Aspect)> { ["cover"] = (i.CoverKey, i.CoverBlurhash, i.CoverAspect) } : [];
                        var known = cover.Count > 0 || i.MetadataFetchedAt != null || i.Custom || i.LockedFields.Length > 0;
                        any |= known;
                        if (Keep(db, notes, $"i{i.Id}", known, Beside.OfItem(i.Format, i.Path, twins.Contains(i.Id)), cover, credits, p => Beside.Of(i, kind, p))) written++;
                    }
                    var pictures = new Dictionary<string, (string Key, string? Hash, float? Aspect)>();
                    if (s.CoverLocked && s.CoverKey != null && books.All(i => i.CoverKey != s.CoverKey)) pictures["cover"] = (s.CoverKey, s.CoverBlurhash, s.CoverAspect);
                    if (!Metadata.MetadataService.NoBanner(s)) pictures["backdrop"] = (s.BackdropKey!, s.BackdropBlurhash, null);
                    if (s.BannerKey != null) pictures["banner"] = (s.BannerKey, null, null);
                    if (s.PosterKey != null) pictures["poster"] = (s.PosterKey, null, null);
                    foreach (var drawn in pictures.Where(p => credits.GetValueOrDefault(p.Value.Key)?.Generated == true).Select(p => p.Key).ToList()) pictures.Remove(drawn);
                    if (Keep(db, notes, $"s{s.Id}", pictures.Count > 0 || (any && books.Count > 1) || s.MetadataFetchedAt != null || s.Custom || s.LockedFields.Length > 0, Beside.OfSeries(s.GroupKey, s.FolderPath, books[0].Format, books[0].Path), pictures, credits, p => Beside.Of(s, kind, p))) written++;
                    open.Add(s.LibraryId);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // One folder that is closed is often all of them: the next pass tries again.
                    log.LogWarning("Nothing can be written next to the books of {Library}: {Message}", s.Library!.Name, ex.Message);
                    closed[s.LibraryId] = ex is UnauthorizedAccessException ? "Le serveur n'a pas le droit d'écrire dans ce dossier." : "Écriture impossible dans ce dossier : le disque est peut-être plein.";
                }
            }
            await db.SaveChangesAsync(ct);
        }
        await using (var db = await dbf.CreateDbContextAsync(ct))
        {
            foreach (var (id, why) in closed) await db.Libraries.Where(l => l.Id == id).ExecuteUpdateAsync(u => u.SetProperty(l => l.BesideError, why), ct);
            foreach (var id in open.Where(id => !closed.ContainsKey(id))) await db.Libraries.Where(l => l.Id == id && l.BesideError != null).ExecuteUpdateAsync(u => u.SetProperty(l => l.BesideError, (string?)null), ct);
        }
        if (written > 0) log.LogInformation("{Count} entries written next to the books", written);
    }

    /// <summary>The names, texts and pictures that somebody gave to collections and to the folders of authors.</summary>
    public async Task FoldersAsync(CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var kinds = await db.Libraries.Where(l => l.KeepBeside && l.BesideError == null).ToDictionaryAsync(l => l.Id, l => l.Kind, ct);
        var groups = (await db.Groups.AsNoTracking().ToListAsync(ct)).Where(g => kinds.ContainsKey(g.LibraryId)).ToList();
        var notes = await db.BesideNotes.Where(n => n.Owner.StartsWith("g")).ToDictionaryAsync(n => n.Owner, ct);
        var keys = groups.SelectMany(g => new[] { g.CoverKey, g.BackdropKey }).OfType<string>().Distinct().ToList();
        var credits = (await db.Artworks.AsNoTracking().Where(a => keys.Contains(a.Key)).ToListAsync(ct)).DistinctBy(a => a.Key).ToDictionary(a => a.Key);
        foreach (var g in groups.Where(g => g.LockedFields.Length > 0 || notes.ContainsKey($"g{g.Id}")))
        {
            var pictures = new Dictionary<string, (string Key, string? Hash, float? Aspect)>();
            if (g.CoverKey != null) pictures["cover"] = (g.CoverKey, null, null);
            if (g.BackdropKey != null) pictures["backdrop"] = (g.BackdropKey, null, null);
            try { Keep(db, notes, $"g{g.Id}", g.LockedFields.Length > 0, Beside.OfFolder(g.FolderPath), pictures, credits, p => Beside.Of(g, kinds[g.LibraryId], p)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.LogWarning("Nothing can be written in {Folder}: {Message}", g.Key, ex.Message); }
        }
        // A folder that is no collection any more keeps its file: it may be one again.
        var there = groups.Select(g => $"g{g.Id}").ToHashSet();
        db.BesideNotes.RemoveRange(notes.Values.Where(n => !there.Contains(n.Owner) && n.At < DateTime.UtcNow.AddDays(-30)));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Writes one entry when it changed. True: something was written.</summary>
    private bool Keep(AppDb db, Dictionary<string, BesideNote> notes, string owner, bool known, Beside.Place place, Dictionary<string, (string Key, string? Hash, float? Aspect)> pictures, Dictionary<string, Artwork> credits, Func<Dictionary<string, BesidePicture>?, BesideInfo> info)
    {
        var note = notes.GetValueOrDefault(owner);
        if (!known)
        {
            if (note == null) return false;
            Remove(note.Files.Split('\n')); db.BesideNotes.Remove(note);
            return false;
        }
        // A disk that is not there for now.
        if (!Directory.Exists(place.Folder)) return false;
        var list = new Dictionary<string, BesidePicture>(); var from = new Dictionary<string, string>();
        foreach (var (kind, p) in pictures)
        {
            if (images.Resolve(p.Key, 100_000) is not { } source) continue;
            var a = credits.GetValueOrDefault(p.Key);
            from[kind] = source;
            list[kind] = new() { File = Path.GetFileName(place.Picture(kind)), Key = p.Key, Size = new FileInfo(source).Length, Blurhash = p.Hash, Aspect = p.Aspect, Provider = a?.Provider, Url = a?.Url, Page = a?.Page, Author = a?.Author, License = a?.License, LicenseUrl = a?.LicenseUrl };
        }
        var bytes = Beside.Bytes(info(list.Count > 0 ? list : null));
        var files = from.Keys.Select(place.Picture).Append(place.Info).ToList();
        var digest = Convert.ToHexStringLower(SHA1.HashData([.. Encoding.UTF8.GetBytes(place.Info + "\n"), .. bytes]));
        if (note?.Digest == digest && files.All(File.Exists)) return false;
        // Somebody else's file has that name.
        if (File.Exists(place.Info) && Beside.Read(place.Info) == null && new FileInfo(place.Info).Length > 0) { log.LogInformation("{File} is not ours: left alone", place.Info); return false; }
        foreach (var (kind, source) in from)
        {
            var to = place.Picture(kind); var there = new FileInfo(to);
            if (there.Exists && there.Length == list[kind].Size && note?.Digest != null && Beside.Read(place.Info)?.Pictures?.GetValueOrDefault(kind)?.Key == list[kind].Key) continue;
            File.Copy(source, to + ".beside-tmp", true); File.Move(to + ".beside-tmp", to, true);
        }
        File.WriteAllBytes(place.Info + ".beside-tmp", bytes); File.Move(place.Info + ".beside-tmp", place.Info, true);
        if (note != null) Remove(note.Files.Split('\n').Except(files, StringComparer.OrdinalIgnoreCase));
        else db.BesideNotes.Add(note = new BesideNote { Owner = owner });
        (note.Digest, note.Files, note.At) = (digest, string.Join('\n', files), DateTime.UtcNow);
        return true;
    }

    /// <summary>Only what was written here goes.</summary>
    public static void Remove(IEnumerable<string> files)
    {
        // The pictures first: the ".info" says that they are ours.
        foreach (var f in files.Where(f => f.Length > 0).OrderBy(f => f.EndsWith(Beside.Extension)))
            try { if (File.Exists(f) && (f.EndsWith(Beside.Extension) ? Beside.Read(f) != null : Beside.IsPicture(f))) File.Delete(f); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* it stays */ }
    }

    /// <summary>A library that keeps nothing in its folders any more: what was written there goes.</summary>
    public async Task<int> ClearAsync(int libraryId, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var n = 0;
        var owners = (await db.Items.Where(i => i.LibraryId == libraryId).Select(i => i.Id).ToListAsync(ct)).Select(i => $"i{i}").Concat((await db.Series.Where(s => s.LibraryId == libraryId).Select(s => s.Id).ToListAsync(ct)).Select(s => $"s{s}")).Concat((await db.Groups.Where(g => g.LibraryId == libraryId).Select(g => g.Id).ToListAsync(ct)).Select(g => $"g{g}"));
        foreach (var some in owners.Chunk(500))
            foreach (var note in await db.BesideNotes.Where(x => some.Contains(x.Owner)).ToListAsync(ct)) { Remove(note.Files.Split('\n')); db.BesideNotes.Remove(note); n++; }
        await db.SaveChangesAsync(ct);
        return n;
    }
}
