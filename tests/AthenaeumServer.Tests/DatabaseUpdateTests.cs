using AthenaeumServer.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>The first start after an update: a copy of the database, then the changes, and the copy back in its place if they fail.</summary>
public class DatabaseUpdateTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("ath-update").FullName;
    private string DbFile => Path.Combine(dir, "athenaeum.db");
    private AppDb Open(string? file = null) => new(new DbContextOptionsBuilder<AppDb>().UseSqlite($"Data Source={file ?? DbFile};Pooling=False").Options);

    /// <summary>A database as 2.8.3 leaves it, with a library in it.</summary>
    private void Old()
    {
        using var db = Open();
        db.GetService<IMigrator>().Migrate("SecurityEvents");
        db.Database.ExecuteSqlRaw("INSERT INTO Settings (Key, Value) VALUES ('here', 'before')");
    }
    private long Count(string file, string table)
    {
        using var c = new SqliteConnection($"Data Source={file};Pooling=False"); c.Open();
        using var q = c.CreateCommand(); q.CommandText = "select count(*) from sqlite_master where type='table' and name=$t"; q.Parameters.AddWithValue("$t", table);
        return (long)q.ExecuteScalar()!;
    }

    [Fact]
    public async Task AnOldDatabaseIsCopiedThenUpdated()
    {
        Old();
        await using (var db = Open())
        {
            var r = await DatabaseUpdate.RunAsync(db, DbFile, "9.9.9", _ => Task.CompletedTask);
            Assert.True(r.Updated);
            Assert.NotNull(r.Copy);
            Assert.Equal("before", (await db.Settings.FindAsync("here"))!.Value);
            Assert.Equal(0, Count(r.Copy!, "Groups"));
        }
        Assert.Equal(1, Count(DbFile, "Groups"));
        // The next start has nothing to do, and makes no other copy.
        await using (var db = Open()) Assert.False((await DatabaseUpdate.RunAsync(db, DbFile, "9.9.9", _ => Task.CompletedTask)).Updated);
        Assert.Single(Directory.GetFiles(Path.Combine(dir, DatabaseUpdate.Folder)));
    }

    [Fact]
    public async Task AnUpdateThatFailsLeavesTheDatabaseAsItWas()
    {
        Old();
        await using (var db = Open())
        {
            var ex = await Assert.ThrowsAsync<DatabaseUpdateException>(() => DatabaseUpdate.RunAsync(db, DbFile, "9.9.9", async x =>
            {
                await x.Database.ExecuteSqlRawAsync("DELETE FROM Settings");
                throw new InvalidOperationException("the disk is full");
            }));
            Assert.Contains("nothing is lost", ex.Message);
        }
        Assert.Equal(0, Count(DbFile, "Groups"));
        await using var again = Open();
        Assert.Equal("before", (await again.Database.SqlQueryRaw<string>("select Value from Settings where Key = 'here'").ToListAsync()).Single());
        // And the same database can be updated afterwards.
        Assert.True((await DatabaseUpdate.RunAsync(again, DbFile, "9.9.10", _ => Task.CompletedTask)).Updated);
    }

    /// <summary>Whoever skipped several versions arrives at this one all the same.</summary>
    [Fact]
    public async Task EveryVersionFromBeforeCanBeUpdated()
    {
        List<string> versions;
        await using (var db = Open(Path.Combine(dir, "none.db"))) versions = db.Database.GetMigrations().ToList();
        foreach (var from in versions.SkipLast(1))
        {
            var file = Path.Combine(dir, from + ".db");
            await using (var db = Open(file)) { db.GetService<IMigrator>().Migrate(from); await db.Database.ExecuteSqlRawAsync("INSERT INTO Settings (Key, Value) VALUES ('here', {0})", from); }
            await using var now = Open(file);
            Assert.True(DatabaseUpdate.Needed(now, file));
            Assert.True((await DatabaseUpdate.RunAsync(now, file, "9.9.9", Upgrades.RunAsync)).Updated);
            Assert.Empty(now.Database.GetPendingMigrations());
            Assert.Equal(from, (await now.Settings.AsNoTracking().FirstAsync(x => x.Key == "here")).Value);
        }
        Assert.True(versions.Count > 10);
    }

    [Fact]
    public async Task ANewDatabaseHasNoCopy()
    {
        await using var db = Open();
        Assert.Null((await DatabaseUpdate.RunAsync(db, DbFile, "9.9.9", _ => Task.CompletedTask)).Copy);
        Assert.False(Directory.Exists(Path.Combine(dir, DatabaseUpdate.Folder)));
    }

    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }
}
