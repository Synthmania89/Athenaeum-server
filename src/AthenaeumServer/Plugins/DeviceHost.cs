using System.Text.Json;
using Athenaeum.Plugins;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using AthenaeumServer.Journals;
using AthenaeumServer.Media;
using Microsoft.EntityFrameworkCore;

using DeviceBook = Athenaeum.Plugins.DeviceBook;

namespace AthenaeumServer.Plugins;

/// <summary>What devices that read ask for, and bring back (<see cref="IDeviceHost"/>). Nothing goes out that the account may not open.</summary>
public class DeviceHost(IDbContextFactory<AppDb> dbf, UserService users, Journal journal, ReadingHost reading, ImageService images, JournalHost story, ILogger<DeviceHost> log) : IDeviceHost
{
    private static readonly string[] Colors = ["yellow", "green", "blue", "pink", "violet"], Styles = ["fill", "line", "strike", "wave"], Vias = ["kobo", "koreader", "file", "web"];

    private IQueryable<Item> Mine(AppDb db, int user) { var libs = users.AllowedLibraryIds(user); return db.Items.Include(i => i.Series).ThenInclude(s => s!.Library).Where(i => libs.Contains(i.LibraryId)).For(users.SeesAdult(user)); }

    public async Task<IReadOnlyList<int>> FindAsync(string query, int userId, int most, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct); most = Math.Clamp(most, 1, 5000);
        // "What I want" and "what I am reading" are about books, not about their series: the third volume, and not the ten of them.
        var state = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(query).TryGetValue("state", out var said) ? said.ToString() : "";
        var series = await new ShelfHost(dbf, users).FilterAsync(query, userId, 5000, ct); var all = new List<(int Id, DateTime At)>();
        foreach (var some in series.Chunk(500))
        {
            var books = Mine(db, userId).AsNoTracking().Where(i => some.Contains(i.SeriesId));
            books = state switch
            {
                "want" => books.Where(i => db.WantedBooks.Any(w => w.UserId == userId && w.ItemId == i.Id)),
                "reading" => books.Where(i => db.Progress.Any(p => p.UserId == userId && p.ItemId == i.Id && !p.Finished && p.AsideAt == null)),
                "unread" => books.Where(i => !db.Progress.Any(p => p.UserId == userId && p.ItemId == i.Id)),
                _ => books,
            };
            all.AddRange((await books.Select(i => new { i.Id, i.AddedAt }).ToListAsync(ct)).Select(i => (i.Id, i.AddedAt)));
        }
        return [.. all.OrderByDescending(x => x.At).ThenByDescending(x => x.Id).Take(most).Select(x => x.Id)];
    }

    public async Task<IReadOnlyList<DeviceBook>> BooksAsync(IReadOnlyCollection<int> ids, int userId, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct); var all = new Dictionary<int, DeviceBook>();
        foreach (var some in ids.Distinct().Chunk(400))
        {
            var items = await Mine(db, userId).AsNoTracking().Where(i => some.Contains(i.Id)).ToListAsync(ct);
            var places = await db.Progress.AsNoTracking().Where(p => p.UserId == userId && some.Contains(p.ItemId)).ToDictionaryAsync(p => p.ItemId, ct);
            var wants = (await db.WantedBooks.AsNoTracking().Where(w => w.UserId == userId && some.Contains(w.ItemId)).Select(w => w.ItemId).ToListAsync(ct)).ToHashSet();
            var reads = (await db.BookReads.AsNoTracking().Where(r => r.UserId == userId && some.Contains(r.ItemId)).OrderBy(r => r.Id).ToListAsync(ct)).GroupBy(r => r.ItemId).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var i in items) all[i.Id] = Of(i, places.GetValueOrDefault(i.Id), reads.GetValueOrDefault(i.Id) ?? [], wants.Contains(i.Id));
        }
        return [.. ids.Distinct().Where(all.ContainsKey).Select(id => all[id])];
    }

    private static DeviceBook Of(Item i, Progress? p, List<BookRead> reads, bool want)
    {
        var r = reads.LastOrDefault(); var s = i.Series!; var alone = s.ItemCount == 1; var parts = Titles.Of(i, s, s.Library!.Kind); Dictionary<string, string> ids = [];
        foreach (var raw in new[] { alone ? s.ProviderIds : null, i.ProviderIds }) try { if (raw is { Length: > 2 }) foreach (var (k, v) in JsonSerializer.Deserialize<Dictionary<string, string>>(raw) ?? []) ids[k] = v; } catch (JsonException) { }
        var file = i.Path; long size = i.Size; try { if (i.Format == ItemFormat.Epub && !OtherBooks.Straight(i.Path)) { file = OtherBooks.Real(i.Path); size = new FileInfo(file).Length; } } catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException) { }
        return new(i.Id, i.SeriesId, i.LibraryId, (MediaKind)(int)s.Library.Kind, parts.Title ?? Titles.Text(parts, Titles.Order(null)), i.Format switch { ItemFormat.Epub => "epub", ItemFormat.Pdf => "pdf", ItemFormat.Audio => "audio", _ => "archive" }, i.Signature)
        {
            File = file, FileName = i.FileName, Size = size, Authors = i.Authors ?? s.Authors, Publisher = i.Publisher ?? s.Publisher, Language = i.Language ?? s.Language, Isbn = Metadata.Isbn.Clean(i.Isbn), Summary = i.Summary ?? (alone ? s.Summary : null),
            Genres = i.Genres ?? s.Genres, Series = parts.Saga, Number = i.SagaNumber ?? i.Number, Year = i.Year ?? (alone ? s.Year : null), Cover = i.CoverKey ?? s.CoverKey, Pages = i.PageCount, Duration = i.Duration, AddedAt = i.AddedAt, Ids = ids,
            Place = p == null && r == null && !want ? null : new(p?.Percent ?? r?.Percent ?? 0, p?.Finished == true, p?.UpdatedAt ?? r?.At ?? i.AddedAt)
            {
                Pointer = p?.Pointer, Page = p?.Page ?? 0, Position = p?.Position ?? 0, Rating = reads.LastOrDefault(x => x.Rating != null)?.Rating, Ends = [.. reads.Where(x => x.State == ReadState.Finished && x.EndedAt != null).Select(x => x.EndedAt!.Value)], StartedAt = r?.StartedAt, FinishedAt = p?.FinishedAt ?? r?.EndedAt,
                State = r?.State is ReadState.Paused or ReadState.Dropped ? r.State.ToString().ToLowerInvariant() : p?.Finished == true ? "finished" : want ? "want" : p is { Percent: > 0 } || r?.State == ReadState.Reading ? "reading" : r?.State == ReadState.Finished ? "finished" : null,
            },
        };
    }

    public async Task<int?> FileAsync(string fileName, long? size, int userId, CancellationToken ct)
    {
        var name = fileName.Replace('\\', '/').Split('/')[^1]; if (name.Length == 0) return null;
        await using var db = await dbf.CreateDbContextAsync(ct); var found = await Mine(db, userId).AsNoTracking().Where(i => i.FileName == name).OrderBy(i => i.Id).Select(i => new { i.Id, i.Size }).Take(50).ToListAsync(ct);
        return found.Count == 1 ? found[0].Id : found.FirstOrDefault(i => i.Size == size)?.Id;
    }
    public async Task<int?> IsbnAsync(string isbn, int userId, CancellationToken ct)
    {
        if (Metadata.Isbn.Clean(isbn) is not { } clean) return null; await using var db = await dbf.CreateDbContextAsync(ct);
        return await Mine(db, userId).AsNoTracking().Where(i => i.Isbn == clean || i.Isbn == isbn).OrderBy(i => i.Format == ItemFormat.Audio).Select(i => (int?)i.Id).FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<int>> ChangedAsync(int userId, DateTime since, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        return await db.Progress.Where(p => p.UserId == userId && p.UpdatedAt > since).Select(p => p.ItemId)
            .Union(db.BookReads.Where(r => r.UserId == userId && r.At > since).Select(r => r.ItemId)).Union(db.WantedBooks.Where(w => w.UserId == userId && w.At > since).Select(w => w.ItemId)).Take(5000).ToListAsync(ct);
    }

    public async Task<bool> SavePlaceAsync(int userId, int itemId, DevicePlace place, string via, string? device, double? seconds, CancellationToken ct)
    {
        if (!double.IsFinite(place.Percent)) return false;
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await Mine(db, userId).AsNoTracking().FirstOrDefaultAsync(i => i.Id == itemId, ct) is not { } item) return false;
        var p = await db.Progress.FirstOrDefaultAsync(x => x.UserId == userId && x.ItemId == itemId, ct); var at = Utc(place.At) is var d && d > DateTime.UtcNow ? DateTime.UtcNow : d;
        if (p != null && p.UpdatedAt >= at) return false;
        var first = p == null; if (p == null) db.Progress.Add(p = new Progress { UserId = userId, ItemId = itemId, SeriesId = item.SeriesId });
        var before = p.Place(); var was = p.Percent; p.Percent = Math.Clamp(place.Percent, 0, 1);
        if (item.Format == ItemFormat.Epub) { if (place.Pointer is { Length: > 0 and <= 2000 } pointer && pointer != p.Pointer) { p.Pointer = pointer; p.Locator = null; } }
        else if (item.Format == ItemFormat.Audio) p.Position = Math.Clamp(place.Position, 0, Math.Max(item.Duration, place.Position));
        else p.Page = Math.Clamp(place.Page > 0 ? place.Page : (int)Math.Round(p.Percent * Math.Max(0, item.PageCount - 1)), 0, Math.Max(0, item.PageCount - 1));
        var done = place.Finished || Scanning.Rules.Of(item.Series!.Library!).Done(p.Percent);
        if (done && !p.Finished) p.FinishedAt = at;
        p.Finished = done; p.UpdatedAt = at; p.Back(before);
        var from = Vias.Contains(via) ? via : "web";
        await journal.SaveAsync(db, p, before, was, first, from, seconds, false, ct);
        reading.Saved(p, from, Cut(device, 100));
        return true;
    }

    public async Task<IReadOnlyList<DeviceMark>> MarksAsync(int userId, int itemId, bool gone, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (!await Mine(db, userId).AnyAsync(i => i.Id == itemId, ct)) return [];
        return [.. (await db.Marks.AsNoTracking().Where(m => m.UserId == userId && m.ItemId == itemId && (gone || m.DeletedAt == null)).OrderBy(m => m.Percent).ToListAsync(ct)).Select(m => new DeviceMark(m.Key ?? $"ath-{m.Id}", m.Percent, m.UpdatedAt)
            { Text = m.Text, Note = m.Note, Chapter = m.Chapter, Color = m.Color, Style = m.Style, Pointer = m.Pointer, PointerEnd = m.PointerEnd, Page = m.Page, Position = m.Position, Via = m.Via, Gone = m.DeletedAt != null })];
    }

    public async Task<int> SaveMarksAsync(int userId, int itemId, IReadOnlyCollection<DeviceMark> marks, string via, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (marks.Count == 0 || await Mine(db, userId).AsNoTracking().FirstOrDefaultAsync(i => i.Id == itemId, ct) is not { } item) return 0;
        var mine = await db.Marks.Where(m => m.UserId == userId && m.ItemId == itemId).ToListAsync(ct); var n = 0; var room = 20_000 - await db.Marks.CountAsync(m => m.UserId == userId, ct);
        foreach (var x in marks.Take(5000))
        {
            if (x.Key.Length is 0 or > 200 || !double.IsFinite(x.Percent)) continue;
            var m = mine.FirstOrDefault(y => y.Key == x.Key || y.Key == null && x.Key == $"ath-{y.Id}");
            // The same words at the same place, that came another way: one passage, not two.
            m ??= mine.FirstOrDefault(y => y.DeletedAt == null && y.Text != null && x.Text != null && Same(y.Text, x.Text) && Math.Abs(y.Percent - x.Percent) < .02);
            if (x.Gone) { if (m is { DeletedAt: null } && m.UpdatedAt <= Utc(x.At)) { m.DeletedAt = m.UpdatedAt = DateTime.UtcNow; n++; } continue; }
            if (m == null) { if (room-- <= 0) break; m = new Mark { UserId = userId, ItemId = itemId, SeriesId = item.SeriesId, Book = Journal.Of(item, userId).Title, Via = Vias.Contains(via) ? via : "file", Key = x.Key, CreatedAt = Utc(x.At) }; db.Marks.Add(m); mine.Add(m); }
            else if (m.UpdatedAt >= Utc(x.At) || m.DeletedAt != null && m.UpdatedAt > Utc(x.At)) continue;
            m.Percent = Math.Clamp(x.Percent, 0, 1); m.Text = Cut(x.Text, 10_000) ?? m.Text; m.Note = x.Note == null ? m.Note : Cut(x.Note, 10_000); m.Chapter = Cut(x.Chapter, 300) ?? m.Chapter;
            if (Colors.Contains(x.Color)) m.Color = x.Color!; if (Styles.Contains(x.Style)) m.Style = x.Style!;
            if (x.Pointer is { Length: > 0 and <= 2000 }) { if (m.Pointer != x.Pointer) m.Cfi = null; m.Pointer = x.Pointer; m.PointerEnd = Cut(x.PointerEnd, 2000); }
            if (x.Page is { } page) m.Page = Math.Clamp(page, 0, 1_000_000); if (x.Position is { } s) m.Position = Math.Max(0, s);
            m.DeletedAt = null; m.UpdatedAt = Utc(x.At); n++;
        }
        await db.SaveChangesAsync(ct); if (n > 0) story.Say(userId);
        return n;
    }

    public async Task<int> SaveReadingsAsync(int userId, int itemId, IReadOnlyCollection<DeviceReading> readings, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.Users.Where(u => u.Id == userId).Select(u => u.NoJournal).FirstOrDefaultAsync(ct) || await Mine(db, userId).AsNoTracking().FirstOrDefaultAsync(i => i.Id == itemId, ct) is not { } item) return 0;
        var had = await db.BookReads.Where(r => r.UserId == userId && r.ItemId == itemId).ToListAsync(ct); var n = 0; var place = await db.Progress.FirstOrDefaultAsync(p => p.UserId == userId && p.ItemId == itemId, ct);
        foreach (var x in readings.Take(200).OrderBy(x => x.EndedAt ?? x.StartedAt ?? DateTime.MaxValue))
        {
            if (x.State == "want") { if (place == null && had.Count == 0 && !await db.WantedBooks.AnyAsync(w => w.UserId == userId && w.ItemId == itemId, ct)) { db.WantedBooks.Add(new WantedBook { UserId = userId, ItemId = itemId }); n++; } continue; }
            var state = x.State switch { "finished" => ReadState.Finished, "paused" => ReadState.Paused, "dropped" => ReadState.Dropped, _ => ReadState.Reading }; var end = x.EndedAt is { } e ? Utc(e) : (DateTime?)null;
            var one = had.FirstOrDefault(r => r.State == state && (r.EndedAt?.Date == end?.Date || r.EndedAt == null || end == null)) ?? (state == ReadState.Reading ? had.LastOrDefault(r => r.State != ReadState.Finished) : null);
            if (one != null)
            {
                // What the person already has stays; what is missing is filled.
                if (one.Rating == null && x.Rating != null || one.Note == null && x.Note != null || one.StartedAt == null && x.StartedAt != null || one.EndedAt == null && end != null && state != ReadState.Reading)
                { one.Rating ??= Stars(x.Rating); one.Note ??= Cut(x.Note, 10_000); one.StartedAt ??= x.StartedAt is { } s ? Utc(s) : null; if (state != ReadState.Reading) one.EndedAt ??= end; n++; }
                continue;
            }
            var made = Journal.Of(item, userId); made.State = state; made.StartedAt = x.StartedAt is { } from ? Utc(from) : null; made.EndedAt = state is ReadState.Finished or ReadState.Dropped ? end : null; made.Percent = state == ReadState.Finished ? 1 : place?.Percent ?? 0;
            made.Rating = Stars(x.Rating); made.Note = Cut(x.Note, 10_000); made.ByHand = true; made.At = end ?? made.StartedAt ?? DateTime.UtcNow; db.BookReads.Add(made); had.Add(made); n++;
            if (state == ReadState.Finished && place == null) { place = new Progress { UserId = userId, ItemId = itemId, SeriesId = item.SeriesId, Percent = 1, Finished = true, FinishedAt = end, UpdatedAt = end ?? DateTime.UtcNow, Page = Math.Max(0, item.PageCount - 1) }; db.Progress.Add(place); }
        }
        await db.SaveChangesAsync(ct); if (n > 0) story.Say(userId);
        return n;
    }
    private static double? Stars(double? v) => v is > 0 and <= 5 ? Math.Round(v.Value * 2) / 2 : null;

    public async Task<int> SaveSessionsAsync(int userId, int itemId, IReadOnlyCollection<DeviceSession> sessions, string via, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        if (await db.Users.Where(u => u.Id == userId).Select(u => u.NoJournal).FirstOrDefaultAsync(ct) || await Mine(db, userId).AsNoTracking().FirstOrDefaultAsync(i => i.Id == itemId, ct) is not { } item) return 0;
        var from = Vias.Contains(via) ? via : "file"; var had = (await db.ReadingSessions.Where(s => s.UserId == userId && s.ItemId == itemId && s.Via == from).Select(s => s.StartedAt).ToListAsync(ct)).Select(d => d.Ticks / TimeSpan.TicksPerMinute).ToHashSet();
        var read = await db.BookReads.Where(r => r.UserId == userId && r.ItemId == itemId).OrderByDescending(r => r.Id).FirstOrDefaultAsync(ct); var n = 0;
        foreach (var x in sessions.Take(10_000))
        {
            var start = Utc(x.StartedAt); if (x.Seconds is < 10 or > 43_200 || start > DateTime.UtcNow || !had.Add(start.Ticks / TimeSpan.TicksPerMinute)) continue;
            if (read == null) { read = Journal.Of(item, userId); read.StartedAt = start; read.At = start; read.Percent = Math.Clamp(x.To, 0, 1); db.BookReads.Add(read); await db.SaveChangesAsync(ct); }
            if (read.StartedAt > start) read.StartedAt = start;
            db.ReadingSessions.Add(new ReadingSession { UserId = userId, ItemId = itemId, ReadId = read.Id, StartedAt = start, EndedAt = start.AddSeconds(x.Seconds), Seconds = x.Seconds, From = Math.Clamp(x.From, 0, 1), To = Math.Clamp(x.To, 0, 1), Pages = Math.Clamp(x.Pages, 0, 5000), Via = from }); n++;
        }
        await db.SaveChangesAsync(ct); if (n > 0) story.Say(userId);
        return n;
    }

    public async Task<byte[]?> CoverAsync(int itemId, int userId, int width, int height, bool grey, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var key = await Mine(db, userId).Where(i => i.Id == itemId).Select(i => i.CoverKey ?? i.Series!.CoverKey).FirstOrDefaultAsync(ct);
        if (key == null || images.Resolve(key, images.PickWidth(Math.Clamp(width, 60, 1600))) is not { } path || !File.Exists(path)) return null;
        try { return ImageService.Jpeg(await File.ReadAllBytesAsync(path, ct), Math.Clamp(width, 40, 2000), Math.Clamp(height, 40, 2600), grey); } catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "A cover could not be made for a device"); return null; }
    }

    private static DateTime Utc(DateTime d) => d.Kind switch { DateTimeKind.Local => d.ToUniversalTime(), DateTimeKind.Unspecified => DateTime.SpecifyKind(d, DateTimeKind.Utc), _ => d };
    private static bool Same(string a, string b) { static string F(string s) => string.Concat(s.Where(char.IsLetterOrDigit)).ToLowerInvariant(); return F(a) == F(b); }
    private static string? Cut(string? s, int max) => s?.Trim() is { Length: > 0 } t ? t.Length > max ? t[..max] : t : null;
}
