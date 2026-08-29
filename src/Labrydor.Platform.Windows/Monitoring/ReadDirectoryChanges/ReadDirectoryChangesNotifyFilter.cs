namespace Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;

internal static class ReadDirectoryChangesNotifyFilter
{
    internal const uint FileName = 0x00000001;
    internal const uint DirectoryName = 0x00000002;
    internal const uint Attributes = 0x00000004;
    internal const uint Size = 0x00000008;
    internal const uint LastWrite = 0x00000010;
    internal const uint Creation = 0x00000040;
    internal const uint Security = 0x00000100;
}
