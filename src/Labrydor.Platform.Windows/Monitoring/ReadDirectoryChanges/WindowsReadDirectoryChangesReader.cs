using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;

public sealed class WindowsReadDirectoryChangesReader : IReadDirectoryChangesReader
{
    private const int FileNotifyInformationHeaderSize = 12;

    private readonly SafeFileHandle _directoryHandle;
    private readonly string _rootPath;

    public WindowsReadDirectoryChangesReader(string rootPath)
    {
        _rootPath = NormalizeRootPath(rootPath);
        _directoryHandle = OpenDirectory(_rootPath);
    }

    public async ValueTask<ReadDirectoryChangesReadResult> ReadAsync(
        ReadDirectoryChangesReadRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        byte[] buffer = new byte[request.BufferSize];

        return await Task.Run(
            () => ReadCore(buffer, request, cancellationToken),
            CancellationToken.None).ConfigureAwait(false);
    }

    public ValueTask DisposeAsync()
    {
        // A synchronous ReadDirectoryChangesW call holds a reference on the handle, so closing it does not
        // interrupt the call; it would block until the next change in the folder. Cancel it first. A false
        // return (ERROR_NOT_FOUND) only means nothing was pending.
        if (!_directoryHandle.IsClosed && !_directoryHandle.IsInvalid)
        {
            _ = ReadDirectoryChangesNativeMethods.CancelIoEx(_directoryHandle, IntPtr.Zero);
        }

        _directoryHandle.Dispose();
        return ValueTask.CompletedTask;
    }

    private ReadDirectoryChangesReadResult ReadCore(
        byte[] buffer,
        ReadDirectoryChangesReadRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        bool succeeded = ReadDirectoryChangesNativeMethods.ReadDirectoryChangesW(
            _directoryHandle,
            buffer,
            (uint)buffer.Length,
            request.IncludeSubdirectories,
            request.NotifyFilter,
            out uint bytesReturned,
            IntPtr.Zero,
            IntPtr.Zero);

        if (!succeeded)
        {
            throw TranslateLastWin32Error(_rootPath);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (bytesReturned == 0)
        {
            return new ReadDirectoryChangesReadResult(
                Overflowed: true,
                Array.Empty<ReadDirectoryChangesNotification>());
        }

        return new ReadDirectoryChangesReadResult(
            Overflowed: false,
            ParseNotifications(buffer.AsSpan(0, checked((int)bytesReturned)), _rootPath));
    }

    private static SafeFileHandle OpenDirectory(string rootPath)
    {
        SafeFileHandle handle = ReadDirectoryChangesNativeMethods.CreateFile(
            rootPath,
            ReadDirectoryChangesNativeMethods.FileListDirectory,
            ReadDirectoryChangesNativeMethods.SharedReadWriteDelete,
            IntPtr.Zero,
            ReadDirectoryChangesNativeMethods.OpenExisting,
            ReadDirectoryChangesNativeMethods.FileFlagBackupSemantics,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            throw TranslateLastWin32Error(rootPath);
        }

        return handle;
    }

    private static IReadOnlyList<ReadDirectoryChangesNotification> ParseNotifications(
        ReadOnlySpan<byte> buffer,
        string rootPath)
    {
        List<ReadDirectoryChangesNotification> notifications = new();
        int offset = 0;
        DateTimeOffset observedAtUtc = DateTimeOffset.UtcNow;

        while (offset + FileNotifyInformationHeaderSize <= buffer.Length)
        {
            uint nextEntryOffset = BinaryPrimitives.ReadUInt32LittleEndian(buffer.Slice(offset, 4));
            uint actionValue = BinaryPrimitives.ReadUInt32LittleEndian(buffer.Slice(offset + 4, 4));
            uint fileNameLength = BinaryPrimitives.ReadUInt32LittleEndian(buffer.Slice(offset + 8, 4));

            if (!Enum.IsDefined(typeof(ReadDirectoryChangesAction), (int)actionValue) ||
                fileNameLength > int.MaxValue ||
                offset + FileNotifyInformationHeaderSize + fileNameLength > buffer.Length)
            {
                break;
            }

            string relativePath = Encoding.Unicode.GetString(
                buffer.Slice(offset + FileNotifyInformationHeaderSize, (int)fileNameLength));

            notifications.Add(new ReadDirectoryChangesNotification(
                (ReadDirectoryChangesAction)actionValue,
                Path.Combine(rootPath, relativePath),
                observedAtUtc));

            if (nextEntryOffset == 0)
            {
                break;
            }

            offset += checked((int)nextEntryOffset);
        }

        return notifications;
    }

    private static string NormalizeRootPath(string rootPath)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            throw new ArgumentException("ReadDirectoryChangesW root path must not be blank.", nameof(rootPath));
        }

        return Path.GetFullPath(rootPath.Trim());
    }

    private static ReadDirectoryChangesException TranslateLastWin32Error(string rootPath)
    {
        int error = Marshal.GetLastWin32Error();
        Win32Exception exception = new(error);

        return error switch
        {
            ReadDirectoryChangesNativeMethods.ErrorNotifyEnumDir => new ReadDirectoryChangesOverflowException(
                "ReadDirectoryChangesW was unable to record every directory change."),
            ReadDirectoryChangesNativeMethods.ErrorOperationAborted => new ReadDirectoryChangesUnavailableException(
                "ReadDirectoryChangesW operation was canceled.",
                exception),
            ReadDirectoryChangesNativeMethods.ErrorInvalidFunction => new ReadDirectoryChangesUnavailableException(
                $"ReadDirectoryChangesW is not supported for '{rootPath}'.",
                exception),
            ReadDirectoryChangesNativeMethods.ErrorFileNotFound or
            ReadDirectoryChangesNativeMethods.ErrorPathNotFound or
            ReadDirectoryChangesNativeMethods.ErrorAccessDenied or
            ReadDirectoryChangesNativeMethods.ErrorInvalidHandle or
            ReadDirectoryChangesNativeMethods.ErrorInvalidParameter or
            ReadDirectoryChangesNativeMethods.ErrorNetNameDeleted or
            ReadDirectoryChangesNativeMethods.ErrorBadNetPath or
            ReadDirectoryChangesNativeMethods.ErrorNetworkUnreachable or
            ReadDirectoryChangesNativeMethods.ErrorNotEnoughMemory => new ReadDirectoryChangesUnavailableException(
                $"ReadDirectoryChangesW is unavailable for '{rootPath}': {exception.Message}",
                exception),
            _ => new ReadDirectoryChangesUnavailableException(
                $"ReadDirectoryChangesW failed for '{rootPath}': {exception.Message}",
                exception)
        };
    }
}
