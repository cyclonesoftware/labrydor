namespace Labrydor.Application.Health;

/// <summary>One source of local health, such as the durable queue or watch reconciliation.</summary>
public interface IHealthContributor
{
    string Name { get; }

    Task<HealthComponentSnapshot> ContributeAsync(CancellationToken cancellationToken);
}
