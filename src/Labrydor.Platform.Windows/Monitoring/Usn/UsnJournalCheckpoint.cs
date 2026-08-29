namespace Labrydor.Platform.Windows.Monitoring.Usn;

internal sealed record UsnJournalCheckpoint(
    string VolumePath,
    ulong JournalId,
    long NextUsn,
    int FormatVersion)
{
    internal const int CurrentFormatVersion = 1;

    internal static UsnJournalCheckpoint Create(UsnJournalVolumeState volumeState, long nextUsn)
        => new(
            volumeState.VolumePath,
            volumeState.JournalId,
            nextUsn,
            CurrentFormatVersion);
}
