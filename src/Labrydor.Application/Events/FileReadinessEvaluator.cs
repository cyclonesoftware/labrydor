using Labrydor.Application.Time;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Events;

public sealed class FileReadinessEvaluator
{
    private readonly IFileReadinessProbe _probe;
    private readonly IClock _clock;
    private readonly FileReadinessOptions _options;
    private readonly EventCorrelationOptions _correlationOptions;

    public FileReadinessEvaluator(
        IFileReadinessProbe probe,
        IClock clock,
        FileReadinessOptions options,
        EventCorrelationOptions correlationOptions)
    {
        _probe = probe;
        _clock = clock;
        _options = options;
        _correlationOptions = correlationOptions;
    }

    public async Task<FileReadinessEvaluation> EvaluateAsync(
        LogicalFilesystemEvent logicalEvent,
        CancellationToken cancellationToken,
        bool? requireExclusiveAccessOverride = null)
    {
        ArgumentNullException.ThrowIfNull(logicalEvent);

        bool requireExclusiveAccess = requireExclusiveAccessOverride ?? _options.RequireExclusiveAccess;
        DateTimeOffset now = _clock.UtcNow;
        DateTimeOffset earliestByDelay = logicalEvent.ObservedAtUtc.Add(_options.InitialDelay);

        if (now < earliestByDelay)
        {
            return Pending(now, earliestByDelay, logicalEvent, "Initial readiness delay has not elapsed.");
        }

        if (!RequiresFileProbe(logicalEvent.Kind))
        {
            return Ready(now, logicalEvent);
        }

        FileReadinessSnapshot? snapshot = await _probe
            .TryGetSnapshotAsync(logicalEvent.Path, requireExclusiveAccess, cancellationToken)
            .ConfigureAwait(false);

        if (snapshot is null)
        {
            return Pending(now, now.Add(_correlationOptions.ReadinessRetryInterval), logicalEvent, "File is not currently observable.");
        }

        if (requireExclusiveAccess && !snapshot.HasExclusiveAccess)
        {
            return PendingFromSnapshot(now, now.Add(_correlationOptions.ReadinessRetryInterval), snapshot, "File is still locked by another process.");
        }

        DateTimeOffset minimumAgeAt = snapshot.CreatedAtUtc.Add(_options.MinimumAge);
        if (now < minimumAgeAt)
        {
            return PendingFromSnapshot(now, minimumAgeAt, snapshot, "File has not reached the configured minimum age.");
        }

        DateTimeOffset quietAt = snapshot.LastWriteAtUtc.Add(_options.QuietPeriod);
        if (now < quietAt)
        {
            return PendingFromSnapshot(now, quietAt, snapshot, "File has not been quiet for the configured interval.");
        }

        if (_options.StableSizeInterval > TimeSpan.Zero)
        {
            bool sameObservedFileState =
                logicalEvent.ReadinessObservedLength == snapshot.Length
                && logicalEvent.ReadinessObservedLastWriteUtc == snapshot.LastWriteAtUtc;

            if (!sameObservedFileState || logicalEvent.ReadinessCheckedAtUtc is null)
            {
                return PendingFromSnapshot(
                    now,
                    now.Add(_options.StableSizeInterval),
                    snapshot,
                    "File size stability window has started.");
            }

            DateTimeOffset stableAt = logicalEvent.ReadinessCheckedAtUtc.Value.Add(_options.StableSizeInterval);
            if (now < stableAt)
            {
                return PendingFromSnapshot(now, stableAt, snapshot, "File size stability window has not elapsed.");
            }
        }

        return Ready(now, logicalEvent, snapshot);
    }

    private static bool RequiresFileProbe(FilesystemEventKind kind)
        => kind is FilesystemEventKind.FileCreated
            or FilesystemEventKind.FileModified
            or FilesystemEventKind.FileRenamed;

    private static FileReadinessEvaluation Ready(
        DateTimeOffset now,
        LogicalFilesystemEvent logicalEvent,
        FileReadinessSnapshot? snapshot = null)
    {
        return new FileReadinessEvaluation(
            true,
            now,
            now,
            snapshot?.Length ?? logicalEvent.ReadinessObservedLength,
            snapshot?.LastWriteAtUtc ?? logicalEvent.ReadinessObservedLastWriteUtc,
            null);
    }

    private static FileReadinessEvaluation Pending(
        DateTimeOffset now,
        DateTimeOffset nextCheckAtUtc,
        LogicalFilesystemEvent logicalEvent,
        string reason)
    {
        return new FileReadinessEvaluation(
            false,
            nextCheckAtUtc,
            now,
            logicalEvent.ReadinessObservedLength,
            logicalEvent.ReadinessObservedLastWriteUtc,
            reason);
    }

    private static FileReadinessEvaluation PendingFromSnapshot(
        DateTimeOffset now,
        DateTimeOffset nextCheckAtUtc,
        FileReadinessSnapshot snapshot,
        string reason)
    {
        return new FileReadinessEvaluation(
            false,
            nextCheckAtUtc,
            now,
            snapshot.Length,
            snapshot.LastWriteAtUtc,
            reason);
    }
}
