using Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;

namespace Labrydor.Infrastructure.Tests.Monitoring.ReadDirectoryChanges;

public sealed class WindowsReadDirectoryChangesReaderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));

    public WindowsReadDirectoryChangesReaderTests()
    {
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public async Task DisposeUnblocksAPendingReadInAQuietDirectory()
    {
        // A pending synchronous ReadDirectoryChangesW call returns only on a change. Stopping a watch on a
        // quiet folder must cancel it, or service stop and watch pause/edit hang until a file changes.
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        WindowsReadDirectoryChangesReader reader = new(_root);
        Task read = reader.ReadAsync(
            new ReadDirectoryChangesReadRequest(IncludeSubdirectories: true, NotifyFilter: 0x1 | 0x2 | 0x10, BufferSize: 16384),
            CancellationToken.None).AsTask();

        await Task.Delay(300);
        Assert.False(read.IsCompleted, "The read should be waiting for a change.");

        await reader.DisposeAsync();

        Task finished = await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(5)));
        Assert.Same(read, finished);
        await Assert.ThrowsAnyAsync<Exception>(() => read);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
