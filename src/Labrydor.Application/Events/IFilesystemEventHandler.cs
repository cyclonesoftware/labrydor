namespace Labrydor.Application.Events;

public interface IFilesystemEventHandler
{
    Task HandleAsync(
        DurableFilesystemEvent filesystemEvent,
        CancellationToken cancellationToken);
}
