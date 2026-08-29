using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Labrydor.Platform.Windows.Monitoring.Usn;

public sealed class WindowsUsnJournalReader : IUsnJournalReader
{
    private const int UsnSize = sizeof(long);
    private const int UsnJournalDataV0Size = 56;
    private const int ReadUsnJournalDataV0Size = 40;

    public ValueTask<UsnJournalVolumeState> QueryVolumeAsync(
        string rootPath,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using SafeFileHandle volumeHandle = OpenVolume(rootPath);
        byte[] output = new byte[UsnJournalDataV0Size];

        if (!WindowsNativeMethods.DeviceIoControl(
            volumeHandle,
            WindowsNativeMethods.FsctlQueryUsnJournal,
            null,
            0,
            output,
            output.Length,
            out int bytesReturned,
            IntPtr.Zero))
        {
            throw TranslateLastWin32Error(rootPath);
        }

        if (bytesReturned < UsnJournalDataV0Size)
        {
            throw new UsnJournalUnavailableException("USN journal query returned an incomplete response.");
        }

        return ValueTask.FromResult(new UsnJournalVolumeState(
            NormalizeVolumeRoot(rootPath),
            BinaryPrimitives.ReadUInt64LittleEndian(output.AsSpan(0, 8)),
            BinaryPrimitives.ReadInt64LittleEndian(output.AsSpan(8, 8)),
            BinaryPrimitives.ReadInt64LittleEndian(output.AsSpan(16, 8)),
            BinaryPrimitives.ReadInt64LittleEndian(output.AsSpan(24, 8))));
    }

    public ValueTask<UsnJournalReadResult> ReadChangesAsync(
        string rootPath,
        UsnJournalReadRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using SafeFileHandle volumeHandle = OpenVolume(rootPath);
        byte[] input = CreateReadInput(request);
        byte[] output = new byte[request.BufferSize];

        if (!WindowsNativeMethods.DeviceIoControl(
            volumeHandle,
            WindowsNativeMethods.FsctlReadUsnJournal,
            input,
            input.Length,
            output,
            output.Length,
            out int bytesReturned,
            IntPtr.Zero))
        {
            throw TranslateLastWin32Error(rootPath);
        }

        if (bytesReturned < UsnSize)
        {
            return ValueTask.FromResult(new UsnJournalReadResult(
                request.JournalId,
                request.StartUsn,
                Array.Empty<UsnJournalRecord>()));
        }

        long nextUsn = BinaryPrimitives.ReadInt64LittleEndian(output.AsSpan(0, UsnSize));
        List<UsnJournalRecord> records = new();
        string watchRoot = NormalizeWatchRoot(rootPath);
        int offset = UsnSize;

        while (offset + sizeof(int) <= bytesReturned)
        {
            uint recordLength = BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(offset, sizeof(uint)));

            if (recordLength == 0 || offset + recordLength > bytesReturned)
            {
                break;
            }

            UsnJournalRecord? record = TryParseRecord(output.AsSpan(offset, (int)recordLength), volumeHandle, watchRoot);

            if (record is not null)
            {
                records.Add(record);
            }

            offset += (int)recordLength;
        }

        return ValueTask.FromResult(new UsnJournalReadResult(request.JournalId, nextUsn, records));
    }

    private static SafeFileHandle OpenVolume(string rootPath)
    {
        string root = NormalizeVolumeRoot(rootPath);

        if (root.Length < 2 || root[1] != ':')
        {
            throw new UsnJournalUnavailableException($"USN monitoring requires a drive-letter volume root. Path: '{rootPath}'.");
        }

        string volumePath = @"\\.\" + root[..2];

        SafeFileHandle handle = WindowsNativeMethods.CreateFile(
            volumePath,
            WindowsNativeMethods.GenericRead,
            WindowsNativeMethods.SharedReadWriteDelete,
            IntPtr.Zero,
            WindowsNativeMethods.OpenExisting,
            WindowsNativeMethods.FileFlagBackupSemantics,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            throw TranslateLastWin32Error(rootPath);
        }

        return handle;
    }

    private static string NormalizeVolumeRoot(string path)
    {
        string fullPath = Path.GetFullPath(path);
        string? root = Path.GetPathRoot(fullPath);

        if (string.IsNullOrWhiteSpace(root))
        {
            throw new UsnJournalUnavailableException($"USN monitoring requires a local volume root. Path: '{path}'.");
        }

        return root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
    }

    private static string NormalizeWatchRoot(string path)
    {
        string fullPath = Path.GetFullPath(path);
        return fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
    }

    private static byte[] CreateReadInput(UsnJournalReadRequest request)
    {
        byte[] input = new byte[ReadUsnJournalDataV0Size];
        BinaryPrimitives.WriteInt64LittleEndian(input.AsSpan(0, 8), request.StartUsn);
        BinaryPrimitives.WriteUInt32LittleEndian(input.AsSpan(8, 4), request.ReasonMask);
        BinaryPrimitives.WriteUInt32LittleEndian(input.AsSpan(12, 4), 0);
        BinaryPrimitives.WriteUInt64LittleEndian(input.AsSpan(16, 8), 0);
        BinaryPrimitives.WriteUInt64LittleEndian(input.AsSpan(24, 8), 0);
        BinaryPrimitives.WriteUInt64LittleEndian(input.AsSpan(32, 8), request.JournalId);
        return input;
    }

    private static UsnJournalRecord? TryParseRecord(
        ReadOnlySpan<byte> record,
        SafeFileHandle volumeHandle,
        string rootPath)
    {
        ushort majorVersion = BinaryPrimitives.ReadUInt16LittleEndian(record.Slice(4, 2));

        return majorVersion switch
        {
            2 => TryParseRecordV2(record, volumeHandle, rootPath),
            3 => TryParseRecordV3(record, rootPath),
            _ => null
        };
    }

    private static UsnJournalRecord? TryParseRecordV2(
        ReadOnlySpan<byte> record,
        SafeFileHandle volumeHandle,
        string rootPath)
    {
        long fileReferenceNumber = BinaryPrimitives.ReadInt64LittleEndian(record.Slice(8, 8));
        long usn = BinaryPrimitives.ReadInt64LittleEndian(record.Slice(24, 8));
        long fileTime = BinaryPrimitives.ReadInt64LittleEndian(record.Slice(32, 8));
        uint reason = BinaryPrimitives.ReadUInt32LittleEndian(record.Slice(40, 4));
        uint fileAttributes = BinaryPrimitives.ReadUInt32LittleEndian(record.Slice(52, 4));
        ushort fileNameLength = BinaryPrimitives.ReadUInt16LittleEndian(record.Slice(56, 2));
        ushort fileNameOffset = BinaryPrimitives.ReadUInt16LittleEndian(record.Slice(58, 2));

        string? path = TryResolvePathByFileId(volumeHandle, fileReferenceNumber);

        if (!IsUnderRoot(path, rootPath))
        {
            return null;
        }

        string fileName = Encoding.Unicode.GetString(record.Slice(fileNameOffset, fileNameLength));

        return new UsnJournalRecord(
            usn,
            reason,
            fileAttributes,
            path ?? Path.Combine(rootPath, fileName),
            PreviousPath: null,
            DateTimeOffset.FromFileTime(fileTime));
    }

    private static UsnJournalRecord? TryParseRecordV3(
        ReadOnlySpan<byte> record,
        string rootPath)
    {
        long usn = BinaryPrimitives.ReadInt64LittleEndian(record.Slice(40, 8));
        long fileTime = BinaryPrimitives.ReadInt64LittleEndian(record.Slice(48, 8));
        uint reason = BinaryPrimitives.ReadUInt32LittleEndian(record.Slice(56, 4));
        uint fileAttributes = BinaryPrimitives.ReadUInt32LittleEndian(record.Slice(68, 4));
        ushort fileNameLength = BinaryPrimitives.ReadUInt16LittleEndian(record.Slice(72, 2));
        ushort fileNameOffset = BinaryPrimitives.ReadUInt16LittleEndian(record.Slice(74, 2));
        string fileName = Encoding.Unicode.GetString(record.Slice(fileNameOffset, fileNameLength));

        return new UsnJournalRecord(
            usn,
            reason,
            fileAttributes,
            Path.Combine(rootPath, fileName),
            PreviousPath: null,
            DateTimeOffset.FromFileTime(fileTime));
    }

    private static string? TryResolvePathByFileId(
        SafeFileHandle volumeHandle,
        long fileReferenceNumber)
    {
        WindowsNativeMethods.FileIdDescriptor descriptor = new()
        {
            DwSize = Marshal.SizeOf<WindowsNativeMethods.FileIdDescriptor>(),
            Type = WindowsNativeMethods.FileIdType.FileId,
            FileId = fileReferenceNumber
        };

        using SafeFileHandle fileHandle = WindowsNativeMethods.OpenFileById(
            volumeHandle,
            ref descriptor,
            0,
            WindowsNativeMethods.SharedReadWriteDelete,
            IntPtr.Zero,
            WindowsNativeMethods.FileFlagBackupSemantics);

        if (fileHandle.IsInvalid)
        {
            return null;
        }

        StringBuilder builder = new(1024);
        uint length = WindowsNativeMethods.GetFinalPathNameByHandle(
            fileHandle,
            builder,
            (uint)builder.Capacity,
            WindowsNativeMethods.VolumeNameDos);

        if (length == 0)
        {
            return null;
        }

        if (length > builder.Capacity)
        {
            builder.EnsureCapacity((int)length + 1);
            length = WindowsNativeMethods.GetFinalPathNameByHandle(
                fileHandle,
                builder,
                (uint)builder.Capacity,
                WindowsNativeMethods.VolumeNameDos);
        }

        return NormalizeFinalPath(builder.ToString());
    }

    private static string NormalizeFinalPath(string path)
    {
        const string extendedDosPrefix = @"\\?\";

        return path.StartsWith(extendedDosPrefix, StringComparison.Ordinal)
            ? path[extendedDosPrefix.Length..]
            : path;
    }

    private static bool IsUnderRoot(string? path, string rootPath)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        string normalizedPath = Path.GetFullPath(path);
        string normalizedRoot = Path.GetFullPath(rootPath);

        return normalizedPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
    }

    private static UsnJournalException TranslateLastWin32Error(string rootPath)
    {
        int error = Marshal.GetLastWin32Error();
        Win32Exception exception = new(error);

        return error switch
        {
            WindowsNativeMethods.ErrorJournalEntryDeleted => new UsnJournalContinuityException(
                "USN journal checkpoint is older than retained journal history."),
            WindowsNativeMethods.ErrorJournalDeleteInProgress => new UsnJournalContinuityException(
                "USN journal is being deleted."),
            WindowsNativeMethods.ErrorJournalNotActive => new UsnJournalUnavailableException(
                $"USN journal is not active for '{rootPath}'.",
                exception),
            _ => new UsnJournalUnavailableException(
                $"USN journal operation failed for '{rootPath}': {exception.Message}",
                exception)
        };
    }
}
