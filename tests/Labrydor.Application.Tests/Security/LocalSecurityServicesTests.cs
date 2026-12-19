using Labrydor.Application.Persistence;
using Labrydor.Application.Security;
using Labrydor.Application.Tests.Reconciliation;

namespace Labrydor.Application.Tests.Security;

public sealed class LocalSecurityServicesTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AuthenticatorResolvesRoleForValidTokenAndRejectsInvalid()
    {
        InMemoryLocalCredentialStore store = new();
        Pbkdf2TokenHasher hasher = new();
        LocalCredentialService service = new(store, hasher, new RecordingAuditWriter(), new MutableClock(Now));

        string token = await service.CreateAsync("admin", LocalRole.Admin, "bootstrap", CancellationToken.None);

        LocalAuthenticator authenticator = new(store, hasher);
        LocalPrincipal? principal = await authenticator.AuthenticateAsync(token, CancellationToken.None);

        Assert.NotNull(principal);
        Assert.Equal("admin", principal!.Name);
        Assert.Equal(LocalRole.Admin, principal.Role);
        Assert.Null(await authenticator.AuthenticateAsync("not-the-token", CancellationToken.None));
        Assert.Null(await authenticator.AuthenticateAsync(null, CancellationToken.None));
    }

    [Fact]
    public async Task CredentialCreationStoresOnlyHashAndAudits()
    {
        InMemoryLocalCredentialStore store = new();
        RecordingAuditWriter audit = new();
        LocalCredentialService service = new(store, new Pbkdf2TokenHasher(), audit, new MutableClock(Now));

        string token = await service.CreateAsync("ops", LocalRole.Operator, "admin", CancellationToken.None);

        LocalCredential stored = Assert.Single(store.Credentials, credential => credential.Name == "ops");
        Assert.NotEqual(token, stored.TokenHash);
        Assert.DoesNotContain(token, stored.TokenHash, StringComparison.Ordinal);
        Assert.Contains(audit.Records, r => r.Action == AuditActions.CredentialCreated && r.Target == "ops");
    }

    [Fact]
    public async Task SecretServiceAuditsByNameNeverValue()
    {
        InMemorySecretStore secrets = new();
        RecordingAuditWriter audit = new();
        LocalSecretService service = new(secrets, audit);

        await service.SetAsync("smtp-password", "super-secret-value", "admin", CancellationToken.None);

        Assert.Equal("super-secret-value", secrets.Secrets["smtp-password"]);
        (string Actor, string Action, string Target, string? Previous, string? New) record =
            Assert.Single(audit.Records);
        Assert.Equal(AuditActions.SecretSet, record.Action);
        Assert.Equal("smtp-password", record.Target);
        Assert.Null(record.Previous);
        Assert.Null(record.New);
    }

    [Fact]
    public async Task AuditWriterRedactsKnownSecretsFromDiffs()
    {
        RecordingAuditEventStore auditStore = new();
        SecretRedactor redactor = new(new[] { "leaked-secret" });
        LocalAuditWriter writer = new(auditStore, new MutableClock(Now), redactor);

        await writer.RecordAsync("admin", "configuration.activated", "config", "old", "value leaked-secret here", CancellationToken.None);

        AuditEvent recorded = Assert.Single(auditStore.Events);
        Assert.DoesNotContain("leaked-secret", recorded.NewValue!, StringComparison.Ordinal);
        Assert.Contains(SecretRedactor.Marker, recorded.NewValue!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SecretListNeverExposesValues()
    {
        InMemorySecretStore secrets = new();
        LocalSecretService service = new(secrets, new RecordingAuditWriter());
        await service.SetAsync("a", "value-a", "admin", CancellationToken.None);
        await service.SetAsync("b", "value-b", "admin", CancellationToken.None);

        IReadOnlyList<string> names = await service.ListNamesAsync(CancellationToken.None);

        Assert.Equal(new[] { "a", "b" }, names);
    }
}
