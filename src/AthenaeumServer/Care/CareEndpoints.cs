using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using AthenaeumServer.Api;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using AthenaeumServer.Metadata;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Care;

public record RuleInput(string Field, List<string> From, List<string> To);
public record MergeInput(int Keep, List<int> Others);

/// <summary>The upkeep of the library: how it is, what is twice, how names are written, and what is broken. For administrators.</summary>
public static partial class CareEndpoints
{
    public static void MapCare(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin/care").RequireAuthorization("admin"); var o = app.ServiceProvider.GetRequiredService<AppOptions>();

        // ---------------- how it is
        admin.MapGet("/stats", async (AppDb db, CancellationToken ct, int? library = null) =>
        {
            var rows = await Rows(db, library).ToListAsync(ct);
            Dictionary<string, int> Count(IEnumerable<string?> values, int take = 40) => values.Where(v => !string.IsNullOrWhiteSpace(v)).GroupBy(v => v!, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).Take(take).ToDictionary(g => g.Key, g => g.Count());
            var first = rows.Count == 0 ? DateTime.UtcNow : rows.Min(r => r.Added); var months = new List<string>(); for (var d = new DateTime(first.Year, first.Month, 1); d <= DateTime.UtcNow; d = d.AddMonths(1)) months.Add(d.ToString("yyyy-MM"));
            var by = rows.GroupBy(r => r.Added.ToString("yyyy-MM")).ToDictionary(g => g.Key, g => (N: g.Count(), B: g.Sum(r => r.Size))); int n = 0; long b = 0; var growth = new List<object>();
            foreach (var m in months) { var x = by.GetValueOrDefault(m); n += x.N; b += x.B; growth.Add(new { month = m, added = x.N, books = n, bytes = b }); }
            var scores = rows.Select(Score).ToList();
            return new
            {
                books = rows.Count, bytes = rows.Sum(r => r.Size), hours = Math.Round(rows.Sum(r => r.Duration) / 3600), pages = rows.Sum(r => (long)r.Pages), growth,
                formats = rows.GroupBy(r => r.Kind + "|" + Ending(r)).Select(g => new { kind = g.Key.Split('|')[0], format = g.Key.Split('|')[1], n = g.Count(), bytes = g.Sum(r => r.Size) }).OrderByDescending(x => x.bytes),
                languages = Count(rows.Select(r => CatalogService.LanguageName(r.Language) ?? r.Language), 14), genres = Count(rows.SelectMany(r => NameParts(r.Genres)), 24), decades = rows.Where(r => r.Year is > 1000 and < 2200).GroupBy(r => r.Year!.Value / 10 * 10).OrderBy(g => g.Key).ToDictionary(g => g.Key.ToString(), g => g.Count()),
                authors = Count(rows.SelectMany(r => NameParts(r.Authors)), 12), publishers = Count(rows.Select(r => r.Publisher), 12),
                missing = Wants.ToDictionary(w => w.Key, w => rows.Count(r => w.Value(r) == false)), score = scores.Count == 0 ? 100 : Math.Round(scores.Average()), spread = Enumerable.Range(0, 10).Select(i => scores.Count(s => Math.Min(s / 10, 9) == i)),
            };
        });
        // Where to begin: the entries with the most to gain, the ones that are read first.
        admin.MapGet("/worst", async (AppDb db, CancellationToken ct, int? library = null, string? without = null, int offset = 0, int limit = 40) =>
        {
            var rows = await Rows(db, library).ToListAsync(ct); var opened = (await db.Progress.AsNoTracking().GroupBy(p => p.ItemId).Select(g => new { g.Key, n = g.Count() }).ToListAsync(ct)).ToDictionary(x => x.Key, x => x.n);
            var asked = without != null && Wants.TryGetValue(without, out var want) ? rows.Where(r => want(r) == false) : rows.Where(r => Score(r) < 85);
            var list = asked.Select(r => (r, s: Score(r))).OrderBy(x => x.s - Math.Min(20, opened.GetValueOrDefault(x.r.Id) * 5)).ThenBy(x => x.r.Name, NaturalComparer.Instance).ToList();
            return new { total = list.Count, items = list.Skip(Math.Max(0, offset)).Take(Math.Clamp(limit, 1, 200)).Select(x => new { x.r.Id, x.r.SeriesId, title = x.r.Title ?? x.r.Name, series = x.r.Name, x.r.Authors, cover = x.r.Cover, kind = x.r.Kind, score = x.s, wants = Wants.Where(w => w.Value(x.r) == false).Select(w => w.Key) }) };
        });

        // ---------------- what is twice
        admin.MapGet("/doubles", async (AppDb db, CancellationToken ct) => await DoublesAsync(db, ct));
        // One entry for two: the place, the readings, the notes and the lists of everybody go to the one that stays. Its file is left alone; so is the other.
        admin.MapPost("/merge", async (MergeInput input, AppDb db, UserService users, CancellationToken ct) =>
        {
            var keep = await db.Items.AsNoTracking().Include(i => i.Series).FirstOrDefaultAsync(i => i.Id == input.Keep, ct); var others = await db.Items.AsNoTracking().Where(i => input.Others.Contains(i.Id) && i.Id != input.Keep).ToListAsync(ct);
            if (keep == null || others.Count == 0) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct); int moved = 0;
            foreach (var o in others) moved += await MoveAsync(db, o, keep, ct);
            await tx.CommitAsync(ct); users.Invalidate();
            return Results.Ok(new { moved });
        });

        // ---------------- names
        admin.MapGet("/names/{field}", async (string field, AppDb db, CancellationToken ct) => field is not ("people" or "genres" or "tags" or "publisher") ? Results.NotFound()
            : Results.Ok(new { names = await NameRules.ListAsync(db, field, ct), rules = NameRules.All.Where(r => r.Field == field) }));
        // From several to one: they are the same. From one to several: it was two people. To none: never again.
        admin.MapPost("/names", async (RuleInput input, AppDb db, SettingsService settings, CancellationToken ct) =>
        {
            var to = input.To.Select(t => t.Trim().Replace(",", " ")).Where(t => t.Length is > 0 and < 120).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); var from = input.From.Select(f => f.Trim()).Where(f => f.Length > 0).Distinct().ToList();
            if (input.Field is not ("people" or "genres" or "tags" or "publisher") || from.Count == 0 || input.To.Count > 0 && to.Count == 0) return Results.BadRequest(new { error = "Il faut un nom." });
            // The same name in other letters: "tolkien" to "Tolkien" is a rule too, and it must not lead to itself for ever.
            var rules = NameRules.All.Where(r => !(r.Field == input.Field && from.Contains(r.From, StringComparer.OrdinalIgnoreCase))).Concat(from.Where(f => !(to.Count == 1 && to[0] == f)).Select(f => new NameRule(input.Field, f, to))).ToList();
            settings.Save(new Dictionary<string, string> { [NameRules.Setting] = NameRules.Write(rules) }); NameRules.Load(NameRules.Write(rules));
            return Results.Ok(new { changed = await NameRules.SweepAsync(db, input.Field, from, CancellationToken.None) });
        });
        admin.MapDelete("/names", (string field, string from, SettingsService settings) =>
        {
            var rules = NameRules.All.Where(r => !(r.Field == field && r.From.Equals(from, StringComparison.OrdinalIgnoreCase))).ToList();
            settings.Save(new Dictionary<string, string> { [NameRules.Setting] = NameRules.Write(rules) }); NameRules.Load(NameRules.Write(rules)); return Results.NoContent();
        });

        // ---------------- files that are gone, that cannot be read, and what is left behind
        admin.MapPost("/check", async (AppDb db, CancellationToken ct) => Results.Ok(await CheckAsync(db, o, ct)));
        admin.MapPost("/check/clean", async (AppDb db, CancellationToken ct) =>
        {
            var left = await LeftAsync(db, o, ct); long bytes = 0; var n = 0;
            foreach (var f in left) try { var size = f.Length; f.Delete(); bytes += size; n++; } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return Results.Ok(new { files = n, bytes });
        });

        // ---------------- the fields of the house
        app.MapGet("/api/fields", (SettingsService settings) => OwnFields.Read(settings.Get(OwnFields.Setting))).RequireAuthorization();
        app.MapPut("/api/admin/fields", (List<OwnField> fields, SettingsService settings) =>
        {
            var clean = fields.Where(f => OwnFields.Good(f.Key) && !string.IsNullOrWhiteSpace(f.Name)).DistinctBy(f => f.Key).Take(20).Select(f => f with { Name = f.Name.Trim()[..Math.Min(60, f.Name.Trim().Length)], Type = f.Type is "number" or "date" or "yes" or "choice" ? f.Type : "text", Choices = f.Type == "choice" ? [.. (f.Choices ?? []).Select(c => c.Trim()).Where(c => c.Length is > 0 and < 80).Distinct().Take(40)] : null, Kinds = f.Kinds is { Count: > 0 } ? f.Kinds : null }).ToList();
            settings.Save(new Dictionary<string, string> { [OwnFields.Setting] = OwnFields.Write(clean) }); return clean;
        }).RequireAuthorization("admin");
        app.MapPut("/api/admin/items/{id:int}/fields", async (int id, Dictionary<string, string?> values, AppDb db, SettingsService settings, CancellationToken ct) =>
        {
            var row = await db.Items.AsNoTracking().Where(i => i.Id == id).Select(i => new { i.Extra }).FirstOrDefaultAsync(ct); if (row == null) return Results.NotFound();
            var extra = OwnFields.With(row.Extra, values, OwnFields.Read(settings.Get(OwnFields.Setting))); await db.Items.Where(i => i.Id == id).ExecuteUpdateAsync(u => u.SetProperty(i => i.Extra, extra), ct);
            return Results.Ok(OwnFields.Of(extra));
        }).RequireAuthorization("admin");
    }

    // ---------------------------------------------------------------- how complete an entry is

    private sealed record Row(int Id, int SeriesId, string Kind, ItemFormat Format, string Path, string? Title, string Name, string? Authors, string? Summary, string? Genres, string? Publisher, string? Language, int? Year, string? Ids, string? Cover, double? Rating, long Size, int Pages, double Duration, DateTime Added);
    private static IQueryable<Row> Rows(AppDb db, int? library) => db.Items.AsNoTracking().Where(i => library == null || i.LibraryId == library).Where(i => i.Series!.Library!.Kind != LibraryKind.Podcast)
        .Select(i => new Row(i.Id, i.SeriesId, i.Series!.Library!.Kind.ToString().ToLower(), i.Format, i.Path, i.Title, i.Series.Name, i.Authors ?? i.Series.Authors ?? i.Series.Artists, (i.Summary ?? i.Series.Summary) == null || (i.Summary ?? i.Series.Summary) == "" ? null : "y", i.Genres ?? i.Series.Genres, i.Publisher ?? i.Series.Publisher, i.Language ?? i.Series.Language, i.Year ?? i.Series.Year, i.Isbn ?? (i.ProviderIds != "{}" ? i.ProviderIds : i.Series.ProviderIds != "{}" ? i.Series.ProviderIds : null), i.CoverKey ?? i.Series.CoverKey, i.Rating ?? i.Series.Rating, i.Size, i.PageCount, i.Duration, i.AddedAt));

    private static readonly Dictionary<string, int> Points = new() { ["cover"] = 22, ["summary"] = 20, ["authors"] = 16, ["genres"] = 12, ["year"] = 9, ["language"] = 8, ["publisher"] = 6, ["ids"] = 7 };
    private static readonly Dictionary<string, Func<Row, bool>> Wants = new()
    {
        ["cover"] = r => r.Cover != null, ["summary"] = r => r.Summary != null, ["authors"] = r => !string.IsNullOrWhiteSpace(r.Authors), ["genres"] = r => !string.IsNullOrWhiteSpace(r.Genres), ["year"] = r => r.Year != null, ["language"] = r => !string.IsNullOrWhiteSpace(r.Language), ["publisher"] = r => !string.IsNullOrWhiteSpace(r.Publisher), ["ids"] = r => r.Ids != null,
    };
    private static int Score(Row r) => Wants.Where(w => w.Value(r)).Sum(w => Points[w.Key]);
    private static IEnumerable<string> NameParts(string? s) => (s ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    private static string Ending(Row r) => r.Format switch { ItemFormat.ImageFolder => "images", ItemFormat.Audio => Path.GetExtension(r.Path).TrimStart('.').ToLowerInvariant() is { Length: > 0 and < 6 } e ? e : "audio", _ => Path.GetExtension(r.Path).TrimStart('.').ToLowerInvariant() };

    // ---------------------------------------------------------------- doubles

    private static async Task<object> DoublesAsync(AppDb db, CancellationToken ct)
    {
        var rows = await db.Items.AsNoTracking().Where(i => i.Series!.Library!.Kind != LibraryKind.Podcast).Select(i => new { i.Id, i.SeriesId, i.LibraryId, Library = i.Series!.Library!.Name, i.Series.Library.Kind, i.Format, i.Path, i.Size, i.WorkId, i.Isbn, i.Title, i.Series.Name, i.Authors, i.Language, i.Number, i.Duration, i.PageCount, Cover = i.CoverKey ?? i.Series.CoverKey, i.AddedAt }).ToListAsync(ct);
        var groups = new List<(string Why, List<int> Ids)>(); var seen = new HashSet<int>(); var by = rows.ToDictionary(r => r.Id);
        void Take(string why, IEnumerable<IEnumerable<int>> some) { foreach (var g in some) { var ids = g.Where(i => !seen.Contains(i)).ToList(); if (ids.Count < 2) continue; groups.Add((why, ids)); foreach (var i in ids) seen.Add(i); } }

        // The same file: as heavy, and the same at its beginning, its middle and its end.
        var same = new List<List<int>>();
        foreach (var g in rows.Where(r => r.Size > 1000 && r.Format != ItemFormat.ImageFolder).GroupBy(r => (r.Size, r.Format)).Where(g => g.Count() > 1 && g.Count() < 60))
            foreach (var d in g.GroupBy(r => Digest(r.Path, r.Size)).Where(d => d.Key != null && d.Count() > 1)) same.Add([.. d.Select(r => r.Id)]);
        Take("file", same);
        static string Lang(string? l) => CatalogService.LanguageName(l) ?? "";
        Take("isbn", rows.Where(r => Isbn.Clean(r.Isbn) != null).GroupBy(r => (Isbn.Clean(r.Isbn), Audio: r.Format == ItemFormat.Audio)).Select(g => g.Select(r => r.Id)));
        // Two readings of a book are not a double: a recording has a twin when it is as long, within three per cent.
        Take("work", rows.Where(r => r.WorkId != null).GroupBy(r => (r.WorkId, Audio: r.Format == ItemFormat.Audio, L: Lang(r.Language), r.Number)).Select(g => g.Where(a => a.Format != ItemFormat.Audio || g.Any(b => b.Id != a.Id && a.Duration > 0 && Math.Abs(a.Duration - b.Duration) < a.Duration * .03)).Select(r => r.Id)));
        // A comic has no work: its series, its number and about as many pages say it.
        Take("title", rows.Where(r => r.Kind is LibraryKind.Comic or LibraryKind.Manga && r.Number != null).GroupBy(r => (NameParser.Normalize(r.Name), r.Number, L: Lang(r.Language))).SelectMany(g => g.GroupBy(r => r.PageCount / 12)).Select(g => g.Select(r => r.Id)));

        var used = (await db.Progress.AsNoTracking().Where(p => seen.Contains(p.ItemId)).GroupBy(p => p.ItemId).Select(g => new { g.Key, n = g.Count() }).ToListAsync(ct)).ToDictionary(x => x.Key, x => x.n);
        return groups.Take(500).Select(g =>
        {
            // The one to keep: the most read, else the best file.
            var all = g.Ids.Select(i => by[i]).OrderByDescending(r => used.GetValueOrDefault(r.Id)).ThenByDescending(r => r.Format == ItemFormat.Epub).ThenByDescending(r => r.Size).ToList();
            return new { why = g.Why, title = all[0].Title ?? all[0].Name, regain = all.Skip(1).Sum(r => r.Size), items = all.Select(r => new { r.Id, r.SeriesId, title = r.Title ?? r.Name, series = r.Name, r.Library, r.Authors, r.Language, r.Cover, r.Size, file = Path.GetFileName(r.Path), folder = Path.GetDirectoryName(r.Path), kind = r.Kind, r.AddedAt, readers = used.GetValueOrDefault(r.Id), pages = r.PageCount, r.Duration }) };
        }).OrderByDescending(g => g.regain);
    }

    private static string? Digest(string path, long size)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); var part = new byte[65536];
            foreach (var at in new[] { 0, size / 2, Math.Max(0, size - part.Length) }) { f.Position = at; var n = f.Read(part); h.AppendData(part, 0, n); }
            return Convert.ToHexString(h.GetHashAndReset());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>All that people did with one book is what they did with the other. When both have a place, the latest one stays.</summary>
    private static async Task<int> MoveAsync(AppDb db, Item from, Item to, CancellationToken ct)
    {
        var n = 0; int a = from.Id, b = to.Id;
        var mine = await db.Progress.Where(p => p.ItemId == b).ToDictionaryAsync(p => p.UserId, ct);
        foreach (var p in await db.Progress.AsNoTracking().Where(p => p.ItemId == a).ToListAsync(ct))
        {
            if (mine.TryGetValue(p.UserId, out var had)) { if (had.UpdatedAt >= p.UpdatedAt && (had.Finished || !p.Finished)) continue; db.Progress.Remove(had); await db.SaveChangesAsync(ct); }
            // A page number is that of one file; the share of the book is that of both.
            var alike = from.Format == to.Format && from.PageCount == to.PageCount && Math.Abs(from.Duration - to.Duration) < 5;
            db.Progress.Add(new Progress { UserId = p.UserId, ItemId = b, SeriesId = to.SeriesId, Page = alike ? p.Page : to.PageCount > 0 ? (int)(p.Percent * (to.PageCount - 1)) : 0, Locator = alike ? p.Locator : null, Pointer = alike ? p.Pointer : null, Position = alike ? p.Position : p.Percent * to.Duration, Percent = p.Percent, Finished = p.Finished, FinishedAt = p.FinishedAt, UpdatedAt = p.UpdatedAt, AsideAt = p.AsideAt }); n++;
        }
        await db.SaveChangesAsync(ct);
        await db.Progress.Where(p => p.ItemId == a).ExecuteDeleteAsync(ct);
        n += await db.BookReads.Where(r => r.ItemId == a).ExecuteUpdateAsync(u => u.SetProperty(r => r.ItemId, b).SetProperty(r => r.SeriesId, to.SeriesId).SetProperty(r => r.LibraryId, to.LibraryId), ct);
        n += await db.ReadingSessions.Where(r => r.ItemId == a).ExecuteUpdateAsync(u => u.SetProperty(r => r.ItemId, b), ct);
        n += await db.Marks.Where(r => r.ItemId == a).ExecuteUpdateAsync(u => u.SetProperty(r => r.ItemId, b).SetProperty(r => r.SeriesId, to.SeriesId), ct);
        var wanted = await db.WantedBooks.Where(w => w.ItemId == b).Select(w => w.UserId).ToListAsync(ct);
        await db.WantedBooks.Where(w => w.ItemId == a && wanted.Contains(w.UserId)).ExecuteDeleteAsync(ct);
        n += await db.WantedBooks.Where(w => w.ItemId == a).ExecuteUpdateAsync(u => u.SetProperty(w => w.ItemId, b), ct);
        return n;
    }

    // ---------------------------------------------------------------- what is broken

    private static async Task<object> CheckAsync(AppDb db, AppOptions o, CancellationToken ct)
    {
        var libs = await db.Libraries.AsNoTracking().ToListAsync(ct); var up = libs.ToDictionary(l => l.Id, l => l.PathList.Where(Directory.Exists).ToList());
        var items = await db.Items.AsNoTracking().Select(i => new { i.Id, i.SeriesId, i.LibraryId, i.Path, i.Title, i.Series!.Name, i.Format, i.PageCount, i.Duration, i.CoverKey, i.Size }).ToListAsync(ct);
        // A disk that is off is not a book that is gone.
        var gone = items.Where(i => up[i.LibraryId].Any(r => i.Path.StartsWith(r, StringComparison.OrdinalIgnoreCase)) && !File.Exists(i.Path) && !Directory.Exists(i.Path)).ToList();
        var away = libs.Where(l => up[l.Id].Count < l.PathList.Count()).Select(l => new { l.Name, folders = l.PathList.Where(p => !Directory.Exists(p)) }).ToList();
        var dead = items.Where(i => i.Size == 0 || i.Format == ItemFormat.Audio && i.Duration <= 0 || i.Format is ItemFormat.Archive or ItemFormat.Pdf or ItemFormat.ImageFolder && i.PageCount == 0).Except(gone).ToList();
        var keys = await UsedAsync(db, ct); var blind = keys.Where(k => !Exists(o, k)).ToHashSet(); var noCover = items.Where(i => i.CoverKey != null && blind.Contains(i.CoverKey)).ToList();
        var left = await LeftAsync(db, o, ct); object Line(int id, int seriesId, string? title, string name, string path) => new { id, seriesId, title = title ?? name, series = name, file = path };
        return new
        {
            books = items.Count, away, gone = new { n = gone.Count, some = gone.Take(50).Select(i => Line(i.Id, i.SeriesId, i.Title, i.Name, i.Path)) }, dead = new { n = dead.Count, some = dead.Take(50).Select(i => Line(i.Id, i.SeriesId, i.Title, i.Name, i.Path)) },
            covers = new { n = noCover.Count, some = noCover.Take(50).Select(i => Line(i.Id, i.SeriesId, i.Title, i.Name, i.Path)) }, left = new { n = left.Count, bytes = left.Sum(f => f.Length) },
        };
    }

    private static async Task<HashSet<string>> UsedAsync(AppDb db, CancellationToken ct)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal); void Add(IEnumerable<string?> some) { foreach (var k in some) if (!string.IsNullOrEmpty(k)) keys.Add(k); }
        Add(await db.Items.Select(i => i.CoverKey).Distinct().ToListAsync(ct));
        foreach (var s in await db.Series.Select(s => new { s.CoverKey, s.BackdropKey, s.BannerKey, s.PosterKey }).ToListAsync(ct)) Add([s.CoverKey, s.BackdropKey, s.BannerKey, s.PosterKey]);
        foreach (var g in await db.Groups.Select(g => new { g.CoverKey, g.BackdropKey }).ToListAsync(ct)) Add([g.CoverKey, g.BackdropKey]);
        Add(await db.Libraries.Select(l => l.CoverKey).ToListAsync(ct)); Add(await db.Users.Select(u => u.AvatarUrl).ToListAsync(ct)); Add(await db.People.Select(p => p.PortraitKey).ToListAsync(ct)); Add(await db.Artworks.Select(a => a.Key).ToListAsync(ct)); Add(await db.PodcastEpisodes.Select(e => e.Image).ToListAsync(ct)); Add(await db.PodcastFeeds.Select(e => e.Image).ToListAsync(ct));
        return keys;
    }
    private static bool Exists(AppOptions o, string key) => key.Length < 16 || !key.All(char.IsAsciiHexDigit) || Directory.Exists(Path.Combine(o.ThumbDir, key[..2])) && Directory.EnumerateFiles(Path.Combine(o.ThumbDir, key[..2]), $"{key}-*.webp").Any();
    [GeneratedRegex("[0-9a-f]{16,40}")] private static partial Regex KeyIn();

    /// <summary>
    /// Pictures that no book, person or account uses any more, for a month at least. A key that a plugin or a setting has written anywhere counts as used:
    /// when in doubt, a picture stays.
    /// </summary>
    private static async Task<List<FileInfo>> LeftAsync(AppDb db, AppOptions o, CancellationToken ct)
    {
        if (!Directory.Exists(o.ThumbDir)) return [];
        var used = await UsedAsync(db, ct); var old = DateTime.UtcNow.AddDays(-30); void Read(string? text) { if (text != null) foreach (Match m in KeyIn().Matches(text)) used.Add(m.Value); }
        foreach (var v in await db.Settings.Select(x => x.Value).ToListAsync(ct)) Read(v);
        foreach (var v in await db.Users.Select(x => x.Preferences).ToListAsync(ct)) Read(v);
        var plugins = Path.Combine(o.DataDir, "plugin-data");
        if (Directory.Exists(plugins)) foreach (var f in new DirectoryInfo(plugins).EnumerateFiles("*.json", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })) { if (f.Length > 80_000_000) return []; Read(await File.ReadAllTextAsync(f.FullName, ct)); }
        return [.. new DirectoryInfo(o.ThumbDir).EnumerateFiles("*.webp", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Where(f => f.LastWriteTimeUtc < old && f.Name.Split('-')[0] is { Length: >= 16 } key && key.All(char.IsAsciiHexDigit) && !used.Contains(key))];
    }
}
