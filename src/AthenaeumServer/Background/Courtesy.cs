namespace AthenaeumServer.Background;

/// <summary>
/// Whoever reads or listens goes first. The books are often on one slow disk: a scan of a thousand files on it, and a page takes a
/// minute to come. So the work nobody waits for (scans, pictures, downloads) stops between two files while somebody turns pages.
/// </summary>
public static class Courtesy
{
    private static int _open;
    private static long _last = long.MinValue / 2;

    private sealed class End(Action run) : IDisposable { private Action? _run = run; public void Dispose() => Interlocked.Exchange(ref _run, null)?.Invoke(); }

    /// <summary>Around everything sent to a reader or a player.</summary>
    public static IDisposable Serving()
    {
        Interlocked.Increment(ref _open);
        return new End(() => { Interlocked.Exchange(ref _last, Environment.TickCount64); Interlocked.Decrement(ref _open); });
    }

    /// <summary>Somebody is waiting for a page, or has just had one: the next is probably coming.</summary>
    public static bool Busy => Volatile.Read(ref _open) > 0 || Environment.TickCount64 - Interlocked.Read(ref _last) < 4000;

    /// <summary>Between two pieces of work: waits while somebody reads, but not for ever, or a scan would never end.</summary>
    public static async Task GiveWayAsync(CancellationToken ct, int seconds = 6)
    {
        for (var i = 0; i < seconds * 5 && Busy; i++) await Task.Delay(200, ct);
    }
}
