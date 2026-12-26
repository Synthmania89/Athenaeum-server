using Athenaeum.Plugins;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BlankPlugin;

/// <summary>Work in the background. Turned off until you take away the // in front of it in Plugin.cs, in ConfigureServices.</summary>
public class Worker(IReadingHost reading, ILogger<Worker> log) : BackgroundService
{
    /// <summary>From time to time. How often: the hour below.</summary>
    private async Task EveryHour(CancellationToken ct)
    {
    }

    /// <summary>Somebody turned a page, or listened a little further: who, which book, how far. Shown to others? Ask that person first.</summary>
    private async Task PageTurned(HostPlace place)
    {
    }

    // ---------------------------------------------------------------- how they are called: nothing to change here

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        reading.PlaceSaved += OnPlace;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), ct);   // let the server start
            while (true)
            {
                await Safely(() => EveryHour(ct));
                await Task.Delay(TimeSpan.FromHours(1), ct);
            }
        }
        catch (OperationCanceledException) { }                 // the server stops
        finally { reading.PlaceSaved -= OnPlace; }
    }

    // The reader waits for this to return, so the work is done elsewhere.
    private void OnPlace(HostPlace place) => _ = Task.Run(() => Safely(() => PageTurned(place)));

    // An error that nobody catches here would stop the whole server.
    private async Task Safely(Func<Task> work)
    {
        try { await work(); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { log.LogError(ex, "Blank Plugin"); }
    }
}
