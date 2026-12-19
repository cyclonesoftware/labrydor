using Labrydor.Domain.Watches;

namespace Labrydor.Application.Monitoring;

/// <summary>
/// Owns running monitor sessions for the local Agent. It diffs active configuration against the
/// running set, respects pause/resume, and treats a session restart as a continuity gap so
/// reconciliation can recover changes missed between stop and start.
/// </summary>
public interface IWatchSessionManager
{
    Task ApplyActiveConfigurationAsync(CancellationToken cancellationToken);

    Task ApplyPauseAsync(WatchId watchId, CancellationToken cancellationToken);

    Task ApplyResumeAsync(WatchId watchId, CancellationToken cancellationToken);

    IReadOnlyList<WatchSessionSnapshot> GetSnapshots();

    Task StopAllAsync(CancellationToken cancellationToken);
}
