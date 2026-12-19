namespace Labrydor.Application.Monitoring;

/// <summary>Probes whether a watch root is currently available without leaking filesystem APIs into callers.</summary>
public interface IWatchRootAccessor
{
    bool Exists(string rootPath);
}
