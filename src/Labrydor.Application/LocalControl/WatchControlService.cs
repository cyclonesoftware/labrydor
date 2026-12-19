using Labrydor.Application.Monitoring;
using Labrydor.Application.Security;
using Labrydor.Application.Time;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.LocalControl;

/// <summary>Pauses and resumes watches on the local Agent, recording each change to the audit log.</summary>
public sealed class WatchControlService
{
    private readonly IWatchControlStore _controlStore;
    private readonly ILocalAuditWriter _auditWriter;
    private readonly IClock _clock;
    private readonly IWatchSessionManager? _watchSessions;

    public WatchControlService(
        IWatchControlStore controlStore,
        ILocalAuditWriter auditWriter,
        IClock clock,
        IWatchSessionManager? watchSessions = null)
    {
        _controlStore = controlStore ?? throw new ArgumentNullException(nameof(controlStore));
        _auditWriter = auditWriter ?? throw new ArgumentNullException(nameof(auditWriter));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _watchSessions = watchSessions;
    }

    public Task PauseAsync(WatchId watchId, string actor, CancellationToken cancellationToken)
        => SetPausedAsync(watchId, paused: true, actor, AuditActions.WatchPaused, cancellationToken);

    public Task ResumeAsync(WatchId watchId, string actor, CancellationToken cancellationToken)
        => SetPausedAsync(watchId, paused: false, actor, AuditActions.WatchResumed, cancellationToken);

    public Task<WatchControlState?> GetAsync(WatchId watchId, CancellationToken cancellationToken)
        => _controlStore.GetAsync(watchId, cancellationToken);

    public Task<IReadOnlyList<WatchControlState>> GetAllAsync(CancellationToken cancellationToken)
        => _controlStore.GetAllAsync(cancellationToken);

    private async Task SetPausedAsync(WatchId watchId, bool paused, string actor, string auditAction, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);

        await _controlStore.SetPausedAsync(watchId, paused, _clock.UtcNow, cancellationToken).ConfigureAwait(false);
        await _auditWriter
            .RecordAsync(actor, auditAction, watchId.ToString(), previousValue: null, newValue: null, cancellationToken)
            .ConfigureAwait(false);

        if (_watchSessions is not null)
        {
            if (paused)
            {
                await _watchSessions.ApplyPauseAsync(watchId, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await _watchSessions.ApplyResumeAsync(watchId, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
