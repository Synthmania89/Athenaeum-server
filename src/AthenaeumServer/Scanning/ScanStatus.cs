namespace AthenaeumServer.Scanning;

public record ScanResult(int LibraryId, string LibraryName, DateTime StartedAt, double Seconds, int Found, int Added, int Updated,
    int Removed, int Unchanged, int Errors, string? Message);

/// <summary>Live scan progress for the admin page.</summary>
public class ScanStatus
{
    private readonly Lock _lock = new();
    public int? LibraryId { get; private set; }
    public string? LibraryName { get; private set; }
    public string Phase { get; private set; } = "idle";
    public int Done { get; private set; }
    public int Total { get; private set; }
    public DateTime? StartedAt { get; private set; }
    public string? CurrentPath { get; private set; }
    public Dictionary<int, ScanResult> LastResults { get; } = new();
    public List<string> RecentErrors { get; } = [];

    public void Start(int id, string name) { lock (_lock) { LibraryId = id; LibraryName = name; Phase = "discovering"; Done = 0; Total = 0; StartedAt = DateTime.UtcNow; } }
    public void SetPhase(string phase, int total = 0) { lock (_lock) { Phase = phase; Total = total; Done = 0; } }
    public void Tick(string? path = null) { lock (_lock) { Done++; CurrentPath = path; } }
    public void Error(string message) { lock (_lock) { RecentErrors.Insert(0, $"{DateTime.Now:HH:mm:ss} {message}"); if (RecentErrors.Count > 50) RecentErrors.RemoveAt(50); } }
    public void Finish(ScanResult result) { lock (_lock) { LastResults[result.LibraryId] = result; LibraryId = null; LibraryName = null; Phase = "idle"; CurrentPath = null; StartedAt = null; } }

    public object Snapshot()
    {
        lock (_lock)
            return new
            {
                running = LibraryId != null, libraryId = LibraryId, libraryName = LibraryName, phase = Phase, done = Done, total = Total,
                startedAt = StartedAt, currentPath = CurrentPath, last = LastResults.Values.OrderByDescending(r => r.StartedAt).ToList(),
                errors = RecentErrors.Take(20).ToList(),
            };
    }
}
