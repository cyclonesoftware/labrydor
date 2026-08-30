using Labrydor.Domain.Watches;
using Labrydor.Domain.Watches.Filtering;
using Labrydor.Domain.Workflows;

namespace Labrydor.Domain.Configuration;

/// <summary>
/// Configuration-time description of a Watch, as it appears inside a configuration package.
/// </summary>
/// <remarks>
/// This is deliberately distinct from the runtime <see cref="Watch"/> aggregate. A definition is an
/// immutable, stateless description that can be validated, staged, activated, exported, and owned by
/// either the Local Controller or a future Enterprise Controller. It carries no runtime state such as
/// the current <see cref="WatchState"/>. Structural and semantic validation is performed by the
/// Application-layer validators so multiple problems can be reported at once instead of failing on the
/// first invalid value.
/// </remarks>
public sealed record WatchDefinition
{
    public WatchDefinition(
        WatchId id,
        string name,
        string rootPath,
        WatchMonitoringMode monitoringMode,
        IReadOnlyList<FilesystemEventKind> eventKinds,
        WorkflowId? workflowId,
        ConfigurationObjectOwnership ownership,
        IReadOnlyList<WatchFilter>? filters = null)
    {
        Id = id;
        Name = name;
        RootPath = rootPath;
        MonitoringMode = monitoringMode;
        EventKinds = eventKinds;
        WorkflowId = workflowId;
        Ownership = ownership;
        Filters = filters ?? Array.Empty<WatchFilter>();
    }

    public WatchId Id { get; }

    public string Name { get; }

    public string RootPath { get; }

    public WatchMonitoringMode MonitoringMode { get; }

    public IReadOnlyList<FilesystemEventKind> EventKinds { get; }

    /// <summary>
    /// The Workflow this Watch triggers, if any. When set, package validation requires the referenced
    /// Workflow to exist in the same configuration package.
    /// </summary>
    public WorkflowId? WorkflowId { get; }

    public ConfigurationObjectOwnership Ownership { get; }

    /// <summary>
    /// Ordered include/exclude filters. An event is eligible only when the filters admit it; when the
    /// list is empty, all events for the watch are admitted.
    /// </summary>
    public IReadOnlyList<WatchFilter> Filters { get; }
}
