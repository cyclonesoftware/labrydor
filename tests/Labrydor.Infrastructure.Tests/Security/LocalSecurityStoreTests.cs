using Labrydor.Application.Security;
using Labrydor.Infrastructure.Persistence;
using Labrydor.Infrastructure.Security;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Security;

public sealed class LocalSecurityStoreTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 8, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly string _databasePath;

    public LocalSecurityStoreTests()
    {
        string directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _databasePath = Path.Combine(directory, "agent.db");
    }

    [Fact]
    public async Task MigrationCreatesSecurityTables()
    {
        await MigrateAsync();

        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync();

        Assert.True(SqliteLocalDatabaseMigrator.LatestSchemaVersion >= 6);
        Assert.Equal(1, await CountTableAsync(connection, "local_secrets"));
        Assert.Equal(1, await CountTableAsync(connection, "local_credentials"));
        Assert.Equal(1, await CountTableAsync(connection, "watch_control"));
    }

    [Fact]
    public async Task DpapiSecretStoreRoundTripsEncryptedValueAndListsNamesOnly()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // DPAPI is Windows-only; the store throws on other platforms by design.
        }

        await MigrateAsync();

        DpapiSecretStore store = new(_databasePath);
        await store.SetAsync("smtp-password", "p@ss w0rd", CancellationToken.None);

        Assert.Equal("p@ss w0rd", await store.GetAsync("smtp-password", CancellationToken.None));
        Assert.Equal(new[] { "smtp-password" }, await store.ListNamesAsync(CancellationToken.None));

        // The stored blob must not contain the plaintext.
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(_databasePath);
        await connection.OpenAsync();
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT protected_value FROM local_secrets WHERE name = 'smtp-password';";
        byte[] blob = (byte[])(await command.ExecuteScalarAsync())!;
        Assert.DoesNotContain("p@ss w0rd", System.Text.Encoding.UTF8.GetString(blob), StringComparison.Ordinal);

        Assert.True(await store.DeleteAsync("smtp-password", CancellationToken.None));
        Assert.Null(await store.GetAsync("smtp-password", CancellationToken.None));
    }

    [Fact]
    public async Task CredentialStorePersistsAndRoundTrips()
    {
        await MigrateAsync();
        SqliteLocalCredentialStore store = new(_databasePath);

        await store.UpsertAsync(new LocalCredential("admin", LocalRole.Admin, "hash", "salt", Now), CancellationToken.None);

        LocalCredential? loaded = await new SqliteLocalCredentialStore(_databasePath).GetAsync("admin", CancellationToken.None);
        Assert.Equal(LocalRole.Admin, loaded!.Role);
        Assert.Equal("hash", loaded.TokenHash);

        Assert.True(await store.RemoveAsync("admin", CancellationToken.None));
        Assert.Empty(await store.GetAllAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CredentialStoreKeepsApiTokenAndConsolePasswordWithTheSameName()
    {
        await MigrateAsync();
        SqliteLocalCredentialStore store = new(_databasePath);

        await store.UpsertAsync(
            new LocalCredential("admin", LocalRole.Admin, "token-hash", "token-salt", Now, LocalCredentialKind.ApiToken),
            CancellationToken.None);
        await store.UpsertAsync(
            new LocalCredential("admin", LocalRole.Admin, "password-hash", "password-salt", Now, LocalCredentialKind.ConsolePassword),
            CancellationToken.None);

        LocalCredential? token = await store.GetAsync("admin", LocalCredentialKind.ApiToken, CancellationToken.None);
        LocalCredential? password = await store.GetAsync("admin", LocalCredentialKind.ConsolePassword, CancellationToken.None);

        Assert.Equal("token-hash", token!.TokenHash);
        Assert.Equal("password-hash", password!.TokenHash);
        Assert.Equal(2, (await store.GetAllAsync(CancellationToken.None)).Count);
    }

    private static async Task<int> CountTableAsync(SqliteConnection connection, string table)
    {
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name;";
        command.Parameters.AddWithValue("$name", table);
        return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task MigrateAsync()
    {
        SqliteLocalDatabaseMigrator migrator = new(_databasePath);
        await migrator.MigrateAsync(CancellationToken.None);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        string? directory = Path.GetDirectoryName(_databasePath);

        if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
