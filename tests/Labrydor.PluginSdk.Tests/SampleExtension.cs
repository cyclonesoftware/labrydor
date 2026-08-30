using Labrydor.PluginSdk;
using Labrydor.PluginSdk.Actions;
using Labrydor.PluginSdk.Catalog;
using Labrydor.PluginSdk.Notifications;

namespace Labrydor.PluginSdk.Tests;

/// <summary>A sample community-style action provider implemented purely against the public SDK.</summary>
internal sealed class SampleActionProvider : IWorkflowActionProvider
{
    public ProviderMetadata Metadata { get; } = new("com.example.actions.echo", "Echo Action", "1.0.0");

    public string ActionKind => "Echo";

    public Task<ActionOutcome> ExecuteAsync(ActionRequest request, CancellationToken cancellationToken)
        => Task.FromResult(ActionOutcome.Succeeded("Echoed", request.TriggerPath));
}

/// <summary>A sample notification provider implemented purely against the public SDK.</summary>
internal sealed class SampleNotificationProvider : INotificationProvider
{
    public ProviderMetadata Metadata { get; } = new("com.example.notify.console", "Console Notifier", "1.0.0");

    public Task<NotificationOutcome> SendAsync(NotificationRequest request, CancellationToken cancellationToken)
        => Task.FromResult(NotificationOutcome.Sent());
}

/// <summary>A sample extension declaring the two capabilities it provides.</summary>
internal sealed class SampleExtension : ILabrydorExtension
{
    public ProviderMetadata Metadata { get; } = new("com.example.extension", "Example Extension", "1.0.0");

    public IReadOnlyList<LabrydorCapability> ProvidedCapabilities { get; } =
        new[] { LabrydorCapability.WorkflowAction, LabrydorCapability.Notification };
}
