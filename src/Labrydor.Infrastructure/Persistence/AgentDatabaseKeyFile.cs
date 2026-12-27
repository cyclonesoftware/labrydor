using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Labrydor.Infrastructure.Persistence;

/// <summary>
/// Stores the random database key beside the database, protected by Windows data protection (DPAPI). The protection
/// is machine-wide so that an administrator can run the offline recovery command under their own account; the file's
/// access list keeps other users out. An optional second copy of the key can be opened with the recovery key.
/// </summary>
internal static class AgentDatabaseKeyFile
{
    private const int CurrentVersion = 1;
    private const int KeyBytes = 32;

    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Labrydor.AgentDatabaseKey.v1");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static string PathFor(string databasePath) => Path.GetFullPath(databasePath) + ".key";

    /// <summary>Creates a key and returns it as hexadecimal text. An existing key file is never replaced.</summary>
    public static string Create(string databasePath)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw NotSupported();
        }

        byte[] key = RandomNumberGenerator.GetBytes(KeyBytes);
        try
        {
            byte[] protectedKey = ProtectedData.Protect(key, Entropy, DataProtectionScope.LocalMachine);
            Write(PathFor(databasePath), new Content(CurrentVersion, protectedKey, null), replace: false);
            return Convert.ToHexString(key);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>Whether the key file has a copy of the key that a recovery key can open.</summary>
    /// <exception cref="AgentDatabaseUnreadableException">The key file is missing or cannot be read.</exception>
    public static bool HasRecoveryKey(string databasePath) => ReadExisting(PathFor(databasePath)).Recovery is not null;

    /// <summary>Adds a copy of the key that the new recovery key can open, replacing an earlier one.</summary>
    /// <exception cref="AgentDatabaseUnreadableException">The key file cannot be used. It was not changed.</exception>
    public static void SetRecoveryKey(string databasePath, DatabaseRecoveryKey recoveryKey)
    {
        string path = PathFor(databasePath);
        Content content = ReadExisting(path);
        byte[] key = Unprotect(path, content);
        try
        {
            Write(path, content with { Recovery = recoveryKey.Protect(key) }, replace: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// Protects the key for this computer again. Nothing is changed unless the recovery key is right and the key passes
    /// <paramref name="opensDatabase"/>.
    /// </summary>
    /// <exception cref="AgentDatabaseUnreadableException">Recovery is not possible. Nothing was changed.</exception>
    public static void Recover(string databasePath, DatabaseRecoveryKey? recoveryKey, Func<string, bool> opensDatabase)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw NotSupported();
        }

        string path = PathFor(databasePath);
        Content content = ReadExisting(path);
        if (content.Recovery is null)
        {
            throw new AgentDatabaseUnreadableException(
                $"No recovery key was created for the database key file '{path}', so it cannot be recovered. Nothing was changed.");
        }

        byte[] key = recoveryKey?.TryUnprotect(content.Recovery) ?? throw new AgentDatabaseUnreadableException(
            $"The recovery key was not accepted. It may have a typing mistake, belong to another database, or have been replaced by a newer one. The key file is '{path}'. Nothing was changed.");
        try
        {
            if (key.Length != KeyBytes || !opensDatabase(Convert.ToHexString(key)))
            {
                throw new AgentDatabaseUnreadableException(
                    $"The recovery key is right, but the database is damaged or does not belong to the key file '{path}'. Nothing was changed.");
            }

            byte[] protectedKey = ProtectedData.Protect(key, Entropy, DataProtectionScope.LocalMachine);
            Write(path, content with { ProtectedKey = protectedKey }, replace: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>Reads the key as hexadecimal text, or returns null when there is no key file.</summary>
    /// <exception cref="AgentDatabaseUnreadableException">There is a key file, but it cannot be used here.</exception>
    public static string? TryRead(string databasePath)
    {
        string path = PathFor(databasePath);
        if (ReadContent(path) is not { } content)
        {
            return null;
        }

        byte[] key = Unprotect(path, content);
        try
        {
            return Convert.ToHexString(key);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static byte[] Unprotect(string path, Content content)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw NotSupported();
        }

        try
        {
            byte[] key = ProtectedData.Unprotect(content.ProtectedKey!, Entropy, DataProtectionScope.LocalMachine);
            return key.Length == KeyBytes ? key : throw Unusable(path, null, content.Recovery is not null);
        }
        catch (CryptographicException exception)
        {
            throw Unusable(path, exception, content.Recovery is not null);
        }
    }

    private static Content ReadExisting(string path)
        => ReadContent(path) ?? throw new AgentDatabaseUnreadableException(
            $"The database key file '{path}' is missing. " + AgentDatabaseEncryption.Advice);

    private static Content? ReadContent(string path)
    {
        try
        {
            Content? content = JsonSerializer.Deserialize<Content>(File.ReadAllBytes(path), Json);
            if (content is { Version: > CurrentVersion })
            {
                throw new AgentDatabaseUnreadableException(
                    $"The database key file '{path}' was made by a newer version of the Agent. Install that version. Nothing was changed.");
            }

            if (content is not { Version: CurrentVersion, ProtectedKey: not null })
            {
                throw Unusable(path, null, canRecover: false);
            }

            return content;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (JsonException exception)
        {
            throw Unusable(path, exception, canRecover: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new AgentDatabaseUnreadableException(
                $"The Agent's account could not read the database key file '{path}': {exception.Message} Nothing was changed.", exception);
        }
    }

    /// <summary>
    /// Writes a complete file first and then gives it its name, so an interruption never leaves a damaged key file.
    /// An unfinished temporary file never protected a database, so it can be replaced.
    /// </summary>
    private static void Write(string path, Content content, bool replace)
    {
        string temporaryPath = path + ".tmp";
        File.Delete(temporaryPath);
        using (FileStream stream = RestrictedFile.Create(temporaryPath, keepServicesOf: replace ? path : null))
        {
            JsonSerializer.Serialize(stream, content, Json);
            stream.Flush(flushToDisk: true);
        }

        File.Move(temporaryPath, path, overwrite: replace);
    }

    private static AgentDatabaseUnreadableException Unusable(string path, Exception? cause, bool canRecover)
    {
        string message = $"The database key file '{path}' is damaged or was made on another computer. "
            + (canRecover ? "If you have its recovery key, run the Agent once with --recover-database. " : string.Empty)
            + AgentDatabaseEncryption.Advice;
        return cause is null ? new(message) : new(message, cause);
    }

    private static PlatformNotSupportedException NotSupported()
        => new("The encrypted Agent database requires Windows data protection (DPAPI).");

    private sealed record Content(int Version, byte[]? ProtectedKey, RecoveryCopy? Recovery);
}
