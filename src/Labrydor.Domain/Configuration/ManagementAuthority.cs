namespace Labrydor.Domain.Configuration;

/// <summary>
/// Identifies which control surface is authoritative for an Agent's configuration.
/// </summary>
/// <remarks>
/// Public Labrydor implements <see cref="Local"/> and the break-glass <see cref="Recovery"/> mode.
/// <see cref="Enterprise"/> is represented so an Agent can be Enterprise-managed by a future
/// Enterprise Controller, but public Labrydor does not implement centralized enrollment or
/// desired-state transport.
/// </remarks>
public enum ManagementAuthority
{
    /// <summary>
    /// The Local Controller is authoritative. Local tools may create, edit, and activate configuration.
    /// </summary>
    Local = 1,

    /// <summary>
    /// A future Enterprise Controller is authoritative for managed configuration. Local tools remain
    /// useful for health, history, diagnostics, and viewing effective configuration.
    /// </summary>
    Enterprise = 2,

    /// <summary>
    /// Break-glass local control used when Enterprise management is unavailable or trust has been
    /// removed. Recovery operations must be explicit, audited, and must not destroy the last valid
    /// configuration.
    /// </summary>
    Recovery = 3
}
