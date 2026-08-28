using Labrydor.Application.Events;

namespace Labrydor.Application.Monitoring;

/// <summary>
/// Adapts a provider-native <see cref="RawFilesystemChange"/> into the durable-queue
/// ingestion shape (<see cref="NewFilesystemEvent"/>). Keeping this mapping in one place
/// isolates providers from the durable-store contract and its normalization rules.
/// </summary>
public static class RawFilesystemEventAdapter
{
    public static NewFilesystemEvent ToNewFilesystemEvent(RawFilesystemChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        return new NewFilesystemEvent(
            change.WatchId,
            change.Kind,
            change.Path,
            change.PreviousPath,
            change.ObservedAtUtc);
    }
}
