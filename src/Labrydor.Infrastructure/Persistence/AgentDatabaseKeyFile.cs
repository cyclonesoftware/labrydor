using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Labrydor.Infrastructure.Persistence;

/// <summary>
/// Stores the random database key beside the database, protected by Windows data protection (DPAPI). The protection
/// is machine-wide so that an administrator can run the offline recovery command under their own account; the file's
/// access list keeps other users out.
/// </summary>
internal static class AgentDatabaseKeyFile
{
    private const int CurrentVersion = 1;
    private const int KeyBytes = 32;

    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Labrydor.AgentDatabaseKey.v1");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string PathFor(string databasePath) => Path.GetFullPath(databasePath) + ".key";

    /// <summary>Creates a key and returns it as hexadecimal text. An existing key file is never replaced.</summary>
    public static string Create(string databasePath)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw NotSupported();
        }

        string path = PathFor(databasePath);
        string temporaryPath = path + ".tmp";
        byte[] key = RandomNumberGenerator.GetBytes(KeyBytes);
        try
        {
            byte[] protectedKey = ProtectedData.Protect(key, Entropy, DataProtectionScope.LocalMachine);

            // Write a complete file first and then give it its name, so an interrupted first start never leaves a
            // damaged key file. An unfinished temporary file never protected a database, so it can be replaced.
            File.Delete(temporaryPath);
            using (FileStream stream = RestrictedFile.Create(temporaryPath))
            {
                JsonSerializer.Serialize(stream, new Content(CurrentVersion, protectedKey), Json);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, path, overwrite: false);
            return Convert.ToHexString(key);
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
        if (!OperatingSystem.IsWindows())
        {
            throw NotSupported();
        }

        string path = PathFor(databasePath);
        byte[]? key = null;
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
                throw Unusable(path, null);
            }

            key = ProtectedData.Unprotect(content.ProtectedKey, Entropy, DataProtectionScope.LocalMachine);
            return key.Length == KeyBytes ? Convert.ToHexString(key) : throw Unusable(path, null);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception exception) when (exception is JsonException or CryptographicException)
        {
            throw Unusable(path, exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new AgentDatabaseUnreadableException(
                $"The Agent's account could not read the database key file '{path}': {exception.Message} Nothing was changed.", exception);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static AgentDatabaseUnreadableException Unusable(string path, Exception? cause)
    {
        string message = $"The database key file '{path}' is damaged or was made on another computer. " + AgentDatabaseEncryption.Advice;
        return cause is null ? new(message) : new(message, cause);
    }

    private static PlatformNotSupportedException NotSupported()
        => new("The encrypted Agent database requires Windows data protection (DPAPI).");

    private sealed record Content(int Version, byte[]? ProtectedKey);
}
