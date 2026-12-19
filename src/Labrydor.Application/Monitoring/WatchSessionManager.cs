using Labrydor.Application.Configuration;
using Labrydor.Application.Health;
using Labrydor.Application.LocalControl;
using Labrydor.Application.Observability;
using Labrydor.Application.Time;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Labrydor.Application.Monitoring;

/// <summary>
/// Starts, pauses, resumes, and diffs monitor sessions for the active local configuration.
/// Unchanged watches keep running. A definition change stops and restarts only that watch and
/// reports lost continuity so Plan 7 reconciliation covers the gap.
/// </summary>
public sealed class WatchSessionManager : IWatchSessionManager
{
    private readonly IConfigurationSource _configurationSource;
    private readonly IWatchControlStore _watchControlStore;
    private readonly IFilesystemMonitorSelector _monitorSelector;
    private readonly IRawFilesystemEventSink _eventSink;
    private readonly IWatchRootAccessor _rootAccessor;
    private readonly IClock _clock;
    private readonly ILogger<WatchSessionManager> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<WatchId, TrackedWatch> _watches = new();

    public WatchSessionManager(
        IConfigurationSource configurationSource,
        IWatchControlStore watchControlStore,
        IFilesystemMonitorSelector monitorSelector,
        IRawFilesystemEventSink eventSink,
        IWatchRootAccessor rootAccessor,
        IClock clock,
        ILogger<WatchSessionManager>? logger = null)
    {
        _configurationSource = configurationSource ?? throw new ArgumentNullException(nameof(configurationSource));
        _watchControlStore = watchControlStore ?? throw new ArgumentNullException(nameof(watchControlStore));
        _monitorSelector = monitorSelector ?? throw new ArgumentNullException(nameof(monitorSelector));
        _eventSink = eventSink ?? throw new ArgumentNullException(nameof(eventSink));
        _rootAccessor = rootAccessor ?? throw new ArgumentNullException(nameof(rootAccessor));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _logger = logger ?? NullLogger<WatchSessionManager>.Instance;
    }

    public async Task ApplyActiveConfigurationAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ActiveConfiguration? active = await _configurationSource
                .GetActiveConfigurationAsync(cancellationToken)
                .ConfigureAwait(false);
            IReadOnlyList<WatchDefinition> desired = active?.Package.Watches ?? Array.Empty<WatchDefinition>();
            HashSet<WatchId> paused = await LoadPausedAsync(cancellationToken).ConfigureAwait(false);

            Dictionary<WatchId, WatchDefinition> desiredById = desired.ToDictionary(watch => watch.Id);
            List<WatchId> removed = _watches.Keys.Where(id => !desiredById.ContainsKey(id)).ToList();

            foreach (WatchId watchId in removed)
            {
                await StopTrackedAsync(_watches[watchId], reportContinuityGap: false, cancellationToken)
                    .ConfigureAwait(false);
                _watches.Remove(watchId);
                _logger.LogInformation(
                    "Stopped monitor session for removed watch {WatchId}",
                    watchId);
            }

            foreach (WatchDefinition definition in desired)
            {
                bool isPaused = paused.Contains(definition.Id);
                if (!_watches.TryGetValue(definition.Id, out TrackedWatch? tracked))
                {
                    tracked = new TrackedWatch(definition, isPaused);
                    _watches[definition.Id] = tracked;
                    if (!isPaused)
                    {
                        await TryStartAsync(tracked, cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        _logger.LogInformation(
                            "Skipping monitor start for paused watch {WatchId} path {Path}",
                            definition.Id,
                            definition.RootPath);
                    }

                    continue;
                }

                bool shapeChanged = !HasSameMonitorShape(tracked.Definition, definition);
                tracked.Definition = definition;
                tracked.Paused = isPaused;

                if (shapeChanged)
                {
                    await RestartAsync(tracked, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                await ApplyPauseStateAsync(tracked, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ApplyPauseAsync(WatchId watchId, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_watches.TryGetValue(watchId, out TrackedWatch? tracked))
            {
                return;
            }

            tracked.Paused = true;
            if (tracked.Session is { } session && session.State == MonitorSessionState.Running)
            {
                await session.PauseAsync(cancellationToken).ConfigureAwait(false);
                _logger.LogInformation(
                    "Paused monitor session for watch {WatchId} path {Path}",
                    watchId,
                    tracked.Definition.RootPath);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(
                exception,
                "Failed to pause monitor session for watch {WatchId}",
                watchId);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ApplyResumeAsync(WatchId watchId, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_watches.TryGetValue(watchId, out TrackedWatch? tracked))
            {
                return;
            }

            tracked.Paused = false;
            await ApplyPauseStateAsync(tracked, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(
                exception,
                "Failed to resume monitor session for watch {WatchId}",
                watchId);
        }
        finally
        {
            _gate.Release();
        }
    }

    public IReadOnlyList<WatchSessionSnapshot> GetSnapshots()
        => _watches.Values.Select(ToSnapshot).ToList();

    public async Task StopAllAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (TrackedWatch tracked in _watches.Values)
            {
                await StopTrackedAsync(tracked, reportContinuityGap: false, cancellationToken).ConfigureAwait(false);
            }

            _watches.Clear();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task RestartAsync(TrackedWatch tracked, CancellationToken cancellationToken)
    {
        using IDisposable? scope = _logger.BeginScope(new Dictionary<string, object>
        {
            [CorrelationProperties.WatchId] = tracked.Definition.Id.ToString(),
            [CorrelationProperties.Path] = tracked.Definition.RootPath
        });

        _logger.LogInformation(
            "Restarting monitor session for watch {WatchId} path {Path} after a configuration change",
            tracked.Definition.Id,
            tracked.Definition.RootPath);

        await StopTrackedAsync(tracked, reportContinuityGap: true, cancellationToken).ConfigureAwait(false);

        if (!tracked.Paused)
        {
            await TryStartAsync(tracked, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ApplyPauseStateAsync(TrackedWatch tracked, CancellationToken cancellationToken)
    {
        if (tracked.Paused)
        {
            if (tracked.Session is { } session && session.State == MonitorSessionState.Running)
            {
                await session.PauseAsync(cancellationToken).ConfigureAwait(false);
                _logger.LogInformation(
                    "Paused monitor session for watch {WatchId} path {Path}",
                    tracked.Definition.Id,
                    tracked.Definition.RootPath);
            }

            return;
        }

        if (tracked.Session is null)
        {
            await TryStartAsync(tracked, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (tracked.Session.State == MonitorSessionState.Paused)
        {
            await tracked.Session.ResumeAsync(cancellationToken).ConfigureAwait(false);
            _logger.LogInformation(
                "Resumed monitor session for watch {WatchId} path {Path}",
                tracked.Definition.Id,
                tracked.Definition.RootPath);
        }
    }

    private async Task TryStartAsync(TrackedWatch tracked, CancellationToken cancellationToken)
    {
        WatchDefinition definition = tracked.Definition;
        using IDisposable? scope = _logger.BeginScope(new Dictionary<string, object>
        {
            [CorrelationProperties.WatchId] = definition.Id.ToString(),
            [CorrelationProperties.Path] = definition.RootPath
        });

        if (!_rootAccessor.Exists(definition.RootPath))
        {
            tracked.FaultCode = HealthFindingCodes.WatchRootUnavailable;
            tracked.FaultReason = $"Watch root '{definition.RootPath}' is not currently available.";
            await ReportContinuityAsync(
                definition.Id,
                MonitorContinuityStatus.Degraded,
                tracked.FaultReason,
                cancellationToken).ConfigureAwait(false);
            _logger.LogWarning(
                "Watch root is unavailable for watch {WatchId} path {Path}",
                definition.Id,
                definition.RootPath);
            return;
        }

        MonitorTarget target;
        try
        {
            target = MonitorTarget.ForDefinition(definition);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            tracked.FaultCode = HealthFindingCodes.WatchSessionFaulted;
            tracked.FaultReason = exception.Message;
            _logger.LogWarning(
                exception,
                "Could not build a monitor target for watch {WatchId} path {Path}",
                definition.Id,
                definition.RootPath);
            return;
        }

        IFilesystemMonitor provider;
        try
        {
            provider = _monitorSelector.Select(target);
        }
        catch (MonitorProviderNotFoundException exception)
        {
            tracked.FaultCode = HealthFindingCodes.WatchProviderUnavailable;
            tracked.FaultReason = exception.Message;
            _logger.LogWarning(
                "No monitoring provider is available for watch {WatchId} path {Path}: {Error}",
                definition.Id,
                definition.RootPath,
                exception.Message);
            return;
        }

        try
        {
            IFilesystemMonitorSession session = await provider
                .StartAsync(target, _eventSink, cancellationToken)
                .ConfigureAwait(false);
            tracked.Session = session;
            tracked.Provider = provider.Name;
            tracked.FaultCode = null;
            tracked.FaultReason = null;
            _logger.LogInformation(
                "Started monitor session for watch {WatchId} path {Path} provider {Provider}",
                definition.Id,
                definition.RootPath,
                provider.Name);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            tracked.FaultCode = HealthFindingCodes.WatchSessionFaulted;
            tracked.FaultReason = exception.Message;
            _logger.LogWarning(
                exception,
                "Failed to start monitor session for watch {WatchId} path {Path}",
                definition.Id,
                definition.RootPath);
        }
    }

    private async Task StopTrackedAsync(TrackedWatch tracked, bool reportContinuityGap, CancellationToken cancellationToken)
    {
        IFilesystemMonitorSession? session = tracked.Session;
        tracked.Session = null;
        tracked.Provider = null;

        if (session is not null)
        {
            try
            {
                await session.StopAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogWarning(
                    exception,
                    "Failed to stop monitor session for watch {WatchId}",
                    tracked.Definition.Id);
            }

            try
            {
                await session.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogWarning(
                    exception,
                    "Failed to dispose monitor session for watch {WatchId}",
                    tracked.Definition.Id);
            }
        }

        if (reportContinuityGap)
        {
            await ReportContinuityAsync(
                tracked.Definition.Id,
                MonitorContinuityStatus.Lost,
                "Watch monitor session restarted after a configuration change.",
                cancellationToken).ConfigureAwait(false);
        }
    }

    private Task ReportContinuityAsync(
        WatchId watchId,
        MonitorContinuityStatus status,
        string reason,
        CancellationToken cancellationToken)
        => _eventSink.ReportContinuityAsync(
            new MonitorContinuityReport(watchId, status, reason, _clock.UtcNow),
            cancellationToken);

    private async Task<HashSet<WatchId>> LoadPausedAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<WatchControlState> states = await _watchControlStore
            .GetAllAsync(cancellationToken)
            .ConfigureAwait(false);

        return states.Where(state => state.Paused).Select(state => state.WatchId).ToHashSet();
    }

    private static bool HasSameMonitorShape(WatchDefinition current, WatchDefinition incoming)
    {
        if (!string.Equals(current.RootPath.Trim(), incoming.RootPath.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (current.MonitoringMode != incoming.MonitoringMode)
        {
            return false;
        }

        return current.EventKinds.ToHashSet().SetEquals(incoming.EventKinds);
    }

    private static WatchSessionSnapshot ToSnapshot(TrackedWatch tracked)
        => new(
            tracked.Definition.Id,
            tracked.Definition.Name,
            tracked.Definition.RootPath,
            tracked.Paused,
            tracked.Session?.State,
            tracked.Provider,
            tracked.FaultCode,
            tracked.FaultReason);

    private sealed class TrackedWatch
    {
        public TrackedWatch(WatchDefinition definition, bool paused)
        {
            Definition = definition;
            Paused = paused;
        }

        public WatchDefinition Definition { get; set; }

        public bool Paused { get; set; }

        public IFilesystemMonitorSession? Session { get; set; }

        public string? Provider { get; set; }

        public string? FaultCode { get; set; }

        public string? FaultReason { get; set; }
    }
}
