using Labrydor.Application.Configuration;
using Labrydor.Application.LocalControl;
using Labrydor.Application.Security;
using Labrydor.Application.Tests.Reconciliation;
using Labrydor.Application.Tests.Security;
using Labrydor.Application.Tests.Workflows;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Tests.LocalControl;

public sealed class LocalControlServicesTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AuthorizerAllowsPermittedRoleAndForbidsOthers()
    {
        InMemoryLocalCredentialStore credentials = new();
        Pbkdf2TokenHasher hasher = new();
        LocalCredentialService credentialService = new(credentials, hasher, new RecordingAuditWriter(), new MutableClock(Now));

        string adminToken = await credentialService.CreateAsync("admin", LocalRole.Admin, "bootstrap", CancellationToken.None);
        string readOnlyToken = await credentialService.CreateAsync("viewer", LocalRole.ReadOnly, "admin", CancellationToken.None);

        LocalRequestAuthorizer authorizer = new(new LocalAuthenticator(credentials, hasher));

        Assert.True((await authorizer.AuthorizeAsync(adminToken, LocalPermission.ManageSecrets, CancellationToken.None)).IsAuthorized);

        LocalAuthorizationResult forbidden = await authorizer.AuthorizeAsync(readOnlyToken, LocalPermission.ManageSecrets, CancellationToken.None);
        Assert.True(forbidden.IsAuthenticated);
        Assert.False(forbidden.IsAuthorized);

        LocalAuthorizationResult unauthenticated = await authorizer.AuthorizeAsync("bogus", LocalPermission.ViewHealth, CancellationToken.None);
        Assert.False(unauthenticated.IsAuthenticated);
    }

    [Fact]
    public async Task WatchControlPausesAndResumesWithAudit()
    {
        InMemoryWatchControlStore store = new();
        RecordingAuditWriter audit = new();
        WatchControlService service = new(store, audit, new MutableClock(Now));
        WatchId watchId = WatchId.New();

        await service.PauseAsync(watchId, "operator", CancellationToken.None);
        Assert.True(store.States[watchId].Paused);
        Assert.Contains(audit.Records, r => r.Action == AuditActions.WatchPaused && r.Target == watchId.ToString());

        await service.ResumeAsync(watchId, "operator", CancellationToken.None);
        Assert.False(store.States[watchId].Paused);
        Assert.Contains(audit.Records, r => r.Action == AuditActions.WatchResumed);
    }

    [Fact]
    public async Task ConfigurationServiceStagesAndActivatesWithAudit()
    {
        InMemoryConfigurationSource source = new();
        StaticManagementAuthorityProvider authority = StaticManagementAuthorityProvider.Local;
        ConfigurationPackageValidator validator = new(new WatchDefinitionValidator(), new WorkflowDefinitionValidator());
        MutableClock clock = new(Now);
        RecordingAuditWriter audit = new();

        LocalConfigurationService service = new(
            new EffectiveConfigurationReader(source, authority),
            validator,
            new ConfigurationStager(validator, authority, source, clock),
            new ConfigurationActivator(source, clock),
            audit);

        ConfigurationPackage package = BuildPackage();

        ConfigurationStagingResult staged = await service.StageAsync(package, "admin", CancellationToken.None);
        Assert.True(staged.Succeeded);
        Assert.Contains(audit.Records, r => r.Action == AuditActions.ConfigurationStaged);

        ConfigurationActivationResult activated = await service.ActivateAsync("admin", CancellationToken.None);
        Assert.True(activated.Succeeded);
        Assert.Contains(audit.Records, r => r.Action == AuditActions.ConfigurationActivated);

        EffectiveConfiguration effective = await service.GetEffectiveAsync(CancellationToken.None);
        Assert.Equal(1, effective.Version!.Value.Value);
    }

    private static ConfigurationPackage BuildPackage()
    {
        WorkflowId workflowId = WorkflowId.New();
        WatchId watchId = WatchId.New();

        return new ConfigurationPackage(
            new ConfigurationVersion(1),
            new[] { WorkflowTestConfiguration.Watch(watchId, workflowId) },
            new[] { WorkflowTestConfiguration.Workflow(workflowId, WorkflowTestConfiguration.Action(1, WorkflowActionKind.WriteStructuredLog)) });
    }
}
