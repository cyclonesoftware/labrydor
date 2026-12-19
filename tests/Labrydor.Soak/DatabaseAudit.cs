using Microsoft.Data.Sqlite;

namespace Labrydor.Soak;

/// <summary>
/// Read-only inspection of the Agent database after the Agent has stopped. It never writes, so the
/// single-writer rule holds; it only reports how many rows ended in each status.
/// </summary>
internal static class DatabaseAudit
{
    // Values of Labrydor.Application.Workflows.ExecutionStatus.
    private static readonly Dictionary<long, string> ExecutionStatusNames = new()
    {
        [1] = "Pending", [2] = "Running", [3] = "Succeeded", [4] = "Failed", [5] = "Canceled", [6] = "WaitingForRetry"
    };

    public static Dictionary<string, Dictionary<string, long>> Read(string databasePath)
    {
        Dictionary<string, Dictionary<string, long>> result = new();
        SqliteConnectionStringBuilder builder = new() { DataSource = databasePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false };
        using SqliteConnection connection = new(builder.ToString());
        connection.Open();

        result["workflow_executions"] = CountByStatus(connection, "workflow_executions", ExecutionStatusNames);
        result["action_executions"] = CountByStatus(connection, "action_executions", ExecutionStatusNames);
        result["filesystem_events"] = CountByStatus(connection, "filesystem_events", null);
        result["logical_filesystem_events"] = CountByStatus(connection, "logical_filesystem_events", null);
        return result;
    }

    private static Dictionary<string, long> CountByStatus(SqliteConnection connection, string table, Dictionary<long, string>? names)
    {
        Dictionary<string, long> counts = new();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT status, COUNT(*) FROM {table} GROUP BY status ORDER BY status;";
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            object raw = reader.GetValue(0);
            string key = raw is long number && names is not null && names.TryGetValue(number, out string? name)
                ? name
                : Convert.ToString(raw, System.Globalization.CultureInfo.InvariantCulture) ?? "null";
            counts[key] = reader.GetInt64(1);
        }

        return counts;
    }
}
