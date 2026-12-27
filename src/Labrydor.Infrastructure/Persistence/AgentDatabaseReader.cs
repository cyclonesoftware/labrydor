using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Persistence;

/// <summary>
/// Opens an Agent database for reading, for tools that inspect it on the same computer. Only the Agent writes to it.
/// </summary>
public static class AgentDatabaseReader
{
    /// <summary>
    /// Returns an open read-only connection that is not kept in a pool. Its connection string contains the database
    /// key, so never log it.
    /// </summary>
    /// <exception cref="AgentDatabaseUnreadableException">The database's key file is missing or cannot be used here.</exception>
    public static SqliteConnection Open(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        string path = Path.GetFullPath(databasePath);
        SqliteConnection connection = new(SqliteLocalDatabase.ConnectionString(
            path, AgentDatabaseEncryption.KeyFor(path), SqliteOpenMode.ReadOnly));
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
