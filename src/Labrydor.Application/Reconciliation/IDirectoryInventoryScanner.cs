namespace Labrydor.Application.Reconciliation;

/// <summary>
/// Enumerates the files and directories under a watch root into a bounded inventory. The scan must
/// honor cancellation and cap memory use with <paramref name="maxEntries"/> so a very large or
/// pathological tree cannot exhaust the Agent. Keeping this behind an abstraction leaves the
/// Application layer free of direct filesystem APIs.
/// </summary>
public interface IDirectoryInventoryScanner
{
    Task<DirectoryInventoryScan> ScanAsync(
        string rootPath,
        bool recursive,
        int maxEntries,
        CancellationToken cancellationToken);
}
