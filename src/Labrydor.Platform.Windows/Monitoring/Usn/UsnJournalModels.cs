namespace Labrydor.Platform.Windows.Monitoring.Usn;

public sealed record UsnJournalVolumeState(
    string VolumePath,
    ulong JournalId,
    long FirstUsn,
    long NextUsn,
    long LowestValidUsn);

public sealed record UsnJournalReadRequest(
    long StartUsn,
    ulong JournalId,
    uint ReasonMask,
    int BufferSize);

public sealed record UsnJournalReadResult(
    ulong JournalId,
    long NextUsn,
    IReadOnlyCollection<UsnJournalRecord> Records);

public sealed record UsnJournalRecord(
    long Usn,
    uint Reason,
    uint FileAttributes,
    string Path,
    string? PreviousPath,
    DateTimeOffset ObservedAtUtc);
