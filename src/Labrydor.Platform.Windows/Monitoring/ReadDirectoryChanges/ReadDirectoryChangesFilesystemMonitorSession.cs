using Labrydor.Application.Monitoring;
using Labrydor.Domain.Watches;

namespace Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;

public sealed class ReadDirectoryChangesFilesystemMonitorSession : IFilesystemMonitorSession
{
    private readonly ReadDirectoryChangesScanCycle _cycle;
    private readonly WatchId _watchId;
    private readonly CancellationTokenSource _cts;
    private readonly object _stateLock = new();

    private Task _loopTask = Task.CompletedTask;

    internal ReadDirectoryChangesFilesystemMonitorSession(
        ReadDirectoryChangesScanCycle cycle,
        WatchId watchId,
        CancellationToken cancellationToken)
    {
        _cycle = cycle ?? throw new ArgumentNullException(nameof(cycle));
        _watchId = watchId;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        State = MonitorSessionState.Created;
    }

    public WatchId WatchId => _watchId;

    public MonitorSessionState State { get; private set; }

    internal void StartLoop()
    {
        State = MonitorSessionState.Running;
        _loopTask = Task.Run(() => RunLoopAsync(_cts.Token));
    }

    public Task PauseAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_stateLock)
        {
            if (State == MonitorSessionState.Running)
            {
                State = MonitorSessionState.Paused;
            }
        }

        return Task.CompletedTask;
    }

    public Task ResumeAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_stateLock)
        {
            if (State == MonitorSessionState.Paused)
            {
                State = MonitorSessionState.Running;
            }
        }

        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await ShutdownAsync().ConfigureAwait(false);
    }

    public MonitorHealthSnapshot GetHealthSnapshot() => _cycle.BuildHealthSnapshot(State);

    public async ValueTask DisposeAsync()
    {
        await ShutdownAsync().ConfigureAwait(false);
        _cts.Dispose();
    }

    private async Task ShutdownAsync()
    {
        if (!_cts.IsCancellationRequested)
        {
            await _cts.CancelAsync().ConfigureAwait(false);
        }

        await _cycle.DisposeAsync().ConfigureAwait(false);

        try
        {
            await _loopTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected on shutdown.
        }

        State = MonitorSessionState.Stopped;
    }

    private async Task RunLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            if (State == MonitorSessionState.Running)
            {
                try
                {
                    await _cycle.ExecuteAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception exception)
                {
                    _cycle.RecordFault(exception.Message);
                }
            }
            else
            {
                try
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }
}
