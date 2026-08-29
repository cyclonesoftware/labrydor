using Labrydor.Application.Configuration;
using Labrydor.Application.Reconciliation;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Tests.Reconciliation;

public sealed class ConfigurationReconciliationTargetResolverTests
{
    [Fact]
    public async Task ResolvesTargetFromConfiguredWatchRootAndOptions()
    {
        WatchId watchId = WatchId.New();
        FakeConfigurationReader reader = new(Watch(watchId, @"C:\Incoming"));
        ReconciliationOptions options = new() { Recursive = false, MaxEntries = 42 };
        ConfigurationReconciliationTargetResolver resolver = new(reader, options);

        ReconciliationTarget? target = await resolver.ResolveAsync(watchId, CancellationToken.None);

        Assert.NotNull(target);
        Assert.Equal(@"C:\Incoming", target!.RootPath);
        Assert.False(target.Recursive);
        Assert.Equal(42, target.MaxEntries);
    }

    [Fact]
    public async Task ReturnsNullForUnknownWatch()
    {
        FakeConfigurationReader reader = new(Watch(WatchId.New(), @"C:\Incoming"));
        ConfigurationReconciliationTargetResolver resolver = new(reader, new ReconciliationOptions());

        ReconciliationTarget? target = await resolver.ResolveAsync(WatchId.New(), CancellationToken.None);

        Assert.Null(target);
    }

    private static WatchDefinition Watch(WatchId id, string rootPath)
        => new(
            id,
            "Incoming",
            rootPath,
            WatchMonitoringMode.Automatic,
            new[] { FilesystemEventKind.FileCreated },
            workflowId: null,
            ConfigurationObjectOwnership.LocalOwned);

    private sealed class FakeConfigurationReader : IEffectiveConfigurationReader
    {
        private readonly EffectiveConfiguration _configuration;

        public FakeConfigurationReader(params WatchDefinition[] watches)
        {
            _configuration = new EffectiveConfiguration(
                ManagementAuthority.Local,
                new ConfigurationVersion(1),
                watches,
                Array.Empty<WorkflowDefinition>());
        }

        public Task<EffectiveConfiguration> ReadAsync(CancellationToken cancellationToken)
            => Task.FromResult(_configuration);
    }
}
