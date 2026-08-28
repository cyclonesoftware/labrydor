using Labrydor.Domain.Watches;

namespace Labrydor.Application.Monitoring;

/// <summary>
/// A running monitor for a single watch. Created by <see cref="IFilesystemMonitor.StartAsync"/>
/// and driven through its lifecycle by the Agent runtime. Disposal must stop monitoring and
/// release any provider resources.
/// </summary>
public interface IFilesystemMonitorSession : IAsyncDisposable
{
    WatchId WatchId { get; }

    MonitorSessionState State { get; }

    Task PauseAsync(CancellationToken cancellationToken);

    Task ResumeAsync(CancellationToken cancellationToken);

    Task StopAsync(CancellationToken cancellationToken);

    MonitorHealthSnapshot GetHealthSnapshot();
}
