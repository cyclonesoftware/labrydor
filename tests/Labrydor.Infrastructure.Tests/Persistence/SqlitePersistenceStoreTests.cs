using Labrydor.Application.Persistence;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Persistence;

public sealed class SqlitePersistenceStoreTests : IDisposable
{
    private readonly string _databasePath;

    public SqlitePersistenceStoreTests()
    {
        string directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _databasePath = Path.Combine(directory, "agent.db");
    }

    [Fact]
    public async Task CheckpointsConfigurationAuditAndExportStateSurviveStoreRecreation()
    {
        SqliteLocalDatabaseMigrator migrator = new(_databasePath);
        await migrator.MigrateAsync(CancellationToken.None);

        WatchId watchId = WatchId.New();
        DateTimeOffset timestamp = new(2026, 8, 25, 16, 0, 0, TimeSpan.Zero);

        SqliteCheckpointStore checkpointStore = new(_databasePath);
        await checkpointStore.UpsertAsync(
            new MonitoringCheckpoint(watchId, "polling", "directory-scan", "cursor-42", timestamp),
            CancellationToken.None);

        SqliteLocalConfigurationStateStore configurationStateStore = new(_databasePath);
        await configurationStateStore.SetActiveVersionAsync(
            new ConfigurationVersion(7),
            timestamp,
            CancellationToken.None);

        Guid auditId = Guid.NewGuid();
        SqliteAuditEventStore auditEventStore = new(_databasePath);
        await auditEventStore.AppendAsync(
            new AuditEvent(
                auditId,
                "local-admin",
                "activate-configuration",
                "configuration:7",
                "6",
                "7",
                timestamp,
                "local-controller"),
            CancellationToken.None);

        SqliteOutboundExportStateStore exportStateStore = new(_databasePath);
        await exportStateStore.UpsertAsync(
            new OutboundExportState("controller-events", "event-42", timestamp, null),
            CancellationToken.None);

        MonitoringCheckpoint? storedCheckpoint = await new SqliteCheckpointStore(_databasePath)
            .GetAsync(watchId, "polling", "directory-scan", CancellationToken.None);
        ConfigurationVersion? storedVersion = await new SqliteLocalConfigurationStateStore(_databasePath)
            .GetActiveVersionAsync(CancellationToken.None);
        IReadOnlyList<AuditEvent> storedAuditEvents = await new SqliteAuditEventStore(_databasePath)
            .GetRecentAsync(10, CancellationToken.None);
        OutboundExportState? storedExportState = await new SqliteOutboundExportStateStore(_databasePath)
            .GetAsync("controller-events", CancellationToken.None);

        Assert.Equal("cursor-42", storedCheckpoint?.CheckpointValue);
        Assert.Equal(new ConfigurationVersion(7), storedVersion);
        Assert.Single(storedAuditEvents);
        Assert.Equal(auditId, storedAuditEvents[0].Id);
        Assert.Equal("event-42", storedExportState?.CursorValue);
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
