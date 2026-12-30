using Microsoft.Extensions.Caching.Memory;
using AthenaeumServer.Auth;
using AthenaeumServer.Background;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Api;

public static class AdminEndpoints
{
    // A rating out of ten, written by hand; zero takes it away.
    private static bool Written(double? now, double? before) => now is { } n && Math.Abs(n - (before ?? 0)) > .001;
    private static double? Out(double rating) => rating <= 0 ? null : Math.Round(Math.Min(rating, 10), 1);

    public static void MapAdmin(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin").RequireAuthorization("admin");

        // ---------------- libraries
        admin.MapGet("/libraries", async (AppDb db, CancellationToken ct) =>
        {
            var held = await db.Items.GroupBy(i => new { i.LibraryId, i.Format }).Select(g => new { g.Key.LibraryId, g.Key.Format, n = g.Count(), bytes = g.Sum(i => i.Size) }).ToListAsync(ct);
            var series = await db.Series.GroupBy(s => s.LibraryId).Select(g => new { g.Key, n = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.n, ct);
            return (await db.Libraries.AsNoTracking().OrderBy(l => l.SortOrder).ThenBy(l => l.Name).ToListAsync(ct)).Select(l => new
            {
                l.Id, l.Name, l.Kind, paths = l.PathList, l.SortOrder, l.Visible, l.Adult,
                l.Grouping, l.UseLocalMetadata, l.ImageFolders, l.FetchMetadata,
                metadataProviders = l.MetadataProviders, l.MetadataLanguage, l.ReadingMode, l.KeepBeside, l.BesideError, l.SagaPages, l.Category, l.CoverKey, l.LastScanAt, rules = Rules.Of(l),
                series = series.GetValueOrDefault(l.Id), items = held.Where(h => h.LibraryId == l.Id).Sum(h => h.n), bytes = held.Where(h => h.LibraryId == l.Id).Sum(h => h.bytes),
                formats = held.Where(h => h.LibraryId == l.Id).OrderByDescending(h => h.n).Select(h => new { h.Format, h.n }),
            });
        });

        admin.MapPost("/libraries", async (LibraryInput input, AppDb db, UserService users, ScanQueue queue, CancellationToken ct) =>
        {
            var missing = input.Paths.Where(p => !SafePath.FolderExists(p)).ToList();
            if (missing.Count > 0) return Results.BadRequest(new { error = $"Dossier introuvable : {string.Join(", ", missing)}" });
            var lib = new Library { Name = input.Name.Trim(), Kind = input.Kind, SortOrder = input.SortOrder ?? await db.Libraries.CountAsync(ct) };
            Apply(lib, input);
            db.Libraries.Add(lib);
            await db.SaveChangesAsync(ct);
            users.Invalidate();
            queue.Enqueue(lib.Id, false);
            return Results.Ok(new { lib.Id });
        });

        admin.MapPut("/libraries/{id:int}", async (int id, LibraryInput input, AppDb db, UserService users, ScanQueue queue, Metadata.MetadataService meta, CancellationToken ct) =>
        {
            var lib = await db.Libraries.FindAsync([id], ct);
            if (lib == null) return Results.NotFound();
            var missing = input.Paths.Where(p => !SafePath.FolderExists(p)).ToList();
            if (missing.Count > 0) return Results.BadRequest(new { error = $"Dossier introuvable : {string.Join(", ", missing)}" });
            var kindChanged = lib.Kind != input.Kind;
            var magazines = lib.Category == Scanning.Issues.Category; var beside = lib.KeepBeside; var sagas = lib.SagaPages; var files = Rules.Of(lib);
            var pathsChanged = !lib.PathList.OrderBy(x => x).SequenceEqual(input.Paths.OrderBy(x => x));
            lib.Name = input.Name.Trim();
            lib.Kind = input.Kind;
            if (input.SortOrder != null) lib.SortOrder = input.SortOrder.Value;
            Apply(lib, input);
            await db.SaveChangesAsync(ct);
            if (kindChanged)
            {
                // Another content type reads the folders differently (series, chapters, tracks): start over.
                await db.Series.Where(s => s.LibraryId == id).ExecuteDeleteAsync(ct);
                await DropOrphanProgress(db, ct);
            }
            users.Invalidate();
            // Names of files are read another way for magazines.
            if (!kindChanged && magazines != (lib.Category == Scanning.Issues.Category)) queue.Enqueue(lib.Id, true);
            else if (kindChanged || pathsChanged || Rules.Of(lib) is var now && !(now.Formats.SequenceEqual(files.Formats) && now.Ignore.SequenceEqual(files.Ignore))) queue.Enqueue(lib.Id, kindChanged);
            if (!kindChanged && lib.SagaPages != sagas) await meta.ShelveAsync(id, null, CancellationToken.None);
            if (lib.KeepBeside && !beside) Beside.RingAll();
            return Results.NoContent();
        });

        // The last scans of one library, with what each brought.
        admin.MapGet("/libraries/{id:int}/scans", async (int id, AppDb db, CancellationToken ct) => await db.ScanRuns.AsNoTracking().Where(x => x.LibraryId == id).OrderByDescending(x => x.At).Take(60).ToListAsync(ct));

        // What rules would leave out, before they are kept: a pattern typed wrong could empty a library.
        admin.MapPost("/libraries/try", (LibraryInput input) =>
        {
            var (files, left, some, whole) = (input.Rules ?? new()).Try(input.Paths, input.Kind);
            return new { files, left, some, whole };
        });

        // Order of libraries in menus and on the home page: body is the list of ids in order.
        admin.MapPut("/libraries/order", async (List<int> ids, AppDb db, UserService users, CancellationToken ct) =>
        {
            var libs = await db.Libraries.ToListAsync(ct);
            foreach (var l in libs) l.SortOrder = ids.IndexOf(l.Id) is var i && i >= 0 ? i : 999;
            await db.SaveChangesAsync(ct);
            users.Invalidate();
            return Results.NoContent();
        });

        // What the server wrote next to the books of a library goes; the books and everything else stay.
        admin.MapDelete("/libraries/{id:int}/beside", async (int id, AppDb db, BesideService beside, CancellationToken ct) =>
        {
            if (await db.Libraries.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, ct) is not { } lib) return Results.NotFound();
            return lib.KeepBeside ? Results.BadRequest(new { error = "Cette bibliothèque garde ses fiches dans ses dossiers." }) : Results.Ok(new { cleared = await beside.ClearAsync(id, CancellationToken.None) });
        });

        admin.MapDelete("/libraries/{id:int}", async (int id, AppDb db, UserService users, CancellationToken ct) =>
        {
            await db.Libraries.Where(l => l.Id == id).ExecuteDeleteAsync(ct);
            await db.UserLibraryAccess.Where(a => a.LibraryId == id).ExecuteDeleteAsync(ct);
            await DropOrphanProgress(db, ct);
            users.Invalidate();
            return Results.NoContent();
        });

        admin.MapPost("/libraries/{id:int}/cover", async (int id, IFormFile file, AppDb db, ImageService images, UserService users, CancellationToken ct) =>
        {
            var lib = await db.Libraries.FindAsync([id], ct);
            if (lib == null) return Results.NotFound();
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms, ct);
            var bytes = ms.ToArray();
            var t = images.Generate(bytes, ImageService.KeyFor(Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(bytes)) + "|library"));
            if (t == null) return Results.BadRequest(new { error = "Image illisible" });
            lib.CoverKey = t.Key;
            await db.SaveChangesAsync(ct);
            users.Invalidate();
            return Results.Ok(new { cover = t.Key });
        }).DisableAntiforgery();

        admin.MapDelete("/libraries/{id:int}/cover", async (int id, AppDb db, UserService users, CancellationToken ct) =>
        {
            await db.Libraries.Where(l => l.Id == id).ExecuteUpdateAsync(s => s.SetProperty(l => l.CoverKey, (string?)null), ct);
            users.Invalidate();
            return Results.NoContent();
        });

        // ---------------- scanning
        admin.MapPost("/libraries/{id:int}/scan", (int id, ScanQueue queue, bool force = false) => { queue.Enqueue(id, force); return Results.Accepted(); });
        admin.MapPost("/scan", async (AppDb db, ScanQueue queue, CancellationToken ct, bool force = false) =>
        {
            queue.EnqueueAll(await db.Libraries.OrderBy(l => l.SortOrder).ThenBy(l => l.Id).Select(l => l.Id).ToListAsync(ct), force);
            return Results.Accepted();
        });
        admin.MapGet("/scan/status", (ScanStatus status, ScanQueue queue) => Results.Ok(new { status = status.Snapshot(), queued = queue.Pending(), round = queue.Round() }));

        // Folder browser for the "add library" dialog.
        admin.MapGet("/fs", (string? path) =>
        {
            if (string.IsNullOrWhiteSpace(path) && !OperatingSystem.IsWindows())
            {
                // The folders of the system have no books in them.
                string[] system = ["app", "bin", "boot", "dev", "etc", "lib", "lib32", "lib64", "libx32", "lost+found", "proc", "run", "sbin", "snap", "sys", "tmp", "usr"];
                static bool Holds(string d) { try { return Directory.EnumerateFileSystemEntries(d).Any(); } catch (Exception e) when (e is UnauthorizedAccessException or IOException) { return false; } }
                return Results.Ok(Directory.GetDirectories("/").Where(d => !system.Contains(Path.GetFileName(d)) && !Path.GetFileName(d).Contains(".usr-is-merged") && Holds(d)).Order()
                    .Select(d => new { name = d, path = d }));
            }
            if (string.IsNullOrWhiteSpace(path))
                return Results.Ok(DriveInfo.GetDrives().Where(d => d.IsReady).Select(d => new { name = d.Name, path = d.RootDirectory.FullName }));
            if (!Directory.Exists(path)) return Results.NotFound();
            try
            {
                return Results.Ok(Directory.GetDirectories(path).OrderBy(d => d, NaturalComparer.Instance)
                    .Select(d => new { name = Path.GetFileName(d), path = d }));
            }
            catch (UnauthorizedAccessException) { return Results.Forbid(); }
        });

        // ---------------- settings
        admin.MapGet("/settings", (SettingsService s) => Results.Ok(s.Shown()));
        admin.MapPut("/settings", async (Dictionary<string, string> values, SettingsService s, AppDb db) =>
        {
            var before = s.Get(Titles.Setting);
            s.Save(values);
            // Books that are alone in their folder are in the alphabet by what is read first.
            if (s.Get(Titles.Setting) != before) await Titles.SortAsync(db, Titles.Order(s.Get(Titles.Setting)), null, CancellationToken.None);
            return Results.NoContent();
        });

        // The series of books there are, for the list of the edit window: "The Farseer Trilogy", 3 books, by Robin Hobb.
        admin.MapGet("/sagas", async (AppDb db, CancellationToken ct, string kind = "book") =>
        {
            // Books and their recordings share their sagas, comics and manga theirs.
            var kinds = kind is "book" or "audiobook" ? new[] { LibraryKind.Book, LibraryKind.Audiobook } : [LibraryKind.Comic, LibraryKind.Manga];
            var said = await db.Items.AsNoTracking().Where(i => i.Saga != null && i.Saga != "" && kinds.Contains(i.Series!.Library!.Kind)).Select(i => new { Name = i.Saga!, i.Id, i.WorkId, i.SagaNumber, Authors = i.Authors ?? i.Series!.Authors }).ToListAsync(ct);
            return Results.Ok(said.GroupBy(i => Metadata.MetadataService.SagaKey(i.Name) is { Length: > 0 } key ? key : i.Name.Trim().ToLowerInvariant())
                // "Farseer" and "The Farseer Trilogy" are one: it has the name most of its books say. The same book on paper and read aloud counts once.
                .Select(g => new { name = g.GroupBy(i => i.Name.Trim()).OrderByDescending(n => n.Count()).ThenByDescending(n => n.Key.Length).First().Key, books = g.Select(i => i.WorkId is { } w ? -w : i.Id).Distinct().Count(),
                    volumes = g.Select(i => i.SagaNumber).OfType<double>().Distinct().Order().ToList(), authors = g.Select(i => i.Authors).Where(a => !string.IsNullOrWhiteSpace(a)).GroupBy(a => a).OrderByDescending(a => a.Count()).Select(a => a.Key).FirstOrDefault() })
                .OrderBy(s => NameParser.SortName(s.name), StringComparer.Ordinal));
        });

        // ---------------- users and access
        admin.MapGet("/users", async (AppDb db, AccountCheck accounts, CancellationToken ct) =>
        {
            var alerts = (await db.SecurityEvents.AsNoTracking().Where(e => !e.Seen && e.UserId != null).ToListAsync(ct)).Where(SecurityLog.IsAlert).ToLookup(e => e.UserId!.Value);
            var users = await db.Users.AsNoTracking().OrderBy(u => u.Username).ToListAsync(ct);
            var rules = await db.UserLibraryAccess.AsNoTracking().ToListAsync(ct);
            return Results.Ok(users.Select(u => new
            {
                u.Id, u.Username, u.Role, u.FirstSeenAt, u.LastSeenAt, local = u.PasswordHash != null, u.Disabled, u.HiddenOnLogin, seesAdult = u.SeesAdult, u.AdultInBanner, single = u.Subject != null, u.Rights, u.MaxAge, u.Unrated, u.HiddenGenres, u.Email, avatar = Media.Owls.Of(u.AvatarUrl, u.Username),
                lockedUntil = accounts.LockedUntil(u), alerts = alerts[u.Id].Count(),
                access = rules.Where(r => r.UserId == u.Id).ToDictionary(r => r.LibraryId.ToString(), r => r.Allowed),
            }));
        });

        // Body: { "libraryId": true|false|null } — null removes the rule (back to the library default).
        admin.MapPut("/users/{id:int}/access", async (int id, Dictionary<int, bool?> rules, AppDb db, UserService users, CancellationToken ct) =>
        {
            foreach (var (libraryId, allowed) in rules)
            {
                var row = await db.UserLibraryAccess.FindAsync([id, libraryId], ct);
                if (allowed == null) { if (row != null) db.UserLibraryAccess.Remove(row); }
                else if (row == null) db.UserLibraryAccess.Add(new UserLibraryAccess { UserId = id, LibraryId = libraryId, Allowed = allowed.Value });
                else row.Allowed = allowed.Value;
            }
            await db.SaveChangesAsync(ct);
            users.Invalidate();
            return Results.NoContent();
        });

        // ---------------- metadata editing
        // Edited fields are locked automatically, so rescans and metadata refreshes keep them.
        // Send lockedFields to set the locks explicitly instead.
        admin.MapPut("/series/{id:int}", async (int id, SeriesEditInput input, AppDb db, SettingsService settings, Metadata.CatalogService catalog, LibraryScanner scanner, CancellationToken ct) =>
        {
            var s = await db.Series.Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s == null) return Results.NotFound();
            var before = ByHand.Of(s);
            var locks = Locks(s.LockedFields);
            void Set<T>(string field, T? value, Func<T?> get, Action<T?> set)
            {
                if (value is null || Equals(value, get())) return;
                set(value);
                locks.Add(field);
            }
            Set("name", input.Name?.Trim(), () => s.Name, v => { s.Name = v!; s.SortName = NameParser.SortName(v!); });
            Set("originalName", input.OriginalName, () => s.OriginalName ?? "", v => s.OriginalName = NullIfEmpty(v!));
            Set("summary", input.Summary, () => s.Summary ?? "", v => s.Summary = NullIfEmpty(v!));
            Set("genres", input.Genres, () => s.Genres ?? "", v => s.Genres = NullIfEmpty(v!));
            Set("tags", input.Tags, () => s.Tags ?? "", v => s.Tags = NullIfEmpty(v!));
            Set("publisher", input.Publisher, () => s.Publisher ?? "", v => s.Publisher = NullIfEmpty(v!));
            Set("language", input.Language, () => s.Language ?? "", v => s.Language = NullIfEmpty(v!));
            if (input.Year != null && input.Year != (s.Year ?? 0)) { s.Year = input.Year == 0 ? null : input.Year; locks.Add("year"); }
            Set("status", input.Status, () => s.Status ?? "", v => s.Status = NullIfEmpty(v!));
            Set("ageRating", input.AgeRating, () => s.AgeRating ?? "", v => s.AgeRating = NullIfEmpty(v!));
            if (Written(input.Rating, s.Rating)) { (s.Rating, s.Sources) = (Out(input.Rating!.Value), Metadata.RatingService.Unsaid(s.Sources)); locks.Add("rating"); }
            // Empty: worked out again.
            if (input.Origin != null) s.Origin = input.Origin is { Length: 2 } o ? o.ToLowerInvariant() : null;
            if (input.ReadingMode != null) s.ReadingMode = Media.Reading.Clean(input.ReadingMode);
            Set("studios", input.Studios?.Trim(), () => s.Studios ?? "", v => s.Studios = NullIfEmpty(v!));
            // Empty: its name says it again.
            if (input.Form != null) s.Form = Forms.Clean(input.Form);
            var renamed = input.Name != null && db.Entry(s).Property(x => x.Name).IsModified;
            s.LockedFields = input.LockedFields != null ? string.Join(',', input.LockedFields) : string.Join(',', locks);
            s.SearchText = string.Join(' ', NameParser.Normalize($"{s.Name} {s.OriginalName} {input.Authors ?? s.Authors} {input.Artists ?? s.Artists} {s.Narrators} {s.SearchText}").Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct());
            if (input.Custom == false) { s.Custom = false; db.Entry(s).Property(x => x.Custom).IsModified = true; }
            var people = false;
            foreach (var (field, value, now) in new[] { ("authors", input.Authors, s.Authors), ("artists", input.Artists, s.Artists), ("narrators", input.Narrators, s.Narrators) })
                if (value != null && value != (now ?? "")) { await Metadata.MetadataService.WriteAsync(db, s, null, field, NullIfEmpty(value), ct); people = true; }
            if (await OnlyAsync(db, s, ct) is { } only)
            {
                ByHand.Share(s, only, before, toSeries: false, always: Metadata.MetadataService.PerItem(s.Library!.Kind));
                if (input.Custom == false) { only.Custom = false; db.Entry(only).Property(x => x.Custom).IsModified = true; }
            }
            if (input.Form != null) s.Alone = Forms.Alone(s, await db.Items.Where(i => i.SeriesId == id).Take(2).ToListAsync(ct), s.Library!.Kind);
            var studios = db.Entry(s).Property(x => x.Studios).IsModified;
            await db.SaveChangesAsync(ct);
            // The page and the books on it have one name.
            if (renamed) await scanner.RenameSagaAsync(id, CancellationToken.None);
            await Titles.SortAsync(db, Titles.Order(settings.Get(Titles.Setting)), id, ct);
            if (people || studios) await catalog.IndexNowAsync(id, CancellationToken.None);
            return Results.NoContent();
        });

        admin.MapPut("/items/{id:int}", async (int id, ItemEditInput input, AppDb db, SettingsService settings, IMemoryCache cache, Metadata.CatalogService catalog, Metadata.MetadataService meta, CancellationToken ct) =>
        {
            var i = await db.Items.Include(x => x.Series).ThenInclude(x => x!.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (i == null) return Results.NotFound();
            var before = ByHand.Of(i);
            var locks = Locks(i.LockedFields);
            void Set(string field, string? value, string? current, Action<string?> set)
            {
                if (value is null || value == (current ?? "")) return;
                set(NullIfEmpty(value));
                locks.Add(field);
            }
            Set("title", input.Title, i.Title, v => i.Title = v);
            Set("summary", input.Summary, i.Summary, v => i.Summary = v);
            // The page showed the text of the series, and somebody does not want it there.
            if (input.Summary != null && string.IsNullOrWhiteSpace(input.Summary) && i.Summary == null && i.Series!.Summary != null) locks.Add("summary");
            Set("genres", input.Genres, i.Genres, v => i.Genres = v);
            Set("tags", input.Tags, i.Tags, v => i.Tags = v);
            Set("ageRating", input.AgeRating, i.AgeRating, v => i.AgeRating = v);
            Set("publisher", input.Publisher, i.Publisher, v => i.Publisher = v);
            Set("language", input.Language, i.Language, v => i.Language = v);
            Set("isbn", input.Isbn, i.Isbn, v => i.Isbn = v);
            Set("saga", input.Saga, i.Saga, v => i.Saga = v);
            if (input.SagaNumber != null && input.SagaNumber != i.SagaNumber) { i.SagaNumber = input.SagaNumber < 0 ? null : input.SagaNumber; locks.Add("saga"); }
            if (input.Year != null && input.Year != (i.Year ?? 0)) { i.Year = input.Year == 0 ? null : input.Year; locks.Add("year"); }
            if (input.Number != null && input.Number != i.Number) { i.Number = input.Number < 0 ? null : input.Number; i.NumberKind = input.NumberKind ?? i.NumberKind; locks.Add("number"); }
            var placed = db.Entry(i).Property(x => x.Number).CurrentValue != db.Entry(i).Property(x => x.Number).OriginalValue || i.Saga != db.Entry(i).Property(x => x.Saga).OriginalValue || i.SagaNumber != db.Entry(i).Property(x => x.SagaNumber).OriginalValue;
            var rated = Written(input.Rating, i.Rating);
            if (rated) { (i.Rating, i.Sources) = (Out(input.Rating!.Value), Metadata.RatingService.Unsaid(i.Sources)); locks.Add("rating"); }
            i.LockedFields = input.LockedFields != null ? string.Join(',', input.LockedFields) : string.Join(',', locks);
            if (input.Custom == false) { i.Custom = false; db.Entry(i).Property(x => x.Custom).IsModified = true; }
            var people = false;
            foreach (var (field, value, now) in new[] { ("authors", input.Authors, i.Authors), ("artists", input.Artists, i.Artists), ("narrators", input.Narrators, i.Narrators), ("guests", input.Guests, i.Guests) })
                if (value != null && value != (now ?? "")) { await Metadata.MetadataService.WriteAsync(db, i.Series!, i, field, NullIfEmpty(value), ct); people = true; }
            if (await OnlyAsync(db, i.Series!, ct) != null)
            {
                ByHand.Share(i.Series!, i, before, toSeries: true, always: Metadata.MetadataService.PerItem(i.Series!.Library!.Kind));
                if (input.Custom == false) { i.Series!.Custom = false; db.Entry(i.Series).Property(x => x.Custom).IsModified = true; }
            }
            i.SearchText = NameParser.Normalize($"{i.Title} {i.Saga} {i.FileName} {input.Authors ?? i.Authors} {input.Artists ?? i.Artists} {input.Narrators ?? i.Narrators}");
            i.Series!.SearchText = string.Join(' ', NameParser.Normalize($"{i.Series.SearchText} {i.Title} {i.Saga}").Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct());
            // Its place among the others follows its number at once.
            if (placed) Shelving.Number(await db.Items.Where(x => x.SeriesId == i.SeriesId).ToListAsync(ct), i.Series.Library!.Kind);
            await db.SaveChangesAsync(ct);
            await Titles.SortAsync(db, Titles.Order(settings.Get(Titles.Setting)), i.SeriesId, ct);
            if (rated && Metadata.MetadataService.PerItem(i.Series!.Library!.Kind)) await Metadata.RatingService.AverageAsync(db, i.SeriesId, ct);
            if (people) await catalog.IndexNowAsync(i.SeriesId, CancellationToken.None);
            cache.Remove($"item:{id}");
            // Another saga is another page.
            if (placed && i.Series!.Library!.Kind is LibraryKind.Book or LibraryKind.Audiobook) await meta.ShelveAsync(i.LibraryId, i.Saga, CancellationToken.None);
            return Results.Ok(new { series = await db.Items.AsNoTracking().Where(x => x.Id == id).Select(x => x.SeriesId).FirstAsync(CancellationToken.None) });
        });

        admin.MapPost("/series/{id:int}/cover", async (int id, IFormFile file, AppDb db, ImageService images, CancellationToken ct) =>
        {
            var s = await db.Series.FindAsync([id], ct);
            if (s == null) return Results.NotFound();
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms, ct);
            var bytes = ms.ToArray();
            var t = images.Generate(bytes, ImageService.KeyFor(Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(bytes)) + "|series"));
            if (t == null) return Results.BadRequest(new { error = "Image illisible" });
            s.CoverKey = t.Key; s.CoverBlurhash = t.Blurhash; s.CoverAspect = t.Aspect; s.CoverLocked = true;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { cover = t.Key });
        }).DisableAntiforgery();

        // The banner: a picture of one's own, or back to the window of glass (and to the search for a real one).
        admin.MapPost("/series/{id:int}/backdrop", async (int id, IFormFile file, AppDb db, ImageService images, CancellationToken ct) =>
        {
            var s = await db.Series.FindAsync([id], ct);
            if (s == null) return Results.NotFound();
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms, ct);
            var bytes = ms.ToArray();
            var t = images.Generate(bytes, ImageService.KeyFor(Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(bytes)) + "|backdrop"), false, ImageService.BackdropWidths);
            if (t == null) return Results.BadRequest(new { error = "Image illisible" });
            s.BackdropKey = t.Key; s.BackdropBlurhash = t.Blurhash; s.BackdropSource = "chosen";
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { backdrop = t.Key });
        }).DisableAntiforgery();

        admin.MapDelete("/series/{id:int}/backdrop", async (int id, AppDb db, AthenaeumServer.Metadata.BannerService banners, CancellationToken ct) =>
        {
            var s = await db.Series.FindAsync([id], ct);
            if (s == null) return Results.NotFound();
            await banners.DrawAsync(db, s, ct);
            // Asked for by somebody: the search does not replace it next month either.
            if (s.BackdropKey != null) s.BackdropSource = "chosen";
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        admin.MapDelete("/series/{id:int}/cover", async (int id, AppDb db, CancellationToken ct) =>
        {
            await db.Series.Where(s => s.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.CoverLocked, false), ct);
            return Results.NoContent();
        });
    }

    /// <summary>Reading progress of books that no longer exist (library deleted or rebuilt).</summary>
    private static Task<int> DropOrphanProgress(AppDb db, CancellationToken ct) =>
        db.Progress.Where(p => !db.Items.Any(i => i.Id == p.ItemId)).ExecuteDeleteAsync(ct);

    private static void Apply(Library lib, LibraryInput input)
    {
        lib.Paths = string.Join('\n', input.Paths.Select(p => p.Trim()).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));
        if (input.Visible != null) lib.Visible = input.Visible.Value;
        if (input.Adult != null) lib.Adult = input.Adult.Value;
        if (input.Grouping != null) lib.Grouping = input.Grouping.Value;
        if (input.UseLocalMetadata != null) lib.UseLocalMetadata = input.UseLocalMetadata.Value;
        if (input.ImageFolders != null) lib.ImageFolders = input.ImageFolders.Value;
        if (input.FetchMetadata != null) lib.FetchMetadata = input.FetchMetadata.Value;
        // An empty list (or none) means "the defaults of this kind".
        if (input.MetadataProviders != null) lib.MetadataProviders = input.MetadataProviders.Count == 0 ? null : string.Join(',', input.MetadataProviders.Distinct());
        if (input.KeepBeside != null) { if (input.KeepBeside == false) lib.BesideError = null; lib.KeepBeside = input.KeepBeside.Value; }
        if (input.Rules != null) lib.Rules = input.Rules.Write();
        if (input.SagaPages != null) lib.SagaPages = input.SagaPages.Value;
        if (input.Category != null || lib.Kind is not (LibraryKind.Manga or LibraryKind.Comic)) lib.Category = lib.Kind == LibraryKind.Manga && input.Category is "manga" or "manhwa" or "hentai" || lib.Kind == LibraryKind.Comic && input.Category == Scanning.Issues.Category ? input.Category : null;
        // Nobody sees such a library who has not been let in.
        if (lib.Category == "hentai" && input.Adult == null) lib.Adult = true;
        if (input.ReadingMode != null) lib.ReadingMode = Media.Reading.Clean(input.ReadingMode);
        if (input.MetadataLanguage != null) lib.MetadataLanguage = string.IsNullOrWhiteSpace(input.MetadataLanguage) ? null : input.MetadataLanguage.Trim();
    }

    private static string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static HashSet<string> Locks(string fields) => ByHand.Locks(fields);

    /// <summary>The book, when a series has only one. An episode is never its show.</summary>
    private static async Task<Item?> OnlyAsync(AppDb db, Series s, CancellationToken ct) =>
        s.Library!.Kind != LibraryKind.Podcast && await db.Items.Where(x => x.SeriesId == s.Id).Take(2).ToListAsync(ct) is [var only] ? only : null;
}
