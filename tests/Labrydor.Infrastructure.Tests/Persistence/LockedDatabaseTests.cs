using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Persistence;

/// <summary>
/// Opening an encrypted database reads from it, so a locked one makes the call wait for the full timeout. Meanwhile no
/// other test in the process can open a connection, so this test must not run beside others.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LockedDatabaseCollection
{
    public const string Name = "Locked database";
}

[Collection(LockedDatabaseCollection.Name)]
public sealed class LockedDatabaseTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
    private readonly string _databasePath;

    public LockedDatabaseTests()
    {
        Directory.CreateDirectory(_directory);
        _databasePath = Path.Combine(_directory, "agent.db");
    }

    [Fact]
    public async Task MigrateAsyncFailsClearlyWhenDatabaseIsLocked()
    {
        AgentDatabaseEncryption.Prepare(_databasePath);
        await using SqliteConnection lockingConnection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await lockingConnection.OpenAsync();

        await using SqliteCommand lockCommand = lockingConnection.CreateCommand();
        lockCommand.CommandText =
            """
            BEGIN EXCLUSIVE;

            CREATE TABLE lock_holder (
                id INTEGER PRIMARY KEY
            );
            """;
        await lockCommand.ExecuteNonQueryAsync();

        SqliteLocalDatabaseMigrator blockedMigrator = new(_databasePath);

        LocalDatabaseMigrationException exception = await Assert.ThrowsAsync<LocalDatabaseMigrationException>(
            () => blockedMigrator.MigrateAsync(CancellationToken.None));

        Assert.IsType<SqliteException>(exception.InnerException);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, recursive: true);
    }
}
