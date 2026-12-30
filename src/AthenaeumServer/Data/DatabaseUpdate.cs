using System.Diagnostics;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Data;

/// <summary>
/// Brings the database to this version, at the first start after an update. Nobody has anything to do: what changed between two versions comes with the server.
/// A copy is made first. If the update fails, that copy takes its place again, so that nothing is lost and the version from before can still be used.
/// </summary>
public static class DatabaseUpdate
{
    public const string Folder = "backups";
    private const int Keep = 3;

    public record Report(bool Updated, string? Copy, TimeSpan Took);

    /// <summary>A database of an older version is there.</summary>
    public static bool Needed(AppDb db, string file) => File.Exists(file) && new FileInfo(file).Length > 0 && db.Database.GetAppliedMigrations().Any() && db.Database.GetPendingMigrations().Any();

    /// <param name="step">Told what is being done: copy, update, tidy.</param>
    /// <param name="after">What the new version makes of the old content (Upgrades.cs).</param>
    public static async Task<Report> RunAsync(AppDb db, string file, string version, Func<AppDb, Task> after, Action<string>? say = null, Action<string>? step = null)
    {
        var clock = Stopwatch.StartNew();
        // New, or already at this version: nothing to keep safe.
        if (!Needed(db, file))
        {
            db.Database.Migrate();
            await after(db);
            return new(false, null, clock.Elapsed);
        }

        say?.Invoke($"The database comes from an older version: it is being updated ({db.Database.GetPendingMigrations().Count()} steps).");
        step?.Invoke("copy");
        var copy = await CopyAsync(db, file, version, say);
        try
        {
            step?.Invoke("update");
            db.Database.Migrate();
            step?.Invoke("tidy");
            await after(db);
        }
        catch (Exception ex) when (copy != null)
        {
            await db.Database.CloseConnectionAsync();
            SqliteConnection.ClearAllPools();
            PutBack(copy, file);
            throw new DatabaseUpdateException($"The database could not be updated to {version}. It was put back as it was, and nothing is lost: install the version from before to go on, and report this. ({ex.Message})", ex);
        }
        say?.Invoke($"The database is up to date, in {clock.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s." + (copy == null ? "" : $" As it was before: {copy}"));
        return new(true, copy, clock.Elapsed);
    }

    private static async Task<string?> CopyAsync(AppDb db, string file, string version, Action<string>? say)
    {
        var folder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file))!, Folder);
        var size = new FileInfo(file).Length + (File.Exists(file + "-wal") ? new FileInfo(file + "-wal").Length : 0);
        string? part = null;
        try
        {
            Directory.CreateDirectory(folder);
            if (new DriveInfo(Path.GetFullPath(folder)).AvailableFreeSpace < size * 2) { say?.Invoke($"No copy of the database was made: there is not enough room in {folder}."); return null; }
            var to = Path.Combine(folder, $"athenaeum-before-{version}-{DateTime.Now:yyyyMMdd-HHmmss}.db");
            part = to + ".part";
            // SQLite makes the copy itself: whole, whatever is still on its way to the file.
            await db.Database.ExecuteSqlRawAsync("VACUUM INTO {0}", part);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(part, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(part, to, true);
            foreach (var old in Directory.GetFiles(folder, "athenaeum-before-*.db").OrderByDescending(File.GetLastWriteTimeUtc).Skip(Keep)) File.Delete(old);
            return to;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException or ArgumentException)
        {
            if (part != null) try { File.Delete(part); } catch (IOException) { }
            say?.Invoke($"No copy of the database was made: {ex.Message}");
            return null;
        }
    }

    private static void PutBack(string copy, string file)
    {
        foreach (var x in new[] { file + "-wal", file + "-shm" }) File.Delete(x);
        File.Copy(copy, file, true);
    }
}

public class DatabaseUpdateException(string message, Exception inner) : Exception(message, inner);
