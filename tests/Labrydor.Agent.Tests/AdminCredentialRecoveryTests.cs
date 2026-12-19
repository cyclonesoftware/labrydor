using Labrydor.Application.Security;
using Labrydor.Infrastructure.Persistence;
using Labrydor.Infrastructure.Security;
using Labrydor.Infrastructure.Time;

namespace Labrydor.Agent.Tests;

public sealed class AdminCredentialRecoveryTests
{
    [Fact]
    public async Task RecoveryRevokesOldAdminCredentialsAndPreservesOtherUsers()
    {
        string path = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"), "agent.db");
        await new SqliteLocalDatabaseMigrator(path).MigrateAsync(CancellationToken.None);
        SqliteLocalCredentialStore store = new(path);
        Pbkdf2TokenHasher hasher = new();
        SqliteAuditEventStore audit = new(path);
        LocalCredentialService credentials = new(store, hasher, new LocalAuditWriter(audit, new SystemClock()), new SystemClock());
        await credentials.SetConsolePasswordAsync("admin", "old-password", LocalRole.Admin, "test", CancellationToken.None);
        string oldToken = await credentials.CreateAsync("admin", LocalRole.Admin, "test", CancellationToken.None);
        await credentials.SetConsolePasswordAsync("other", "other-password", LocalRole.Operator, "test", CancellationToken.None);
        LocalConsoleSession? oldSession = await credentials.AuthenticateConsoleSessionAsync("admin", "old-password", CancellationToken.None);
        Assert.NotNull(oldSession);

        await Assert.ThrowsAsync<ArgumentException>(() => AdminCredentialRecovery.ResetAsync(path, credentials, " ", CancellationToken.None));
        Assert.NotNull(await credentials.AuthenticateConsolePasswordAsync("admin", "old-password", CancellationToken.None));
        await AdminCredentialRecovery.ResetAsync(path, credentials, "new-password", CancellationToken.None);

        Assert.Null(await credentials.AuthenticateConsolePasswordAsync("admin", "old-password", CancellationToken.None));
        Assert.NotNull(await credentials.AuthenticateConsolePasswordAsync("admin", "new-password", CancellationToken.None));
        Assert.Null(await new LocalAuthenticator(store, hasher).AuthenticateAsync(oldToken, CancellationToken.None));
        Assert.False(await credentials.IsConsoleSessionValidAsync(oldSession.Principal, oldSession.CredentialVersion, CancellationToken.None));
        Assert.NotNull(await credentials.AuthenticateConsolePasswordAsync("other", "other-password", CancellationToken.None));
        Assert.Contains(await audit.GetRecentAsync(10, CancellationToken.None), entry => entry.Actor == "local-recovery");
    }
}
