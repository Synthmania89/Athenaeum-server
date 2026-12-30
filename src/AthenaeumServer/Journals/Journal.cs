using System.Collections.Concurrent;
using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Journals;

/// <summary>
/// Keeps what each person reads, for that person alone: the moments spent in a book (<see cref="ReadingSession"/>) and each time it was read
/// (<see cref="BookRead"/>). Nothing has to be started or stopped: it follows the places that the readers, the player and the other apps save.
/// </summary>
public class Journal(Hosting.Traffic traffic, Plugins.JournalHost host, ILogger<Journal> log)
{
    /// <summary>Left alone for longer than this, the next page is another moment.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromMinutes(20);
    /// <summary>Between two saves of an app that does not say how long it was read: more than this on one page is a cup of tea.</summary>
    private const double LongestPage = 300, LongestSound = 90;
    /// <summary>Opened and closed again: not worth a line.</summary>
    private const int Shortest = 15;

    private sealed class Open { public int SessionId, ReadId, Pages; public DateTime Start, Last; public double From, Seconds; }

    private readonly ConcurrentDictionary<(int User, int Item, string Via), Open> _open = new();
    private readonly ConcurrentDictionary<int, (bool Off, DateTime At)> _off = new();
    private readonly SemaphoreSlim[] _gates = [.. Enumerable.Range(0, 32).Select(_ => new SemaphoreSlim(1, 1))];

    public void Forget(int user) { _off.TryRemove(user, out _); foreach (var k in _open.Keys.Where(k => k.User == user)) _open.TryRemove(k, out _); }

    private async Task<bool> OffAsync(AppDb db, int user, CancellationToken ct)
    {
        if (_off.TryGetValue(user, out var o) && DateTime.UtcNow - o.At < TimeSpan.FromMinutes(5)) return o.Off;
        var off = await db.Users.AsNoTracking().Where(u => u.Id == user).Select(u => u.NoJournal).FirstOrDefaultAsync(ct);
        _off[user] = (off, DateTime.UtcNow);
        return off;
    }

    /// <summary>
    /// Saves a place that was just changed, and what it says about the reading, together. <paramref name="spent"/>: the seconds read since the last
    /// save, when the app knows them. <paramref name="byHand"/>: the person pressed a button, and did not read.
    /// </summary>
    public async Task SaveAsync(AppDb db, Progress p, (int Page, string? Locator, string? Pointer, double Position, bool Finished) before, double was, bool first, string via, double? spent, bool byHand, CancellationToken ct)
    {
        var gate = _gates[(uint)p.UserId % _gates.Length];
        await gate.WaitAsync(ct);
        try
        {
            try { if (!await OffAsync(db, p.UserId, ct)) await FollowAsync(db, p, before, was, first, via, spent, byHand, ct); }
            // The place in the book matters more than the story of how it was reached.
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "The journal could not follow a book"); Drop(db); }
            await db.SaveChangesAsync(ct);
        }
        finally { gate.Release(); }
        host.Say(p.UserId);
    }

    private static void Drop(AppDb db)
    {
        foreach (var e in db.ChangeTracker.Entries().Where(e => e.Entity is BookRead or ReadingSession or WantedBook).ToList()) e.State = EntityState.Detached;
    }

    private async Task FollowAsync(AppDb db, Progress p, (int Page, string? Locator, string? Pointer, double Position, bool Finished) before, double was, bool first, string via, double? spent, bool byHand, CancellationToken ct)
    {
        var moved = first || p.Page != before.Page || p.Locator != before.Locator && before.Locator != null || p.Pointer != before.Pointer && p.Locator == null || Math.Abs(p.Position - before.Position) > 1;
        if (!moved && p.Finished == before.Finished && spent is null or <= 0) return;
        if (!p.Finished && p.Percent <= 0 && p.Position <= 0 && spent is null or <= 0) return;

        var at = p.UpdatedAt;
        var read = await db.BookReads.Where(r => r.UserId == p.UserId && r.ItemId == p.ItemId).OrderByDescending(r => r.Id).FirstOrDefaultAsync(ct);
        if (read == null || read.State == ReadState.Finished && !p.Finished && p.Percent < .6 && !byHand)
        {
            if (read != null || !byHand || p.Finished)
            {
                read = await BeginAsync(db, p.UserId, p.ItemId, ct);
                if (read == null) return;
                read.StartedAt = byHand ? null : at - TimeSpan.FromSeconds(Math.Clamp(spent ?? 0, 0, 3600)); read.ByHand = byHand;
                db.BookReads.Add(read);
            }
            else return;
        }
        // Taken up again after a pause, or after it was given up.
        else if (read.State is ReadState.Paused or ReadState.Dropped && (!byHand || p.Finished)) { read.State = ReadState.Reading; read.EndedAt = null; }
        read.Percent = p.Percent; read.At = at;
        if (p.Finished && read.State == ReadState.Reading) { read.State = ReadState.Finished; read.EndedAt = at; }
        // "Not read" pressed by mistake or on purpose: this reading goes on.
        else if (!p.Finished && before.Finished && read.State == ReadState.Finished && byHand) { read.State = ReadState.Reading; read.EndedAt = null; }
        if (await db.WantedBooks.FindAsync([p.UserId, p.ItemId], ct) is { } wanted) db.WantedBooks.Remove(wanted);
        if (byHand) return;

        var key = (p.UserId, p.ItemId, via);
        var listens = p.Position > 0 || before.Position > 0;
        if (!_open.TryGetValue(key, out var open) || at - open.Last > Pause || at < open.Last - TimeSpan.FromSeconds(5) || open.ReadId != read.Id && open.ReadId != 0)
        {
            // Read without a connection, it all comes in one save: half a day at most. Otherwise nobody stays an hour on a page.
            var took = Math.Clamp(spent ?? 0, 0, DateTime.UtcNow - at > TimeSpan.FromMinutes(5) ? 12 * 3600 : 3600);
            open = new Open { Start = at - TimeSpan.FromSeconds(took), Seconds = took, From = first ? 0 : was };
            _open[key] = open;
            if (took > 0) traffic.Add(listens ? "listened" : "read", (long)took);
            if (_open.Count > 500) foreach (var (k, v) in _open) if (at - v.Last > Pause && k != key) _open.TryRemove(k, out _);
        }
        else
        {
            var gap = Math.Max(0, (at - open.Last).TotalSeconds);
            var more = spent is { } s ? Math.Clamp(s, 0, gap + 5) : Math.Min(gap, listens ? LongestSound : LongestPage);
            open.Seconds += more; traffic.Add(listens ? "listened" : "read", (long)Math.Round(more));
        }
        open.Last = at;
        if (p.Page - before.Page is > 0 and <= 8 && !listens) open.Pages += p.Page - before.Page;
        if (open.Seconds < Shortest && open.Pages < 2) return;

        var row = open.SessionId > 0 ? await db.ReadingSessions.FirstOrDefaultAsync(x => x.Id == open.SessionId && x.UserId == p.UserId, ct) : null;
        if (row == null)
        {
            // Both get their number now: the moment has to know its reading, and the next save has to find the moment.
            if (read.Id == 0) await db.SaveChangesAsync(ct);
            row = new ReadingSession { UserId = p.UserId, ItemId = p.ItemId, ReadId = read.Id, StartedAt = open.Start, From = open.From, Via = via };
            db.ReadingSessions.Add(row);
        }
        row.EndedAt = at; row.Seconds = (int)Math.Round(open.Seconds); row.To = p.Percent; row.Pages = open.Pages;
        if (row.Id == 0) { await db.SaveChangesAsync(ct); open.SessionId = row.Id; open.ReadId = read.Id; }
    }

    /// <summary>A new reading of a book, with what will be needed to tell about it later. Null: there is no such book.</summary>
    public static async Task<BookRead?> BeginAsync(AppDb db, int user, int item, CancellationToken ct)
    {
        var i = await db.Items.AsNoTracking().Include(x => x.Series).ThenInclude(x => x!.Library).FirstOrDefaultAsync(x => x.Id == item, ct);
        return i == null ? null : Of(i, user);
    }

    public static BookRead Of(Item i, int user) => new()
    {
        UserId = user, ItemId = i.Id, SeriesId = i.SeriesId, LibraryId = i.LibraryId, Kind = i.Series!.Library!.Kind, Title = Titles.Text(Titles.Of(i, i.Series, i.Series.Library.Kind), Titles.Order(null)), Maker = i.Authors ?? i.Series.Authors,
    };

    /// <summary>Everything that was kept about a person: readings, moments, and the list of what they want to read when <paramref name="all"/>.</summary>
    public async Task EraseAsync(AppDb db, int user, bool all, CancellationToken ct)
    {
        await db.ReadingSessions.Where(x => x.UserId == user).ExecuteDeleteAsync(ct);
        await db.BookReads.Where(x => x.UserId == user).ExecuteDeleteAsync(ct);
        if (all) await db.WantedBooks.Where(x => x.UserId == user).ExecuteDeleteAsync(ct);
        Forget(user); host.SayErased(user);
    }
}
