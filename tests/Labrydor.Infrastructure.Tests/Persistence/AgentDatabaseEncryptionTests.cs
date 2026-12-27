using System.Net;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Labrydor.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Persistence;

public sealed class AgentDatabaseEncryptionTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));

    public AgentDatabaseEncryptionTests() => Directory.CreateDirectory(_directory);

    [Theory]
    [InlineData("agent.db")]
    [InlineData("50% off #1 & more.db")]
    [InlineData("données ü 数据 'quoted';x=1.db")]
    public async Task DatabaseIsCreatedAtExactlyTheConfiguredPath(string name)
    {
        string path = Path.Combine(_directory, name);

        await new SqliteLocalDatabaseMigrator(path).MigrateAsync(CancellationToken.None);

        Assert.True(new FileInfo(path).Length > 0);
        Assert.True(await CountMigrationsAsync(path) > 0);
    }

    [Fact]
    public async Task DatabaseOnANetworkPathWorks()
    {
        string path = Path.Combine(_directory, "agent.db");
        string networkPath = $@"\\{Dns.GetHostName()}\{path[0]}$\{path[3..]}";
        if (!Directory.Exists(Path.GetDirectoryName(networkPath)))
        {
            return; // The administrative share needs elevated rights, which not every computer running the tests has.
        }

        await new SqliteLocalDatabaseMigrator(networkPath).MigrateAsync(CancellationToken.None);

        Assert.True(new FileInfo(path).Length > 0);
        Assert.True(await CountMigrationsAsync(networkPath) > 0);
    }

    [Fact]
    public async Task HalfWrittenFirstPageIsRepairedFromTheWriteAheadLog()
    {
        string source = Path.Combine(_directory, "source.db");
        await new SqliteLocalDatabaseMigrator(source).MigrateAsync(CancellationToken.None);
        string interrupted = CopyWhileOpen(source, "interrupted.db");
        Assert.True(new FileInfo(interrupted + "-wal").Length > 0);
        using (FileStream database = new(interrupted, FileMode.Open, FileAccess.Write))
        {
            database.Position = 2048;
            database.Write(new byte[2048]);
        }

        AgentDatabaseEncryption.Prepare(interrupted);

        Assert.Equal(await CountMigrationsAsync(source), await CountMigrationsAsync(interrupted));
        Assert.Empty(Directory.GetFiles(_directory, "*.check*"));
    }

    [Fact]
    public async Task WrongKeyChangesNeitherTheDatabaseNorItsWriteAheadLog()
    {
        string source = Path.Combine(_directory, "source.db");
        string other = Path.Combine(_directory, "other.db");
        await new SqliteLocalDatabaseMigrator(source).MigrateAsync(CancellationToken.None);
        await new SqliteLocalDatabaseMigrator(other).MigrateAsync(CancellationToken.None);
        string stopped = CopyWhileOpen(source, "stopped.db");
        File.Copy(other + ".key", stopped + ".key", overwrite: true);
        byte[] database = File.ReadAllBytes(stopped);
        byte[] log = File.ReadAllBytes(stopped + "-wal");
        Assert.NotEmpty(log);

        Assert.False(AgentDatabaseEncryption.CanOpen(stopped));
        AgentDatabaseUnreadableException exception =
            Assert.Throws<AgentDatabaseUnreadableException>(() => AgentDatabaseEncryption.Prepare(stopped));

        Assert.Contains(stopped, exception.Message, StringComparison.Ordinal);
        Assert.Equal(database, File.ReadAllBytes(stopped));
        Assert.Equal(log, File.ReadAllBytes(stopped + "-wal"));
        Assert.Empty(Directory.GetFiles(_directory, "*.check*"));
    }

    [Fact]
    public async Task DatabaseInUseCanBePreparedAgain()
    {
        string path = Path.Combine(_directory, "agent.db");
        SqliteLocalDatabaseMigrator migrator = new(path);
        await migrator.MigrateAsync(CancellationToken.None);
        using CancellationTokenSource stop = new();
        Task writer = Task.Run(async () =>
        {
            await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(path);
            await connection.OpenAsync();
            await using SqliteCommand command = connection.CreateCommand();
            for (int i = 0; !stop.IsCancellationRequested; i++)
            {
                command.CommandText = $"CREATE TABLE extra_{i} (id INTEGER); PRAGMA wal_checkpoint(PASSIVE);";
                await command.ExecuteNonQueryAsync();
            }
        });

        for (int i = 0; i < 100; i++)
        {
            await migrator.MigrateAsync(CancellationToken.None);
        }

        await stop.CancelAsync();
        await writer;
        Assert.Empty(Directory.GetFiles(_directory, "*.check*"));
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public async Task ReplacedKeyFileKeepsTheServiceButNotOtherUsers()
    {
        string path = Path.Combine(_directory, "agent.db");
        await new SqliteLocalDatabaseMigrator(path).MigrateAsync(CancellationToken.None);
        SecurityIdentifier service = new("S-1-5-80-1545953630-1307764831-1952911599-2801967123-2045619107");
        SecurityIdentifier users = new(WellKnownSidType.BuiltinUsersSid, null);
        FileInfo keyFile = new(path + ".key");
        FileSecurity security = keyFile.GetAccessControl(AccessControlSections.Access);
        security.AddAccessRule(new FileSystemAccessRule(service, FileSystemRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(users, FileSystemRights.Read, AccessControlType.Allow));
        keyFile.SetAccessControl(security);

        string recoveryKey = new AgentDatabaseRecovery(path).Create();
        AssertAccess();
        AgentDatabaseRecovery.Recover(path, recoveryKey);
        AssertAccess();

        void AssertAccess()
        {
            IdentityReference[] allowed = [.. new FileInfo(path + ".key").GetAccessControl(AccessControlSections.Access)
                .GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Select(rule => rule.IdentityReference)];
            Assert.Contains(service, allowed);
            Assert.DoesNotContain(users, allowed);
        }
    }

    [Fact]
    public void UnfinishedKeyFileOfAnInterruptedFirstStartIsReplaced()
    {
        string path = Path.Combine(_directory, "agent.db");
        File.WriteAllText(path + ".key.tmp", "{");

        AgentDatabaseEncryption.Prepare(path);

        Assert.True(File.Exists(path + ".key"));
        Assert.False(File.Exists(path + ".key.tmp"));
    }

    [Fact]
    public void KeyFileFromANewerVersionIsKept()
    {
        string path = Path.Combine(_directory, "agent.db");
        File.WriteAllText(path + ".key", """{"version":2,"somethingNew":true}""");

        AgentDatabaseUnreadableException exception =
            Assert.Throws<AgentDatabaseUnreadableException>(() => AgentDatabaseEncryption.Prepare(path));

        Assert.Contains("newer version", exception.Message, StringComparison.Ordinal);
        Assert.Equal("""{"version":2,"somethingNew":true}""", File.ReadAllText(path + ".key"));
    }

    [Fact]
    public async Task TemporaryDataStaysInMemory()
    {
        string path = Path.Combine(_directory, "agent.db");
        await new SqliteLocalDatabaseMigrator(path).MigrateAsync(CancellationToken.None);
        await using SqliteConnection connection = AgentDatabaseReader.Open(path);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT sqlite_compileoption_used('TEMP_STORE=2');";

        Assert.Equal(1L, await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task FailureMessagesNeverContainTheKey()
    {
        string original = Path.Combine(_directory, "original.db");
        await new SqliteLocalDatabaseMigrator(original).MigrateAsync(CancellationToken.None);
        string path = Path.Combine(_directory, "damaged.db");
        File.Copy(original + ".key", path + ".key");
        string key = AgentDatabaseKeyFile.TryRead(path)!;
        File.WriteAllBytes(path, Encoding.ASCII.GetBytes(new string('x', 8192)));

        AgentDatabaseUnreadableException prepared =
            Assert.Throws<AgentDatabaseUnreadableException>(() => AgentDatabaseEncryption.Prepare(path));
        SqliteException opened = Assert.Throws<SqliteException>(() => AgentDatabaseReader.Open(path));

        Assert.DoesNotContain(key, prepared.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(key, opened.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, recursive: true);
    }

    /// <summary>Copies the files as a killed Agent leaves them: with changes that are only in the write-ahead log.</summary>
    private string CopyWhileOpen(string source, string name)
    {
        string target = Path.Combine(_directory, name);
        using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(source);
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version = 7;";
        command.ExecuteNonQuery();
        foreach (string suffix in new[] { "", "-wal", ".key" })
        {
            using FileStream from = new(source + suffix, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using FileStream to = File.Create(target + suffix);
            from.CopyTo(to);
        }

        return target;
    }

    private static async Task<long> CountMigrationsAsync(string path)
    {
        await using SqliteConnection connection = AgentDatabaseReader.Open(path);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM schema_migrations;";
        return (long)(await command.ExecuteScalarAsync())!;
    }
}
