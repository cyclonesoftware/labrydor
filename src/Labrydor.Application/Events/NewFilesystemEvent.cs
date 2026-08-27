using Labrydor.Domain.Watches;

namespace Labrydor.Application.Events;

public sealed record NewFilesystemEvent(
    WatchId WatchId,
    FilesystemEventKind Kind,
    string Path,
    string? PreviousPath,
    DateTimeOffset ObservedAtUtc)
{
    public string Path { get; init; } = NormalizePath(Path);

    public string? PreviousPath { get; init; } = string.IsNullOrWhiteSpace(PreviousPath)
        ? null
        : PreviousPath.Trim();

    private static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Filesystem event path must not be blank.", nameof(path));
        }

        return path.Trim();
    }
}
