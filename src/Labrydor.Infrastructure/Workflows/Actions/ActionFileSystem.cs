using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Labrydor.Infrastructure.Workflows.Actions;

/// <summary>
/// Windows action I/O anchored to open directory handles. Each component is opened without following
/// reparse points; handles deny directory rename/deletion until the operation finishes. Child opens
/// and rename destinations are relative to those handles, never re-resolved through an ancestor path.
/// </summary>
internal sealed class ActionFileSystem : IDisposable
{
    private const uint ReadAttributes = 0x80;
    private const uint Synchronize = 0x100000;
    private const uint Delete = 0x10000;
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private readonly Dictionary<string, SafeFileHandle> _directories = new(StringComparer.OrdinalIgnoreCase);

    public ActionFileSystem()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Confined filesystem actions require the Windows handle provider.");
        }
    }

    public void CreateDirectory(string path) => _ = DirectoryHandle(path, create: true);

    public bool DirectoryExists(string path)
    {
        try { _ = DirectoryHandle(path, create: false); return true; }
        catch (FileNotFoundException) { return false; }
        catch (IOException exception) when (exception.InnerException is Win32Exception { NativeErrorCode: 267 }) { return false; }
    }

    public bool FileExists(string path)
    {
        try
        {
            using SafeFileHandle handle = OpenFile(path, ReadAttributes, disposition: 1);
            return true;
        }
        catch (FileNotFoundException) { return false; }
    }

    public FileStream OpenRead(string path)
        => new(OpenFile(path, GenericRead, disposition: 1, share: FileShare.Read), FileAccess.Read, 65536, false);

    // FILE_CREATE is exclusive: a pre-existing symlink, hardlink, or stale staging file is never
    // truncated. Callers explicitly remove stale entries or choose an unpredictable staging name.
    public FileStream CreateNew(string path)
        => new(OpenFile(path, GenericWrite, disposition: 2, share: FileShare.None), FileAccess.Write, 65536, false);

    public void DeleteFile(string path)
    {
        SafeFileHandle handle;
        try { handle = OpenFile(path, Delete, disposition: 1); }
        catch (FileNotFoundException) { return; }
        using (handle)
        {
            byte[] disposition = [1];
            if (!SetFileInformationByHandle(handle, 4, disposition, (uint)disposition.Length))
            {
                throw Error(Marshal.GetLastWin32Error());
            }
        }
    }

    public void MoveFile(string source, string destination, bool overwrite)
    {
        using SafeFileHandle sourceHandle = OpenFile(source, Delete, disposition: 1);
        SafeFileHandle parent = DirectoryHandle(Path.GetDirectoryName(Path.GetFullPath(destination))!, false);
        byte[] name = Encoding.Unicode.GetBytes(Path.GetFileName(destination));
        int rootOffset = IntPtr.Size == 8 ? 8 : 4;
        int lengthOffset = rootOffset + IntPtr.Size;
        byte[] info = new byte[lengthOffset + 4 + name.Length];
        BitConverter.GetBytes(overwrite ? 1u : 0u).CopyTo(info, 0);
        if (IntPtr.Size == 8) { BitConverter.GetBytes(parent.DangerousGetHandle().ToInt64()).CopyTo(info, rootOffset); }
        else { BitConverter.GetBytes(parent.DangerousGetHandle().ToInt32()).CopyTo(info, rootOffset); }
        BitConverter.GetBytes((uint)name.Length).CopyTo(info, lengthOffset);
        name.CopyTo(info, lengthOffset + 4);
        int status = NtSetInformationFile(sourceHandle, out _, info, (uint)info.Length, 10);
        if (status < 0)
        {
            throw Error((int)RtlNtStatusToDosError(status));
        }
        GC.KeepAlive(parent);
    }

    public void CopyFile(string source, string destination)
    {
        using FileStream input = OpenRead(source);
        using FileStream output = CreateNew(destination);
        input.CopyTo(output);
        output.Flush(flushToDisk: true);
    }

    public void WriteAllText(string path, string text)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (FileStream stream = CreateNew(temporary))
            using (StreamWriter writer = new(stream, new UTF8Encoding(false)))
            {
                writer.Write(text);
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }
            MoveFile(temporary, path, overwrite: true);
        }
        finally { DeleteFile(temporary); }
    }

    public IReadOnlyList<string> EnumerateNames(string path)
    {
        SafeFileHandle directory = DirectoryHandle(path, false);
        IntPtr buffer = Marshal.AllocHGlobal(65536);
        try
        {
            List<string> names = new();
            bool restart = true;
            while (true)
            {
                int status = NtQueryDirectoryFile(directory, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                    out _, buffer, 65536, 12, false, IntPtr.Zero, restart);
                restart = false;
                if (unchecked((uint)status) == 0x80000006) { break; } // STATUS_NO_MORE_FILES
                if (status < 0) { throw Error((int)RtlNtStatusToDosError(status)); }
                int offset = 0;
                while (true)
                {
                    IntPtr entry = IntPtr.Add(buffer, offset);
                    int next = Marshal.ReadInt32(entry);
                    int length = Marshal.ReadInt32(entry, 8);
                    string name = Marshal.PtrToStringUni(IntPtr.Add(entry, 12), length / 2)!;
                    if (name is not "." and not "..") { names.Add(name); }
                    if (next == 0) { break; }
                    offset += next;
                }
            }
            return names;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private SafeFileHandle OpenFile(string path, uint access, uint disposition,
        FileShare share = FileShare.ReadWrite | FileShare.Delete)
    {
        string full = ValidatePath(path);
        SafeFileHandle parent = DirectoryHandle(Path.GetDirectoryName(full)!, false);
        return Open(parent, Path.GetFileName(full), access | ReadAttributes | Synchronize, share,
            disposition, directory: false);
    }

    private SafeFileHandle DirectoryHandle(string path, bool create)
    {
        string full = ValidatePath(path);
        if (_directories.TryGetValue(full, out SafeFileHandle? cached)) { return cached; }
        string root = Path.GetPathRoot(full)!;
        SafeFileHandle handle;
        if (string.Equals(full.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
        {
            string nativeRoot = root.StartsWith(@"\\", StringComparison.Ordinal)
                ? @"\??\UNC\" + root[2..] : @"\??\" + root;
            handle = Open(null, nativeRoot, 1 | ReadAttributes | Synchronize, FileShare.ReadWrite,
                disposition: 1, directory: true);
        }
        else
        {
            SafeFileHandle parent = DirectoryHandle(Path.GetDirectoryName(full)!, create);
            handle = Open(parent, Path.GetFileName(full), 1 | ReadAttributes | Synchronize,
                FileShare.ReadWrite, create ? 3u : 1u, directory: true);
        }
        _directories.Add(full, handle);
        return handle;
    }

    private static string ValidatePath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\?\", StringComparison.Ordinal)
            || path.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            throw new UnsafeFilesystemPathException("An ordinary absolute Windows/UNC path is required.");
        }
        string full = Path.GetFullPath(path);
        string root = Path.GetPathRoot(full)!;
        foreach (string part in full[root.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Contains(':') || part.EndsWith('.') || part.EndsWith(' '))
            {
                throw new UnsafeFilesystemPathException("Alternate streams and ambiguous path components are not allowed.");
            }
        }
        return full.Length > root.Length ? full.TrimEnd('\\') : root;
    }

    private static SafeFileHandle Open(SafeFileHandle? parent, string name, uint access, FileShare share,
        uint disposition, bool directory)
    {
        IntPtr text = Marshal.StringToHGlobalUni(name);
        IntPtr unicode = Marshal.AllocHGlobal(Marshal.SizeOf<UnicodeString>());
        try
        {
            Marshal.StructureToPtr(new UnicodeString { Length = checked((ushort)(name.Length * 2)),
                MaximumLength = checked((ushort)(name.Length * 2)), Buffer = text }, unicode, false);
            ObjectAttributes attributes = new() { Length = Marshal.SizeOf<ObjectAttributes>(),
                RootDirectory = parent?.DangerousGetHandle() ?? IntPtr.Zero, ObjectName = unicode,
                Attributes = 0x40 }; // OBJ_CASE_INSENSITIVE; child reparses are opened, then rejected.
            int status = NtCreateFile(out SafeFileHandle handle, access, ref attributes, out _, IntPtr.Zero,
                0, share, disposition, 0x200000 | 0x20 | (directory ? 1u : 0x40u), IntPtr.Zero, 0);
            GC.KeepAlive(parent);
            if (status < 0)
            {
                handle.Dispose();
                throw Error((int)RtlNtStatusToDosError(status));
            }
            try
            {
                if (!GetFileInformationByHandleEx(handle, 9, out AttributeTagInfo info, 8))
                {
                    throw Error(Marshal.GetLastWin32Error());
                }
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    throw new UnsafeFilesystemPathException("Reparse points are not allowed in action paths.");
                }
                return handle;
            }
            catch { handle.Dispose(); throw; }
        }
        finally { Marshal.FreeHGlobal(unicode); Marshal.FreeHGlobal(text); }
    }

    private static IOException Error(int code)
        => code is 2 or 3 ? new FileNotFoundException("Action path does not exist.")
            : new IOException("Confined filesystem operation failed: " + new Win32Exception(code).Message,
                new Win32Exception(code));

    public void Dispose()
    {
        foreach (SafeFileHandle handle in _directories.Values.Reverse()) { handle.Dispose(); }
        _directories.Clear();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UnicodeString { public ushort Length; public ushort MaximumLength; public IntPtr Buffer; }
    [StructLayout(LayoutKind.Sequential)]
    private struct ObjectAttributes
    {
        public int Length; public IntPtr RootDirectory; public IntPtr ObjectName; public uint Attributes;
        public IntPtr SecurityDescriptor; public IntPtr SecurityQualityOfService;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct IoStatusBlock { public IntPtr Status; public UIntPtr Information; }
    [StructLayout(LayoutKind.Sequential)]
    private struct AttributeTagInfo { public FileAttributes Attributes; public uint ReparseTag; }

    [DllImport("ntdll.dll")]
    private static extern int NtCreateFile(out SafeFileHandle handle, uint access, ref ObjectAttributes attributes,
        out IoStatusBlock io, IntPtr allocationSize, uint fileAttributes, FileShare share, uint disposition,
        uint options, IntPtr eaBuffer, uint eaLength);
    [DllImport("ntdll.dll")]
    private static extern uint RtlNtStatusToDosError(int status);
    [DllImport("ntdll.dll")]
    private static extern int NtSetInformationFile(SafeFileHandle handle, out IoStatusBlock io,
        byte[] buffer, uint length, int informationClass);
    [DllImport("ntdll.dll")]
    private static extern int NtQueryDirectoryFile(SafeFileHandle handle, IntPtr eventHandle, IntPtr apcRoutine,
        IntPtr apcContext, out IoStatusBlock io, IntPtr buffer, uint length, int informationClass,
        [MarshalAs(UnmanagedType.U1)] bool singleEntry, IntPtr fileName, [MarshalAs(UnmanagedType.U1)] bool restart);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int informationClass,
        out AttributeTagInfo info, uint size);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int informationClass,
        byte[] buffer, uint size);
}

internal sealed class UnsafeFilesystemPathException(string message) : IOException(message);
