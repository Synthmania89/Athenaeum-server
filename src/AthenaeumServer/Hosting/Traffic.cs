using System.Collections.Concurrent;
using AthenaeumServer.Api;
using AthenaeumServer.Auth;
using AthenaeumServer.Data;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Hosting;

/// <summary>
/// Counts what the server does, hour by hour, for the charts of the administration. Only totals are kept: how many requests, how much was sent, how
/// long it took. No address, no name, no title, no line for each request.
/// </summary>
public sealed class Traffic(IDbContextFactory<AppDb> dbf, ILogger<Traffic> log) : BackgroundService
{
    private sealed class Sum { public long Count, Bytes, Ms; }
    private readonly ConcurrentDictionary<(DateTime Hour, string Name), Sum> _sums = new();
    private readonly ConcurrentDictionary<int, byte> _people = new(), _today = new();
    private DateTime _hour, _day;
    /// <summary>The last seconds, for the page that moves by itself.</summary>
    private readonly long[] _requests = new long[60], _bytes = new long[60]; private long _second;
    private int _now;

    public int Now => Volatile.Read(ref _now);

    public void Add(string name, long count = 1, long bytes = 0, long ms = 0)
    {
        var t = DateTime.UtcNow; var s = _sums.GetOrAdd((new DateTime(t.Year, t.Month, t.Day, t.Hour, 0, 0, DateTimeKind.Utc), name), _ => new Sum());
        Interlocked.Add(ref s.Count, count); Interlocked.Add(ref s.Bytes, bytes); Interlocked.Add(ref s.Ms, ms);
    }

    private void Tick(long requests, long bytes)
    {
        var second = Environment.TickCount64 / 1000;
        lock (_requests)
        {
            for (var x = Math.Max(_second + 1, second - 59); x <= second; x++) { _requests[x % 60] = 0; _bytes[x % 60] = 0; }
            _second = second; _requests[second % 60] += requests; _bytes[second % 60] += bytes;
        }
    }

    /// <summary>Requests and bytes of each of the last sixty seconds, the oldest first.</summary>
    public (long[] Requests, long[] Bytes) LastMinute()
    {
        Tick(0, 0);
        lock (_requests) return ([.. Enumerable.Range(1, 60).Select(n => _requests[(_second + n) % 60])], [.. Enumerable.Range(1, 60).Select(n => _bytes[(_second + n) % 60])]);
    }

    /// <summary>What a request was about. Null: not counted, like the files of the page itself.</summary>
    private static string? About(string path) => path.StartsWith("/img/", StringComparison.Ordinal) ? "covers"
        : path.StartsWith("/api/items/", StringComparison.Ordinal) || path.StartsWith("/api/v1/books/", StringComparison.Ordinal)
            ? path.Contains("/tracks/", StringComparison.Ordinal) ? "sound" : path.Contains("/pages/", StringComparison.Ordinal) ? "pages" : path.Contains("/epub/", StringComparison.Ordinal) || path.EndsWith("/file", StringComparison.Ordinal) ? "books" : "api"
        : path.StartsWith("/api/", StringComparison.Ordinal) ? "api" : path.StartsWith("/opds", StringComparison.Ordinal) ? "books" : null;

    private static string From(HttpRequest r)
    {
        var a = r.Headers.UserAgent.ToString(); var p = r.Path.Value ?? "";
        return a.Contains("AthenaeumAndroid", StringComparison.Ordinal) ? "android" : a.Contains("AthenaeumDesktop", StringComparison.Ordinal) ? "desktop" : a.Contains("KOReader", StringComparison.OrdinalIgnoreCase) || p.StartsWith("/koreader", StringComparison.Ordinal) ? "koreader"
            : p.StartsWith("/api/v1/", StringComparison.Ordinal) || p.StartsWith("/api/v2/", StringComparison.Ordinal) ? "mihon" : p.StartsWith("/opds", StringComparison.Ordinal) ? "opds" : a.StartsWith("Mozilla/", StringComparison.Ordinal) ? "web" : "other";
    }

    public async Task Follow(HttpContext ctx, RequestDelegate next)
    {
        var about = About(ctx.Request.Path.Value ?? "");
        if (about == null) { await next(ctx); return; }
        var from = System.Diagnostics.Stopwatch.GetTimestamp(); Interlocked.Increment(ref _now);
        // A player asks for a whole track and leaves after a minute of it: what was really sent is counted, not what was asked for.
        Counted? counted = null; var body = ctx.Response.Body;
        if (about is "sound" or "books") ctx.Response.Body = counted = new Counted(body, n => Tick(0, n));
        var broke = false;
        try { await next(ctx); }
        // Whoever asked has gone to another page: nothing is wrong, and nobody is there for the answer.
        catch (Exception e) when (e is OperationCanceledException or IOException && ctx.RequestAborted.IsCancellationRequested) { if (!ctx.Response.HasStarted) ctx.Response.StatusCode = StatusCodes.Status499ClientClosedRequest; }
        catch { broke = true; throw; }
        finally
        {
            if (counted != null) ctx.Response.Body = body;
            Interlocked.Decrement(ref _now);
            var bytes = counted?.Sent ?? ctx.Response.ContentLength ?? 0; var ms = (long)System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds;
            Tick(1, counted == null ? bytes : 0);
            Add("kind." + about, 1, bytes, about == "sound" ? 0 : ms); Add("from." + From(ctx.Request), 1, bytes);
            if (broke || ctx.Response.StatusCode >= 500) Add("errors"); else if (ctx.Response.StatusCode is 401 or 403) Add("refused");
            if (ctx.User.Identity?.IsAuthenticated == true) { var id = ctx.User.UserId(); _people.TryAdd(id, 0); _today.TryAdd(id, 0); }
            // Cloudflare says the country of whoever signs in. Only the number of times is kept.
            if (ctx.Response.StatusCode == 200 && ctx.Request.Method == "POST" && ctx.Request.Path.StartsWithSegments("/api/auth/login"))
            { Add("signins"); if (Guards.Country(ctx) is { } c) Add("country." + c); }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromMinutes(1), stop); } catch (OperationCanceledException) { break; }
            await WriteAsync(stop);
        }
        await WriteAsync(CancellationToken.None);
    }

    /// <summary>Puts the totals of the last minute with those of the hour.</summary>
    public async Task WriteAsync(CancellationToken ct)
    {
        try
        {
            var now = DateTime.UtcNow; var hour = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0, DateTimeKind.Utc);
            await using var db = await dbf.CreateDbContextAsync(ct);
            if (_hour != default)
            {
                await MostAsync(db, _hour, "people", _people.Count, ct); await MostAsync(db, _day, "people.day", _today.Count, ct);
                if (_hour != hour) _people.Clear();
                if (_day != hour.Date) { _today.Clear(); var old = now.AddDays(-400); await db.HourTotals.Where(h => h.Hour < old).ExecuteDeleteAsync(ct); }
            }
            _hour = hour; _day = hour.Date;
            foreach (var key in _sums.Keys)
            {
                if (!_sums.TryRemove(key, out var s)) continue;
                await db.Database.ExecuteSqlAsync($"INSERT INTO HourTotals (Hour, Name, Count, Bytes, Ms) VALUES ({key.Hour}, {key.Name}, {s.Count}, {s.Bytes}, {s.Ms}) ON CONFLICT(Hour, Name) DO UPDATE SET Count = Count + excluded.Count, Bytes = Bytes + excluded.Bytes, Ms = Ms + excluded.Ms", ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { log.LogDebug(ex, "The totals of this minute were not kept"); }
    }

    private static async Task MostAsync(AppDb db, DateTime hour, string name, long n, CancellationToken ct)
    {
        if (n > 0) await db.Database.ExecuteSqlAsync($"INSERT INTO HourTotals (Hour, Name, Count, Bytes, Ms) VALUES ({hour}, {name}, {n}, 0, 0) ON CONFLICT(Hour, Name) DO UPDATE SET Count = max(Count, excluded.Count)", ct);
    }

    private sealed class Counted(Stream inner, Action<long> sent) : Stream
    {
        public long Sent;
        private void Said(long n) { Sent += n; sent(n); }
        public override bool CanRead => false; public override bool CanSeek => false; public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override Task FlushAsync(CancellationToken ct) => inner.FlushAsync(ct);
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) { inner.Write(buffer, offset, count); Said(count); }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) => WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default) { await inner.WriteAsync(buffer, ct); Said(buffer.Length); }
    }
}
