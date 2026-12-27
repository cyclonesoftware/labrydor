using System.Security.Cryptography;
using System.Text;
using Labrydor.Infrastructure.Persistence;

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

        using FileStream stream = RestrictedFile.Create(FilePath);
        stream.Write(Encoding.UTF8.GetBytes(password + Environment.NewLine));
        return password;
    }

    public void Delete() => File.Delete(FilePath);
}
