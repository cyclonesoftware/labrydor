namespace Labrydor.Application.Configuration;

/// <summary>
/// Local persistence for an Agent's active and staged configuration.
/// </summary>
/// <remarks>
/// This is the storage shape for single-system, local-only configuration. Public Labrydor ships an
/// in-memory implementation; a durable SQLite-backed implementation is provided by the persistence
/// layer. The source is responsible only for storage and atomic promotion; validation and authority
/// policy live in the stager and activator so the same source can back both the Local Controller and
/// a future Enterprise integration.
/// </remarks>
public interface IConfigurationSource
{
    Task InitializeAsync(CancellationToken cancellationToken);

    Task<ActiveConfiguration?> GetActiveConfigurationAsync(CancellationToken cancellationToken);

    Task<StagedConfiguration?> GetStagedConfigurationAsync(CancellationToken cancellationToken);

    Task SaveStagedConfigurationAsync(StagedConfiguration staged, CancellationToken cancellationToken);

    Task ClearStagedConfigurationAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Atomically replaces the active configuration with the staged configuration and clears staging.
    /// </summary>
    /// <remarks>
    /// Implementations must apply this as a single transactional swap so a failure cannot leave the
    /// Agent without a valid active configuration. The staged version must be newer than the current
    /// active version; implementations reject out-of-order promotion as a defensive invariant.
    /// </remarks>
    Task<ActiveConfiguration> PromoteStagedConfigurationAsync(
        StagedConfiguration staged,
        DateTimeOffset activatedAtUtc,
        CancellationToken cancellationToken);
}
