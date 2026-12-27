using Labrydor.Application.Monitoring;
using Labrydor.Application.Monitoring.Polling;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Monitoring.Polling;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Monitoring;

public sealed class PollingScanCycleTests : IDisposable
{
    private readonly string _rootDirectory;
    private readonly string _databaseDirectory;
    private readonly string _databasePath;
    private readonly MutableTestClock _clock = new(new DateTimeOffset(2026, 8, 27, 12, 0, 0, TimeSpan.Zero));
    private readonly WatchId _watchId = WatchId.New();

    public PollingScanCycleTests()
    {
        string baseDirectory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        _rootDirectory = Path.Combine(baseDirectory, "watch");
        _databaseDirectory = Path.Combine(baseDirectory, "db");
        Directory.CreateDirectory(_rootDirectory);
        Directory.CreateDirectory(_databaseDirectory);
        _databasePath = Path.Combine(_databaseDirectory, "agent.db");

        SqliteLocalDatabaseMigrator migrator = new(_databasePath);
        migrator.MigrateAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    [Fact]
    public async Task FirstCycleEstablishesBaselineWithoutEvents()
    {
        WriteFile("a.txt", "hello");
        RecordingRawFilesystemEventSink sink = new();

        PollCycleOutcome outcome = await NewCycle(sink).ExecuteAsync(CancellationToken.None);

        Assert.True(outcome.BaselineEstablished);
        Assert.Equal(MonitorContinuityStatus.Continuous, outcome.Continuity);
        Assert.Empty(sink.Changes);
    }

    [Fact]
    public async Task DetectsCreateModifyAndDeleteAcrossCycles()
    {
        // Baseline on an empty directory.
        await NewCycle(new RecordingRawFilesystemEventSink()).ExecuteAsync(CancellationToken.None);

        // Create.
        WriteFile("order.csv", "1,2,3");
        RecordingRawFilesystemEventSink createSink = new();
        await NewCycle(createSink).ExecuteAsync(CancellationToken.None);
        RawFilesystemChange created = Assert.Single(createSink.Changes);
        Assert.Equal(FilesystemEventKind.FileCreated, created.Kind);
        Assert.Equal(Path.Combine(_rootDirectory, "order.csv"), created.Path);

        // Modify (grow the file so detection does not rely on timestamp resolution).
        WriteFile("order.csv", "1,2,3,4,5,6");
        RecordingRawFilesystemEventSink modifySink = new();
        await NewCycle(modifySink).ExecuteAsync(CancellationToken.None);
        RawFilesystemChange modified = Assert.Single(modifySink.Changes);
        Assert.Equal(FilesystemEventKind.FileModified, modified.Kind);

        // Delete.
        File.Delete(Path.Combine(_rootDirectory, "order.csv"));
        RecordingRawFilesystemEventSink deleteSink = new();
        await NewCycle(deleteSink).ExecuteAsync(CancellationToken.None);
        RawFilesystemChange deleted = Assert.Single(deleteSink.Changes);
        Assert.Equal(FilesystemEventKind.FileDeleted, deleted.Kind);
    }

    [Fact]
    public async Task RestartPreservesCheckpointSoOnlyNewChangesAreReported()
    {
        WriteFile("existing.txt", "present at baseline");

        // First "process lifetime": establish baseline, then it stops.
        await NewCycle(new RecordingRawFilesystemEventSink()).ExecuteAsync(CancellationToken.None);

        // A change happens while (conceptually) restarting.
        WriteFile("after-restart.txt", "new file");

        // Fresh cycle instance against the same persisted snapshot store == a restart.
        RecordingRawFilesystemEventSink sink = new();
        await NewCycle(sink).ExecuteAsync(CancellationToken.None);

        RawFilesystemChange change = Assert.Single(sink.Changes);
        Assert.Equal(FilesystemEventKind.FileCreated, change.Kind);
        Assert.Equal(Path.Combine(_rootDirectory, "after-restart.txt"), change.Path);
    }

    [Fact]
    public async Task IncompatibleSnapshotTriggersReconciliationInsteadOfSilentSuccess()
    {
        WriteFile("a.txt", "hello");
        await NewCycle(new RecordingRawFilesystemEventSink()).ExecuteAsync(CancellationToken.None);

        // Corrupt the persisted snapshot into an unsupported format version.
        await using (SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath))
        {
            await connection.OpenAsync();
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText =
                """
                UPDATE monitoring_snapshots
                SET format_version = $version
                WHERE watch_id = $watchId;
                """;
            command.Parameters.AddWithValue("$version", DirectorySnapshot.CurrentFormatVersion + 5);
            command.Parameters.AddWithValue("$watchId", _watchId.ToString());
            await command.ExecuteNonQueryAsync();
        }

        RecordingRawFilesystemEventSink sink = new();
        PollCycleOutcome outcome = await NewCycle(sink).ExecuteAsync(CancellationToken.None);

        Assert.Equal(MonitorContinuityStatus.Lost, outcome.Continuity);
        MonitorContinuityReport report = Assert.Single(sink.ContinuityReports);
        Assert.Equal(MonitorContinuityStatus.Lost, report.Status);
        Assert.Empty(sink.Changes);
    }

    [Fact]
    public async Task MissingRootReportsDegradedContinuity()
    {
        // Baseline first, then remove the root directory.
        WriteFile("a.txt", "hello");
        await NewCycle(new RecordingRawFilesystemEventSink()).ExecuteAsync(CancellationToken.None);
        Directory.Delete(_rootDirectory, recursive: true);

        RecordingRawFilesystemEventSink sink = new();
        PollCycleOutcome outcome = await NewCycle(sink).ExecuteAsync(CancellationToken.None);

        Assert.Equal(MonitorContinuityStatus.Degraded, outcome.Continuity);
        Assert.Empty(sink.Changes);
        Assert.Single(sink.ContinuityReports);
    }

    [Fact]
    public async Task BoundedScanReportsDegradedAndDoesNotUpdateBaseline()
    {
        WriteFile("a.txt", "1");
        WriteFile("b.txt", "2");
        WriteFile("c.txt", "3");
        RecordingRawFilesystemEventSink sink = new();
        PollingMonitorOptions options = new() { MaxEntries = 1 };

        PollCycleOutcome outcome = await NewCycle(sink, options).ExecuteAsync(CancellationToken.None);

        Assert.Equal(MonitorContinuityStatus.Degraded, outcome.Continuity);
        Assert.False(outcome.BaselineEstablished);
        Assert.Empty(sink.Changes);
    }

    private PollingScanCycle NewCycle(
        RecordingRawFilesystemEventSink sink,
        PollingMonitorOptions? options = null)
    {
        MonitorTarget target = new(
            _watchId,
            _rootDirectory,
            WatchMonitoringMode.Polling,
            new[] { FilesystemEventKind.FileCreated });

        return new PollingScanCycle(
            "Polling",
            target,
            sink,
            new SqlitePollingSnapshotStore(_databasePath),
            options ?? new PollingMonitorOptions(),
            _clock);
    }

    private void WriteFile(string relativePath, string content)
        => File.WriteAllText(Path.Combine(_rootDirectory, relativePath), content);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        string? baseDirectory = Path.GetDirectoryName(_databaseDirectory);

        if (!string.IsNullOrWhiteSpace(baseDirectory) && Directory.Exists(baseDirectory))
        {
            Directory.Delete(baseDirectory, recursive: true);
        }
    }
}
