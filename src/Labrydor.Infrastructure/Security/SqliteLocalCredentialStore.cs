using Labrydor.Application.Security;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Security;

/// <summary>SQLite-backed store for local management credentials. Only salted token hashes are persisted.</summary>
public sealed class SqliteLocalCredentialStore : ILocalCredentialStore
{
    private readonly string _databasePath;

    public SqliteLocalCredentialStore(string databasePath)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("Database path must not be blank.", nameof(databasePath));
        }

        _databasePath = databasePath;
    }

    public async Task UpsertAsync(LocalCredential credential, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credential);

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO local_credentials (name, role, token_hash, salt, created_at_utc, credential_kind)
            VALUES ($name, $role, $tokenHash, $salt, $createdAtUtc, $credentialKind)
            ON CONFLICT(name, credential_kind) DO UPDATE SET
                role = excluded.role,
                token_hash = excluded.token_hash,
                salt = excluded.salt,
                created_at_utc = excluded.created_at_utc;
            """;
        command.Parameters.AddWithValue("$name", credential.Name);
        command.Parameters.AddWithValue("$role", (int)credential.Role);
        command.Parameters.AddWithValue("$tokenHash", credential.TokenHash);
        command.Parameters.AddWithValue("$salt", credential.Salt);
        command.Parameters.AddWithValue("$createdAtUtc", SqliteLocalDatabase.FormatDateTime(credential.CreatedAtUtc));
        command.Parameters.AddWithValue("$credentialKind", (int)credential.Kind);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> RemoveAsync(string name, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "DELETE FROM local_credentials WHERE name = $name;";
        command.Parameters.AddWithValue("$name", name);

        int affected = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        return affected > 0;
    }

    public async Task<LocalCredential?> GetAsync(string name, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT name, role, token_hash, salt, created_at_utc, credential_kind FROM local_credentials WHERE name = $name;";
        command.Parameters.AddWithValue("$name", name);

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? Map(reader) : null;
    }

    public async Task<LocalCredential?> GetAsync(string name, LocalCredentialKind kind, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT name, role, token_hash, salt, created_at_utc, credential_kind
            FROM local_credentials
            WHERE name = $name AND credential_kind = $credentialKind;
            """;
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$credentialKind", (int)kind);

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? Map(reader) : null;
    }

    public async Task<IReadOnlyList<LocalCredential>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT name, role, token_hash, salt, created_at_utc, credential_kind FROM local_credentials ORDER BY name;";

        List<LocalCredential> credentials = new();

        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            credentials.Add(Map(reader));
        }

        return credentials;
    }

    private static LocalCredential Map(SqliteDataReader reader)
        => new(
            reader.GetString(0),
            (LocalRole)reader.GetInt32(1),
            reader.GetString(2),
            reader.GetString(3),
            SqliteLocalDatabase.ParseDateTime(reader.GetString(4)),
            (LocalCredentialKind)reader.GetInt32(5));
}
