using System.IO.Compression;
using Labrydor.Application.Events;
using Labrydor.Application.Workflows;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;
using Labrydor.Infrastructure.Workflows.Actions;

namespace Labrydor.Infrastructure.Tests.Workflows.Actions;

public sealed class FilesystemActionExecutorTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 8, 29, 12, 0, 0, TimeSpan.Zero);

    private readonly string _root;
    private readonly string _watch;
    private readonly string _dest;

    public FilesystemActionExecutorTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        _watch = Path.Combine(_root, "watch");
        _dest = Path.Combine(_root, "dest");
        Directory.CreateDirectory(_watch);
        Directory.CreateDirectory(_dest);
    }

    [Fact]
    public async Task CopyFilePlacesFileInDestinationDirectory()
    {
        string source = WriteFile("a.csv", "hello");
        WorkflowActionResult result = await Execute(
            new CopyFileActionExecutor(),
            source,
            (FilesystemActionParameters.DestinationDirectory, _dest));

        Assert.Equal(WorkflowActionOutcome.Succeeded, result.Outcome);
        Assert.Equal("Copied", result.ResultCode);
        Assert.Equal("hello", await File.ReadAllTextAsync(Path.Combine(_dest, "a.csv")));
        Assert.True(File.Exists(source));
    }

    [Fact]
    public async Task CopyFileFailsWhenDestinationExistsUnderFailPolicy()
    {
        string source = WriteFile("a.csv", "hello");
        await File.WriteAllTextAsync(Path.Combine(_dest, "a.csv"), "existing");

        WorkflowActionResult result = await Execute(
            new CopyFileActionExecutor(),
            source,
            (FilesystemActionParameters.DestinationDirectory, _dest));

        Assert.Equal(WorkflowActionOutcome.PermanentFailure, result.Outcome);
        Assert.Equal("DestinationExists", result.ResultCode);
        Assert.Equal("existing", await File.ReadAllTextAsync(Path.Combine(_dest, "a.csv")));
    }

    [Fact]
    public async Task CopyFileOverwritesUnderOverwritePolicy()
    {
        string source = WriteFile("a.csv", "new");
        await File.WriteAllTextAsync(Path.Combine(_dest, "a.csv"), "existing");

        WorkflowActionResult result = await Execute(
            new CopyFileActionExecutor(),
            source,
            (FilesystemActionParameters.DestinationDirectory, _dest),
            (FilesystemActionParameters.Overwrite, "overwrite"));

        Assert.Equal(WorkflowActionOutcome.Succeeded, result.Outcome);
        Assert.Equal("new", await File.ReadAllTextAsync(Path.Combine(_dest, "a.csv")));
    }

    [Fact]
    public async Task CopyReplayTreatsMatchingDestinationAsCompleted()
    {
        string source = WriteFile("a.csv", "same-content");
        await File.WriteAllTextAsync(Path.Combine(_dest, "a.csv"), "same-content");

        WorkflowActionResult result = await ExecuteReplay(
            new CopyFileActionExecutor(),
            source,
            (FilesystemActionParameters.DestinationDirectory, _dest));

        Assert.Equal(WorkflowActionOutcome.Succeeded, result.Outcome);
        Assert.Equal("AlreadyCopied", result.ResultCode);
    }

    [Fact]
    public async Task MoveFileRemovesSource()
    {
        string source = WriteFile("a.csv", "hello");
        WorkflowActionResult result = await Execute(
            new MoveFileActionExecutor(),
            source,
            (FilesystemActionParameters.DestinationDirectory, _dest));

        Assert.Equal("Moved", result.ResultCode);
        Assert.False(File.Exists(source));
        Assert.True(File.Exists(Path.Combine(_dest, "a.csv")));
    }

    [Fact]
    public async Task MoveReplayTreatsMissingSourceAndExistingDestinationAsCompleted()
    {
        string source = Path.Combine(_watch, "a.csv");
        await File.WriteAllTextAsync(Path.Combine(_dest, "a.csv"), "moved");

        WorkflowActionResult result = await ExecuteReplay(
            new MoveFileActionExecutor(),
            source,
            (FilesystemActionParameters.DestinationDirectory, _dest));

        Assert.Equal(WorkflowActionOutcome.Succeeded, result.Outcome);
        Assert.Equal("AlreadyMoved", result.ResultCode);
    }

    [Fact]
    public async Task RenameFileRenamesInPlace()
    {
        string source = WriteFile("a.csv", "hello");
        WorkflowActionResult result = await Execute(
            new RenameFileActionExecutor(),
            source,
            (FilesystemActionParameters.NewName, "b.csv"));

        Assert.Equal("Renamed", result.ResultCode);
        Assert.False(File.Exists(source));
        Assert.True(File.Exists(Path.Combine(_watch, "b.csv")));
    }

    [Fact]
    public async Task RenameReplayTreatsMissingSourceAndExistingTargetAsCompleted()
    {
        string source = Path.Combine(_watch, "a.csv");
        await File.WriteAllTextAsync(Path.Combine(_watch, "b.csv"), "renamed");

        WorkflowActionResult result = await ExecuteReplay(
            new RenameFileActionExecutor(),
            source,
            (FilesystemActionParameters.NewName, "b.csv"));

        Assert.Equal(WorkflowActionOutcome.Succeeded, result.Outcome);
        Assert.Equal("AlreadyRenamed", result.ResultCode);
    }

    [Fact]
    public async Task RenameFileRejectsPathSeparatorsInNewName()
    {
        string source = WriteFile("a.csv", "hello");
        WorkflowActionResult result = await Execute(
            new RenameFileActionExecutor(),
            source,
            (FilesystemActionParameters.NewName, @"..\escape.csv"));

        Assert.Equal(WorkflowActionOutcome.PermanentFailure, result.Outcome);
        Assert.Equal("PathNotAllowed", result.ResultCode);
    }

    [Fact]
    public async Task DeleteFileRemovesFileAndIsIdempotent()
    {
        string source = WriteFile("a.csv", "hello");

        Assert.Equal("Deleted", (await Execute(new DeleteFileActionExecutor(), source)).ResultCode);
        Assert.False(File.Exists(source));
        Assert.Equal("Skipped", (await Execute(new DeleteFileActionExecutor(), source)).ResultCode);
    }

    [Fact]
    public async Task CopyFileExpandsEventPathTokenInSource()
    {
        // The console pre-fills source={event.path}; it must resolve to the triggering file.
        string source = WriteFile("token.csv", "hello");
        WorkflowActionResult result = await Execute(
            new CopyFileActionExecutor(),
            source,
            (FilesystemActionParameters.Source, "{event.path}"),
            (FilesystemActionParameters.DestinationDirectory, _dest));

        Assert.Equal(WorkflowActionOutcome.Succeeded, result.Outcome);
        Assert.Equal("hello", await File.ReadAllTextAsync(Path.Combine(_dest, "token.csv")));
    }

    [Fact]
    public async Task MoveFileExpandsWatchRootTokenInSource()
    {
        string source = WriteFile("rooted.csv", "hello");
        WorkflowActionResult result = await Execute(
            new MoveFileActionExecutor(),
            Path.Combine(_watch, "trigger.txt"),
            (FilesystemActionParameters.Source, @"{watch.root}\rooted.csv"),
            (FilesystemActionParameters.DestinationDirectory, _dest));

        Assert.Equal(WorkflowActionOutcome.Succeeded, result.Outcome);
        Assert.False(File.Exists(source));
        Assert.True(File.Exists(Path.Combine(_dest, "rooted.csv")));
    }

    [Fact]
    public async Task DeleteFileHonorsConfiguredPathInsteadOfTrigger()
    {
        string trigger = WriteFile("trigger.csv", "keep");
        string target = WriteFile("target.csv", "remove");

        WorkflowActionResult result = await Execute(
            new DeleteFileActionExecutor(),
            trigger,
            (FilesystemActionParameters.Path, target));

        Assert.Equal("Deleted", result.ResultCode);
        Assert.True(File.Exists(trigger));
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task DeleteFileExpandsEventPathTokenInPath()
    {
        string trigger = WriteFile("trigger.csv", "remove");

        WorkflowActionResult result = await Execute(
            new DeleteFileActionExecutor(),
            trigger,
            (FilesystemActionParameters.Path, "{event.path}"));

        Assert.Equal("Deleted", result.ResultCode);
        Assert.False(File.Exists(trigger));
    }

    [Fact]
    public async Task ExpandedTokenStillCannotEscapeWatchRoot()
    {
        string outside = Path.Combine(_root, "outside.txt");
        await File.WriteAllTextAsync(outside, "secret");

        WorkflowActionResult result = await Execute(
            new CopyFileActionExecutor(),
            Path.Combine(_watch, "trigger.txt"),
            (FilesystemActionParameters.Source, @"{watch.root}\..\outside.txt"),
            (FilesystemActionParameters.DestinationDirectory, _dest));

        Assert.Equal(WorkflowActionOutcome.PermanentFailure, result.Outcome);
        Assert.Equal("PathNotAllowed", result.ResultCode);
    }

    [Fact]
    public async Task CreateDirectoryRejectsPathEscapingRoot()
    {
        WorkflowActionResult result = await Execute(
            new CreateDirectoryActionExecutor(),
            Path.Combine(_watch, "trigger.txt"),
            (FilesystemActionParameters.Path, @"..\..\evil"));

        Assert.Equal(WorkflowActionOutcome.PermanentFailure, result.Outcome);
        Assert.Equal("PathNotAllowed", result.ResultCode);
        Assert.False(Directory.Exists(Path.Combine(_root, "..", "evil")));
    }

    [Fact]
    public async Task CopyFileRejectsSourceEscapingWatchRoot()
    {
        string outside = Path.Combine(_root, "outside.txt");
        await File.WriteAllTextAsync(outside, "secret");

        WorkflowActionResult result = await Execute(
            new CopyFileActionExecutor(),
            Path.Combine(_watch, "trigger.txt"),
            (FilesystemActionParameters.Source, @"..\outside.txt"),
            (FilesystemActionParameters.DestinationDirectory, _dest));

        Assert.Equal(WorkflowActionOutcome.PermanentFailure, result.Outcome);
        Assert.Equal("PathNotAllowed", result.ResultCode);
    }

    [Fact]
    public async Task ZipAndExtractRoundTripsContent()
    {
        Directory.CreateDirectory(Path.Combine(_watch, "payload"));
        await File.WriteAllTextAsync(Path.Combine(_watch, "payload", "one.txt"), "1");
        await File.WriteAllTextAsync(Path.Combine(_watch, "payload", "two.txt"), "2");

        string archiveDirectory = Path.Combine(_watch, "archives");
        WorkflowActionResult zip = await Execute(
            new ZipActionExecutor(),
            Path.Combine(_watch, "trigger.txt"),
            (FilesystemActionParameters.SourceDirectory, "payload"),
            (FilesystemActionParameters.DestinationDirectory, archiveDirectory),
            (FilesystemActionParameters.ArchiveName, "payload.zip"));

        Assert.Equal("Archived", zip.ResultCode);
        string archivePath = Path.Combine(archiveDirectory, "payload.zip");
        Assert.True(File.Exists(archivePath));

        string extractTo = Path.Combine(_root, "extracted");
        WorkflowActionResult extract = await Execute(
            new ExtractZipActionExecutor(),
            archivePath,
            (FilesystemActionParameters.DestinationDirectory, extractTo));

        Assert.Equal("Extracted", extract.ResultCode);
        Assert.Equal("1", await File.ReadAllTextAsync(Path.Combine(extractTo, "one.txt")));
        Assert.Equal("2", await File.ReadAllTextAsync(Path.Combine(extractTo, "two.txt")));
    }

    [Fact]
    public async Task ExtractZipPreventsZipSlip()
    {
        // Craft a malicious archive whose entry escapes the destination via "..".
        string archivePath = Path.Combine(_watch, "evil.zip");
        using (FileStream stream = File.Create(archivePath))
        using (ZipArchive archive = new(stream, ZipArchiveMode.Create))
        {
            ZipArchiveEntry entry = archive.CreateEntry("../escaped.txt");
            await using StreamWriter writer = new(entry.Open());
            await writer.WriteAsync("pwned");
        }

        string extractTo = Path.Combine(_root, "extract-target");
        WorkflowActionResult result = await Execute(
            new ExtractZipActionExecutor(),
            archivePath,
            (FilesystemActionParameters.DestinationDirectory, extractTo));

        Assert.Equal(WorkflowActionOutcome.PermanentFailure, result.Outcome);
        Assert.Equal("PathNotAllowed", result.ResultCode);
        Assert.False(File.Exists(Path.Combine(_root, "escaped.txt")));
    }

    private string WriteFile(string name, string content)
    {
        string path = Path.Combine(_watch, name);
        File.WriteAllText(path, content);
        return path;
    }

    private Task<WorkflowActionResult> Execute(
        IWorkflowActionExecutor executor,
        string triggerPath,
        params (string Key, string Value)[] parameters)
        => ExecuteCore(executor, triggerPath, isCrashReplay: false, parameters);

    private Task<WorkflowActionResult> ExecuteReplay(
        IWorkflowActionExecutor executor,
        string triggerPath,
        params (string Key, string Value)[] parameters)
        => ExecuteCore(executor, triggerPath, isCrashReplay: true, parameters);

    private Task<WorkflowActionResult> ExecuteCore(
        IWorkflowActionExecutor executor,
        string triggerPath,
        bool isCrashReplay,
        params (string Key, string Value)[] parameters)
    {
        Dictionary<string, string> map = parameters.ToDictionary(p => p.Key, p => p.Value);
        WorkflowActionDefinition action = new(WorkflowActionId.New(), 1, "action", executor.Kind, map);

        LogicalFilesystemEvent trigger = new(
            LogicalFilesystemEventId.New(),
            null,
            WatchId.New(),
            FilesystemEventKind.FileCreated,
            triggerPath,
            null,
            Now,
            Now,
            LogicalFilesystemEventStatus.Ready,
            "key");

        WorkflowActionContext context = new(
            WorkflowExecutionId.New(),
            WorkflowId.New(),
            trigger.WatchId,
            _watch,
            action,
            trigger,
            Attempt: 1,
            AttemptToken: "test-token",
            IsCrashReplay: isCrashReplay);

        return executor.ExecuteAsync(context, CancellationToken.None);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
