using System.Collections.Concurrent;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Persistence;

/// <summary>
/// Decides whether a database may be opened or created. It never converts, replaces or deletes a file it cannot read.
/// </summary>
internal static class AgentDatabaseEncryption
{
    internal const string Advice =
        "Without a recovery key, the database only opens with its own key file, on the computer where it was created. Restore the matching "
        + "database and key file from a backup of this computer, or move both away to start with a new database. Nothing was changed.";

    private const int NotADatabase = 26;
    private const int Corrupt = 11;

    private static readonly byte[] PlainHeader = Encoding.ASCII.GetBytes("SQLite format 3\0");

    // Keys of the databases that this process has prepared. Every operation opens a connection, so the key is not read
    // from disk each time.
    private static readonly ConcurrentDictionary<string, string> Keys = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Checks an existing database, or creates the key for a new one. Call before the database is opened.</summary>
    /// <exception cref="AgentDatabaseUnreadableException">The database cannot be opened. No file was changed.</exception>
    internal static void Prepare(string databasePath)
    {
        string path = Path.GetFullPath(databasePath);
        bool isNew = new FileInfo(path) is { Exists: false } or { Length: 0 };
        if (!isNew && Keys.ContainsKey(path))
        {
            // The test below reads the file without locks, so it is only reliable before this process uses the database.
            return;
        }

        if (!isNew && IsPlain(path))
        {
            throw new AgentDatabaseUnreadableException(
                $"The database '{path}' is not encrypted, and this version of the Agent only opens encrypted databases. "
                + "Move it away to start with a new database. Nothing was changed.");
        }

        string? key = AgentDatabaseKeyFile.TryRead(path);
        if (isNew)
        {
            key ??= AgentDatabaseKeyFile.Create(path);
        }
        else if (key is null)
        {
            throw new AgentDatabaseUnreadableException(
                $"The database key file '{AgentDatabaseKeyFile.PathFor(path)}' is missing. " + Advice);
        }
        else if (!Opens(path, key))
        {
            throw new AgentDatabaseUnreadableException(
                $"The database '{path}' is damaged, or the key file '{AgentDatabaseKeyFile.PathFor(path)}' belongs to another database. " + Advice);
        }

        Keys[path] = key;
    }

    /// <summary>Makes a database from another computer usable on this one. The Agent must own the database.</summary>
    /// <exception cref="AgentDatabaseUnreadableException">Recovery is not possible. Nothing was changed.</exception>
    internal static void Recover(string databasePath, DatabaseRecoveryKey? recoveryKey)
    {
        string path = Path.GetFullPath(databasePath);
        if (new FileInfo(path) is { Exists: false } or { Length: 0 })
        {
            throw new AgentDatabaseUnreadableException(
                $"There is no database at '{path}'. Check Storage:DatabasePath. Nothing was changed.");
        }

        AgentDatabaseKeyFile.Recover(path, recoveryKey, key => !IsPlain(path) && Opens(path, key));
    }

    /// <summary>Whether an existing database can be opened. Changes nothing.</summary>
    internal static bool CanOpen(string databasePath)
    {
        string path = Path.GetFullPath(databasePath);
        try
        {
            return new FileInfo(path) is { Exists: true, Length: > 0 }
                && !IsPlain(path)
                && AgentDatabaseKeyFile.TryRead(path) is { } key
                && Opens(path, key);
        }
        catch (Exception exception) when (exception is AgentDatabaseUnreadableException
            or SqliteException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static string KeyFor(string fullPath)
        => Keys.TryGetValue(fullPath, out string? key)
            ? key
            : AgentDatabaseKeyFile.TryRead(fullPath) ?? throw new AgentDatabaseUnreadableException(
                $"The database key file '{AgentDatabaseKeyFile.PathFor(fullPath)}' is missing. " + Advice);

    private static bool IsPlain(string path)
    {
        using FileStream stream = OpenShared(path);
        byte[] header = new byte[PlainHeader.Length];
        return stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length
            && header.AsSpan().SequenceEqual(PlainHeader);
    }

    /// <summary>
    /// Tests the key without touching the database. Opening it normally with a wrong key could let SQLite move the
    /// write-ahead log of a stopped Agent into it.
    /// </summary>
    private static bool Opens(string path, string key)
        => Reads(SqliteLocalDatabase.ConnectionString(path, key, SqliteOpenMode.ReadOnly, immutable: true))
            || CopyOpens(path, key);

    /// <summary>
    /// After a power failure the first page can be half-written, and only the write-ahead log can repair it. Try that on
    /// a copy, which is as encrypted as the original.
    /// </summary>
    private static bool CopyOpens(string path, string key)
    {
        if (!File.Exists(path + "-wal") && !File.Exists(path + "-journal"))
        {
            return false;
        }

        string copy = path + ".check";
        string[] suffixes = ["", "-wal", "-journal", "-shm"];
        try
        {
            foreach (string suffix in suffixes)
            {
                File.Delete(copy + suffix);
                if (suffix != "-shm" && File.Exists(path + suffix))
                {
                    using FileStream source = OpenShared(path + suffix);
                    using FileStream target = File.Create(copy + suffix);
                    source.CopyTo(target);
                }
            }

            return Reads(SqliteLocalDatabase.ConnectionString(copy, key, SqliteOpenMode.ReadWrite));
        }
        finally
        {
            foreach (string suffix in suffixes)
            {
                File.Delete(copy + suffix);
            }
        }
    }

    private static bool Reads(string connectionString)
    {
        try
        {
            using SqliteConnection connection = new(connectionString);
            connection.Open();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM sqlite_schema;";
            command.ExecuteScalar();
            return true;
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode is NotADatabase or Corrupt)
        {
            return false;
        }
    }

    private static FileStream OpenShared(string path)
        => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
}
