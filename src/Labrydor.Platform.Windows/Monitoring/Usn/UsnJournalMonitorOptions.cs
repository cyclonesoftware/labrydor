namespace Labrydor.Platform.Windows.Monitoring.Usn;

public sealed class UsnJournalMonitorOptions
{
    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(2);

    public int BufferSize { get; init; } = 1024 * 1024;

    public uint ReasonMask { get; init; } =
        UsnJournalReason.FileCreate |
        UsnJournalReason.FileDelete |
        UsnJournalReason.RenameOldName |
        UsnJournalReason.RenameNewName |
        UsnJournalReason.DataOverwrite |
        UsnJournalReason.DataExtend |
        UsnJournalReason.DataTruncation |
        UsnJournalReason.BasicInfoChange |
        UsnJournalReason.SecurityChange |
        UsnJournalReason.Close;

    internal void Validate()
    {
        if (Interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(Interval), "USN monitor interval must be positive.");
        }

        if (BufferSize < 4096)
        {
            throw new ArgumentOutOfRangeException(nameof(BufferSize), "USN monitor buffer must be at least 4096 bytes.");
        }
    }
}
