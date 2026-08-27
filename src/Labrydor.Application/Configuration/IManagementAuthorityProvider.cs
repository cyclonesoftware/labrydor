using Labrydor.Domain.Configuration;

namespace Labrydor.Application.Configuration;

/// <summary>
/// Exposes the Agent's current management authority and the local-staging policy derived from it.
/// </summary>
/// <remarks>
/// The provider is the single source of truth for whether a locally initiated configuration change is
/// permitted. Public Labrydor ships a static provider; a future Enterprise integration may supply a
/// provider whose authority changes as the Agent enrolls, loses connectivity, or enters recovery.
/// </remarks>
public interface IManagementAuthorityProvider
{
    ManagementAuthority Authority { get; }

    /// <summary>
    /// Indicates whether an object with the given ownership may be created or changed by a locally
    /// initiated staging operation under the current authority.
    /// </summary>
    bool CanStageLocally(ConfigurationObjectOwnership ownership);
}
