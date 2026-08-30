using Labrydor.PluginSdk;
using Labrydor.PluginSdk.Actions;
using Labrydor.PluginSdk.Catalog;
using Labrydor.PluginSdk.Configuration;
using Labrydor.PluginSdk.Export;
using Labrydor.PluginSdk.Health;
using Labrydor.PluginSdk.Notifications;
using Labrydor.PluginSdk.Secrets;
using Xunit;

namespace Labrydor.PluginSdk.Tests;

public sealed class CatalogCompatibilityTests
{
    [Fact]
    public async Task SampleProvidersSatisfyTheirContracts()
    {
        SampleActionProvider action = new();
        ActionOutcome outcome = await action.ExecuteAsync(
            new ActionRequest("Echo", new Dictionary<string, string>(), @"C:\in\a.txt", null, "FileCreated", @"C:\in", "corr-1", 1),
            CancellationToken.None);

        Assert.Equal(ActionOutcomeKind.Succeeded, outcome.Kind);
        Assert.Equal("Echoed", outcome.ResultCode);

        NotificationOutcome sent = await new SampleNotificationProvider()
            .SendAsync(new NotificationRequest("ops", "s", "b", NotificationSeverity.Information, new Dictionary<string, string>()), CancellationToken.None);
        Assert.True(sent.Delivered);
    }

    [Fact]
    public void CapabilityCatalogReportsAvailableAndMissingProviders()
    {
        ICapabilityCatalog catalog = new LocalCapabilityCatalog(
            actionProviders: new IWorkflowActionProvider[] { new SampleActionProvider() },
            notificationProviders: new INotificationProvider[] { new SampleNotificationProvider() },
            secretStoreProviders: Array.Empty<ISecretStoreProvider>(),
            configurationProviders: Array.Empty<ILocalConfigurationProvider>(),
            eventExportSinks: Array.Empty<IEventExportSink>(),
            healthContributors: Array.Empty<IHealthContributor>());

        Assert.True(catalog.IsAvailable(LabrydorCapability.WorkflowAction));
        Assert.True(catalog.IsAvailable(LabrydorCapability.Notification));
        Assert.False(catalog.IsAvailable(LabrydorCapability.SecretStore));

        // Every capability appears; the ones without a provider are reported as missing, no license logic.
        Assert.Equal(Enum.GetValues<LabrydorCapability>().Length, catalog.GetAll().Count);
        Assert.Equal(
            new[]
            {
                LabrydorCapability.SecretStore,
                LabrydorCapability.LocalConfiguration,
                LabrydorCapability.EventExport,
                LabrydorCapability.Health
            },
            catalog.GetMissing());

        CapabilityDescriptor descriptor = Assert.Single(catalog.Describe(LabrydorCapability.WorkflowAction).Providers);
        Assert.Equal("com.example.actions.echo", descriptor.Provider.Id);
        Assert.Equal("Echo", descriptor.Detail);
    }

    [Fact]
    public void EmptyCatalogReportsEverythingMissing()
    {
        ICapabilityCatalog catalog = new LocalCapabilityCatalog(
            Array.Empty<IWorkflowActionProvider>(),
            Array.Empty<INotificationProvider>(),
            Array.Empty<ISecretStoreProvider>(),
            Array.Empty<ILocalConfigurationProvider>(),
            Array.Empty<IEventExportSink>(),
            Array.Empty<IHealthContributor>());

        Assert.Equal(Enum.GetValues<LabrydorCapability>().Length, catalog.GetMissing().Count);
        Assert.All(catalog.GetAll(), availability => Assert.False(availability.IsAvailable));
    }

    [Fact]
    public void ExtensionCatalogListsInstalledExtensions()
    {
        IExtensionCatalog catalog = new LocalExtensionCatalog(new ILabrydorExtension[] { new SampleExtension() });

        ExtensionDescriptor extension = Assert.Single(catalog.GetInstalled());
        Assert.Equal("com.example.extension", extension.Metadata.Id);
        Assert.Single(catalog.ProvidersOf(LabrydorCapability.WorkflowAction));
        Assert.Empty(catalog.ProvidersOf(LabrydorCapability.Health));
    }
}
