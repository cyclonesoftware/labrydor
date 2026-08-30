using Labrydor.Application.Configuration;
using Labrydor.Application.LocalControl;
using Labrydor.Domain.Nodes;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Health;

/// <summary>
/// Operator-paused watches are an intentional reduced-coverage state, not a failure. All configured
/// watches paused is reported as Paused; a subset is a warning so it is not mistaken for a healthy
/// full monitoring surface.
/// </summary>
public sealed class WatchControlHealthContributor : IHealthContributor
{
    public const string ComponentName = "watches";

    private readonly IEffectiveConfigurationReader _configurationReader;
    private readonly IWatchControlStore _watchControlStore;

    public WatchControlHealthContributor(
        IEffectiveConfigurationReader configurationReader,
        IWatchControlStore watchControlStore)
    {
        _configurationReader = configurationReader ?? throw new ArgumentNullException(nameof(configurationReader));
        _watchControlStore = watchControlStore ?? throw new ArgumentNullException(nameof(watchControlStore));
    }

    public string Name => ComponentName;

    public async Task<HealthComponentSnapshot> ContributeAsync(CancellationToken cancellationToken)
    {
        EffectiveConfiguration configuration = await _configurationReader.ReadAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<WatchControlState> controlStates = await _watchControlStore.GetAllAsync(cancellationToken).ConfigureAwait(false);

        HashSet<WatchId> paused = controlStates
            .Where(state => state.Paused)
            .Select(state => state.WatchId)
            .ToHashSet();

        int configured = configuration.Watches.Count;
        int pausedConfigured = configuration.Watches.Count(watch => paused.Contains(watch.Id));

        Dictionary<string, long> metrics = new(3)
        {
            ["configured"] = configured,
            ["paused"] = pausedConfigured,
            ["active"] = Math.Max(0, configured - pausedConfigured)
        };

        if (configured == 0)
        {
            return HealthComponentSnapshot.Healthy(ComponentName, "No watches are configured.", metrics);
        }

        if (pausedConfigured == 0)
        {
            return HealthComponentSnapshot.Healthy(ComponentName, $"{configured} watch(es) are active.", metrics);
        }

        if (pausedConfigured == configured)
        {
            return new HealthComponentSnapshot(
                ComponentName,
                OperationalStatus.Paused,
                "All configured watches are paused.",
                new[]
                {
                    new HealthFinding(
                        HealthFindingCodes.AllWatchesPaused,
                        OperationalStatus.Paused,
                        "Every configured watch is paused; the Agent is not monitoring filesystems.")
                },
                metrics);
        }

        return new HealthComponentSnapshot(
            ComponentName,
            OperationalStatus.Warning,
            $"{pausedConfigured} of {configured} watch(es) are paused.",
            new[]
            {
                new HealthFinding(
                    HealthFindingCodes.WatchesPaused,
                    OperationalStatus.Warning,
                    $"{pausedConfigured} of {configured} watch(es) are paused; monitoring coverage is reduced.")
            },
            metrics);
    }
}
