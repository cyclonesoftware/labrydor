using Labrydor.Application.Monitoring;
using Labrydor.Domain.Watches;

namespace Labrydor.Platform.Windows.Monitoring.Usn;

public sealed class UsnJournalFilesystemMonitorSession : IFilesystemMonitorSession
{
    private readonly UsnJournalScanCycle _cycle;
    private readonly WatchId _watchId;
    private readonly TimeSpan _interval;
    private readonly CancellationTokenSource _cts;
    private readonly object _stateLock = new();

    private Task _loopTask = Task.CompletedTask;

    internal UsnJournalFilesystemMonitorSession(
        UsnJournalScanCycle cycle,
        WatchId watchId,
        TimeSpan interval,
        CancellationToken cancellationToken)
    {
        _cycle = cycle ?? throw new ArgumentNullException(nameof(cycle));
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
