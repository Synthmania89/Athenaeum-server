using AthenaeumServer.Metadata;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Scanning;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Api;

public static class BrowseEndpoints
{
    /// <summary>The first words of a text, on one line.</summary>
    internal static string? Beginning(string? text, int length)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var one = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (one.Length <= length) return one;
        var end = one.LastIndexOf(' ', length);
        return one[..(end > length / 2 ? end : char.IsHighSurrogate(one[length - 1]) ? length - 1 : length)].TrimEnd(' ', ',', '.', ';', ':') + "…";
    }

    public static void MapBrowse(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/me", (HttpContext ctx, UserService users) =>
        {
            var id = ctx.User.UserId();
            return Results.Ok(new { id, name = ctx.User.Identity!.Name, role = ctx.User.IsAdmin() ? "admin" : "user", isAdmin = ctx.User.IsAdmin(), rights = users.RightsOf(ctx.User), since = users.State(id).Since,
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

        // What the person took out of "Continue", the last one first.
        api.MapGet("/me/aside", async (HttpContext ctx, UserService users, AppDb db, CancellationToken ct) =>
        {
            var id = ctx.User.UserId(); var libs = users.AllowedLibraryIds(id);
            var aside = await db.Progress.AsNoTracking().Where(p => p.UserId == id && p.AsideAt != null && !p.Finished).OrderByDescending(p => p.AsideAt).Take(200).ToListAsync(ct);
            var ids = aside.Select(p => p.ItemId).ToList();
            var items = await db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library).Where(i => ids.Contains(i.Id) && libs.Contains(i.LibraryId)).For(users.SeesAdult(id)).ToDictionaryAsync(i => i.Id, ct);
            return aside.Where(p => items.ContainsKey(p.ItemId)).Select(p => Map.Begun(items[p.ItemId], p)).ToList();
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
            return await users.SavePreferencesAsync(ctx.User.UserId(), prefs) ? Results.NoContent() : Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        });

        // Only what was chosen just now: another device that was open meanwhile keeps nothing old of its own over it.
        api.MapPut("/me/preferences/changes", async (HttpContext ctx, UserService users, PreferenceChanges changes) =>
            await users.ChangePreferencesAsync(ctx.User.UserId(), changes) ? Results.NoContent() : Results.StatusCode(StatusCodes.Status413PayloadTooLarge));

        // Libraries the user may open, with tile covers and counts.
        api.MapGet("/libraries", async (HttpContext ctx, UserService users, AppDb db, CancellationToken ct) =>
        {
            var allowed = users.AllowedLibraryIds(ctx.User.UserId());
            var hidden = users.Preferences(ctx.User.UserId()).HiddenLibraries.ToHashSet();
            var counts = await (await Families.OneEachAsync(db, users, ctx.User.UserId(), db.Series.Where(s => allowed.Contains(s.LibraryId)).For(users.SeesAdult(ctx.User.UserId())), ct)).GroupBy(s => s.LibraryId)
                .Select(g => new { g.Key, Series = g.Count(), Items = g.Sum(s => s.ItemCount), Cover = g.OrderByDescending(s => s.UpdatedAt).Select(s => new { s.CoverKey, s.CoverBlurhash }).FirstOrDefault() })
                .ToDictionaryAsync(x => x.Key, ct);
            return users.Libraries().Where(l => allowed.Contains(l.Id)).Select(l =>
            {
                counts.TryGetValue(l.Id, out var c);
                return new
                {
                    library = new LibraryDto(l.Id, l.Name, l.Kind, l.SortOrder, l.Adult, l.CoverKey ?? c?.Cover?.CoverKey, l.CoverKey != null ? null : c?.Cover?.CoverBlurhash,
                        c?.Series ?? 0, c?.Items ?? 0, l.LastScanAt) { Category = l.Category, Icon = Scanning.Rules.Of(l).Icon },
                    hidden = hidden.Contains(l.Id),
                };
            }).ToList();
        });

        // Series grid of one library: sort, filter, paging. limit=0 returns everything.
        api.MapGet("/libraries/{id:int}/series", async (int id, [AsParameters] Filter f, HttpContext ctx, UserService users, AppDb db, CancellationToken ct,
            string sort = "name", string dir = "asc", string? then = null, string? thenDir = null, int offset = 0, int limit = 100) =>
        {
            var uid = ctx.User.UserId();
            if (!users.AllowedLibraryIds(uid).Contains(id)) return Results.NotFound();
            var query = Finder.Apply(db.Series.AsNoTracking().Where(s => s.LibraryId == id).For(users.SeesAdult(uid)), f, db, uid);
            // One card for a series that is here in several languages.
            query = await Families.OneEachAsync(db, users, uid, query, ct);
            var total = await query.CountAsync(ct);
            query = Finder.Order(query, db, uid, sort, dir.Equals("desc", StringComparison.OrdinalIgnoreCase), then, "desc".Equals(thenDir, StringComparison.OrdinalIgnoreCase));
            if (offset > 0) query = query.Skip(offset);
            if (limit > 0) query = query.Take(Math.Min(limit, 1000));
            var page = await query.ToListAsync(ct);
            return Results.Ok(new PagedDto<SeriesCardDto>(total, await Cards(db, uid, page, ct)));
        });

        api.MapGet("/series/{id:int}", async (int id, HttpContext ctx, UserService users, AppDb db, MetadataService meta, SettingsService settings, CancellationToken ct, string? tongue = null) =>
        {
            var s = await db.Series.AsNoTracking().Include(x => x.Library).Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id, ct);
            // Its books went to the page of their saga, or came back from there.
            if (s == null && SagaEndpoints.Went(id) is { } went) return Results.NotFound(new { error = "Cette série est maintenant ailleurs.", went });
            if (s == null || !users.CanOpen(ctx.User.UserId(), s.LibraryId, s.Adult == true && !s.Library!.Adult)) return Results.NotFound();
            var uid = ctx.User.UserId();
            var progress = await db.Progress.AsNoTracking().Where(p => p.UserId == uid && p.SeriesId == id).ToDictionaryAsync(p => p.ItemId, ct);
            var ways = s.Library!.Kind == LibraryKind.Podcast ? null : await WaysEndpoints.OfSeriesAsync(db, users, uid, s, ct);
            // Its books are here in several languages, side by side in its folder: those of one of them, when the page asks for that ("auto": the one that suits this person).
            var shown = tongue == null ? null : WaysEndpoints.TongueFor(s, WaysEndpoints.TonguesIn(s.Items), tongue, users.Preferences(uid), users.TongueOf(uid), progress);
            var items = (shown == null ? s.Items : Families.Beside(s.Items, shown, i => i.Language)).OrderBy(i => i.SortKey).ToList();
            // Continue: the most recently touched unfinished item, else the first unfinished one.
            var cont = progress.Values.Where(p => !p.Finished).OrderByDescending(p => p.UpdatedAt).Select(p => (int?)p.ItemId).FirstOrDefault()
                ?? items.FirstOrDefault(i => !progress.TryGetValue(i.Id, out var p) || !p.Finished)?.Id;
            return Results.Ok(new SeriesDetailDto(s.Id, s.LibraryId, s.Library!.Name, s.Library.Kind, s.Name, s.OriginalName, s.Summary, s.Authors,
                s.Narrators, s.Genres, s.Tags, s.Publisher, shown ?? s.Language, s.Year, s.Status, s.AgeRating, s.CoverKey, s.CoverBlurhash, s.CoverAspect,
                shown == null ? s.ItemCount : items.Count, shown == null ? s.TotalPages : items.Sum(i => (long)i.PageCount), shown == null ? s.TotalDuration : items.Sum(i => i.Duration), s.AddedAt, s.UpdatedAt, s.LockedFields, s.ProviderIds, s.CoverLocked,
                s.BackdropKey, s.BackdropBlurhash, s.Rating, meta.LinksFor(s.ProviderIds, saga: items.Count > 1 && s.Library!.Kind is LibraryKind.Book or LibraryKind.Audiobook), s.MetadataFetchedAt, items.Select(i => Map.Card(i, progress.GetValueOrDefault(i.Id))).ToList(), cont,
                await LinkEndpoints.CompanionsAsync(db, uid, users, items.Select(i => i.Id).ToList(), ct), (await Cards(db, uid, [s], ct))[0].Formats)
            {
                Custom = ctx.User.IsAdmin() && s.Custom, Origin = Media.Reading.Type(s.Origin), ReadingMode = s.ReadingMode, Artists = s.Artists, Theme = ThemeEndpoints.Url(s), Banner = s.BannerKey, Poster = PosterOf(s, settings),
                Ways = ways, Alone = s.Alone, Form = Forms.Of(s), FormSaid = Forms.Clean(s.Form), Studios = s.Studios, Within = await WithinAsync(db, s.GroupId, ct),
                Reading = Media.Reading.Drawn(s.Library.Kind) ? Media.Reading.ModeOf(s.Library.Kind, s.Origin, s.LongStrip, s.ReadingMode, s.Library.ReadingMode) : null,
            });
        });

        // The episodes of a show with what they are about and who speaks, some at a time: a show may have thousands.
        api.MapGet("/series/{id:int}/episodes", async (int id, HttpContext ctx, UserService users, AppDb db, CancellationToken ct, string? q = null, string order = "newest", int offset = 0, int limit = 30, string show = "all") =>
        {
            var s = await db.Series.AsNoTracking().Include(x => x.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (s == null || !users.CanOpen(ctx.User.UserId(), s.LibraryId, s.Adult == true && !s.Library!.Adult)) return Results.NotFound();
            var some = db.Items.AsNoTracking().Where(i => i.SeriesId == id);
            foreach (var word in NameParser.Normalize(q ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
                some = some.Where(i => i.SearchText.Contains(word) || (i.Guests != null && EF.Functions.Like(i.Guests, $"%{word}%")) || (i.Summary != null && EF.Functions.Like(i.Summary, $"%{word}%")));
            var me = ctx.User.UserId();
            some = show switch
            {
                "new" => some.Where(i => !db.Progress.Any(p => p.UserId == me && p.ItemId == i.Id && (p.Finished || p.Percent > 0))),
                "started" => some.Where(i => db.Progress.Any(p => p.UserId == me && p.ItemId == i.Id && !p.Finished && p.Percent > 0)),
                "done" => some.Where(i => db.Progress.Any(p => p.UserId == me && p.ItemId == i.Id && p.Finished)),
                _ => some,
            };
            var total = await some.CountAsync(ct);
            // The place of an episode is the newest first; the oldest are the last.
            var list = await (order == "oldest" ? some.OrderByDescending(i => i.SortKey) : some.OrderBy(i => i.SortKey)).Skip(Math.Max(0, offset)).Take(Math.Clamp(limit, 1, 100)).ToListAsync(ct);
            var ids = list.Select(i => i.Id).ToList(); var uid = ctx.User.UserId();
            var progress = await db.Progress.AsNoTracking().Where(p => p.UserId == uid && ids.Contains(p.ItemId)).ToDictionaryAsync(p => p.ItemId, ct);
            var credits = await db.Credits.AsNoTracking().Where(c => c.SeriesId == id && (c.ItemId == null || ids.Contains(c.ItemId.Value))).OrderBy(c => c.Order)
                .Join(db.People, c => c.PersonId, p => p.Id, (c, p) => new { c.ItemId, c.Role, c.Order, p.Id, p.Name, p.PortraitKey, p.PortraitBlurhash }).ToListAsync(ct);
            return Results.Ok(new PagedDto<EpisodeDto>(total, list.Select(i =>
            {
                var own = credits.Where(c => c.ItemId == i.Id).ToList();
                var people = own.Concat(credits.Where(c => c.ItemId == null && own.All(o => o.Role != c.Role))).Where(c => c.Role is CreditRole.Author or CreditRole.Guest).OrderBy(c => c.Role == CreditRole.Guest).ThenBy(c => c.Order).DistinctBy(c => c.Id)
                    .Select(c => new EpisodePersonDto(c.Id, c.Name, c.Role == CreditRole.Guest ? "guest" : "host", c.PortraitKey, c.PortraitBlurhash)).ToList();
                // Not read yet: the names alone.
                foreach (var (names, role) in new[] { (i.Authors ?? s.Authors, "host"), (i.Guests, "guest") })
                    if (people.All(p => p.Role != role)) people.AddRange((names ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(n => people.All(p => p.Name != n)).Select(n => new EpisodePersonDto(null, n, role, null, null)));
                return new EpisodeDto(Map.Card(i, progress.GetValueOrDefault(i.Id)), Beginning(i.Summary, 420), i.PublishedAt, i.Rating, people);
            }).ToList()));
        });

        // What is played after an episode: the next one that was not heard to the end, towards the newest or towards the oldest. "place": where the episode is, from the newest.
        api.MapGet("/items/{id:int}/following", async (int id, HttpContext ctx, UserService users, AppDb db, CancellationToken ct, string way = "newer") =>
        {
            var i = await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(s => s!.Library).FirstOrDefaultAsync(x => x.Id == id, ct);
            var uid = ctx.User.UserId();
            if (i == null || !users.CanOpen(uid, i.LibraryId, i.Series!.Adult == true && !i.Series.Library!.Adult)) return Results.NotFound();
            var others = db.Items.AsNoTracking().Where(x => x.SeriesId == i.SeriesId && x.Id != id);
            // In the language of this one: a series may have its volumes in two.
            if (Languages.Two(i.Language) != null && await OtherTonguesAsync(db, i, ct) is { Count: > 0 } foreign) others = others.Where(x => !foreign.Contains(x.Id));
            var place = await others.CountAsync(x => x.SortKey < i.SortKey, ct);
            // The place of an episode is counted from the newest; the volumes of a book, from the first.
            var up = i.Series.Library!.Kind == LibraryKind.Podcast && way != "older";
            var left = others.Where(x => !db.Progress.Any(p => p.UserId == uid && p.ItemId == x.Id && p.Finished));
            var next = await (up ? left.Where(x => x.SortKey < i.SortKey).OrderByDescending(x => x.SortKey) : left.Where(x => x.SortKey > i.SortKey).OrderBy(x => x.SortKey)).FirstOrDefaultAsync(ct);
            var p = next == null ? null : await db.Progress.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == uid && x.ItemId == next.Id, ct);
            return Results.Ok(new { place, next = next == null ? null : Map.Card(next, p) });
        });

        api.MapGet("/items/{id:int}", async (int id, HttpContext ctx, UserService users, AppDb db, MetadataService meta, SettingsService settings, CancellationToken ct) =>
        {
            var i = await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(s => s!.Library)
                .Include(x => x.Tracks).Include(x => x.Chapters).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (i == null || !users.CanOpen(ctx.User.UserId(), i.LibraryId, i.Series!.Adult == true && !i.Series.Library!.Adult)) return Results.NotFound();
            var uid = ctx.User.UserId();
            var p = await db.Progress.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == uid && x.ItemId == id, ct);
            var siblings = Families.Beside(await db.Items.AsNoTracking().Where(x => x.SeriesId == i.SeriesId).OrderBy(x => x.SortKey).Select(x => new { x.Id, x.Language }).ToListAsync(ct), i.Language, x => x.Language).Select(x => x.Id).ToList();
            var pos = siblings.IndexOf(i.Id);
            var beside = siblings.Count > 1 ? (Prev: pos > 0 ? siblings[pos - 1] : null, Next: pos >= 0 && pos < siblings.Count - 1 ? siblings[pos + 1] : (int?)null) : await InSagaAsync(db, i, users.AllowedLibraryIds(uid), users.SeesAdult(uid), ct);
            // A book that belongs to no series has this page only: what was written on that of its folder is said here.
            var closed = ByHand.Locks(i.LockedFields);
            string? Or(string field, string? own, Func<Series, string?> its) => own ?? (i.Series!.Alone && !closed.Contains(field) ? its(i.Series) : null);
            return Results.Ok(new ItemDetailDto(Map.Card(i, p), i.LibraryId, i.Series!.Library!.Kind, i.Series.Name, i.Series.CoverKey,
                ByHand.Summary(i, i.Series), Or("authors", i.Authors, s => s.Authors), Or("narrators", i.Narrators, s => s.Narrators), Or("genres", i.Genres, s => s.Genres), Or("publisher", i.Publisher, s => s.Publisher), Or("language", i.Language, s => s.Language), i.Isbn, i.Size,
                ctx.User.IsAdmin() ? i.Path : Path.GetFileName(i.Path),
                i.Tracks.OrderBy(t => t.Index).Select(t => new TrackDto(t.Index, t.Title, t.Duration, t.Offset, t.Mime, t.Size)).ToList(),
                i.Chapters.OrderBy(c => c.Index).Select(c => new ChapterDto(c.Index, c.Title, c.Start, c.End)).ToList(),
                beside.Prev, beside.Next,
                ImageVersion(i), i.ProviderIds, i.LockedFields, i.CoverLocked, meta.LinksFor(i.ProviderIds), i.MetadataFetchedAt, i.PublishedAt,
                (await LinkEndpoints.CompanionsAsync(db, uid, users, [i.Id], ct)).GetValueOrDefault(i.Id) ?? [], i.Series.BackdropKey, Or("tags", i.Tags, s => s.Tags), Or("ageRating", i.AgeRating, s => s.AgeRating), i.Rating ?? (i.Series.Alone && !closed.Contains("rating") ? i.Series.Rating : null))
            {
                Own = Care.OwnFields.Of(i.Extra), Custom = ctx.User.IsAdmin() && i.Custom, Alone = siblings.Count == 1, Origin = Media.Reading.Type(i.Series.Origin), Saga = i.Saga, SagaNumber = i.SagaNumber, Artists = Or("artists", i.Artists, s => s.Artists), Guests = i.Guests, Theme = ThemeEndpoints.Url(i) ?? ThemeEndpoints.Url(i.Series), SeriesSummary = i.Summary == null && ByHand.Summary(i, i.Series) != null, SeriesBanner = i.Series.BannerKey, SeriesPoster = PosterOf(i.Series, settings),
                Ways = await WaysEndpoints.OfItemAsync(db, users, uid, i, ct), Standalone = i.Series.Alone, Studios = i.Series.Studios, Within = await WithinAsync(db, i.Series.GroupId, ct),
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
            var inProgressIds = recent.Where(p => !p.Finished && p.Percent > 0 && p.AsideAt == null).Select(p => p.ItemId).ToList();
            var finished = recent.Where(p => p.Finished).ToList();

            // "Up next": for recently finished items, the following unfinished item of the same series.
            var upNextIds = new List<int>();
            var seenSeries = new HashSet<int>(recent.Where(p => !p.Finished).Select(p => p.SeriesId));
            foreach (var f in finished)
            {
                if (!seenSeries.Add(f.SeriesId)) continue;
                var cur = await db.Items.AsNoTracking().Include(i => i.Series).FirstOrDefaultAsync(i => i.Id == f.ItemId, ct);
                if (cur == null) continue;
                // The next volume of its trilogy, wherever it is, for a book that is alone in its folder.
                if (cur.Series!.ItemCount == 1)
                {
                    if ((await InSagaAsync(db, cur, libs, adult, ct)).Next is { } after && !recent.Any(p => p.ItemId == after)) upNextIds.Add(after);
                    if (upNextIds.Count >= size) break;
                    continue;
                }
                var foreign = Languages.Two(cur.Language) != null ? await OtherTonguesAsync(db, cur, ct) : [];
                var next = await db.Items.AsNoTracking().Where(i => i.SeriesId == f.SeriesId && i.SortKey > cur.SortKey && !foreign.Contains(i.Id))
                    .Where(i => !db.Progress.Any(p => p.UserId == uid && p.ItemId == i.Id && p.Finished))
                    .OrderBy(i => i.SortKey).Select(i => i.Id).FirstOrDefaultAsync(ct);
                if (next != 0) upNextIds.Add(next);
                if (upNextIds.Count >= size) break;
            }

            var wanted = inProgressIds.Concat(upNextIds).Distinct().ToList();
            var items = await db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library)
                .Where(i => wanted.Contains(i.Id) && libs.Contains(i.LibraryId)).For(adult).ToDictionaryAsync(i => i.Id, ct);
            var progress = recent.ToDictionary(p => p.ItemId);
            // A library may say that a few pages looked at are not a book that is being read.
            inProgressIds.RemoveAll(id => items.TryGetValue(id, out var i) && !users.RulesOf(i.LibraryId).Begun(progress[id].Percent));
            ContinueDto C(int id) => Map.Begun(items[id], progress.GetValueOrDefault(id));

            var rows = new List<object>();
            foreach (var lib in users.Libraries().Where(l => libs.Contains(l.Id)))
            {
                var shelf = await Families.OneEachAsync(db, users, uid, db.Series.AsNoTracking().Where(s => s.LibraryId == lib.Id).For(adult), ct);
                var added = await shelf.OrderByDescending(s => s.AddedAt.Date).ThenByDescending(s => s.Year).ThenByDescending(s => s.AddedAt).Take(size).ToListAsync(ct);
                if (added.Count == 0) continue;
                rows.Add(new
                {
                    library = new { lib.Id, lib.Name, lib.Kind },
                    recentlyAdded = await Cards(db, uid, added, ct),
                    releases = await ReleasesAsync(db, uid, lib, shelf, size, ct),
                });
            }

            // Spotlight, the banner of the home page. What it shows is a server setting the user can override.
            var source = spotlight is { Length: > 0 } ? spotlight : settings.Get("home.spotlight");
            var count = Math.Clamp(settings.GetInt("home.spotlightCount"), 1, 20);
            List<int> Chosen(string list) => list.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, out var id) ? id : 0).Where(libs.Contains).ToList();
            // The libraries this person chose, else those of the server, else all of them.
            var pool = spotlightLibraries is { Length: > 0 } && Chosen(spotlightLibraries) is { Count: > 0 } own ? own : Chosen(settings.Get("home.spotlightLibraries")) is { Count: > 0 } usual ? usual : libs.ToList();
            var q = db.Series.AsNoTracking().Where(s => pool.Contains(s.LibraryId) && (s.BackdropKey != null || s.CoverKey != null)).For(adult);
            // No 18+ in the big banner, which everyone around the screen sees, unless an administrator turned it on for this person.
            if (!users.State(uid).AdultInBanner) q = q.Where(s => s.Adult != true && !s.Library!.Adult);
            var readingSeries = recent.Where(p => !p.Finished && p.AsideAt == null).Select(p => p.SeriesId).Distinct().ToList();
            q = source switch
            {
                "topRated" => q.Where(s => s.Rating != null),
                "continue" => q.Where(s => readingSeries.Contains(s.Id)),
                "unread" => q.Where(s => !db.Progress.Any(p => p.UserId == uid && p.SeriesId == s.Id)),
                _ => q,
            };
            var preferBanner = settings.GetBool("home.spotlightRequireBanner") && source != "continue";
            var spot = source is "recent" or "updated" ? await NewestSpotlight(db, q, source == "updated", pool, count, settings.GetBool("posters.cover"), ct) : source == "off" ? [] : await Spotlight(q, source, pool, count, preferBanner, settings.GetBool("posters.cover"), ct);
            var single = spot.Where(s => s.ItemCount == 1 && s.Only == null && s.Kind != LibraryKind.Podcast).Select(s => s.Id).ToList();
            if (single.Count > 0)
            {
                var called = (await db.Items.AsNoTracking().Where(i => single.Contains(i.SeriesId) && i.Saga != null).ToListAsync(ct)).GroupBy(i => i.SeriesId).ToDictionary(g => g.Key, g => Map.Title(g.First()));
                spot = spot.Select(s => called.TryGetValue(s.Id, out var only) ? s with { Only = only } : s).ToList();
            }
            if (source == "continue") spot = spot.OrderBy(s => readingSeries.IndexOf(s.Id)).ToList();

            return Results.Ok(new
            {
                spotlight = spot,
                spotlightSource = source,
                sections = settings.Get("home.sections").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                continueItems = inProgressIds.Where(items.ContainsKey).Take(size).Select(C).ToList(),
                upNext = upNextIds.Where(items.ContainsKey).Take(size).Select(C).ToList(),
                libraries = rows,
                wanted = await Journals.JournalEndpoints.WantedAsync(db, users, uid, size, ct),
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
            var faces = await Families.FacesAsync(db, users, ctx.User.UserId(), sq, ct, apart: true);
            var series = await faces.Of(sq).OrderBy(s => s.SortName.StartsWith(nq) ? 0 : 1).ThenBy(s => s.SortName).Take(limit).Include(s => s.Library).ToListAsync(ct);
            var items = await iq.OrderBy(i => i.SortKey).Take(limit).Include(i => i.Series).ThenInclude(s => s!.Library).ToListAsync(ct);
            var open = db.Series.Where(s => libs.Contains(s.LibraryId)).For(adult); var pq = db.People.AsNoTracking().Where(p => db.Credits.Any(c => c.PersonId == p.Id && open.Any(s => s.Id == c.SeriesId)));
            foreach (var t in tokens) pq = pq.Where(p => p.SortName.Contains(t));
            // A genre or a keyword, for what the title did not say already; and the folders that are a collection or a studio, when there is something in them to see.
            var found = series.Select(s => s.Id).ToList(); var raw = q.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(8).Select(w => $"%{w.Replace("\\", "").Replace("%", "").Replace("_", "\\_")}%").ToList();
            var tq = db.Series.AsNoTracking().Where(s => libs.Contains(s.LibraryId) && !found.Contains(s.Id) && (s.Genres != null || s.Tags != null)).For(adult);
            foreach (var w in raw) tq = tq.Where(s => EF.Functions.Like(s.Genres!, w, "\\") || EF.Functions.Like(s.Tags!, w, "\\"));
            var themed = await (await Families.OneEachAsync(db, users, ctx.User.UserId(), tq, ct)).OrderByDescending(s => s.Rating).ThenBy(s => s.SortName).Take(limit).Include(s => s.Library).ToListAsync(ct);
            var gq = db.Groups.AsNoTracking().Where(g => libs.Contains(g.LibraryId) && (g.Role == FolderRole.Collection || g.Role == FolderRole.Studio));
            foreach (var t in tokens) gq = gq.Where(g => g.SortName.Contains(t));
            var seen = db.Series.AsNoTracking().Where(s => libs.Contains(s.LibraryId)).For(adult);
            var groups = await gq.Where(g => seen.Any(s => s.GroupId == g.Id) || db.Groups.Any(x => x.ParentId == g.Id && seen.Any(s => s.GroupId == x.Id))).OrderBy(g => g.SortName).Take(12)
                .Select(g => new { g.Id, g.Name, role = g.Role == FolderRole.Studio ? "studio" : "collection", libraryName = db.Libraries.Where(l => l.Id == g.LibraryId).Select(l => l.Name).FirstOrDefault() }).ToListAsync(ct);
            return Results.Ok(new
            {
                groups, themes = (await Cards(db, ctx.User.UserId(), themed, ct)).Select((c, n) => new { card = c, libraryName = themed[n].Library!.Name, kind = themed[n].Library!.Kind }),
                people = await pq.OrderByDescending(p => db.Credits.Count(c => c.PersonId == p.Id)).Take(Math.Min(limit, 12)).Select(p => new PersonDto(p.Id, p.Name, p.PortraitKey, p.PortraitBlurhash, db.Credits.Count(c => c.PersonId == p.Id))).ToListAsync(ct),
                series = (await Cards(db, ctx.User.UserId(), series, ct)).Select((c, n) => new { card = c, libraryName = series[n].Library!.Name, kind = series[n].Library!.Kind }),
                items = items.Select(i => new { card = Map.Card(i, null), seriesName = i.Series!.Name, libraryId = i.LibraryId, kind = i.Series.Library!.Kind }),
            });
        });
    }

    /// <summary>The collection a series is in, the author that one is in…</summary>
    internal static async Task<List<GroupLink>> WithinAsync(AppDb db, int? group, CancellationToken ct)
    {
        var chain = new List<Group>();
        for (var id = group; id != null && chain.Count < 8; id = chain[^1].ParentId)
            if (await db.Groups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == id, ct) is { } g) chain.Add(g); else break;
        if (chain.Count == 0) return [];
        var links = await ShelvesEndpoints.LinksAsync(db, chain.Select(g => g.Id), chain.ToDictionary(g => g.Id), ct);
        return [.. chain.Select(g => links[g.Id])];
    }

    /// <summary>Changes whenever the file changes; reader URLs carry it so pages can be cached forever.</summary>
    public static string ImageVersion(Item i) => ImageServiceKey(i.Signature);
    private static string ImageServiceKey(string s) => Media.ImageService.KeyFor(s)[..8];

    /// <summary>Wider than this, a cover is not a poster: those of audiobooks are square.</summary>
    /// <summary>The volumes before and after a book in its trilogy: a text after a text, a recording after a recording, by the same author.</summary>
    /// <summary>The volumes of the same series that are in another language than this one.</summary>
    private static async Task<List<int>> OtherTonguesAsync(AppDb db, Item i, CancellationToken ct)
    {
        var all = await db.Items.AsNoTracking().Where(x => x.SeriesId == i.SeriesId).Select(x => new { x.Id, x.Language }).ToListAsync(ct);
        var mine = Families.Beside(all, i.Language, x => x.Language).Select(x => x.Id).ToHashSet();
        return [.. all.Where(x => !mine.Contains(x.Id)).Select(x => x.Id)];
    }

    private static async Task<(int? Prev, int? Next)> InSagaAsync(AppDb db, Item i, IReadOnlyCollection<int> libs, Sight adult, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(i.Saga) || i.SagaNumber is not { } place) return default;
        var audio = i.Format == ItemFormat.Audio;
        var others = (await db.Items.AsNoTracking().Include(x => x.Series).Where(x => x.Saga == i.Saga && x.SagaNumber != null && x.Id != i.Id && (x.Format == ItemFormat.Audio) == audio && libs.Contains(x.LibraryId)).For(adult).ToListAsync(ct))
            .Where(x => Metadata.MetadataService.SamePerson(x.Authors ?? x.Series!.Authors, i.Authors ?? i.Series?.Authors) != false).ToList();
        // The next one is in the same language. A book that does not say its own goes with all of them.
        others = Families.Beside(others, i.Language ?? i.Series?.Language, x => x.Language ?? x.Series!.Language);
        // Two copies of the same volume: the one of the same library.
        int? Nearest(IEnumerable<Item> side) => side.OrderBy(x => Math.Abs(x.SagaNumber!.Value - place)).ThenBy(x => x.LibraryId == i.LibraryId ? 0 : 1).ThenBy(x => x.Id).FirstOrDefault()?.Id;
        return (Nearest(others.Where(x => x.SagaNumber < place)), Nearest(others.Where(x => x.SagaNumber > place)));
    }

    private const float TallCover = .85f;
    /// <summary>The tall picture for a phone. When no source has one, the cover of the book can take its place, rather than a drawing.</summary>
    private static string? PosterOf(Series s, SettingsService settings) => s.PosterKey ?? (settings.GetBool("posters.cover") && s.CoverAspect < TallCover && (s.BackdropKey == null || s.BackdropSource?.StartsWith("glass") == true) ? s.CoverKey : null);

    public record SpotlightDto(int Id, int LibraryId, string Name, string? Summary, int? Year, string? Genres, double? Rating, string? Authors, string? Cover, string? CoverBlurhash,
        float CoverAspect, string? Backdrop, string? BackdropBlurhash, int ItemCount, LibraryKind Kind, string? Banner = null, string? Poster = null)
    {
        /// <summary>The book or the episode this is about, when it is not the whole series; the texts and the cover are then its own.</summary>
        public ItemCardDto? Item { get; init; }
        public DateTime? PublishedAt { get; init; }
        public TitleDto? Only { get; init; }
        /// <summary>A book that belongs to no series: there is no other page than its own.</summary>
        public int? ItemId { get; init; }
    }
    /// <summary>The only book of a series, when it belongs to a trilogy or the like: it is called by it.</summary>
    private static TitleDto? Single(Series s, Item? i) => s.ItemCount == 1 && i?.Saga != null && s.Library?.Kind != LibraryKind.Podcast ? Map.Title(i) : null;

    /// <summary>The last releases, or what was added last: the very episode or book, on the picture of its series. The newest is the first.</summary>
    private static async Task<List<SpotlightDto>> NewestSpotlight(AppDb db, IQueryable<Series> q, bool released, List<int> libraries, int count, bool coverAsPoster, CancellationToken ct)
    {
        var shelves = new List<List<Newest.Entry>>();
        foreach (var lib in libraries) shelves.Add(released ? await Newest.ReleasedAsync(db, lib, q, count, ct) : await Newest.AddedAsync(db, lib, q, count, ct));
        var list = released ? Newest.Releases(shelves, count) : Newest.Additions(shelves, count);
        return list.Select(e =>
        {
            var (s, i) = (e.Series, e.Item);
            // A book alone in its series, or a series that came in all at once: its page says it better.
            var own = s.ItemCount > 1 && !e.Whole;
            var poster = s.PosterKey ?? (coverAsPoster && s.CoverAspect < TallCover && (s.BackdropKey == null || s.BackdropSource?.StartsWith("glass") == true) ? s.CoverKey : null);
            return new SpotlightDto(s.Id, s.LibraryId, s.Name, own ? ByHand.Summary(i, s) : ByHand.Summary(s, i), i.Year ?? s.Year, (own ? i.Genres : null) ?? s.Genres, (own ? i.Rating : null) ?? s.Rating, (own ? i.Authors : null) ?? s.Authors ?? s.Artists,
                (own ? i.CoverKey : null) ?? s.CoverKey, own && i.CoverKey != null ? i.CoverBlurhash : s.CoverBlurhash, own && i.CoverKey != null ? i.CoverAspect : s.CoverAspect, s.BackdropKey, s.BackdropBlurhash, s.ItemCount, s.Library!.Kind, s.BannerKey, poster)
            { Item = own ? Map.Card(i, null) : null, PublishedAt = own ? i.PublishedAt : null, Only = Single(s, i), ItemId = s.Alone ? i.Id : null };
        }).ToList();
    }

    /// <summary>The last releases of one library, from the newest: several episodes of a show, one volume of a series.</summary>
    private static async Task<List<ContinueDto>> ReleasesAsync(AppDb db, int uid, Library lib, IQueryable<Series> shelf, int size, CancellationToken ct)
    {
        List<Item> list;
        if (lib.Kind == LibraryKind.Podcast)
        {
            var ids = shelf.Select(s => s.Id);
            var last = await db.Items.AsNoTracking().Include(i => i.Series).Where(i => i.LibraryId == lib.Id && ids.Contains(i.SeriesId) && i.PublishedAt != null).OrderByDescending(i => i.PublishedAt).Take(size * 12).ToListAsync(ct);
            // A show that speaks every day leaves some room to the others.
            var most = Math.Max(4, (int)Math.Ceiling(size / (double)Math.Max(1, last.Select(i => i.SeriesId).Distinct().Count())));
            list = last.GroupBy(i => i.SeriesId).SelectMany(g => g.Take(most)).OrderByDescending(i => i.PublishedAt).Take(size).ToList();
        }
        else list = (await Newest.ReleasedAsync(db, lib.Id, shelf, size, ct)).Select(e => { e.Item.Series = e.Series; e.Item.Year ??= e.Series.Year; return e.Item; }).ToList();
        var wanted = list.Select(i => i.Id).ToList();
        var progress = await db.Progress.AsNoTracking().Where(p => p.UserId == uid && wanted.Contains(p.ItemId)).ToDictionaryAsync(p => p.ItemId, ct);
        return list.Select(i => new ContinueDto(Map.Card(i, progress.GetValueOrDefault(i.Id)), i.Series!.Name, lib.Id, lib.Kind) { PublishedAt = i.PublishedAt, SeriesCover = i.Series.CoverKey, Alone = i.Series.ItemCount == 1 }).ToList();
    }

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
                "topRated" => mine.ThenByDescending(s => s.Rating).ThenBy(s => EF.Functions.Random()),
                _ => mine.ThenBy(s => EF.Functions.Random()),
            };
            var found = await mine.Take(count).Select(s => new SpotlightDto(s.Id, s.LibraryId, s.Name,
                // Books carry their summary themselves: the first one that has one speaks for the series.
                s.Summary ?? (("," + s.LockedFields + ",").Contains(",summary,") ? null : s.Items.Where(i => i.Summary != null).OrderBy(i => i.SortKey).Select(i => i.Summary).FirstOrDefault()),
                s.Year, s.Genres, s.Rating, s.Authors ?? s.Artists, s.CoverKey, s.CoverBlurhash, s.CoverAspect, s.BackdropKey, s.BackdropBlurhash, s.ItemCount, s.Library!.Kind, s.BannerKey, s.PosterKey ?? (coverAsPoster && s.CoverAspect < TallCover && (s.BackdropKey == null || (s.BackdropSource != null && s.BackdropSource.StartsWith("glass"))) ? s.CoverKey : null)) { ItemId = s.Alone ? s.Items.Select(i => (int?)i.Id).FirstOrDefault() : null }).ToListAsync(ct);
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
        // A book alone in its folder is called by its series of books and its volume, as on its own page.
        var single = list.Where(s => s.ItemCount == 1 && kinds.GetValueOrDefault(s.LibraryId) != LibraryKind.Podcast).Select(s => s.Id).ToList();
        var only = single.Count == 0 ? [] : (await db.Items.AsNoTracking().Where(i => single.Contains(i.SeriesId) && i.Saga != null)
            .Select(i => new { i.SeriesId, T = new TitleDto(i.Title, i.FileName, i.Number, i.NumberKind, i.NumberLabel, i.IsSpecial, i.Saga, i.SagaNumber) }).ToListAsync(ct)).GroupBy(x => x.SeriesId).ToDictionary(g => g.Key, g => g.First().T);
        // Nothing stands between the shelf and a book that belongs to no series.
        var alone = list.Where(s => s.Alone).Select(s => s.Id).ToList();
        var books = alone.Count == 0 ? [] : (await db.Items.AsNoTracking().Where(i => alone.Contains(i.SeriesId)).Select(i => new { i.SeriesId, i.Id }).ToListAsync(ct)).GroupBy(x => x.SeriesId).ToDictionary(g => g.Key, g => (int?)g.First().Id);
        // The languages it is here in: those of the pages it shares its card with, on the same shelf, and those of its own books.
        var kin = list.Where(s => s.FamilyId != null).Select(s => s.FamilyId!.Value).Distinct().ToList(); var several = list.Where(s => s.ItemCount > 1 && kinds.GetValueOrDefault(s.LibraryId) != LibraryKind.Podcast).Select(s => s.Id).ToList();
        var sisters = kin.Count == 0 ? [] : (await db.Series.AsNoTracking().Where(s => s.FamilyId != null && kin.Contains(s.FamilyId.Value) && s.Language != null).Select(s => new { F = s.FamilyId!.Value, s.LibraryId, s.Language }).ToListAsync(ct)).GroupBy(x => (x.F, x.LibraryId)).ToDictionary(g => g.Key, g => g.Select(x => Languages.Two(x.Language)).OfType<string>().Distinct().ToList());
        var inside = several.Count == 0 ? [] : (await db.Items.AsNoTracking().Where(i => several.Contains(i.SeriesId) && i.Language != null).Select(i => new { i.SeriesId, i.Language }).Distinct().ToListAsync(ct)).GroupBy(x => x.SeriesId).ToDictionary(g => g.Key, g => g.Select(x => Languages.Two(x.Language)).OfType<string>().Distinct().ToList());
        List<string>? TonguesOf(Series s)
        {
            var own = Languages.Two(s.Language); var there = (s.FamilyId is { } f ? sisters.GetValueOrDefault((f, s.LibraryId)) ?? [] : []).Concat(inside.GetValueOrDefault(s.Id) ?? []).Distinct().OrderByDescending(l => l == own).ThenBy(l => l, StringComparer.Ordinal).ToList();
            return there.Count > 1 ? there : null;
        }
        return list.Select(s =>
        {
            var done = finished.GetValueOrDefault(s.Id);
            var pct = s.ItemCount > 0 ? Math.Round(done / (double)s.ItemCount, 3) : 0;
            return Map.Card(s, pct, done, kinds.TryGetValue(s.LibraryId, out var k) ? k : null, formats.GetValueOrDefault(s.Id), genres.GetValueOrDefault(s.Id)) with { Only = only.GetValueOrDefault(s.Id), ItemId = books.GetValueOrDefault(s.Id), Tongues = TonguesOf(s) };
        }).ToList();
    }
}
