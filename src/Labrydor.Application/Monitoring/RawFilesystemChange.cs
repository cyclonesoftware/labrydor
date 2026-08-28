using Labrydor.Domain.Watches;

namespace Labrydor.Application.Monitoring;

/// <summary>
/// A single filesystem change as reported by a monitoring provider, before it has been
/// normalized and enqueued into the durable raw-event queue. Providers emit these from
/// notification callbacks and must do no further work themselves.
/// </summary>
public sealed record RawFilesystemChange(
    WatchId WatchId,
    FilesystemEventKind Kind,
    string Path,
    string? PreviousPath,
    DateTimeOffset ObservedAtUtc);
