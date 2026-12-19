using Labrydor.Platform.Windows.Monitoring.Usn;

namespace Labrydor.Infrastructure.Tests.Monitoring.Usn;

internal sealed class FakeUsnJournalReader : IUsnJournalReader
{
    private readonly Queue<UsnJournalReadResult> _readResults = new();

    public UsnJournalVolumeState VolumeState { get; set; } = new(
        @"C:\",
        JournalId: 10,
        FirstUsn: 100,
        NextUsn: 200,
        LowestValidUsn: 100);

    public List<UsnJournalReadRequest> Requests { get; } = new();

    public Exception? ReadException { get; set; }

    public Exception? QueryException { get; set; }

    public ValueTask<UsnJournalVolumeState> QueryVolumeAsync(
        string rootPath,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (QueryException is not null)
        {
            throw QueryException;
        }

        return ValueTask.FromResult(VolumeState);
    }

    public ValueTask<UsnJournalReadResult> ReadChangesAsync(
        string rootPath,
        UsnJournalReadRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Requests.Add(request);

        if (ReadException is not null)
        {
            throw ReadException;
        }

        if (_readResults.Count == 0)
        {
            return ValueTask.FromResult(new UsnJournalReadResult(
                request.JournalId,
                request.StartUsn,
                Array.Empty<UsnJournalRecord>()));
        }

        return ValueTask.FromResult(_readResults.Dequeue());
    }

    public void Enqueue(UsnJournalReadResult result) => _readResults.Enqueue(result);
}
