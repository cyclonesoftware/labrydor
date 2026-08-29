using System.Text.Json;
using Labrydor.Application.Monitoring.Polling;
using Labrydor.Application.Reconciliation;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Reconciliation;

/// <summary>
/// SQLite-backed persistence for the reconciliation baseline inventory, one row per watch. Entries
/// are stored as JSON. A stored baseline whose <c>format_version</c> does not match
/// <see cref="DirectorySnapshot.CurrentFormatVersion"/>, or whose JSON cannot be read, is reported as
/// incompatible so reconciliation rebuilds the baseline rather than trusting a partial comparison.
/// </summary>
public sealed class SqliteReconciliationInventoryStore : IReconciliationInventoryStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false
    };

    private readonly string _databasePath;

    public SqliteReconciliationInventoryStore(string databasePath)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("Database path must not be blank.", nameof(databasePath));
        }

        _databasePath = databasePath;
    }

    public async Task SaveAsync(DirectorySnapshot inventory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inventory);

        string entriesJson = JsonSerializer.Serialize(inventory.Entries, SerializerOptions);

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO reconciliation_inventory (
                watch_id,
                format_version,
                captured_at_utc,
                entries_json)
            VALUES (
                $watchId,
                $formatVersion,
                $capturedAtUtc,
                $entriesJson)
            ON CONFLICT(watch_id) DO UPDATE SET
                format_version = excluded.format_version,
                captured_at_utc = excluded.captured_at_utc,
                entries_json = excluded.entries_json;
            """;
        command.Parameters.AddWithValue("$watchId", inventory.WatchId.ToString());
        command.Parameters.AddWithValue("$formatVersion", inventory.FormatVersion);
        command.Parameters.AddWithValue("$capturedAtUtc", SqliteLocalDatabase.FormatDateTime(inventory.CapturedAtUtc));
        command.Parameters.AddWithValue("$entriesJson", entriesJson);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<DirectorySnapshotLoad> LoadAsync(WatchId watchId, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT
                format_version,
                captured_at_utc,
                entries_json
            FROM reconciliation_inventory
            WHERE watch_id = $watchId;
            """;
        command.Parameters.AddWithValue("$watchId", watchId.ToString());

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return DirectorySnapshotLoad.NotFound;
        }

        int formatVersion = reader.GetInt32(0);

        if (formatVersion != DirectorySnapshot.CurrentFormatVersion)
        {
            return DirectorySnapshotLoad.Incompatible;
        }

        DateTimeOffset capturedAtUtc = SqliteLocalDatabase.ParseDateTime(reader.GetString(1));
        string entriesJson = reader.GetString(2);

        List<DirectorySnapshotEntry>? entries;

        try
        {
            entries = JsonSerializer.Deserialize<List<DirectorySnapshotEntry>>(entriesJson, SerializerOptions);
        }
        catch (JsonException)
        {
            return DirectorySnapshotLoad.Incompatible;
        }

        if (entries is null)
        {
            return DirectorySnapshotLoad.Incompatible;
        }

        return DirectorySnapshotLoad.Loaded(
            new DirectorySnapshot(watchId, formatVersion, capturedAtUtc, entries));
    }

    public async Task ClearAsync(WatchId watchId, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            DELETE FROM reconciliation_inventory
            WHERE watch_id = $watchId;
            """;
        command.Parameters.AddWithValue("$watchId", watchId.ToString());

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
