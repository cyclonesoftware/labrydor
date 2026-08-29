using Labrydor.Application.Reconciliation;
using Labrydor.Infrastructure.Monitoring.Polling;

namespace Labrydor.Infrastructure.Reconciliation;

/// <summary>
/// The default <see cref="IDirectoryInventoryScanner"/>. It reuses the bounded, cancellation-aware
/// polling directory scanner, so reconciliation and polling share one tolerant enumeration path. The
/// synchronous scan is offloaded so a large tree does not block the caller's async context.
/// </summary>
public sealed class FilesystemDirectoryInventoryScanner : IDirectoryInventoryScanner
{
    public async Task<DirectoryInventoryScan> ScanAsync(
        string rootPath,
        bool recursive,
        int maxEntries,
        CancellationToken cancellationToken)
    {
        DirectoryScanResult result = await Task.Run(
            () => DirectoryScanner.Scan(rootPath, recursive, maxEntries, cancellationToken),
            cancellationToken).ConfigureAwait(false);

        return new DirectoryInventoryScan(result.RootExists, result.Bounded, result.Entries);
    }
}
