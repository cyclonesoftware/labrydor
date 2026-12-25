using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace Labrydor.LocalApi.Console;

/// <summary>
/// One-time handoff of the generated first-run console password. The file sits beside the Agent database,
/// is readable only by administrators and the Agent account, and is removed after the first admin sign-in.
/// </summary>
public sealed class InitialAdminPasswordFile
{
    public const string FileName = "initial-admin-password.txt";

    // Omits characters that are easily confused when the password is read and typed by hand.
    private const string PasswordAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";
    private const int PasswordLength = 24;

    public InitialAdminPasswordFile(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        FilePath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(databasePath))!, FileName);
    }

    public string FilePath { get; }

    public bool Exists => File.Exists(FilePath);

    /// <summary>Generates a password and writes it, replacing any file left by an interrupted first run.</summary>
    public string Create()
    {
        string password = RandomNumberGenerator.GetString(PasswordAlphabet, PasswordLength);
        Delete();

        using FileStream stream = OpenRestricted();
        stream.Write(Encoding.UTF8.GetBytes(password + Environment.NewLine));
        return password;
    }

    public void Delete() => File.Delete(FilePath);

    private FileStream OpenRestricted()
    {
        if (!OperatingSystem.IsWindows())
        {
            return new FileStream(FilePath, new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
            });
        }

        // Apply the access list at creation so the password is never briefly readable by other users, even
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

        return new FileInfo(FilePath).Create(
            FileMode.CreateNew, FileSystemRights.Write, FileShare.None, bufferSize: 4096, FileOptions.None, security);
    }
}
