namespace Labrydor.Platform.Windows.Monitoring.Usn;

internal static class UsnJournalReason
{
    internal const uint DataOverwrite = 0x00000001;
    internal const uint DataExtend = 0x00000002;
    internal const uint DataTruncation = 0x00000004;
    internal const uint FileCreate = 0x00000100;
    internal const uint FileDelete = 0x00000200;
    internal const uint SecurityChange = 0x00000800;
    internal const uint RenameOldName = 0x00001000;
    internal const uint RenameNewName = 0x00002000;
    internal const uint BasicInfoChange = 0x00008000;
    internal const uint Close = 0x80000000;
}
