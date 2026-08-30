using Labrydor.Application.LocalControl;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.LocalControl;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.LocalControl;

public sealed class SqliteWatchControlStoreTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 8, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly string _databasePath;

    public SqliteWatchControlStoreTests()
    {
        string directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _databasePath = Path.Combine(directory, "agent.db");
    }

    [Fact]
    public async Task PauseStatePersistsAndSurvivesRestart()
    {
        await new SqliteLocalDatabaseMigrator(_databasePath).MigrateAsync(CancellationToken.None);
        WatchId watchId = WatchId.New();

        await new SqliteWatchControlStore(_databasePath).SetPausedAsync(watchId, paused: true, Now, CancellationToken.None);

        WatchControlState? state = await new SqliteWatchControlStore(_databasePath).GetAsync(watchId, CancellationToken.None);
        Assert.True(state!.Paused);

        await new SqliteWatchControlStore(_databasePath).SetPausedAsync(watchId, paused: false, Now.AddMinutes(1), CancellationToken.None);
        WatchControlState resumed = Assert.Single(await new SqliteWatchControlStore(_databasePath).GetAllAsync(CancellationToken.None));
        Assert.False(resumed.Paused);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        string? directory = Path.GetDirectoryName(_databasePath);

        if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
