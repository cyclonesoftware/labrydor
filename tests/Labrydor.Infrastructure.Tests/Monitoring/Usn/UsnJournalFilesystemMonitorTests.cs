using Labrydor.Application.Monitoring;
using Labrydor.Application.Persistence;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Persistence;
using Labrydor.Platform.Windows.Monitoring.Usn;

namespace Labrydor.Infrastructure.Tests.Monitoring.Usn;

public sealed class UsnJournalFilesystemMonitorTests : IDisposable
{
    private readonly string _baseDirectory;
    private readonly string _rootDirectory;
    private readonly string _databasePath;
    private readonly MutableTestClock _clock = new(new DateTimeOffset(2026, 8, 28, 12, 0, 0, TimeSpan.Zero));
    private readonly FakeUsnJournalReader _reader = new();

    public UsnJournalFilesystemMonitorTests()
    {
        _baseDirectory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        _rootDirectory = Path.Combine(_baseDirectory, "watch");
        Directory.CreateDirectory(_rootDirectory);
        _databasePath = Path.Combine(_baseDirectory, "agent.db");

        SqliteLocalDatabaseMigrator migrator = new(_databasePath);
        migrator.MigrateAsync(CancellationToken.None).GetAwaiter().GetResult();
    }

    [Fact]
    public void UsnMonitorAdvertisesUsnModeAndRejectsUncPaths()
    {
        UsnJournalFilesystemMonitor monitor = CreateMonitor();

        Assert.Equal(WatchMonitoringMode.UsnJournal, monitor.Mode);
        Assert.Equal("UsnJournal", monitor.Name);
        Assert.False(monitor.CanMonitor(Target(@"\\server\share")));
    }

    [Fact]
    public void UsnMonitorDeclinesTargetWhenJournalCannotBeOpened()
    {
        // A non-administrator service account gets "Access is denied" opening the volume. Declining lets
        // automatic selection fall back to ReadDirectoryChangesW instead of failing every cycle.
        if (!OperatingSystem.IsWindows() || new DriveInfo(Path.GetPathRoot(_rootDirectory)!).DriveFormat is not ("NTFS" or "ReFS"))
        {
            return;
        }

        UsnJournalFilesystemMonitor monitor = CreateMonitor();
        Assert.True(monitor.CanMonitor(Target(_rootDirectory)));

        _reader.QueryException = new UsnJournalUnavailableException("USN journal operation failed: Access is denied.");

        Assert.False(monitor.CanMonitor(Target(_rootDirectory)));
    }

    [Fact]
    public async Task FirstCyclePersistsCurrentNextUsnAsBaselineWithoutEvents()
    {
        UsnJournalScanCycle cycle = NewCycle(new RecordingRawFilesystemEventSink());

        UsnJournalCycleOutcome outcome = await cycle.ExecuteAsync(CancellationToken.None);

        Assert.True(outcome.BaselineEstablished);
        Assert.Equal(MonitorContinuityStatus.Continuous, outcome.Continuity);
        Assert.Equal(200, outcome.NextUsn);

        MonitoringCheckpoint? checkpoint = await CheckpointStore().GetAsync(
            TargetWatchId,
            "UsnJournal",
            "volume-usn-v1",
            CancellationToken.None);
        Assert.NotNull(checkpoint);
    }

    [Fact]
    public async Task RestartUsesPersistedCheckpointAndQueuesMatchingChanges()
    {
        await NewCycle(new RecordingRawFilesystemEventSink()).ExecuteAsync(CancellationToken.None);

        _reader.VolumeState = _reader.VolumeState with { NextUsn = 250 };
        _reader.Enqueue(new UsnJournalReadResult(
            JournalId: 10,
            NextUsn: 250,
            new[]
            {
                new UsnJournalRecord(
                    Usn: 225,
                    Reason: UsnJournalReason.FileCreate,
                    FileAttributes: 0,
                    Path.Combine(_rootDirectory, "after-restart.txt"),
                    PreviousPath: null,
                    new DateTimeOffset(2026, 8, 28, 12, 0, 5, TimeSpan.Zero))
            }));

        RecordingRawFilesystemEventSink sink = new();
        UsnJournalCycleOutcome outcome = await NewCycle(sink).ExecuteAsync(CancellationToken.None);

        Assert.False(outcome.BaselineEstablished);
        Assert.Equal(1, outcome.AcceptedRecordCount);
        RawFilesystemChange change = Assert.Single(sink.Changes);
        Assert.Equal(FilesystemEventKind.FileCreated, change.Kind);
        Assert.Equal(Path.Combine(_rootDirectory, "after-restart.txt"), change.Path);
        Assert.Equal(200, Assert.Single(_reader.Requests).StartUsn);
    }

    [Fact]
    public async Task JournalIdentityChangeReportsLostContinuityAndResetsCheckpoint()
    {
        await NewCycle(new RecordingRawFilesystemEventSink()).ExecuteAsync(CancellationToken.None);
        _reader.VolumeState = _reader.VolumeState with { JournalId = 11, NextUsn = 300 };

        RecordingRawFilesystemEventSink sink = new();
        UsnJournalCycleOutcome outcome = await NewCycle(sink).ExecuteAsync(CancellationToken.None);

        Assert.Equal(MonitorContinuityStatus.Lost, outcome.Continuity);
        MonitorContinuityReport report = Assert.Single(sink.ContinuityReports);
        Assert.Equal(MonitorContinuityStatus.Lost, report.Status);
        Assert.Contains("identity changed", report.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task JournalWrapReportsLostContinuityAndDoesNotReplayUnsafeRange()
    {
        await NewCycle(new RecordingRawFilesystemEventSink()).ExecuteAsync(CancellationToken.None);
        _reader.VolumeState = _reader.VolumeState with { FirstUsn = 225, LowestValidUsn = 225, NextUsn = 300 };

        RecordingRawFilesystemEventSink sink = new();
        UsnJournalCycleOutcome outcome = await NewCycle(sink).ExecuteAsync(CancellationToken.None);

        Assert.Equal(MonitorContinuityStatus.Lost, outcome.Continuity);
        Assert.Empty(_reader.Requests);
        Assert.Single(sink.ContinuityReports);
    }

    [Fact]
    public async Task WindowsUsnJournalReaderSmokeTestIsManuallyGated()
    {
        if (!OperatingSystem.IsWindows() ||
            Environment.GetEnvironmentVariable("LABRYDOR_RUN_USN_INTEGRATION") != "1")
        {
            return;
        }

        DriveInfo drive = new(Path.GetPathRoot(_rootDirectory)!);

        if (!string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(drive.DriveFormat, "ReFS", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        WindowsUsnJournalReader reader = new();
        UsnJournalVolumeState state = await reader.QueryVolumeAsync(_rootDirectory, CancellationToken.None);

        Assert.True(state.JournalId > 0);
        Assert.True(state.NextUsn >= state.FirstUsn);
    }

    private static WatchId TargetWatchId { get; } = WatchId.New();

    private UsnJournalFilesystemMonitor CreateMonitor()
        => new(CheckpointStore(), _reader, new UsnJournalMonitorOptions(), _clock);

    private UsnJournalScanCycle NewCycle(RecordingRawFilesystemEventSink sink)
        => new(
            Target(_rootDirectory),
            sink,
            CheckpointStore(),
            _reader,
            new UsnJournalMonitorOptions(),
            _clock);

    private SqliteCheckpointStore CheckpointStore() => new(_databasePath);

    private static MonitorTarget Target(string rootPath)
        => new(
            TargetWatchId,
            rootPath,
            WatchMonitoringMode.UsnJournal,
            new[]
            {
                FilesystemEventKind.FileCreated,
                FilesystemEventKind.FileModified,
                FilesystemEventKind.FileDeleted,
                FilesystemEventKind.FileRenamed
            });

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        if (Directory.Exists(_baseDirectory))
        {
            Directory.Delete(_baseDirectory, recursive: true);
        }
    }
}
