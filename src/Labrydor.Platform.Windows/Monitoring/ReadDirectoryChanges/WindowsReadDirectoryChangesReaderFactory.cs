namespace Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;

public sealed class WindowsReadDirectoryChangesReaderFactory : IReadDirectoryChangesReaderFactory
{
    public IReadDirectoryChangesReader Open(string rootPath)
        => new WindowsReadDirectoryChangesReader(rootPath);
}
