namespace Labrydor.PluginSdk;

/// <summary>
/// The categories of extension point Labrydor exposes. A capability is "available" when at least one
/// provider is registered for it; availability is a pure count of providers and carries no licensing or
/// entitlement meaning.
/// </summary>
public enum LabrydorCapability
{
    /// <summary>Executes a kind of workflow action.</summary>
    WorkflowAction = 1,

    /// <summary>Delivers a notification to an external destination.</summary>
    Notification = 2,

    /// <summary>Stores and retrieves local secrets.</summary>
    SecretStore = 3,

    /// <summary>Supplies local configuration.</summary>
    LocalConfiguration = 4,

    /// <summary>Exports events to an external sink.</summary>
    EventExport = 5,

    /// <summary>Contributes to the local health report.</summary>
    Health = 6
}
