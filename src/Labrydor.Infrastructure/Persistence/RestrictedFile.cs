using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Labrydor.Infrastructure.Persistence;

/// <summary>Creates files that only administrators and the Agent's own account can open.</summary>
public static class RestrictedFile
{
    /// <summary>Creates a new file for writing. Fails when the file already exists.</summary>
    public static FileStream Create(string path) => Create(path, keepServicesOf: null);

    /// <summary>
    /// Creates a file that replaces <paramref name="keepServicesOf"/>. Windows services that can read that file keep
    /// their access, so an administrator can replace the file for the Agent's service.
    /// </summary>
    internal static FileStream Create(string path, string? keepServicesOf)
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
        foreach (SecurityIdentifier identity in (SecurityIdentifier[])
        [
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            agent.User ?? throw new InvalidOperationException("The Agent process has no Windows user identity."),
            .. keepServicesOf is null ? [] : ServicesWithAccess(keepServicesOf)
        ])
        {
            security.AddAccessRule(new FileSystemAccessRule(identity, FileSystemRights.FullControl, AccessControlType.Allow));
        }

        return new FileInfo(path).Create(
            FileMode.CreateNew, FileSystemRights.Write, FileShare.None, bufferSize: 4096, FileOptions.None, security);
    }

    [SupportedOSPlatform("windows")]
    private static IEnumerable<SecurityIdentifier> ServicesWithAccess(string path)
        => new FileInfo(path).GetAccessControl(AccessControlSections.Access)
            .GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Where(rule => rule.AccessControlType == AccessControlType.Allow && rule.FileSystemRights.HasFlag(FileSystemRights.Read))
            .Select(rule => (SecurityIdentifier)rule.IdentityReference)
            .Where(identity => IsService(identity))
            .Distinct();

    // S-1-5-80-0 is the group of all services, not one service.
    [SupportedOSPlatform("windows")]
    private static bool IsService(SecurityIdentifier identity)
        => identity.Value.StartsWith("S-1-5-80-", StringComparison.Ordinal) && identity.Value != "S-1-5-80-0";
}
