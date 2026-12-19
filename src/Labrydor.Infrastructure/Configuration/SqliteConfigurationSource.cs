using Labrydor.Application.Configuration;
using Labrydor.Application.Configuration.Serialization;
using Labrydor.Application.Persistence;
using Labrydor.Domain.Configuration;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Configuration;

/// <summary>
/// Durable <see cref="IConfigurationSource"/> stored in the Agent SQLite database. Staged and active
/// packages are persisted as the shared Local API document so a restart of the single Agent host
/// recovers the last activated configuration.
/// </summary>
public sealed class SqliteConfigurationSource : IConfigurationSource
{
    private const string ActiveSlot = "active";
    private const string StagedSlot = "staged";

    private readonly string _databasePath;
    private readonly ILocalDatabaseMigrator _migrator;

    public SqliteConfigurationSource(string databasePath)
        : this(databasePath, new SqliteLocalDatabaseMigrator(databasePath))
    {
    }

    public SqliteConfigurationSource(string databasePath, ILocalDatabaseMigrator migrator)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("Database path must not be blank.", nameof(databasePath));
        }

        _databasePath = databasePath;
        _migrator = migrator ?? throw new ArgumentNullException(nameof(migrator));
    }

    public Task InitializeAsync(CancellationToken cancellationToken)
        => _migrator.MigrateAsync(cancellationToken);

    public async Task<ActiveConfiguration?> GetActiveConfigurationAsync(CancellationToken cancellationToken)
    {
        StoredPackage? stored = await ReadSlotAsync(ActiveSlot, cancellationToken).ConfigureAwait(false);
        if (stored is null)
        {
            return null;
        }

        ConfigurationVersion? previous = stored.PreviousVersion is { } previousValue
            ? new ConfigurationVersion(previousValue)
            : null;

        return new ActiveConfiguration(stored.Package, stored.RecordedAtUtc, previous);
    }

    public async Task<StagedConfiguration?> GetStagedConfigurationAsync(CancellationToken cancellationToken)
    {
        StoredPackage? stored = await ReadSlotAsync(StagedSlot, cancellationToken).ConfigureAwait(false);
        return stored is null ? null : new StagedConfiguration(stored.Package, stored.RecordedAtUtc);
    }

    public async Task SaveStagedConfigurationAsync(StagedConfiguration staged, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(staged);

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await UpsertSlotAsync(
            connection,
            transaction: null,
            StagedSlot,
            staged.Package,
            staged.StagedAtUtc,
            previousVersion: null,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task ClearStagedConfigurationAsync(CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await DeleteSlotAsync(connection, transaction: null, StagedSlot, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ActiveConfiguration> PromoteStagedConfigurationAsync(
        StagedConfiguration staged,
        DateTimeOffset activatedAtUtc,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(staged);

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using SqliteTransaction transaction = (SqliteTransaction)await connection
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            StoredPackage? current = await ReadSlotAsync(connection, transaction, ActiveSlot, cancellationToken)
                .ConfigureAwait(false);

            if (current is not null && staged.Version <= current.Package.Version)
            {
                throw new InvalidOperationException(
                    $"Cannot activate configuration version {staged.Version} because the active version is {current.Package.Version}.");
            }

            long? previousVersion = current?.Package.Version.Value;
            await UpsertSlotAsync(
                connection,
                transaction,
                ActiveSlot,
                staged.Package,
                activatedAtUtc,
                previousVersion,
                cancellationToken).ConfigureAwait(false);
            await DeleteSlotAsync(connection, transaction, StagedSlot, cancellationToken).ConfigureAwait(false);
            await WriteActiveVersionMetadataAsync(
                connection,
                transaction,
                staged.Version,
                activatedAtUtc,
                cancellationToken).ConfigureAwait(false);

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

            return new ActiveConfiguration(
                staged.Package,
                activatedAtUtc,
                previousVersion is { } value ? new ConfigurationVersion(value) : null);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }
    }

    private async Task<StoredPackage?> ReadSlotAsync(string slot, CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        return await ReadSlotAsync(connection, transaction: null, slot, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<StoredPackage?> ReadSlotAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string slot,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            SELECT package_json, recorded_at_utc, previous_version
            FROM configuration_packages
            WHERE slot = $slot;
            """;
        command.Parameters.AddWithValue("$slot", slot);

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        string json = reader.GetString(0);
        DateTimeOffset recordedAtUtc = SqliteLocalDatabase.ParseDateTime(reader.GetString(1));
        long? previousVersion = reader.IsDBNull(2) ? null : reader.GetInt64(2);

        return new StoredPackage(ConfigurationPackageCodec.Deserialize(json), recordedAtUtc, previousVersion);
    }

    private static async Task UpsertSlotAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string slot,
        ConfigurationPackage package,
        DateTimeOffset recordedAtUtc,
        long? previousVersion,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO configuration_packages (
                slot,
                format_version,
                package_json,
                recorded_at_utc,
                previous_version)
            VALUES (
                $slot,
                $formatVersion,
                $packageJson,
                $recordedAtUtc,
                $previousVersion)
            ON CONFLICT(slot) DO UPDATE SET
                format_version = excluded.format_version,
                package_json = excluded.package_json,
                recorded_at_utc = excluded.recorded_at_utc,
                previous_version = excluded.previous_version;
            """;
        command.Parameters.AddWithValue("$slot", slot);
        command.Parameters.AddWithValue("$formatVersion", ConfigurationPackageCodec.CurrentFormatVersion);
        command.Parameters.AddWithValue("$packageJson", ConfigurationPackageCodec.Serialize(package));
        command.Parameters.AddWithValue("$recordedAtUtc", SqliteLocalDatabase.FormatDateTime(recordedAtUtc));
        command.Parameters.AddWithValue("$previousVersion", (object?)previousVersion ?? DBNull.Value);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task DeleteSlotAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string slot,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            DELETE FROM configuration_packages
            WHERE slot = $slot;
            """;
        command.Parameters.AddWithValue("$slot", slot);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task WriteActiveVersionMetadataAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        ConfigurationVersion version,
        DateTimeOffset activatedAtUtc,
        CancellationToken cancellationToken)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO local_configuration_state (
                id,
                active_version,
                activated_at_utc)
            VALUES (
                1,
                $activeVersion,
                $activatedAtUtc)
            ON CONFLICT(id) DO UPDATE SET
                active_version = excluded.active_version,
                activated_at_utc = excluded.activated_at_utc;
            """;
        command.Parameters.AddWithValue("$activeVersion", version.Value);
        command.Parameters.AddWithValue("$activatedAtUtc", SqliteLocalDatabase.FormatDateTime(activatedAtUtc));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed record StoredPackage(
        ConfigurationPackage Package,
        DateTimeOffset RecordedAtUtc,
        long? PreviousVersion);
}
