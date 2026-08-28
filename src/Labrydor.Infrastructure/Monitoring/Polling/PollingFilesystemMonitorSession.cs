using Labrydor.Application.Monitoring;
using Labrydor.Application.Monitoring.Polling;
using Labrydor.Domain.Watches;

namespace Labrydor.Infrastructure.Monitoring.Polling;

/// <summary>
/// A running polling monitor for one watch. It drives a <see cref="PollingScanCycle"/> on a
/// fixed interval and exposes lifecycle control and health. Pausing suspends scanning without
/// tearing down state; disposal cancels and awaits the loop.
/// </summary>
public sealed class PollingFilesystemMonitorSession : IFilesystemMonitorSession
{
    private readonly PollingScanCycle _cycle;
    private readonly WatchId _watchId;
    private readonly TimeSpan _interval;
    private readonly CancellationTokenSource _cts;
    private readonly object _stateLock = new();

    private Task _loopTask = Task.CompletedTask;

    internal PollingFilesystemMonitorSession(
        PollingScanCycle cycle,
        WatchId watchId,
        TimeSpan interval,
        CancellationToken cancellationToken)
    {
        _cycle = cycle;
        _watchId = watchId;
        _interval = interval;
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
                    // Keep monitoring across transient failures; surface the reason via health.
                    _cycle.RecordFault(exception.Message);
                }
            }

            try
            {
                await Task.Delay(_interval, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
