using Labrydor.Domain.Configuration;

namespace Labrydor.Application.Configuration;

/// <summary>
/// Thread-safe in-memory <see cref="IConfigurationSource"/> for standalone operation and testing.
/// </summary>
/// <remarks>
/// Promotion is guarded so a stored active configuration is only replaced by a strictly newer version,
/// preventing an out-of-order swap from discarding a valid configuration. Durable persistence is
/// provided separately by the persistence layer.
/// </remarks>
public sealed class InMemoryConfigurationSource : IConfigurationSource
{
    private readonly object _gate = new();
    private ActiveConfiguration? _active;
    private StagedConfiguration? _staged;

    public InMemoryConfigurationSource(ActiveConfiguration? initialActive = null)
    {
        _active = initialActive;
    }

    public Task InitializeAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    public Task<ActiveConfiguration?> GetActiveConfigurationAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_active);
        }
    }

    public Task<StagedConfiguration?> GetStagedConfigurationAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_staged);
        }
    }

    public Task SaveStagedConfigurationAsync(StagedConfiguration staged, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(staged);
        lock (_gate)
        {
            _staged = staged;
        }

        return Task.CompletedTask;
    }

    public Task ClearStagedConfigurationAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _staged = null;
        }

        return Task.CompletedTask;
    }

    public Task<ActiveConfiguration> PromoteStagedConfigurationAsync(
        StagedConfiguration staged,
        DateTimeOffset activatedAtUtc,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(staged);

        lock (_gate)
        {
            ConfigurationVersion? previousVersion = _active?.Version;

            if (previousVersion is { } current && staged.Version <= current)
            {
                throw new InvalidOperationException(
                    $"Cannot activate configuration version {staged.Version} because the active version is {current}.");
            }

            ActiveConfiguration activated = new(staged.Package, activatedAtUtc, previousVersion);
            _active = activated;
            _staged = null;
            return Task.FromResult(activated);
        }
    }
}
