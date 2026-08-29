using Labrydor.Application.Reconciliation;
using Labrydor.Infrastructure.Reconciliation;

namespace Labrydor.Infrastructure.Tests.Reconciliation;

public sealed class FilesystemDirectoryInventoryScannerTests : IDisposable
{
    private readonly string _root;

    public FilesystemDirectoryInventoryScannerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public async Task ScanEnumeratesFilesAndDirectories()
    {
        await File.WriteAllTextAsync(Path.Combine(_root, "a.txt"), "hello");
        Directory.CreateDirectory(Path.Combine(_root, "sub"));
        await File.WriteAllTextAsync(Path.Combine(_root, "sub", "b.txt"), "world");

        FilesystemDirectoryInventoryScanner scanner = new();
        DirectoryInventoryScan scan = await scanner.ScanAsync(_root, recursive: true, maxEntries: 1000, CancellationToken.None);

        Assert.True(scan.RootExists);
        Assert.False(scan.Bounded);
        Assert.Contains(scan.Entries, e => e.Path.EndsWith("a.txt", StringComparison.Ordinal) && !e.IsDirectory);
        Assert.Contains(scan.Entries, e => e.Path.EndsWith("b.txt", StringComparison.Ordinal));
        Assert.Contains(scan.Entries, e => e.Path.EndsWith("sub", StringComparison.Ordinal) && e.IsDirectory);
    }

    [Fact]
    public async Task ScanReportsMissingRoot()
    {
        FilesystemDirectoryInventoryScanner scanner = new();

        DirectoryInventoryScan scan = await scanner.ScanAsync(
            Path.Combine(_root, "does-not-exist"),
            recursive: true,
            maxEntries: 1000,
            CancellationToken.None);

        Assert.False(scan.RootExists);
    }

    [Fact]
    public async Task ScanReportsBoundedWhenEntryCapReached()
    {
        for (int i = 0; i < 5; i++)
        {
            await File.WriteAllTextAsync(Path.Combine(_root, $"f{i}.txt"), "x");
        }

        FilesystemDirectoryInventoryScanner scanner = new();
        DirectoryInventoryScan scan = await scanner.ScanAsync(_root, recursive: true, maxEntries: 2, CancellationToken.None);

        Assert.True(scan.RootExists);
        Assert.True(scan.Bounded);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
