using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Persistence;

internal static class SqliteLocalDatabase
{
    internal const string DateTimeFormat = "O";
    private const int DefaultTimeoutSeconds = 5;

    internal static SqliteConnection OpenConnection(string databasePath)
    {
        string path = Path.GetFullPath(databasePath);
        return new SqliteConnection(ConnectionString(path, AgentDatabaseEncryption.KeyFor(path)));
    }

    /// <summary>The result contains the database key, so it must never reach a log or an error message.</summary>
    /// <remarks>
    /// The mode is only set for connections that must not create or change a database; those are not pooled.
    /// </remarks>
    internal static string ConnectionString(string fullPath, string key, SqliteOpenMode? mode = null, bool immutable = false)
    {
        // The file format is SQLCipher 4, which other SQLCipher programs can read. It is selected in a file address, so
        // the path is escaped as a whole: that also keeps network paths and characters such as '#' and '%' intact.
        string address = "file:" + Uri.EscapeDataString(fullPath) + "?cipher=sqlcipher&legacy=4" + (immutable ? "&immutable=1" : "");
        SqliteConnectionStringBuilder builder = new()
        {
            DataSource = address,
            Password = $"x'{key}'",
            ForeignKeys = true,
            Mode = mode ?? SqliteOpenMode.ReadWriteCreate,
            Pooling = mode is null
        };
        builder.Add("Default Timeout", DefaultTimeoutSeconds.ToString(CultureInfo.InvariantCulture));
        return builder.ToString();
    }

    internal static string FormatDateTime(DateTimeOffset value)
        => value.ToUniversalTime().ToString(DateTimeFormat, CultureInfo.InvariantCulture);

    internal static DateTimeOffset ParseDateTime(string value)
        => DateTimeOffset.ParseExact(
            value,
            DateTimeFormat,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal);

    internal static void AddNullableString(
        SqliteParameterCollection parameters,
        string name,
        string? value)
    {
        parameters.AddWithValue(name, (object?)value ?? DBNull.Value);
    }

    internal static void AddNullableDateTime(
        SqliteParameterCollection parameters,
        string name,
        DateTimeOffset? value)
    {
        parameters.AddWithValue(name, value.HasValue ? FormatDateTime(value.Value) : (object)DBNull.Value);
    }
}
