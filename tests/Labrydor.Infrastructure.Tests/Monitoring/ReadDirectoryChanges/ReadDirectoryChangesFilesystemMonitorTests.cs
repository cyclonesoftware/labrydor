using Labrydor.Application.Monitoring;
using Labrydor.Domain.Watches;
using Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;

namespace Labrydor.Infrastructure.Tests.Monitoring.ReadDirectoryChanges;

public sealed class ReadDirectoryChangesFilesystemMonitorTests : IDisposable
{
    private readonly string _baseDirectory;
    private readonly string _rootDirectory;
    private readonly MutableTestClock _clock = new(new DateTimeOffset(2026, 8, 29, 12, 0, 0, TimeSpan.Zero));
    private readonly FakeReadDirectoryChangesReaderFactory _readerFactory = new();
    private readonly WatchId _watchId = WatchId.New();

    public ReadDirectoryChangesFilesystemMonitorTests()
    {
        _baseDirectory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        _rootDirectory = Path.Combine(_baseDirectory, "watch");
        Directory.CreateDirectory(_rootDirectory);
    }

    [Fact]
    public void MonitorAdvertisesReadDirectoryChangesMode()
    {
        ReadDirectoryChangesFilesystemMonitor monitor = CreateMonitor();

        Assert.Equal(WatchMonitoringMode.ReadDirectoryChanges, monitor.Mode);
        Assert.Equal("ReadDirectoryChangesW", monitor.Name);
        Assert.Equal(OperatingSystem.IsWindows(), monitor.CanMonitor(Target(_rootDirectory)));
        Assert.Equal(OperatingSystem.IsWindows(), monitor.CanMonitor(Target(@"\\server\share")));
    }

    [Fact]
    public async Task CycleQueuesTranslatedFileChanges()
    {
        string path = Path.Combine(_rootDirectory, "order.csv");
        File.WriteAllText(path, "new");
        _readerFactory.Reader.Enqueue(new ReadDirectoryChangesReadResult(
            Overflowed: false,
            new[]
            {
                new ReadDirectoryChangesNotification(
                    ReadDirectoryChangesAction.Added,
                    path,
                    _clock.UtcNow)
            }));

        RecordingRawFilesystemEventSink sink = new();
        int acceptedCount = await NewCycle(sink).ExecuteAsync(CancellationToken.None);

        Assert.Equal(1, acceptedCount);
        RawFilesystemChange change = Assert.Single(sink.Changes);
        Assert.Equal(FilesystemEventKind.FileCreated, change.Kind);
        Assert.Equal(path, change.Path);
        Assert.Empty(sink.ContinuityReports);
    }

    [Fact]
    public async Task CycleCombinesConsecutiveRenamePairIntoOneRawRename()
    {
        string oldPath = Path.Combine(_rootDirectory, "before.txt");
        string newPath = Path.Combine(_rootDirectory, "after.txt");
        File.WriteAllText(newPath, "renamed");
        _readerFactory.Reader.Enqueue(new ReadDirectoryChangesReadResult(
            Overflowed: false,
            new[]
            {
                new ReadDirectoryChangesNotification(
                    ReadDirectoryChangesAction.RenamedOldName,
                    oldPath,
                    _clock.UtcNow),
                new ReadDirectoryChangesNotification(
                    ReadDirectoryChangesAction.RenamedNewName,
                    newPath,
                    _clock.UtcNow)
            }));

        RecordingRawFilesystemEventSink sink = new();
        int acceptedCount = await NewCycle(sink).ExecuteAsync(CancellationToken.None);

        Assert.Equal(1, acceptedCount);
        RawFilesystemChange change = Assert.Single(sink.Changes);
        Assert.Equal(FilesystemEventKind.FileRenamed, change.Kind);
        Assert.Equal(newPath, change.Path);
        Assert.Equal(oldPath, change.PreviousPath);
    }

    [Fact]
    public async Task BufferOverflowReportsLostContinuityWithoutEvents()
    {
        _readerFactory.Reader.Enqueue(new ReadDirectoryChangesReadResult(
            Overflowed: true,
            Array.Empty<ReadDirectoryChangesNotification>()));

        RecordingRawFilesystemEventSink sink = new();
        int acceptedCount = await NewCycle(sink).ExecuteAsync(CancellationToken.None);

        Assert.Equal(0, acceptedCount);
        Assert.Empty(sink.Changes);
        MonitorContinuityReport report = Assert.Single(sink.ContinuityReports);
        Assert.Equal(MonitorContinuityStatus.Lost, report.Status);
        Assert.Contains("overflow", report.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task NativeOverflowErrorReportsLostContinuity()
    {
        _readerFactory.Reader.Exception = new ReadDirectoryChangesOverflowException(
            "ReadDirectoryChangesW was unable to record every directory change.");

        RecordingRawFilesystemEventSink sink = new();
        int acceptedCount = await NewCycle(sink).ExecuteAsync(CancellationToken.None);

        Assert.Equal(0, acceptedCount);
        MonitorContinuityReport report = Assert.Single(sink.ContinuityReports);
        Assert.Equal(MonitorContinuityStatus.Lost, report.Status);
        Assert.True(_readerFactory.Reader.Disposed);
    }

    [Fact]
    public async Task NetworkInterruptionReportsDegradedContinuity()
    {
        _readerFactory.Reader.Exception = new ReadDirectoryChangesUnavailableException(
            "The network name is no longer available.");

        RecordingRawFilesystemEventSink sink = new();
        int acceptedCount = await NewCycle(sink).ExecuteAsync(CancellationToken.None);

        Assert.Equal(0, acceptedCount);
        MonitorContinuityReport report = Assert.Single(sink.ContinuityReports);
        Assert.Equal(MonitorContinuityStatus.Degraded, report.Status);
        Assert.Contains("network", report.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.True(_readerFactory.Reader.Disposed);
    }

    [Fact]
    public async Task WindowsReadDirectoryChangesReaderSmokeTestIsManuallyGated()
    {
        if (!OperatingSystem.IsWindows() ||
            Environment.GetEnvironmentVariable("LABRYDOR_RUN_RDCW_INTEGRATION") != "1")
        {
            return;
        }

        string path = Path.Combine(_rootDirectory, "native.txt");
        await using WindowsReadDirectoryChangesReader reader = new(_rootDirectory);

        ValueTask<ReadDirectoryChangesReadResult> readTask = reader.ReadAsync(
            new ReadDirectoryChangesReadRequest(
                IncludeSubdirectories: true,
                ReadDirectoryChangesNotifyFilter.FileName | ReadDirectoryChangesNotifyFilter.LastWrite,
                BufferSize: 64 * 1024),
            CancellationToken.None);

        await Task.Delay(TimeSpan.FromMilliseconds(200));
        File.WriteAllText(path, "native");
        ReadDirectoryChangesReadResult result = await readTask.AsTask().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(result.Overflowed);
        Assert.Contains(result.Notifications, notification => notification.Path == path);
    }

    [Fact]
    public async Task WindowsReadDirectoryChangesReaderUncSmokeTestIsManuallyGated()
    {
        string? uncRoot = Environment.GetEnvironmentVariable("LABRYDOR_RDCW_UNC_PATH");

        if (!OperatingSystem.IsWindows() ||
            Environment.GetEnvironmentVariable("LABRYDOR_RUN_RDCW_UNC_INTEGRATION") != "1" ||
            string.IsNullOrWhiteSpace(uncRoot))
        {
            return;
        }

        string testRoot = Path.Combine(uncRoot, "LabrydorRdcw", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testRoot);

        try
        {
            string path = Path.Combine(testRoot, "unc-native.txt");
            await using WindowsReadDirectoryChangesReader reader = new(testRoot);

            ValueTask<ReadDirectoryChangesReadResult> readTask = reader.ReadAsync(
                new ReadDirectoryChangesReadRequest(
                    IncludeSubdirectories: true,
                    ReadDirectoryChangesNotifyFilter.FileName | ReadDirectoryChangesNotifyFilter.LastWrite,
                    BufferSize: 64 * 1024),
                CancellationToken.None);

            await Task.Delay(TimeSpan.FromMilliseconds(200));
            File.WriteAllText(path, "unc");
            ReadDirectoryChangesReadResult result = await readTask.AsTask().WaitAsync(TimeSpan.FromSeconds(15));

            Assert.False(result.Overflowed);
            Assert.Contains(result.Notifications, notification => notification.Path == path);
        }
        finally
        {
            Directory.Delete(testRoot, recursive: true);
        }
    }

    [Fact]
    public async Task CycleCatchesUpFilesCreatedWhileStoppedAndRespectsBaseline()
    {
        string baselineFile = Path.Combine(_rootDirectory, "baseline.txt");
        File.WriteAllText(baselineFile, "before");

        InMemorySnapshotStore snapshotStore = new();
        RecordingRawFilesystemEventSink firstSink = new();
        _readerFactory.Reader.Enqueue(new ReadDirectoryChangesReadResult(Overflowed: false, Array.Empty<ReadDirectoryChangesNotification>()));

        ReadDirectoryChangesScanCycle firstCycle = new(
            Target(_rootDirectory),
            firstSink,
            _readerFactory,
            new ReadDirectoryChangesMonitorOptions(),
            _clock,
            snapshotStore);
        await firstCycle.ExecuteAsync(CancellationToken.None);

        // Cold start must not emit pre-existing files as creates.
        Assert.Empty(firstSink.Changes);

        // Simulate files arriving while the Agent is stopped.
        string missedFile = Path.Combine(_rootDirectory, "missed-during-downtime.txt");
        File.WriteAllText(missedFile, "arrived-while-down");

        RecordingRawFilesystemEventSink secondSink = new();
        _readerFactory.Reader.Enqueue(new ReadDirectoryChangesReadResult(Overflowed: false, Array.Empty<ReadDirectoryChangesNotification>()));

        ReadDirectoryChangesScanCycle secondCycle = new(
            Target(_rootDirectory),
            secondSink,
            _readerFactory,
            new ReadDirectoryChangesMonitorOptions(),
            _clock,
            snapshotStore);
        await secondCycle.ExecuteAsync(CancellationToken.None);

        RawFilesystemChange caughtUp = Assert.Single(secondSink.Changes);
        Assert.Equal(FilesystemEventKind.FileCreated, caughtUp.Kind);
        Assert.Equal(missedFile, caughtUp.Path);
    }

    private sealed class InMemorySnapshotStore : Labrydor.Application.Monitoring.Polling.IDirectorySnapshotStore
    {
        private Labrydor.Application.Monitoring.Polling.DirectorySnapshot? _snapshot;

        public Task SaveAsync(Labrydor.Application.Monitoring.Polling.DirectorySnapshot snapshot, CancellationToken cancellationToken)
        {
            _snapshot = snapshot;
            return Task.CompletedTask;
        }

        public Task<Labrydor.Application.Monitoring.Polling.DirectorySnapshotLoad> LoadAsync(WatchId watchId, CancellationToken cancellationToken)
            => Task.FromResult(_snapshot is null
                ? Labrydor.Application.Monitoring.Polling.DirectorySnapshotLoad.NotFound
                : Labrydor.Application.Monitoring.Polling.DirectorySnapshotLoad.Loaded(_snapshot));

        public Task ClearAsync(WatchId watchId, CancellationToken cancellationToken)
        {
            _snapshot = null;
            return Task.CompletedTask;
        }
    }

    private ReadDirectoryChangesFilesystemMonitor CreateMonitor()
        => new(_readerFactory, new ReadDirectoryChangesMonitorOptions(), _clock);

    private ReadDirectoryChangesScanCycle NewCycle(RecordingRawFilesystemEventSink sink)
        => new(
            Target(_rootDirectory),
            sink,
            _readerFactory,
            new ReadDirectoryChangesMonitorOptions(),
            _clock);

    private MonitorTarget Target(string rootPath)
        => new(
            _watchId,
            rootPath,
            WatchMonitoringMode.ReadDirectoryChanges,
            new[]
            {
                FilesystemEventKind.FileCreated,
                FilesystemEventKind.FileModified,
                FilesystemEventKind.FileDeleted,
                FilesystemEventKind.FileRenamed,
                FilesystemEventKind.DirectoryCreated,
                FilesystemEventKind.DirectoryModified,
                FilesystemEventKind.DirectoryDeleted,
                FilesystemEventKind.DirectoryRenamed
            });

    public void Dispose()
    {
        if (Directory.Exists(_baseDirectory))
        {
            Directory.Delete(_baseDirectory, recursive: true);
        }
    }
}
