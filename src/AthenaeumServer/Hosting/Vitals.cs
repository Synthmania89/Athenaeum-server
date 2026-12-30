using System.Diagnostics;

namespace AthenaeumServer.Hosting;

/// <summary>The pulse of the program: how much of the processor and of the memory it takes, every five seconds. The hours are kept with the other totals.</summary>
public sealed class Vitals(Traffic traffic) : BackgroundService
{
    private const int Kept = 60;
    private readonly Lock _lock = new();
    private readonly double[] _cpu = new double[Kept]; private readonly long[] _memory = new long[Kept]; private int _n;

    /// <summary>The last five minutes, the oldest first: percent of all the processors, and bytes.</summary>
    public (double[] Cpu, long[] Memory) Last() { lock (_lock) { var n = Math.Min(_n, Kept); return ([.. Enumerable.Range(_n - n, n).Select(i => _cpu[i % Kept])], [.. Enumerable.Range(_n - n, n).Select(i => _memory[i % Kept])]); } }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var me = Process.GetCurrentProcess(); var used = me.TotalProcessorTime; var at = Stopwatch.GetTimestamp();
        while (!stop.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(5), stop); } catch (OperationCanceledException) { return; }
            try
            {
                me.Refresh(); var now = me.TotalProcessorTime; var percent = Math.Clamp((now - used).TotalMilliseconds / Stopwatch.GetElapsedTime(at).TotalMilliseconds / Environment.ProcessorCount * 100, 0, 100);
                used = now; at = Stopwatch.GetTimestamp(); var memory = me.WorkingSet64;
                lock (_lock) { _cpu[_n % Kept] = Math.Round(percent, 1); _memory[_n % Kept] = memory; _n++; }
                // An average is a sum and a number of times: thousandths of a percent, and megabytes.
                traffic.Add("vitals", 1, memory / 1048576, (long)(percent * 1000));
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or PlatformNotSupportedException) { return; }
        }
    }
}
