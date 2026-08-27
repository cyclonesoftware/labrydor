using System.Reflection;
using Labrydor.Application.Time;
using Labrydor.Domain.Nodes;

namespace Labrydor.Application.Runtime;

public sealed class LabrydorRuntimeInfo
{
    private const string ProductName = "Labrydor";
    private readonly IClock _clock;

    public LabrydorRuntimeInfo(IClock clock)
    {
        _clock = clock;
    }

    public LabrydorRuntimeSnapshot CreateSnapshot(
        string nodeName,
        NodeComponent components,
        OperationalStatus status)
    {
        return new LabrydorRuntimeSnapshot(
            ProductName,
            NormalizeNodeName(nodeName),
            ValidateComponents(components),
            status,
            GetVersion(),
            _clock.UtcNow);
    }

    private static string NormalizeNodeName(string nodeName)
    {
        if (string.IsNullOrWhiteSpace(nodeName))
        {
            throw new ArgumentException("Node name must not be blank.", nameof(nodeName));
        }

        return nodeName.Trim();
    }

    private static NodeComponent ValidateComponents(NodeComponent components)
    {
        if (components == NodeComponent.None)
        {
            throw new ArgumentException("A runtime snapshot must include at least one local component.", nameof(components));
        }

        return components;
    }

    private static string GetVersion()
    {
        return typeof(LabrydorRuntimeInfo).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion ?? "0.1.0-dev";
    }
}
