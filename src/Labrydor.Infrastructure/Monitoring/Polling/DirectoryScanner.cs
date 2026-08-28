using Labrydor.Application.Monitoring.Polling;

namespace Labrydor.Infrastructure.Monitoring.Polling;

/// <summary>
/// Enumerates files and directories under a watch root into a snapshot. The scan is bounded by
/// a maximum entry count, tolerant of per-directory access errors, and honors cancellation. It
/// deliberately performs no diffing or event generation.
/// </summary>
internal static class DirectoryScanner
{
    public static DirectoryScanResult Scan(
        string rootPath,
        bool recursive,
        int maxEntries,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            throw new ArgumentException("Root path must not be blank.", nameof(rootPath));
        }

        if (maxEntries <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntries), maxEntries, "MaxEntries must be greater than zero.");
        }

        if (!Directory.Exists(rootPath))
        {
            return new DirectoryScanResult(RootExists: false, Bounded: false, Array.Empty<DirectorySnapshotEntry>());
        }

        List<DirectorySnapshotEntry> entries = new();
        Stack<string> pending = new();
        pending.Push(rootPath);

        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string directory = pending.Pop();

            IEnumerable<string> children;

            try
            {
                children = Directory.EnumerateFileSystemEntries(directory);
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or DirectoryNotFoundException or IOException)
            {
                // A directory that vanished or cannot be read mid-scan is skipped rather than
                // aborting the whole cycle.
                continue;
            }

            foreach (string childPath in children)
            {
                cancellationToken.ThrowIfCancellationRequested();

                DirectorySnapshotEntry? entry = DescribeEntry(childPath);

                if (entry is null)
                {
                    continue;
                }

                entries.Add(entry);

                if (entries.Count >= maxEntries)
                {
                    return new DirectoryScanResult(RootExists: true, Bounded: true, entries);
                }

                if (recursive && entry.IsDirectory)
                {
                    pending.Push(childPath);
                }
            }
        }

        return new DirectoryScanResult(RootExists: true, Bounded: false, entries);
    }

    private static DirectorySnapshotEntry? DescribeEntry(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                DirectoryInfo directoryInfo = new(path);
                return new DirectorySnapshotEntry(
                    path,
                    IsDirectory: true,
                    Length: 0,
                    LastWriteTimeUtc: directoryInfo.LastWriteTimeUtc);
            }

            FileInfo fileInfo = new(path);

            if (!fileInfo.Exists)
            {
                return null;
            }

            return new DirectorySnapshotEntry(
                path,
                IsDirectory: false,
                Length: fileInfo.Length,
                LastWriteTimeUtc: fileInfo.LastWriteTimeUtc);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }
}
