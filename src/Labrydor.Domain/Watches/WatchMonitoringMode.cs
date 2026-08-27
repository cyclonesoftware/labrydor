namespace Labrydor.Domain.Watches;

public enum WatchMonitoringMode
{
    Automatic = 1,
    UsnJournal = 2,
    ReadDirectoryChanges = 3,
    Polling = 4
}
