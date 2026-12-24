using AthenaeumServer.Metadata;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Api;

public static class BrowseEndpoints
{
    public static void MapBrowse(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/me", (HttpContext ctx, UserService users) =>
        {
            var id = ctx.User.UserId();
            return Results.Ok(new { id, name = ctx.User.Identity!.Name, role = ctx.User.IsAdmin() ? "admin" : "user", isAdmin = ctx.User.IsAdmin(),
                avatar = Media.Owls.Of(users.State(id).Avatar, ctx.User.Identity!.Name ?? ""), local = id >= 1_000_001, preferences = users.Preferences(id) });
        });

        // What someone has read and heard here, for their profile.
        api.MapGet("/me/stats", async (HttpContext ctx, AppDb db, CancellationToken ct) =>
        {
            var id = ctx.User.UserId();
            var rows = await db.Progress.AsNoTracking().Where(p => p.UserId == id)
                .Join(db.Items, p => p.ItemId, i => i.Id, (p, i) => new { p.Finished, p.Percent, p.Position, p.Page, i.Format, i.Duration, i.PageCount }).ToListAsync(ct);
            var audio = rows.Where(r => r.Format == ItemFormat.Audio).ToList();
            var paper = rows.Where(r => r.Format != ItemFormat.Audio).ToList();
            return Results.Ok(new
            {
                finished = rows.Count(r => r.Finished),
                current = rows.Count(r => !r.Finished && r.Percent > 0),
                hours = Math.Round(audio.Sum(r => r.Finished ? r.Duration : r.Position) / 3600, 1),
                pages = paper.Sum(r => r.Finished ? r.PageCount : r.PageCount > 0 ? Math.Min(r.Page + 1, r.PageCount) : 0),
            });
        });

        // Where the person is in the books kept on a device.
        api.MapGet("/me/progress", async (string ids, HttpContext ctx, AppDb db, CancellationToken ct) =>
        {
            var id = ctx.User.UserId();
            var wanted = ids.Split(',').Select(x => int.TryParse(x, out var n) ? n : 0).Where(n => n > 0).Take(2000).ToList();
            return (await db.Progress.AsNoTracking().Where(p => p.UserId == id && wanted.Contains(p.ItemId)).ToListAsync(ct)).ToDictionary(p => p.ItemId, p => Map.Progress(p));
        });

        // "Other apps" in the profile.
        api.MapGet("/me/apps", async (HttpContext ctx, AppDb db, SettingsService settings, CancellationToken ct) =>
        {
            var id = ctx.User.UserId();
            return Results.Ok(new { on = settings.GetBool("apps.others"), name = ctx.User.Identity!.Name, koreader = await db.Users.AnyAsync(u => u.Id == id && u.KoreaderHash != null, ct) });
        });
        // Whoever signed in before 2.0, or with a code, types the password once for KOReader.
        api.MapPost("/me/apps/koreader", async (Auth.PasswordInput input, HttpContext ctx, AccountCheck accounts, CancellationToken ct) =>
        {
            var r = await accounts.CheckAsync(ctx.User.Identity!.Name, input.Password, ct);
            return r.User?.Id == ctx.User.UserId() ? Results.NoContent() : Results.Json(new { error = r.Error ?? "Identifiant ou mot de passe invalide." }, statusCode: 400);
        });

        api.MapPut("/me/preferences", async (HttpContext ctx, UserService users, UserPreferences prefs) =>
        {
            await users.SavePreferencesAsync(ctx.User.UserId(), prefs);
            return Results.NoContent();
        });

        // Libraries the user may open, with tile covers and counts.
        api.MapGet("/libraries", async (HttpContext ctx, UserService users, AppDb db, CancellationToken ct) =>
        {
            var allowed = users.AllowedLibraryIds(ctx.User.UserId());
            var hidden = users.Preferences(ctx.User.UserId()).HiddenLibraries.ToHashSet();
            var counts = await db.Series.Where(s => allowed.Contains(s.LibraryId)).For(users.SeesAdult(ctx.User.UserId())).GroupBy(s => s.LibraryId)
                .Select(g => new { g.Key, Series = g.Count(), Items = g.Sum(s => s.ItemCount), Cover = g.OrderByDescending(s => s.UpdatedAt).Select(s => new { s.CoverKey, s.CoverBlurhash }).FirstOrDefault() })
                .ToDictionaryAsync(x => x.Key, ct);
            return users.Libraries().Where(l => allowed.Contains(l.Id)).Select(l =>
            {
                counts.TryGetValue(l.Id, out var c);
                return new
                {
                    library = new LibraryDto(l.Id, l.Name, l.Kind, l.SortOrder, l.Adult, l.CoverKey ?? c?.Cover?.CoverKey, l.CoverKey != null ? null : c?.Cover?.CoverBlurhash,
                        c?.Series ?? 0, c?.Items ?? 0, l.LastScanAt),
                    hidden = hidden.Contains(l.Id),
                };
            }).ToList();
        });

        // Series grid of one library: sort, filter, paging. limit=0 returns everything.
        api.MapGet("/libraries/{id:int}/series", async (int id, HttpContext ctx, UserService users, AppDb db, CancellationToken ct,
            string sort = "name", string dir = "asc", int offset = 0, int limit = 100, string? q = null, string? letter = null) =>
        {
            if (!users.AllowedLibraryIds(ctx.User.UserId()).Contains(id)) return Results.NotFound();
            var query = db.Series.AsNoTracking().Where(s => s.LibraryId == id).For(users.SeesAdult(ctx.User.UserId()));
            if (!string.IsNullOrWhiteSpace(q))
            {
                foreach (var token in NameParser.Normalize(q).Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    query = query.Where(s => s.SearchText.Contains(token));
            }
            if (!string.IsNullOrWhiteSpace(letter))
            {
                var l = letter.ToLowerInvariant();
                query = l == "#" ? query.Where(s => string.Compare(s.SortName, "a") < 0) : query.Where(s => s.SortName.StartsWith(l));
            }
            var desc = dir.Equals("desc", StringComparison.OrdinalIgnoreCase);
            query = (sort, desc) switch
            {
                ("added", false) => query.OrderBy(s => s.AddedAt),
                ("added", true) => query.OrderByDescending(s => s.AddedAt),
                ("updated", false) => query.OrderBy(s => s.UpdatedAt),
                ("updated", true) => query.OrderByDescending(s => s.UpdatedAt),
                ("year", false) => query.OrderBy(s => s.Year == null).ThenBy(s => s.Year).ThenBy(s => s.SortName),
                ("year", true) => query.OrderByDescending(s => s.Year).ThenBy(s => s.SortName),
                ("count", false) => query.OrderBy(s => s.ItemCount),
                ("count", true) => query.OrderByDescending(s => s.ItemCount),
                ("random", _) => query.OrderBy(s => EF.Functions.Random()),
                (_, true) => query.OrderByDescending(s => s.SortName),
                _ => query.OrderBy(s => s.SortName),
            };
            var total = await query.CountAsync(ct);
            if (offset > 0) query = query.Skip(offset);
            if (limit > 0) query = query.Take(Math.Min(limit, 1000));
            var page = await query.ToListAsync(ct);
            return Results.Ok(new PagedDto<SeriesCardDto>(total, await Cards(db, ctx.User.UserId(), page, ct)));
        });

        api.MapGet("/series/{id:int}", async (int id, HttpContext ctx, UserService users, AppDb db, MetadataService meta, SettingsService settings, CancellationToken ct) =>
        {
            var s = await db.Series.AsNoTracking().Include(x => x.Library).Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s == null || !users.CanOpen(ctx.User.UserId(), s.LibraryId, s.Adult == true && !s.Library!.Adult)) return Results.NotFound();
            var uid = ctx.User.UserId();
            var progress = await db.Progress.AsNoTracking().Where(p => p.UserId == uid && p.SeriesId == id).ToDictionaryAsync(p => p.ItemId, ct);
            var items = s.Items.OrderBy(i => i.SortKey).ToList();
            // Continue: the most recently touched unfinished item, else the first unfinished one.
            var cont = progress.Values.Where(p => !p.Finished).OrderByDescending(p => p.UpdatedAt).Select(p => (int?)p.ItemId).FirstOrDefault()
                ?? items.FirstOrDefault(i => !progress.TryGetValue(i.Id, out var p) || !p.Finished)?.Id;
            return Results.Ok(new SeriesDetailDto(s.Id, s.LibraryId, s.Library!.Name, s.Library.Kind, s.Name, s.OriginalName, s.Summary, s.Authors,
                s.Narrators, s.Genres, s.Tags, s.Publisher, s.Language, s.Year, s.Status, s.AgeRating, s.CoverKey, s.CoverBlurhash, s.CoverAspect,
                s.ItemCount, s.TotalPages, s.TotalDuration, s.AddedAt, s.UpdatedAt, s.LockedFields, s.ProviderIds, s.CoverLocked,
                s.BackdropKey, s.BackdropBlurhash, s.Rating, meta.LinksFor(s.ProviderIds, saga: items.Count > 1 && s.Library!.Kind is LibraryKind.Book or LibraryKind.Audiobook), s.MetadataFetchedAt, items.Select(i => Map.Card(i, progress.GetValueOrDefault(i.Id))).ToList(), cont,
                await LinkEndpoints.CompanionsAsync(db, uid, users, items.Select(i => i.Id).ToList(), ct), (await Cards(db, uid, [s], ct))[0].Formats)
            {
                Origin = Media.Reading.Type(s.Origin), ReadingMode = s.ReadingMode, Artists = s.Artists, Theme = ThemeEndpoints.Url(s), Banner = s.BannerKey, Poster = PosterOf(s, settings),
                Reading = Media.Reading.Drawn(s.Library.Kind) ? Media.Reading.ModeOf(s.Library.Kind, s.Origin, s.LongStrip, s.ReadingMode, s.Library.ReadingMode) : null,
            });
        });

        api.MapGet("/items/{id:int}", async (int id, HttpContext ctx, UserService users, AppDb db, MetadataService meta, SettingsService settings, CancellationToken ct) =>
        {
            var i = await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(s => s!.Library)
                .Include(x => x.Tracks).Include(x => x.Chapters).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (i == null || !users.CanOpen(ctx.User.UserId(), i.LibraryId, i.Series!.Adult == true && !i.Series.Library!.Adult)) return Results.NotFound();
            var uid = ctx.User.UserId();
            var p = await db.Progress.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == uid && x.ItemId == id, ct);
            var siblings = await db.Items.AsNoTracking().Where(x => x.SeriesId == i.SeriesId).OrderBy(x => x.SortKey).Select(x => x.Id).ToListAsync(ct);
            var pos = siblings.IndexOf(i.Id);
            return Results.Ok(new ItemDetailDto(Map.Card(i, p), i.LibraryId, i.Series!.Library!.Kind, i.Series.Name, i.Series.CoverKey,
                i.Summary ?? i.Series.Summary, i.Authors, i.Narrators, i.Genres, i.Publisher, i.Language, i.Isbn, i.Size,
                ctx.User.IsAdmin() ? i.Path : Path.GetFileName(i.Path),
                i.Tracks.OrderBy(t => t.Index).Select(t => new TrackDto(t.Index, t.Title, t.Duration, t.Offset, t.Mime, t.Size)).ToList(),
                i.Chapters.OrderBy(c => c.Index).Select(c => new ChapterDto(c.Index, c.Title, c.Start, c.End)).ToList(),
                pos > 0 ? siblings[pos - 1] : null, pos >= 0 && pos < siblings.Count - 1 ? siblings[pos + 1] : null,
                ImageVersion(i), i.ProviderIds, i.LockedFields, i.CoverLocked, meta.LinksFor(i.ProviderIds), i.MetadataFetchedAt, i.PublishedAt,
                (await LinkEndpoints.CompanionsAsync(db, uid, users, [i.Id], ct)).GetValueOrDefault(i.Id) ?? [], i.Series.BackdropKey, i.Tags, i.AgeRating, i.Rating)
            {
                Origin = Media.Reading.Type(i.Series.Origin), Saga = i.Saga, SagaNumber = i.SagaNumber, Artists = i.Artists, Guests = i.Guests, Theme = ThemeEndpoints.Url(i) ?? ThemeEndpoints.Url(i.Series), SeriesSummary = i.Summary == null && i.Series.Summary != null, SeriesBanner = i.Series.BannerKey, SeriesPoster = PosterOf(i.Series, settings),
                Reading = Media.Reading.Drawn(i.Series.Library.Kind) ? Media.Reading.ModeOf(i.Series.Library.Kind, i.Series.Origin, i.Series.LongStrip, i.Series.ReadingMode, i.Series.Library.ReadingMode) : null,
            });
        });

        // Everything the home page needs in one round trip.
        api.MapGet("/home", async (HttpContext ctx, UserService users, SettingsService settings, AppDb db, CancellationToken ct, string? spotlight = null, string? spotlightLibraries = null) =>
        {
            var uid = ctx.User.UserId();
            var libs = users.HomeLibraryIds(uid);
            var adult = users.SeesAdult(uid);
            var size = Math.Clamp(settings.GetInt("home.rowSize"), 6, 60);

            var recent = await db.Progress.AsNoTracking().Where(p => p.UserId == uid).OrderByDescending(p => p.UpdatedAt).Take(80).ToListAsync(ct);
            var inProgressIds = recent.Where(p => !p.Finished && p.Percent > 0).Select(p => p.ItemId).ToList();
            var finished = recent.Where(p => p.Finished).ToList();

            // "Up next": for recently finished items, the following unfinished item of the same series.
            var upNextIds = new List<int>();
            var seenSeries = new HashSet<int>(recent.Where(p => !p.Finished).Select(p => p.SeriesId));
            foreach (var f in finished)
            {
                if (!seenSeries.Add(f.SeriesId)) continue;
                var cur = await db.Items.AsNoTracking().Where(i => i.Id == f.ItemId).Select(i => new { i.SortKey }).FirstOrDefaultAsync(ct);
                if (cur == null) continue;
                var next = await db.Items.AsNoTracking().Where(i => i.SeriesId == f.SeriesId && i.SortKey > cur.SortKey)
                    .Where(i => !db.Progress.Any(p => p.UserId == uid && p.ItemId == i.Id && p.Finished))
                    .OrderBy(i => i.SortKey).Select(i => i.Id).FirstOrDefaultAsync(ct);
                if (next != 0) upNextIds.Add(next);
                if (upNextIds.Count >= size) break;
            }

            var wanted = inProgressIds.Concat(upNextIds).Distinct().ToList();
            var items = await db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library)
                .Where(i => wanted.Contains(i.Id) && libs.Contains(i.LibraryId)).For(adult).ToDictionaryAsync(i => i.Id, ct);
            var progress = recent.ToDictionary(p => p.ItemId);
            ContinueDto C(int id) => new(Map.Card(items[id], progress.GetValueOrDefault(id)), items[id].Series!.Name, items[id].LibraryId, items[id].Series!.Library!.Kind);

            var rows = new List<object>();
            foreach (var lib in users.Libraries().Where(l => libs.Contains(l.Id)))
            {
                var added = await db.Series.AsNoTracking().Where(s => s.LibraryId == lib.Id).For(adult).OrderByDescending(s => s.AddedAt).Take(size).ToListAsync(ct);
                if (added.Count == 0) continue;
                var updated = await db.Series.AsNoTracking().Where(s => s.LibraryId == lib.Id && s.UpdatedAt > s.AddedAt.AddMinutes(10)).For(adult)
                    .OrderByDescending(s => s.UpdatedAt).Take(size).ToListAsync(ct);
                rows.Add(new
                {
                    library = new { lib.Id, lib.Name, lib.Kind },
                    recentlyAdded = await Cards(db, uid, added, ct),
                    recentlyUpdated = await Cards(db, uid, updated, ct),
                });
            }

            // Spotlight, the banner of the home page. What it shows is a server setting the user can override.
            var source = spotlight is { Length: > 0 } ? spotlight : settings.Get("home.spotlight");
            var count = Math.Clamp(settings.GetInt("home.spotlightCount"), 1, 20);
            List<int> Chosen(string list) => list.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, out var id) ? id : 0).Where(libs.Contains).ToList();
            // The libraries this person chose, else those of the server, else all of them.
            var pool = spotlightLibraries is { Length: > 0 } && Chosen(spotlightLibraries) is { Count: > 0 } own ? own : Chosen(settings.Get("home.spotlightLibraries")) is { Count: > 0 } usual ? usual : libs.ToList();
            var q = db.Series.AsNoTracking().Where(s => pool.Contains(s.LibraryId) && (s.BackdropKey != null || s.CoverKey != null));
            // No 18+ in the big banner, which everyone around the screen sees, unless an administrator turned it on for this person.
            if (!users.State(uid).AdultInBanner) q = q.Where(s => s.Adult != true && !s.Library!.Adult);
            var readingSeries = recent.Where(p => !p.Finished).Select(p => p.SeriesId).Distinct().ToList();
            q = source switch
            {
                "updated" => q.Where(s => s.UpdatedAt > s.AddedAt.AddMinutes(10)),
                "topRated" => q.Where(s => s.Rating != null),
                "continue" => q.Where(s => readingSeries.Contains(s.Id)),
                "unread" => q.Where(s => !db.Progress.Any(p => p.UserId == uid && p.SeriesId == s.Id)),
                _ => q,
            };
            var preferBanner = settings.GetBool("home.spotlightRequireBanner") && source != "continue";
            var spot = source == "off" ? [] : await Spotlight(q, source, pool, count, preferBanner, settings.GetBool("posters.cover"), ct);
            if (source == "continue") spot = spot.OrderBy(s => readingSeries.IndexOf(s.Id)).ToList();

            return Results.Ok(new
            {
                spotlight = spot,
                spotlightSource = source,
                sections = settings.Get("home.sections").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                continueItems = inProgressIds.Where(items.ContainsKey).Take(size).Select(C).ToList(),
                upNext = upNextIds.Where(items.ContainsKey).Take(size).Select(C).ToList(),
                libraries = rows,
            });
        });

        api.MapGet("/search", async (string q, HttpContext ctx, UserService users, AppDb db, CancellationToken ct, int limit = 12) =>
        {
            var nq = NameParser.Normalize(q);
            if (nq.Length < 2) return Results.Ok(new { series = Array.Empty<object>(), items = Array.Empty<object>(), people = Array.Empty<object>() });
            var libs = users.AllowedLibraryIds(ctx.User.UserId());
            limit = Math.Clamp(limit, 1, 50);
            // Every word must appear, in any order: "attaque titans" finds "L'Attaque des Titans".
            var tokens = nq.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var adult = users.SeesAdult(ctx.User.UserId());
            var sq = db.Series.AsNoTracking().Where(s => libs.Contains(s.LibraryId)).For(adult);
            var iq = db.Items.AsNoTracking().Where(i => libs.Contains(i.LibraryId)).For(adult);
            foreach (var t in tokens) { sq = sq.Where(s => s.SearchText.Contains(t)); iq = iq.Where(i => i.SearchText.Contains(t)); }
            var series = await sq.OrderBy(s => s.SortName.StartsWith(nq) ? 0 : 1).ThenBy(s => s.SortName).Take(limit).Include(s => s.Library).ToListAsync(ct);
            var items = await iq.OrderBy(i => i.SortKey).Take(limit).Include(i => i.Series).ThenInclude(s => s!.Library).ToListAsync(ct);
            var pq = db.People.AsNoTracking().Where(p => db.Credits.Any(c => c.PersonId == p.Id && db.Series.Any(s => s.Id == c.SeriesId && libs.Contains(s.LibraryId) && (adult || s.Adult != true || s.Library!.Adult))));
            foreach (var t in tokens) pq = pq.Where(p => p.SortName.Contains(t));
            return Results.Ok(new
            {
                people = await pq.OrderByDescending(p => db.Credits.Count(c => c.PersonId == p.Id)).Take(Math.Min(limit, 12)).Select(p => new PersonDto(p.Id, p.Name, p.PortraitKey, p.PortraitBlurhash, db.Credits.Count(c => c.PersonId == p.Id))).ToListAsync(ct),
                series = (await Cards(db, ctx.User.UserId(), series, ct)).Select((c, n) => new { card = c, libraryName = series[n].Library!.Name, kind = series[n].Library!.Kind }),
                items = items.Select(i => new { card = Map.Card(i, null), seriesName = i.Series!.Name, libraryId = i.LibraryId, kind = i.Series.Library!.Kind }),
            });
        });
    }

    /// <summary>Changes whenever the file changes; reader URLs carry it so pages can be cached forever.</summary>
    public static string ImageVersion(Item i) => ImageServiceKey(i.Signature);
    private static string ImageServiceKey(string s) => Media.ImageService.KeyFor(s)[..8];

    /// <summary>Wider than this, a cover is not a poster: those of audiobooks are square.</summary>
    private const float TallCover = .85f;
    /// <summary>The tall picture for a phone. When no source has one, the cover of the book can take its place, rather than a drawing.</summary>
    private static string? PosterOf(Series s, SettingsService settings) => s.PosterKey ?? (settings.GetBool("posters.cover") && s.CoverAspect < TallCover && (s.BackdropKey == null || s.BackdropSource?.StartsWith("glass") == true) ? s.CoverKey : null);

    public record SpotlightDto(int Id, int LibraryId, string Name, string? Summary, int? Year, string? Genres, double? Rating, string? Authors, string? Cover, string? CoverBlurhash,
        float CoverAspect, string? Backdrop, string? BackdropBlurhash, int ItemCount, LibraryKind Kind, string? Banner = null, string? Poster = null);

    /// <summary>
    /// The banner of the home page: each library in turn gives one, so that manga, which nearly all have a wide picture, do not take
    /// every place. Within a library, those with a banner (when they are preferred) and a summary come first; the others fill in.
    /// </summary>
    private static async Task<List<SpotlightDto>> Spotlight(IQueryable<Series> q, string source, List<int> libraries, int count, bool preferBanner, bool coverAsPoster, CancellationToken ct)
    {
        var shelves = new List<Queue<SpotlightDto>>();
        foreach (var lib in libraries)
        {
            var mine = q.Where(s => s.LibraryId == lib).OrderBy(s => preferBanner && (s.BackdropKey == null || (s.BackdropSource != null && s.BackdropSource.StartsWith("glass"))) ? 1 : 0)
                .ThenBy(s => s.Summary != null || s.Items.Any(i => i.Summary != null) ? 0 : 1);
            mine = source switch
            {
                "recent" => mine.ThenByDescending(s => s.AddedAt),
                "updated" => mine.ThenByDescending(s => s.UpdatedAt),
                "topRated" => mine.ThenByDescending(s => s.Rating).ThenBy(s => EF.Functions.Random()),
                _ => mine.ThenBy(s => EF.Functions.Random()),
            };
            var found = await mine.Take(count).Select(s => new SpotlightDto(s.Id, s.LibraryId, s.Name,
                // Books carry their summary themselves: the first one that has one speaks for the series.
                s.Summary ?? s.Items.Where(i => i.Summary != null).OrderBy(i => i.SortKey).Select(i => i.Summary).FirstOrDefault(),
                s.Year, s.Genres, s.Rating, s.Authors ?? s.Artists, s.CoverKey, s.CoverBlurhash, s.CoverAspect, s.BackdropKey, s.BackdropBlurhash, s.ItemCount, s.Library!.Kind, s.BannerKey, s.PosterKey ?? (coverAsPoster && s.CoverAspect < TallCover && (s.BackdropKey == null || (s.BackdropSource != null && s.BackdropSource.StartsWith("glass"))) ? s.CoverKey : null))).ToListAsync(ct);
            if (found.Count > 0) shelves.Add(new(found));
        }
        // One from each, in a new order at every round.
        var spot = new List<SpotlightDto>();
        while (spot.Count < count && shelves.Count > 0)
        {
            foreach (var shelf in shelves.OrderBy(_ => Random.Shared.Next()).ToList())
            {
                if (spot.Count >= count) break;
                spot.Add(shelf.Dequeue());
            }
            shelves.RemoveAll(s => s.Count == 0);
        }
        return spot;
    }

    /// <summary>Series cards with the user's progress, the library type and the file formats, in three small queries.</summary>
    internal static async Task<List<SeriesCardDto>> Cards(AppDb db, int uid, List<Series> list, CancellationToken ct)
    {
        if (list.Count == 0) return [];
        var ids = list.Select(s => s.Id).ToList();
        var finished = await db.Progress.AsNoTracking().Where(p => p.UserId == uid && ids.Contains(p.SeriesId) && p.Finished)
            .GroupBy(p => p.SeriesId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var names = await db.Items.AsNoTracking().Where(i => ids.Contains(i.SeriesId))
            .GroupBy(i => i.SeriesId).Select(g => new { g.Key, A = g.Min(i => i.FileName), B = g.Max(i => i.FileName) }).ToListAsync(ct);
        // "Foundation.00 (250MB)" is a folder with a dot in its name, not a format.
        static string Ext(string? f) => Path.GetExtension(f ?? "").TrimStart('.').ToLowerInvariant() is { Length: > 0 and <= 5 } e && e.All(char.IsAsciiLetterOrDigit) && !e.All(char.IsAsciiDigit) ? e : "folder";
        var formats = names.ToDictionary(x => x.Key, x => new[] { x.A, x.B }.Select(Ext).Distinct().ToList());
        // An audiobook in a folder: the format of its files.
        var folders = formats.Where(f => f.Value.Contains("folder")).Select(f => f.Key).ToList();
        if (folders.Count > 0)
            foreach (var t in await (from t in db.AudioTracks.AsNoTracking() join i in db.Items on t.ItemId equals i.Id where folders.Contains(i.SeriesId) && t.Index == 0 group t.Path by i.SeriesId into g select new { g.Key, Path = g.Min() }).ToListAsync(ct))
                formats[t.Key] = formats[t.Key].Select(e => e == "folder" ? Ext(t.Path) : e).Distinct().ToList();
        // A series of books whose genres are only written on the books: the ones its books share most.
        var bare = list.Where(s => string.IsNullOrEmpty(s.Genres)).Select(s => s.Id).ToList();
        var genres = bare.Count == 0 ? [] : (await db.Items.AsNoTracking().Where(i => bare.Contains(i.SeriesId) && i.Genres != null && i.Genres != "").Select(i => new { i.SeriesId, i.Genres }).ToListAsync(ct))
            .GroupBy(i => i.SeriesId).ToDictionary(g => g.Key, g => string.Join(", ", g.SelectMany(i => i.Genres!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .GroupBy(x => x, StringComparer.OrdinalIgnoreCase).OrderByDescending(x => x.Count()).Take(6).Select(x => x.Key)));
        var libIds = list.Select(s => s.LibraryId).Distinct().ToList();
        var kinds = await db.Libraries.AsNoTracking().Where(l => libIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Kind, ct);
        return list.Select(s =>
        {
            var done = finished.GetValueOrDefault(s.Id);
            var pct = s.ItemCount > 0 ? Math.Round(done / (double)s.ItemCount, 3) : 0;
            return Map.Card(s, pct, done, kinds.TryGetValue(s.LibraryId, out var k) ? k : null, formats.GetValueOrDefault(s.Id), genres.GetValueOrDefault(s.Id));
        }).ToList();
    }
}
