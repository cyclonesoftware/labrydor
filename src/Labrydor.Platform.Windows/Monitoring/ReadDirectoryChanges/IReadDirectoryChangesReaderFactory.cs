namespace Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;

public interface IReadDirectoryChangesReaderFactory
{
    IReadDirectoryChangesReader Open(string rootPath);
}
