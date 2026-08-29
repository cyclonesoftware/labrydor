namespace Labrydor.Platform.Windows.Monitoring.Usn;

public interface IUsnJournalReader
{
    ValueTask<UsnJournalVolumeState> QueryVolumeAsync(
        string rootPath,
        CancellationToken cancellationToken);

    ValueTask<UsnJournalReadResult> ReadChangesAsync(
        string rootPath,
        UsnJournalReadRequest request,
        CancellationToken cancellationToken);
}
