namespace Labrydor.Domain.Configuration;

/// <summary>
/// Identifies who owns an individual configuration object such as a Watch or Workflow.
/// </summary>
/// <remarks>
/// Ownership is separate from the Agent-wide <see cref="ManagementAuthority"/> so an Agent can
/// later expose an effective configuration composed of both locally owned and Enterprise-managed
/// objects. Standalone Labrydor creates <see cref="LocalOwned"/> objects.
/// </remarks>
public enum ConfigurationObjectOwnership
{
    /// <summary>
    /// The object was created and is managed by the Local Controller.
    /// </summary>
    LocalOwned = 1,

    /// <summary>
    /// The object is managed by a future Enterprise Controller. Public Labrydor can represent this
    /// ownership but does not centrally control such objects.
    /// </summary>
    EnterpriseManaged = 2
}
