using Athenaeum.Plugins;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Plugins;

/// <summary>What a plugin may know of what somebody reads, to tell that person about it.</summary>
public class JournalHost(IDbContextFactory<AppDb> dbf, UserService users, ILogger<JournalHost> log) : IJournalHost
{
    public event Action<int>? Changed;
    public event Action<int>? Erased;

    public void Say(int user) => Tell(Changed, user);
    public void SayErased(int user) => Tell(Erased, user);
    private void Tell(Action<int>? all, int user)
    {
        if (all == null) return;
        foreach (var one in all.GetInvocationList().Cast<Action<int>>())
            try { one(user); } catch (Exception ex) { log.LogWarning(ex, "A plugin failed on the journal"); }
    }

    public async Task<bool> OnAsync(int userId, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        return !await db.Users.Where(u => u.Id == userId).Select(u => u.NoJournal).FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<HostReading>> ReadingsAsync(int userId, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        return [.. (await db.BookReads.AsNoTracking().Where(r => r.UserId == userId).OrderBy(r => r.Id).ToListAsync(ct)).Select(r => new HostReading(r.Id, r.ItemId, r.SeriesId, r.LibraryId, (MediaKind)(int)r.Kind, r.Title, r.State.ToString().ToLowerInvariant())
        { Maker = r.Maker, StartedAt = r.StartedAt, EndedAt = r.EndedAt, Percent = r.Percent, At = r.At, Rating = r.Rating, ByHand = r.ByHand })];
    }

    public async Task<IReadOnlyList<HostSession>> SessionsAsync(int userId, DateTime? since, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var mine = db.ReadingSessions.AsNoTracking().Where(s => s.UserId == userId);
        if (since is { } d) mine = mine.Where(s => s.EndedAt >= d);
        return await mine.OrderBy(s => s.StartedAt).Select(s => new HostSession(s.Id, s.ItemId, s.ReadId, s.StartedAt, s.EndedAt, s.Seconds, s.From, s.To, s.Pages, s.Via)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<HostMark>> MarksAsync(int userId, DateTime? since, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var mine = db.Marks.AsNoTracking().Where(m => m.UserId == userId && m.DeletedAt == null);
        if (since is { } d) mine = mine.Where(m => m.CreatedAt >= d);
        return await mine.OrderBy(m => m.CreatedAt).Select(m => new HostMark(m.Id, m.ItemId, m.Book, m.CreatedAt, m.Percent) { Text = m.Text, Note = m.Note, Chapter = m.Chapter, Color = m.Color, Page = m.Page, Position = m.Position }).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<HostReadBook>> BooksAsync(IReadOnlyCollection<int> ids, int userId, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var allowed = users.AllowedLibraryIds(userId); var adult = users.SeesAdult(userId); var all = new List<HostReadBook>();
        foreach (var some in ids.Distinct().Chunk(500))
            all.AddRange((await db.Items.AsNoTracking().Include(i => i.Series).ThenInclude(s => s!.Library).Where(i => some.Contains(i.Id) && allowed.Contains(i.LibraryId)).For(adult).ToListAsync(ct)).Select(i => new HostReadBook(i.Id, i.SeriesId, i.LibraryId, (MediaKind)(int)i.Series!.Library!.Kind, Titles.Text(Titles.Of(i, i.Series, i.Series.Library.Kind), Titles.Order(null)), i.Series.Name)
            {
                Authors = i.Authors ?? i.Series.Authors, Narrators = i.Narrators ?? i.Series.Narrators, Genres = i.Genres ?? i.Series.Genres, Language = i.Language ?? i.Series.Language, Year = i.Year ?? i.PublishedAt?.Year ?? i.Series.Year,
                Pages = i.PageCount, Duration = i.Duration, Cover = i.CoverKey ?? i.Series.CoverKey, Blurhash = i.CoverBlurhash ?? i.Series.CoverBlurhash, InSeries = i.Series.ItemCount,
            }));
        return all;
    }
}
