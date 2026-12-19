using Labrydor.Application.Configuration;
using Labrydor.Application.Time;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;
using Labrydor.Infrastructure.Configuration;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Configuration;

public sealed class SqliteConfigurationSourceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 9, 4, 15, 0, 0, TimeSpan.Zero);

    private readonly string _databasePath;

    public SqliteConfigurationSourceTests()
    {
        string directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _databasePath = Path.Combine(directory, "agent.db");
    }

    [Fact]
    public async Task StageAndActivateSurviveStoreRecreation()
    {
        SqliteConfigurationSource first = await CreateSourceAsync();
        ConfigurationPackage package = Package(version: 1, withContent: true);

        await first.SaveStagedConfigurationAsync(new StagedConfiguration(package, Now), CancellationToken.None);
        ActiveConfiguration activated = await first.PromoteStagedConfigurationAsync(
            new StagedConfiguration(package, Now),
            Now.AddMinutes(1),
            CancellationToken.None);

        SqliteConfigurationSource second = new(_databasePath);
        ActiveConfiguration? restored = await second.GetActiveConfigurationAsync(CancellationToken.None);
        StagedConfiguration? staged = await second.GetStagedConfigurationAsync(CancellationToken.None);

        Assert.Equal(package.Version, activated.Version);
        Assert.NotNull(restored);
        Assert.Equal(package.Version, restored.Version);
        Assert.Equal(package.Watches[0].Id, restored.Package.Watches[0].Id);
        Assert.Equal(package.Workflows[0].Actions[0].Id, restored.Package.Workflows[0].Actions[0].Id);
        Assert.Null(staged);
        Assert.Null(restored.PreviousVersion);
    }

    [Fact]
    public async Task OutOfOrderPromotionLeavesActiveConfigurationUnchanged()
    {
        SqliteConfigurationSource source = await CreateSourceAsync();
        ConfigurationPackage v2 = Package(version: 2);
        await source.PromoteStagedConfigurationAsync(new StagedConfiguration(v2, Now), Now, CancellationToken.None);

        ConfigurationPackage v1 = Package(version: 1);
        StagedConfiguration stale = new(v1, Now.AddMinutes(1));
        await source.SaveStagedConfigurationAsync(stale, CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => source.PromoteStagedConfigurationAsync(stale, Now.AddMinutes(2), CancellationToken.None));

        ActiveConfiguration? active = await source.GetActiveConfigurationAsync(CancellationToken.None);
        StagedConfiguration? staged = await source.GetStagedConfigurationAsync(CancellationToken.None);

        Assert.Equal(new ConfigurationVersion(2), active!.Version);
        Assert.Equal(new ConfigurationVersion(1), staged!.Version);
    }

    [Fact]
    public async Task ActivatorRefusalDoesNotReplaceTheLastActivePackage()
    {
        SqliteConfigurationSource source = await CreateSourceAsync();
        ConfigurationActivator activator = new(source, new FixedClock(Now));

        ConfigurationPackage v5 = Package(version: 5);
        await source.PromoteStagedConfigurationAsync(new StagedConfiguration(v5, Now), Now, CancellationToken.None);
        await source.SaveStagedConfigurationAsync(new StagedConfiguration(Package(version: 3), Now), CancellationToken.None);

        ConfigurationActivationResult result = await activator.ActivateStagedAsync(CancellationToken.None);

        Assert.False(result.Succeeded);
        ActiveConfiguration? active = await source.GetActiveConfigurationAsync(CancellationToken.None);
        Assert.Equal(new ConfigurationVersion(5), active!.Version);
        Assert.NotNull(await source.GetStagedConfigurationAsync(CancellationToken.None));
    }

    [Fact]
    public async Task PromotionRecordsPreviousVersionAndClearsStaging()
    {
        SqliteConfigurationSource source = await CreateSourceAsync();
        await source.PromoteStagedConfigurationAsync(
            new StagedConfiguration(Package(version: 1), Now),
            Now,
            CancellationToken.None);

        ActiveConfiguration second = await source.PromoteStagedConfigurationAsync(
            new StagedConfiguration(Package(version: 2), Now),
            Now.AddMinutes(1),
            CancellationToken.None);

        Assert.Equal(new ConfigurationVersion(2), second.Version);
        Assert.Equal(new ConfigurationVersion(1), second.PreviousVersion);
        Assert.Null(await source.GetStagedConfigurationAsync(CancellationToken.None));
    }

    private static ConfigurationPackage Package(long version, bool withContent = false)
    {
        if (!withContent)
        {
            return new ConfigurationPackage(new ConfigurationVersion(version), Array.Empty<WatchDefinition>(), Array.Empty<WorkflowDefinition>());
        }

        WorkflowId workflowId = WorkflowId.New();
        return new ConfigurationPackage(
            new ConfigurationVersion(version),
            new[]
            {
                new WatchDefinition(
                    WatchId.New(),
                    "Incoming",
                    @"C:\Incoming",
                    WatchMonitoringMode.Automatic,
                    new[] { FilesystemEventKind.FileCreated },
                    workflowId,
                    ConfigurationObjectOwnership.LocalOwned)
            },
            new[]
            {
                new WorkflowDefinition(
                    workflowId,
                    "Import",
                    new[] { new WorkflowActionDefinition(WorkflowActionId.New(), 1, "Copy", WorkflowActionKind.CopyFile) },
                    ConfigurationObjectOwnership.LocalOwned)
            });
    }

    private async Task<SqliteConfigurationSource> CreateSourceAsync()
    {
        SqliteConfigurationSource source = new(_databasePath);
        await source.InitializeAsync(CancellationToken.None);
        return source;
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

    private sealed class FixedClock : IClock
    {
        public FixedClock(DateTimeOffset utcNow) => UtcNow = utcNow;

        public DateTimeOffset UtcNow { get; }
    }
}
