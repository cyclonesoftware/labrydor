using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;

internal static partial class ReadDirectoryChangesNativeMethods
{
    internal const uint FileListDirectory = 0x00000001;
    internal const uint FileShareRead = 0x00000001;
    internal const uint FileShareWrite = 0x00000002;
    internal const uint FileShareDelete = 0x00000004;
    internal const uint OpenExisting = 3;
    internal const uint FileFlagBackupSemantics = 0x02000000;
    internal const int ErrorInvalidFunction = 1;
    internal const int ErrorFileNotFound = 2;
    internal const int ErrorPathNotFound = 3;
    internal const int ErrorAccessDenied = 5;
    internal const int ErrorInvalidHandle = 6;
    internal const int ErrorNotEnoughMemory = 8;
    internal const int ErrorInvalidParameter = 87;
    internal const int ErrorNetNameDeleted = 64;
    internal const int ErrorBadNetPath = 53;
    internal const int ErrorNetworkUnreachable = 1231;
    internal const int ErrorNotifyEnumDir = 1022;
    internal const int ErrorOperationAborted = 995;

    internal const uint SharedReadWriteDelete = FileShareRead | FileShareWrite | FileShareDelete;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern SafeFileHandle CreateFile(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ReadDirectoryChangesW(
        SafeFileHandle hDirectory,
        byte[] lpBuffer,
        uint nBufferLength,
        [MarshalAs(UnmanagedType.Bool)] bool bWatchSubtree,
        uint dwNotifyFilter,
        out uint lpBytesReturned,
        IntPtr lpOverlapped,
        IntPtr lpCompletionRoutine);

    /// <summary>Cancels every outstanding I/O on the handle, including a synchronous call on another thread.</summary>
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CancelIoEx(SafeFileHandle hFile, IntPtr lpOverlapped);
}
