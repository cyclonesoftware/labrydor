using System.Text.Json;
using Labrydor.Application.Monitoring.Polling;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Monitoring.Polling;

/// <summary>
/// SQLite-backed persistence for polling directory snapshots. Entries are stored as JSON in a
/// single row per (watch, provider). A stored snapshot whose <c>format_version</c> does not
/// match <see cref="DirectorySnapshot.CurrentFormatVersion"/>, or whose JSON cannot be read,
/// is reported as incompatible so the caller can reconcile rather than trust a partial diff.
/// </summary>
public sealed class SqlitePollingSnapshotStore : IDirectorySnapshotStore
{
    internal const string ProviderName = "Polling";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false
    };

    private readonly string _databasePath;
    private readonly string _providerName;

    public SqlitePollingSnapshotStore(string databasePath, string providerName = ProviderName)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("Database path must not be blank.", nameof(databasePath));
        }

        _databasePath = databasePath;
        _providerName = string.IsNullOrWhiteSpace(providerName) ? ProviderName : providerName;
    }

    public async Task SaveAsync(DirectorySnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        string entriesJson = JsonSerializer.Serialize(snapshot.Entries, SerializerOptions);

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO monitoring_snapshots (
                watch_id,
                provider,
                format_version,
                captured_at_utc,
                entries_json)
            VALUES (
                $watchId,
                $provider,
                $formatVersion,
                $capturedAtUtc,
                $entriesJson)
            ON CONFLICT(watch_id, provider) DO UPDATE SET
                format_version = excluded.format_version,
                captured_at_utc = excluded.captured_at_utc,
                entries_json = excluded.entries_json;
            """;
        command.Parameters.AddWithValue("$watchId", snapshot.WatchId.ToString());
        command.Parameters.AddWithValue("$provider", _providerName);
        command.Parameters.AddWithValue("$formatVersion", snapshot.FormatVersion);
        command.Parameters.AddWithValue("$capturedAtUtc", SqliteLocalDatabase.FormatDateTime(snapshot.CapturedAtUtc));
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
            FROM monitoring_snapshots
            WHERE watch_id = $watchId
                AND provider = $provider;
            """;
        command.Parameters.AddWithValue("$watchId", watchId.ToString());
        command.Parameters.AddWithValue("$provider", _providerName);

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
            DELETE FROM monitoring_snapshots
            WHERE watch_id = $watchId
                AND provider = $provider;
            """;
        command.Parameters.AddWithValue("$watchId", watchId.ToString());
        command.Parameters.AddWithValue("$provider", _providerName);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
