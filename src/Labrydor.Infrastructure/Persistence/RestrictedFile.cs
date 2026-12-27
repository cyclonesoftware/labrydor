using System.Security.AccessControl;
using System.Security.Principal;

namespace Labrydor.Infrastructure.Persistence;

/// <summary>Creates files that only administrators and the Agent's own account can open.</summary>
public static class RestrictedFile
{
    /// <summary>Creates a new file for writing. Fails when the file already exists.</summary>
    public static FileStream Create(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!OperatingSystem.IsWindows())
        {
            return new FileStream(path, new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
            });
        }

        // Apply the access list at creation so the content is never briefly readable by other users, even
        // when the containing directory still inherits broad read access.
        FileSecurity security = new();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        using WindowsIdentity agent = WindowsIdentity.GetCurrent();
        foreach (SecurityIdentifier identity in new[]
        {
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            agent.User ?? throw new InvalidOperationException("The Agent process has no Windows user identity.")
        })
        {
            security.AddAccessRule(new FileSystemAccessRule(identity, FileSystemRights.FullControl, AccessControlType.Allow));
        }

        return new FileInfo(path).Create(
            FileMode.CreateNew, FileSystemRights.Write, FileShare.None, bufferSize: 4096, FileOptions.None, security);
    }
}
