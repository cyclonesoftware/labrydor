using Labrydor.Infrastructure.Workflows.Actions;
using System.IO.Compression;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;
using Labrydor.Infrastructure.Tests.Workflows.Actions.Network;
using Labrydor.Infrastructure.Workflows.Actions.Network;

namespace Labrydor.Infrastructure.Tests.Workflows.Actions;

public sealed class ActionPathBoundaryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
    private readonly List<string> _junctions = new();

    public ActionPathBoundaryTests() => Directory.CreateDirectory(_root);

    [Fact]
    public void HandleRelativeReadCreateAndRenameRoundTrip()
    {
        using ActionFileSystem files = new();
        string child = Path.Combine(_root, "new", "nested");
        files.CreateDirectory(child);
        string first = Path.Combine(child, "first.txt");
        using (StreamWriter writer = new(files.CreateNew(first))) { writer.Write("hello"); }
        string second = Path.Combine(child, "second.txt");
        files.MoveFile(first, second, overwrite: false);
        using StreamReader input = new(files.OpenRead(second));
        Assert.Equal("hello", input.ReadToEnd());
    }

    [Fact]
    public void PinnedAncestorCannotBeReplacedBetweenValidationAndRead()
    {
        string parent = Path.Combine(_root, "original");
        Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(parent, "data.txt"), "inside");
        using ActionFileSystem files = new();
        Assert.True(files.DirectoryExists(parent));
        Assert.Throws<IOException>(() => Directory.Move(parent, parent + "-moved"));
        using StreamReader input = new(files.OpenRead(Path.Combine(parent, "data.txt")));
        Assert.Equal("inside", input.ReadToEnd());
    }

    [Fact]
    public async Task ExistingHardlinkedStagingFileIsNeverTruncated()
    {
        string watch = Path.Combine(_root, "watch");
        string dest = Path.Combine(_root, "dest");
        Directory.CreateDirectory(watch);
        Directory.CreateDirectory(dest);
        string source = Path.Combine(watch, "data.txt");
        string outside = Path.Combine(_root, "outside.txt");
        File.WriteAllText(source, "inside");
        File.WriteAllText(outside, "outside");
        WindowsJunction.HardLink(Path.Combine(dest, "data.txt.labrydor-test-token.tmp"), outside);
        var result = await new CopyFileActionExecutor().ExecuteAsync(NetworkActionTestSupport.Context(
            WorkflowActionKind.CopyFile, watch, source, ("destinationDirectory", dest)), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal("outside", File.ReadAllText(outside));
        Assert.Equal("inside", File.ReadAllText(Path.Combine(dest, "data.txt")));
    }

    [Fact]
    public void LeafReparseCannotBeFollowedByNewFileCreation()
    {
        string outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(outside);
        string link = Path.Combine(_root, "new.txt");
        WindowsJunction.Create(link, outside);
        _junctions.Add(link);
        using ActionFileSystem files = new();
        Assert.ThrowsAny<IOException>(() => files.CreateNew(link));
        Assert.Empty(Directory.EnumerateFileSystemEntries(outside));
    }

    [Fact]
    public void AlternateStreamsAndDevicePathsAreRejected()
    {
        using ActionFileSystem files = new();
        Assert.Throws<UnsafeFilesystemPathException>(() => files.CreateNew(Path.Combine(_root, "data:stream")));
        Assert.Throws<UnsafeFilesystemPathException>(() => files.CreateNew(@"\\.\NUL"));
    }

    [Fact]
    public void InPlaceReparseConversionCannotRedirectHandleRelativeCreation()
    {
        string parent = Path.Combine(_root, "original");
        string outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(parent);
        Directory.CreateDirectory(outside);
        using (ActionFileSystem files = new())
        {
            Assert.True(files.DirectoryExists(parent));
            // Conversion of the same directory object is different from rename/replacement. The
            // existing parent handle must not be re-resolved through this newly attached junction.
            WindowsJunction.Create(parent, outside);
            _junctions.Add(parent);
            try
            {
                using StreamWriter writer = new(files.CreateNew(Path.Combine(parent, "data.txt")));
                writer.Write("inside-original-directory-object");
            }
            catch (IOException) { } // Refusal is also safe; following the target is not.
            Assert.False(File.Exists(Path.Combine(outside, "data.txt")));
        }
    }

    [Theory]
    [InlineData(WorkflowActionKind.CopyFile)]
    [InlineData(WorkflowActionKind.MoveFile)]
    [InlineData(WorkflowActionKind.RenameFile)]
    [InlineData(WorkflowActionKind.DeleteFile)]
    public async Task SourceAncestorJunctionIsRejected(WorkflowActionKind kind)
    {
        string watch = Path.Combine(_root, "watch");
        string outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(watch);
        Directory.CreateDirectory(Path.Combine(outside, "nested"));
        string protectedFile = Path.Combine(outside, "nested", "data.txt");
        File.WriteAllText(protectedFile, "outside");
        string link = Path.Combine(watch, "link");
        WindowsJunction.Create(link, outside);
        _junctions.Add(link);
        IWorkflowActionExecutor executor = kind switch
        {
            WorkflowActionKind.CopyFile => new CopyFileActionExecutor(),
            WorkflowActionKind.MoveFile => new MoveFileActionExecutor(),
            WorkflowActionKind.RenameFile => new RenameFileActionExecutor(),
            _ => new DeleteFileActionExecutor()
        };
        WorkflowActionResult result = await executor.ExecuteAsync(NetworkActionTestSupport.Context(kind, watch,
            Path.Combine(link, "nested", "data.txt"), ("destinationDirectory", Path.Combine(_root, "dest")),
            ("newName", "renamed.txt")), CancellationToken.None);
        Assert.False(result.IsSuccess, result.Message);
        Assert.Equal("outside", File.ReadAllText(protectedFile));
        Assert.False(File.Exists(Path.Combine(_root, "dest", "data.txt")));
    }

    [Theory]
    [InlineData(WorkflowActionKind.CopyFile)]
    [InlineData(WorkflowActionKind.MoveFile)]
    [InlineData(WorkflowActionKind.CreateDirectory)]
    public async Task LinkedDestinationWithMissingDescendantsCannotWriteOutside(WorkflowActionKind kind)
    {
        string watch = Path.Combine(_root, "watch");
        string outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(watch);
        Directory.CreateDirectory(outside);
        string source = Path.Combine(watch, "data.txt");
        File.WriteAllText(source, "inside");
        string link = Path.Combine(watch, "link");
        WindowsJunction.Create(link, outside);
        _junctions.Add(link);
        string destination = Path.Combine(link, "missing", "deep");
        IWorkflowActionExecutor executor = kind switch
        {
            WorkflowActionKind.CopyFile => new CopyFileActionExecutor(),
            WorkflowActionKind.MoveFile => new MoveFileActionExecutor(),
            _ => new CreateDirectoryActionExecutor()
        };
        var context = NetworkActionTestSupport.Context(kind, watch, source,
            ("destinationDirectory", destination), ("path", destination));
        Assert.False((await executor.ExecuteAsync(context, CancellationToken.None)).IsSuccess);
        Assert.Empty(Directory.EnumerateFileSystemEntries(outside));
        Assert.True(File.Exists(source));
    }

    [Fact]
    public async Task ZipRejectsLinkedDescendantAndDoesNotPublishArchive()
    {
        string watch = Path.Combine(_root, "watch");
        string outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(watch);
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "secret.txt"), "outside");
        string link = Path.Combine(watch, "link");
        WindowsJunction.Create(link, outside);
        _junctions.Add(link);
        string dest = Path.Combine(_root, "dest");
        var result = await new ZipActionExecutor().ExecuteAsync(NetworkActionTestSupport.Context(
            WorkflowActionKind.Zip, watch, Path.Combine(watch, "trigger"),
            ("destinationDirectory", dest), ("archiveName", "archive.zip")), CancellationToken.None);
        Assert.False(result.IsSuccess);
        Assert.False(File.Exists(Path.Combine(dest, "archive.zip")));
    }

    [Fact]
    public async Task ExtractRejectsLinkedEntryAncestorAndCompletionMarker()
    {
        string outside = Path.Combine(_root, "outside");
        string dest = Path.Combine(_root, "dest");
        Directory.CreateDirectory(outside);
        Directory.CreateDirectory(dest);
        string link = Path.Combine(dest, "link");
        WindowsJunction.Create(link, outside);
        _junctions.Add(link);
        string archive = Path.Combine(_root, "input.zip");
        using (ZipArchive zip = ZipFile.Open(archive, ZipArchiveMode.Create))
        using (StreamWriter writer = new(zip.CreateEntry("link/nested/data.txt").Open())) { writer.Write("bad"); }
        var result = await new ExtractZipActionExecutor().ExecuteAsync(NetworkActionTestSupport.Context(
            WorkflowActionKind.ExtractZip, _root, archive, ("destinationDirectory", dest)), CancellationToken.None);
        Assert.False(result.IsSuccess);
        Assert.Empty(Directory.EnumerateFileSystemEntries(outside));
        Assert.False(File.Exists(Path.Combine(dest, ".labrydor-test-token.complete")));
    }

    [Theory]
    [InlineData("upload")]
    [InlineData("download")]
    public async Task SftpRejectsLinkedLocalPathsBeforeTransport(string direction)
    {
        string watch = Path.Combine(_root, "watch");
        string outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(watch);
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "data.txt"), "outside");
        string link = Path.Combine(watch, "link");
        WindowsJunction.Create(link, outside);
        _junctions.Add(link);
        NeverCalledTransport transport = new();
        var result = await new SftpTransferActionExecutor(new InMemorySecretStore(), transport).ExecuteAsync(
            NetworkActionTestSupport.Context(WorkflowActionKind.SftpTransfer, watch, "unused",
                ("sftpHost", "unused"), ("sftpUsername", "user"), ("direction", direction),
                ("remotePath", "/data.txt"), ("localPath", Path.Combine(link, "data.txt"))), CancellationToken.None);
        Assert.False(result.IsSuccess);
        Assert.False(transport.Called);
        Assert.Equal("outside", File.ReadAllText(Path.Combine(outside, "data.txt")));
    }

    private sealed class NeverCalledTransport : ISftpTransferClient
    {
        public bool Called { get; private set; }
        public Task TransferAsync(SftpRequest request, CancellationToken cancellationToken)
        {
            Called = true;
            throw new InvalidOperationException("Unsafe local path reached transport.");
        }
    }

    public void Dispose()
    {
        // Remove junction entries only. Never recurse through their targets during fixture cleanup.
        foreach (string link in _junctions) { Directory.Delete(link); }
        if (Directory.Exists(_root)) { Directory.Delete(_root, recursive: true); }
    }
}
