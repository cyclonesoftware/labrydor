using Labrydor.Application.Monitoring;

namespace Labrydor.Infrastructure.Monitoring;

/// <summary>Default watch-root probe using the local filesystem.</summary>
public sealed class FilesystemWatchRootAccessor : IWatchRootAccessor
{
    public bool Exists(string rootPath)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            return false;
        }

        return Directory.Exists(rootPath);
    }
}
