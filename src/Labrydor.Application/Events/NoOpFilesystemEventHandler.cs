namespace Labrydor.Application.Events;

public sealed class NoOpFilesystemEventHandler : IFilesystemEventHandler
{
    public Task HandleAsync(
        DurableFilesystemEvent filesystemEvent,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filesystemEvent);
        return Task.CompletedTask;
    }
}
