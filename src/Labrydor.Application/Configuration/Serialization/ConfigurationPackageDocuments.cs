namespace Labrydor.Application.Configuration.Serialization;

/// <summary>
/// Versioned envelope stored in SQLite. <see cref="Package"/> uses the same shape as the Local API
/// request DTO so the persisted format and the HTTP contract cannot drift.
/// </summary>
public sealed record PersistedConfigurationDocument(
    int FormatVersion,
    ConfigurationPackageDocument Package);

/// <summary>
/// Public configuration package document. This is the single serialization model used by the Local API
/// request body and by durable configuration persistence.
/// </summary>
public sealed record ConfigurationPackageDocument(
    int Version,
    WatchDocument[] Watches,
    WorkflowDocument[] Workflows);

public sealed record WatchDocument(
    Guid? Id,
    string Name,
    string RootPath,
    string MonitoringMode,
    string[] EventKinds,
    Guid? WorkflowId,
    FilterDocument[]? Filters,
    string? Ownership = null);

public sealed record FilterDocument(
    string Effect,
    string Kind,
    string? Pattern,
    string? Comparison,
    long? Threshold,
    DateTimeOffset? TimestampUtc,
    string? Attribute);

public sealed record WorkflowDocument(
    Guid? Id,
    string Name,
    ActionDocument[] Actions,
    string? Ownership = null);

public sealed record ActionDocument(
    Guid? Id,
    int Order,
    string Name,
    string Kind,
    Dictionary<string, string>? Parameters);
