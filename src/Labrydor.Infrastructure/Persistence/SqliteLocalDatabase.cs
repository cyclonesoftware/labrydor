using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Persistence;

internal static class SqliteLocalDatabase
{
    internal const string DateTimeFormat = "O";
    private const int DefaultTimeoutSeconds = 5;

    internal static SqliteConnection OpenConnection(string databasePath)
    {
        SqliteConnectionStringBuilder builder = new()
        {
            DataSource = databasePath,
            ForeignKeys = true
        };
        builder.Add("Default Timeout", DefaultTimeoutSeconds.ToString(CultureInfo.InvariantCulture));

        return new SqliteConnection(builder.ToString());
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
