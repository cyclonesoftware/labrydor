using Labrydor.Application.Runtime;
using Labrydor.Domain.Nodes;

namespace Labrydor.Application.Health;

/// <summary>
/// Confirms the local process is running. A snapshot that can be computed is itself evidence the Agent
/// is not offline; deeper failure is reported by the other contributors.
/// </summary>
public sealed class RuntimeHealthContributor : IHealthContributor
{
    public const string ComponentName = "runtime";

    private readonly LabrydorRuntimeInfo _runtimeInfo;

    public RuntimeHealthContributor(LabrydorRuntimeInfo runtimeInfo)
    {
        _runtimeInfo = runtimeInfo ?? throw new ArgumentNullException(nameof(runtimeInfo));
    }

    public string Name => ComponentName;

    public Task<HealthComponentSnapshot> ContributeAsync(CancellationToken cancellationToken)
    {
        LabrydorRuntimeSnapshot runtime = _runtimeInfo.CreateSnapshot(
            Environment.MachineName,
            NodeComponent.LocalAgent,
            OperationalStatus.Healthy);

        IReadOnlyDictionary<string, long> metrics = new Dictionary<string, long>(1)
        {
            ["components"] = (long)runtime.Components
        };

        return Task.FromResult(HealthComponentSnapshot.Healthy(
            ComponentName,
            $"Agent {runtime.Version} running on {runtime.NodeName}.",
            metrics));
    }
}
