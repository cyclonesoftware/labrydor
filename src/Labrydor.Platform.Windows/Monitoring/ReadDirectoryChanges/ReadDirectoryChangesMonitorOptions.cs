namespace Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;

public sealed class ReadDirectoryChangesMonitorOptions
{
    public bool IncludeSubdirectories { get; init; } = true;

    public int BufferSize { get; init; } = 64 * 1024;

    public uint NotifyFilter { get; init; } =
        ReadDirectoryChangesNotifyFilter.FileName |
        ReadDirectoryChangesNotifyFilter.DirectoryName |
        ReadDirectoryChangesNotifyFilter.Attributes |
        ReadDirectoryChangesNotifyFilter.Size |
        ReadDirectoryChangesNotifyFilter.LastWrite |
        ReadDirectoryChangesNotifyFilter.Creation |
        ReadDirectoryChangesNotifyFilter.Security;

    internal void Validate()
    {
        if (BufferSize < 4096)
        {
            throw new ArgumentOutOfRangeException(nameof(BufferSize), "ReadDirectoryChangesW buffer must be at least 4096 bytes.");
        }

        if (BufferSize > 64 * 1024)
        {
            throw new ArgumentOutOfRangeException(nameof(BufferSize), "ReadDirectoryChangesW buffer must not exceed 64 KB so UNC watches stay valid.");
        }
    }
}
