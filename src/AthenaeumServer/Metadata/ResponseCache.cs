using System.Collections.Concurrent;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using AthenaeumServer.Data;
using Microsoft.Data.Sqlite;

namespace AthenaeumServer.Metadata;

/// <summary>What was asked of a source since the server started.</summary>
public class SourceUse
{
    public int Asked;
    public int Kept;
    public DateTime? LastAt;
    public string? LastError;
    public DateTime? ErrorAt;
}

/// <summary>
/// The answers of the sources, kept on this machine so that the same thing is not asked twice: a small database of its own, that can be
/// deleted at any time. Each source says how long its answers may be kept; some do not allow it at all. Addresses are stored as a
/// fingerprint, because some carry a key.
/// </summary>
public class ResponseCache : IDisposable
{
    /// <summary>Set once at startup. Null (tools, tests): nothing is kept.</summary>
    public static ResponseCache? Current { get; private set; }

    private const long MaxBytes = 250_000_000;
    private readonly string _connection;
    private readonly ILogger<ResponseCache> _log;
    private readonly Timer? _tidy;
    private bool _broken;
    public ConcurrentDictionary<string, SourceUse> Use { get; } = new(StringComparer.OrdinalIgnoreCase);

    public ResponseCache(AppOptions options, ILogger<ResponseCache> log)
    {
        _log = log;
        var folder = Path.Combine(options.CacheRoot, "sources");
        _connection = new SqliteConnectionStringBuilder { DataSource = Path.Combine(folder, "answers.db"), Pooling = true, DefaultTimeout = 10 }.ToString();
        try
        {
            Directory.CreateDirectory(folder);
            Run("PRAGMA journal_mode=WAL; PRAGMA synchronous=OFF; CREATE TABLE IF NOT EXISTS answers (id BLOB PRIMARY KEY, source TEXT NOT NULL, at INTEGER NOT NULL, until INTEGER NOT NULL, found INTEGER NOT NULL, body BLOB) WITHOUT ROWID; CREATE INDEX IF NOT EXISTS ix_until ON answers(until); CREATE INDEX IF NOT EXISTS ix_source ON answers(source);");
            _tidy = new Timer(_ => Tidy(), null, TimeSpan.FromMinutes(3), TimeSpan.FromHours(12));
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException) { _broken = true; log.LogWarning(ex, "The answers of the sources cannot be kept"); }
        Current = this;
    }

    private void Run(string sql) { using var c = Open(); using var q = c.CreateCommand(); q.CommandText = sql; q.ExecuteNonQuery(); }
    private SqliteConnection Open() { var c = new SqliteConnection(_connection); c.Open(); return c; }
    private static byte[] Id(string source, string request) => SHA256.HashData(Encoding.UTF8.GetBytes(source + "\n" + request));
    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>Found: something is known. Body null: the source does not have it.</summary>
    public (bool Found, byte[]? Body) Get(string source, string request)
    {
        if (_broken) return default;
        try
        {
            using var c = Open();
            using var q = c.CreateCommand();
            q.CommandText = "SELECT found, body FROM answers WHERE id = $id AND until > $now";
            q.Parameters.AddWithValue("$id", Id(source, request)); q.Parameters.AddWithValue("$now", Now);
            using var r = q.ExecuteReader();
            if (!r.Read()) return default;
            Interlocked.Increment(ref Of(source).Kept);
            if (r.GetInt32(0) == 0) return (true, null);
            using var packed = new MemoryStream((byte[])r[1]);
            using var gz = new GZipStream(packed, CompressionMode.Decompress);
            using var plain = new MemoryStream();
            gz.CopyTo(plain);
            return (true, plain.ToArray());
        }
        catch (Exception ex) when (ex is SqliteException or InvalidDataException) { _log.LogDebug(ex, "Kept answer unreadable"); return default; }
    }

    public void Put(string source, string request, byte[]? body, TimeSpan keep)
    {
        if (_broken || keep <= TimeSpan.Zero || body?.Length > 4_000_000) return;
        try
        {
            byte[]? packed = null;
            if (body != null)
            {
                using var ms = new MemoryStream();
                using (var gz = new GZipStream(ms, CompressionLevel.Fastest, true)) gz.Write(body);
                packed = ms.ToArray();
            }
            using var c = Open();
            using var q = c.CreateCommand();
            q.CommandText = "INSERT OR REPLACE INTO answers (id, source, at, until, found, body) VALUES ($id, $s, $at, $u, $f, $b)";
            q.Parameters.AddWithValue("$id", Id(source, request)); q.Parameters.AddWithValue("$s", source); q.Parameters.AddWithValue("$at", Now);
            q.Parameters.AddWithValue("$u", Now + (long)keep.TotalSeconds); q.Parameters.AddWithValue("$f", body == null ? 0 : 1); q.Parameters.AddWithValue("$b", (object?)packed ?? DBNull.Value);
            q.ExecuteNonQuery();
        }
        catch (SqliteException ex) { _log.LogDebug(ex, "Answer not kept"); }
    }

    public SourceUse Of(string source) => Use.GetOrAdd(source, _ => new SourceUse());
    public void Asked(string source) { var u = Of(source); Interlocked.Increment(ref u.Asked); u.LastAt = DateTime.UtcNow; }
    public void Failed(string source, string why) { var u = Of(source); u.LastError = why; u.ErrorAt = DateTime.UtcNow; }

    public (long Answers, long Bytes) Size()
    {
        if (_broken) return default;
        try
        {
            using var c = Open(); using var q = c.CreateCommand();
            q.CommandText = "SELECT COUNT(*), COALESCE(SUM(LENGTH(body)),0) FROM answers";
            using var r = q.ExecuteReader();
            return r.Read() ? (r.GetInt64(0), r.GetInt64(1)) : default;
        }
        catch (SqliteException) { return default; }
    }

    public void Clear() { if (!_broken) try { Run("DELETE FROM answers; VACUUM;"); } catch (SqliteException ex) { _log.LogWarning(ex, "Kept answers not cleared"); } }

    /// <summary>Out of date, or too much of it: the oldest go first.</summary>
    private void Tidy()
    {
        try
        {
            Run($"DELETE FROM answers WHERE until < {Now}");
            for (var turn = 0; turn < 20 && Size().Bytes > MaxBytes; turn++) Run("DELETE FROM answers WHERE id IN (SELECT id FROM answers ORDER BY at LIMIT 2000)");
        }
        catch (SqliteException ex) { _log.LogDebug(ex, "Kept answers not tidied"); }
    }

    public void Dispose() { _tidy?.Dispose(); if (Current == this) Current = null; GC.SuppressFinalize(this); }
}
