using Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;

namespace Labrydor.Infrastructure.Tests.Monitoring.ReadDirectoryChanges;

internal sealed class FakeReadDirectoryChangesReaderFactory : IReadDirectoryChangesReaderFactory
{
    public FakeReadDirectoryChangesReader Reader { get; } = new();

    public int OpenCount { get; private set; }

    public IReadDirectoryChangesReader Open(string rootPath)
    {
        OpenCount++;
        return Reader;
    }
}

internal sealed class FakeReadDirectoryChangesReader : IReadDirectoryChangesReader
{
    private readonly Queue<ReadDirectoryChangesReadResult> _results = new();

    public List<ReadDirectoryChangesReadRequest> Requests { get; } = new();

    public Exception? Exception { get; set; }

    public bool Disposed { get; private set; }

    public ValueTask<ReadDirectoryChangesReadResult> ReadAsync(
        ReadDirectoryChangesReadRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Requests.Add(request);

        if (Exception is not null)
        {
            throw Exception;
        }

        return ValueTask.FromResult(_results.Count == 0
            ? new ReadDirectoryChangesReadResult(Overflowed: false, Array.Empty<ReadDirectoryChangesNotification>())
            : _results.Dequeue());
    }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        return ValueTask.CompletedTask;
    }

    public void Enqueue(ReadDirectoryChangesReadResult result) => _results.Enqueue(result);
}
