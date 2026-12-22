using Labrydor.Application.Observability;
using Labrydor.Application.Time;
using Labrydor.Domain.Watches;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Labrydor.Application.Events;

public sealed class FilesystemEventCorrelationHandler : IFilesystemEventHandler
{
    private readonly ILogicalFilesystemEventStore _logicalEventStore;
    private readonly IClock _clock;
    private readonly EventCorrelationOptions _options;
    private readonly FileReadinessOptions _readinessOptions;
    private readonly ILogger<FilesystemEventCorrelationHandler> _logger;

    public FilesystemEventCorrelationHandler(
        ILogicalFilesystemEventStore logicalEventStore,
        IClock clock,
        EventCorrelationOptions options,
        FileReadinessOptions readinessOptions,
        ILogger<FilesystemEventCorrelationHandler>? logger = null)
    {
        _logicalEventStore = logicalEventStore;
        _clock = clock;
        _options = options;
        _readinessOptions = readinessOptions;
        _logger = logger ?? NullLogger<FilesystemEventCorrelationHandler>.Instance;
    }

    public async Task HandleAsync(
        DurableFilesystemEvent filesystemEvent,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filesystemEvent);

        using IDisposable? scope = _logger.BeginScope(CorrelationScope.ForRawEvent(filesystemEvent));

        // A recovered claim may already have completed correlation before the old process stopped.
        // Never reset a Ready/Dispatched logical event or correlate the same input a second time.
        LogicalFilesystemEvent? associated = await _logicalEventStore
            .GetBySourceRawEventIdAsync(filesystemEvent.Id, cancellationToken).ConfigureAwait(false);
        if (associated is not null)
        {
            await _logicalEventStore.SaveCorrelationAsync(associated, filesystemEvent.Id, _clock.UtcNow,
                cancellationToken).ConfigureAwait(false);
            return;
        }

        string correlationKey = CreateCorrelationKey(filesystemEvent.Path);
        LogicalFilesystemEvent? existing = await _logicalEventStore
            .GetPendingByCorrelationKeyAsync(filesystemEvent.WatchId, correlationKey, cancellationToken)
            .ConfigureAwait(false);

        LogicalFilesystemEvent logicalEvent = existing is null
            ? CreateNew(filesystemEvent, correlationKey)
            : Coalesce(existing, filesystemEvent);

        await _logicalEventStore
            .SaveCorrelationAsync(logicalEvent, filesystemEvent.Id, _clock.UtcNow, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            _logger.LogInformation(
                "Correlated raw event {RawEventId} to new logical event {LogicalEventId} with correlation {CorrelationId} for watch {WatchId} path {Path}",
                filesystemEvent.Id,
                logicalEvent.Id,
                logicalEvent.CorrelationId,
                filesystemEvent.WatchId,
                filesystemEvent.Path);
        }
        else
        {
            _logger.LogInformation(
                "Coalesced raw event {RawEventId} into logical event {LogicalEventId} with correlation {CorrelationId} for watch {WatchId} path {Path}",
                filesystemEvent.Id,
                logicalEvent.Id,
                logicalEvent.CorrelationId,
                filesystemEvent.WatchId,
                filesystemEvent.Path);
        }
    }

    private LogicalFilesystemEvent CreateNew(
        DurableFilesystemEvent filesystemEvent,
        string correlationKey)
    {
        LogicalFilesystemEventId id = LogicalFilesystemEventId.New();
        DateTimeOffset readyAtUtc = CalculateNextReadinessCheck(filesystemEvent.ObservedAtUtc);

        return new LogicalFilesystemEvent(
            id,
            filesystemEvent.Id,
            filesystemEvent.WatchId,
            filesystemEvent.Kind,
            filesystemEvent.Path,
            filesystemEvent.PreviousPath,
            filesystemEvent.ObservedAtUtc,
            readyAtUtc,
            LogicalFilesystemEventStatus.Pending,
            correlationKey,
            id.ToString());
    }

    private LogicalFilesystemEvent Coalesce(
        LogicalFilesystemEvent existing,
        DurableFilesystemEvent filesystemEvent)
    {
        DateTimeOffset observedAtUtc = filesystemEvent.ObservedAtUtc > existing.ObservedAtUtc
            ? filesystemEvent.ObservedAtUtc
            : existing.ObservedAtUtc;

        DateTimeOffset readyAtUtc = Max(
            existing.ReadyAtUtc,
            CalculateNextReadinessCheck(observedAtUtc));

        return existing with
        {
            RawEventId = filesystemEvent.Id,
            Kind = CoalesceKind(existing.Kind, filesystemEvent.Kind),
            Path = filesystemEvent.Path,
            PreviousPath = filesystemEvent.PreviousPath ?? existing.PreviousPath,
            ObservedAtUtc = observedAtUtc,
            ReadyAtUtc = readyAtUtc,
            Status = LogicalFilesystemEventStatus.Pending,
            ReadinessCheckedAtUtc = null,
            ReadinessObservedLength = null,
            ReadinessObservedLastWriteUtc = null,
            ReadinessAttempts = 0,
            ReadinessLastError = null
        };
    }

    private DateTimeOffset CalculateNextReadinessCheck(DateTimeOffset observedAtUtc)
        => Max(
            observedAtUtc.Add(_readinessOptions.InitialDelay),
            _clock.UtcNow.Add(_options.DebounceWindow));

    private static FilesystemEventKind CoalesceKind(
        FilesystemEventKind existing,
        FilesystemEventKind incoming)
    {
        if (IsDeleted(incoming))
        {
            return incoming;
        }

        if (IsDeleted(existing))
        {
            return existing;
        }

        if (IsRenamed(existing) && IsModified(incoming))
        {
            return existing;
        }

        if (IsRenamed(incoming) || IsRenamed(existing))
        {
            return incoming;
        }

        if (IsCreated(existing) && IsModified(incoming))
        {
            return existing;
        }

        if (IsCreated(incoming) && IsModified(existing))
        {
            return incoming;
        }

        return incoming;
    }

    private static bool IsCreated(FilesystemEventKind kind)
        => kind is FilesystemEventKind.FileCreated or FilesystemEventKind.DirectoryCreated;

    private static bool IsModified(FilesystemEventKind kind)
        => kind is FilesystemEventKind.FileModified or FilesystemEventKind.DirectoryModified;

    private static bool IsDeleted(FilesystemEventKind kind)
        => kind is FilesystemEventKind.FileDeleted or FilesystemEventKind.DirectoryDeleted;

    private static bool IsRenamed(FilesystemEventKind kind)
        => kind is FilesystemEventKind.FileRenamed or FilesystemEventKind.DirectoryRenamed;

    private static DateTimeOffset Max(DateTimeOffset left, DateTimeOffset right)
        => left >= right ? left : right;

    private static string CreateCorrelationKey(string path)
        => path.Trim().Replace('/', '\\').ToUpperInvariant();
}
