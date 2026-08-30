namespace Labrydor.PluginSdk.Export;

/// <summary>
/// An SDK-neutral event to export. It carries the identifiers and correlation needed to forward Labrydor
/// activity to an external system (SIEM, message bus, data lake) without exposing internal types.
/// </summary>
public sealed record ExportedEvent(
    string EventId,
    string EventType,
    string WatchId,
    string? CorrelationId,
    string Path,
    DateTimeOffset OccurredAtUtc,
    IReadOnlyDictionary<string, string> Properties);

/// <summary>
/// A sink that forwards events to an external destination. The host tracks export progress durably, so a
/// sink only needs to deliver a batch and throw on failure to have it retried; it must be safe to
/// receive the same event more than once (at-least-once delivery).
/// </summary>
public interface IEventExportSink : ILabrydorProvider
{
    Task ExportAsync(IReadOnlyList<ExportedEvent> events, CancellationToken cancellationToken);
}
