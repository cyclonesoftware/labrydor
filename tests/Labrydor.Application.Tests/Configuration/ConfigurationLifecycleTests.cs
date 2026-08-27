using Labrydor.Application.Configuration;
using Labrydor.Domain.Configuration;

namespace Labrydor.Application.Tests.Configuration;

public sealed class ConfigurationLifecycleTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ConfigurationCanBeStagedActivatedAndReadBack()
    {
        Harness harness = Harness.Create(ManagementAuthority.Local);
        ConfigurationPackage package = ConfigurationTestFactory.Package(
            version: 1,
            watches: new[] { ConfigurationTestFactory.Watch() });

        ConfigurationStagingResult staging = await harness.Stager.StageAsync(package, CancellationToken.None);
        Assert.True(staging.Succeeded);

        ConfigurationActivationResult activation = await harness.Activator.ActivateStagedAsync(CancellationToken.None);
        Assert.True(activation.Succeeded);

        EffectiveConfiguration effective = await harness.Reader.ReadAsync(CancellationToken.None);
        Assert.True(effective.HasActiveConfiguration);
        Assert.Equal(new ConfigurationVersion(1), effective.Version);
        Assert.Single(effective.Watches);
        Assert.Equal(ManagementAuthority.Local, effective.Authority);

        StagedConfiguration? staged = await harness.Source.GetStagedConfigurationAsync(CancellationToken.None);
        Assert.Null(staged);
    }

    [Fact]
    public async Task InvalidConfigurationCannotBeStagedAndDoesNotOverwriteActive()
    {
        Harness harness = Harness.Create(ManagementAuthority.Local);

        // Seed an active configuration at version 1.
        await ActivateAsync(harness, ConfigurationTestFactory.Package(version: 1));

        // An invalid package (watch referencing a non-existent workflow) must not be staged.
        ConfigurationPackage invalid = ConfigurationTestFactory.Package(
            version: 2,
            watches: new[] { ConfigurationTestFactory.Watch(workflowId: Domain.Workflows.WorkflowId.New()) });

        ConfigurationStagingResult staging = await harness.Stager.StageAsync(invalid, CancellationToken.None);

        Assert.False(staging.Succeeded);
        Assert.Null(await harness.Source.GetStagedConfigurationAsync(CancellationToken.None));

        ActiveConfiguration? active = await harness.Source.GetActiveConfigurationAsync(CancellationToken.None);
        Assert.NotNull(active);
        Assert.Equal(new ConfigurationVersion(1), active!.Version);
    }

    [Fact]
    public async Task ActivationRejectsVersionThatDoesNotSupersedeActive()
    {
        Harness harness = Harness.Create(ManagementAuthority.Local);
        await ActivateAsync(harness, ConfigurationTestFactory.Package(version: 5));

        // Stage an older version directly through the source to exercise activation ordering.
        StagedConfiguration stale = new(ConfigurationTestFactory.Package(version: 3), Now);
        await harness.Source.SaveStagedConfigurationAsync(stale, CancellationToken.None);

        ConfigurationActivationResult activation = await harness.Activator.ActivateStagedAsync(CancellationToken.None);

        Assert.False(activation.Succeeded);
        ActiveConfiguration? active = await harness.Source.GetActiveConfigurationAsync(CancellationToken.None);
        Assert.Equal(new ConfigurationVersion(5), active!.Version);
    }

    [Fact]
    public async Task ActivationRecordsPreviousVersion()
    {
        Harness harness = Harness.Create(ManagementAuthority.Local);
        await ActivateAsync(harness, ConfigurationTestFactory.Package(version: 1));
        await ActivateAsync(harness, ConfigurationTestFactory.Package(version: 2));

        ActiveConfiguration? active = await harness.Source.GetActiveConfigurationAsync(CancellationToken.None);

        Assert.Equal(new ConfigurationVersion(2), active!.Version);
        Assert.Equal(new ConfigurationVersion(1), active.PreviousVersion);
    }

    [Fact]
    public async Task ActivationFailsWhenNothingStaged()
    {
        Harness harness = Harness.Create(ManagementAuthority.Local);

        ConfigurationActivationResult activation = await harness.Activator.ActivateStagedAsync(CancellationToken.None);

        Assert.False(activation.Succeeded);
        Assert.NotNull(activation.FailureReason);
    }

    [Fact]
    public async Task LocalAuthorityRejectsStagingEnterpriseManagedObjects()
    {
        Harness harness = Harness.Create(ManagementAuthority.Local);
        ConfigurationPackage package = ConfigurationTestFactory.Package(
            workflows: new[]
            {
                ConfigurationTestFactory.Workflow(ownership: ConfigurationObjectOwnership.EnterpriseManaged)
            });

        ConfigurationStagingResult staging = await harness.Stager.StageAsync(package, CancellationToken.None);

        Assert.False(staging.Succeeded);
        Assert.Contains(
            staging.Validation.Errors,
            error => error.Code == ConfigurationErrorCodes.StagingNotPermittedByAuthority);
    }

    [Fact]
    public async Task EnterpriseAuthorityBlocksAllLocalStaging()
    {
        Harness harness = Harness.Create(ManagementAuthority.Enterprise);
        ConfigurationPackage package = ConfigurationTestFactory.Package(
            workflows: new[] { ConfigurationTestFactory.Workflow() });

        ConfigurationStagingResult staging = await harness.Stager.StageAsync(package, CancellationToken.None);

        Assert.False(staging.Succeeded);
        Assert.Contains(
            staging.Validation.Errors,
            error => error.Code == ConfigurationErrorCodes.StagingNotPermittedByAuthority);
    }

    [Fact]
    public async Task RecoveryAuthorityPermitsLocalOwnedButNotEnterpriseManagedStaging()
    {
        Harness harness = Harness.Create(ManagementAuthority.Recovery);

        ConfigurationStagingResult localStaging = await harness.Stager.StageAsync(
            ConfigurationTestFactory.Package(workflows: new[] { ConfigurationTestFactory.Workflow() }),
            CancellationToken.None);
        Assert.True(localStaging.Succeeded);

        ConfigurationStagingResult managedStaging = await harness.Stager.StageAsync(
            ConfigurationTestFactory.Package(
                version: 2,
                workflows: new[]
                {
                    ConfigurationTestFactory.Workflow(ownership: ConfigurationObjectOwnership.EnterpriseManaged)
                }),
            CancellationToken.None);
        Assert.False(managedStaging.Succeeded);
        Assert.Contains(
            managedStaging.Validation.Errors,
            error => error.Code == ConfigurationErrorCodes.StagingNotPermittedByAuthority);
    }

    private static async Task ActivateAsync(Harness harness, ConfigurationPackage package)
    {
        StagedConfiguration staged = new(package, Now);
        await harness.Source.SaveStagedConfigurationAsync(staged, CancellationToken.None);
        ConfigurationActivationResult result = await harness.Activator.ActivateStagedAsync(CancellationToken.None);
        Assert.True(result.Succeeded);
    }

    private sealed class Harness
    {
        public required InMemoryConfigurationSource Source { get; init; }

        public required ConfigurationStager Stager { get; init; }

        public required ConfigurationActivator Activator { get; init; }

        public required EffectiveConfigurationReader Reader { get; init; }

        public static Harness Create(ManagementAuthority authority)
        {
            InMemoryConfigurationSource source = new();
            StaticManagementAuthorityProvider provider = new(authority);
            ConfigurationTestFactory.FixedClock clock = new(Now);

            return new Harness
            {
                Source = source,
                Stager = new ConfigurationStager(
                    ConfigurationTestFactory.PackageValidator(),
                    provider,
                    source,
                    clock),
                Activator = new ConfigurationActivator(source, clock),
                Reader = new EffectiveConfigurationReader(source, provider)
            };
        }
    }
}
