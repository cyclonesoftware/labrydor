using Labrydor.Domain.Configuration;

namespace Labrydor.Application.Configuration;

/// <summary>
/// A fixed <see cref="IManagementAuthorityProvider"/> suitable for standalone Labrydor and testing.
/// </summary>
/// <remarks>
/// The local-staging policy encodes how each authority treats locally initiated changes:
/// <list type="bullet">
/// <item><description><see cref="ManagementAuthority.Local"/>: the Local Controller owns configuration
/// and may stage <see cref="ConfigurationObjectOwnership.LocalOwned"/> objects. It cannot mint
/// Enterprise-managed objects.</description></item>
/// <item><description><see cref="ManagementAuthority.Enterprise"/>: configuration is centrally managed,
/// so locally initiated staging is not permitted for any ownership. Local tools remain useful for
/// health, history, and viewing effective configuration.</description></item>
/// <item><description><see cref="ManagementAuthority.Recovery"/>: break-glass mode re-enables local
/// staging of <see cref="ConfigurationObjectOwnership.LocalOwned"/> objects so an operator can restore
/// local operation, but it still cannot fabricate Enterprise-managed objects.</description></item>
/// </list>
/// </remarks>
public sealed class StaticManagementAuthorityProvider : IManagementAuthorityProvider
{
    public StaticManagementAuthorityProvider(ManagementAuthority authority)
    {
        Authority = authority;
    }

    public ManagementAuthority Authority { get; }

    public static StaticManagementAuthorityProvider Local { get; } = new(ManagementAuthority.Local);

    public bool CanStageLocally(ConfigurationObjectOwnership ownership) => Authority switch
    {
        ManagementAuthority.Local => ownership == ConfigurationObjectOwnership.LocalOwned,
        ManagementAuthority.Enterprise => false,
        ManagementAuthority.Recovery => ownership == ConfigurationObjectOwnership.LocalOwned,
        _ => false
    };
}
