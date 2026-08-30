namespace Labrydor.Application.Security;

/// <summary>
/// The local management roles for a single Agent. These are intentionally coarse; fine-grained Enterprise
/// RBAC scopes are out of scope for public core.
/// </summary>
public enum LocalRole
{
    /// <summary>Full local control, including secrets and credentials.</summary>
    Admin = 1,

    /// <summary>Manage configuration and watch state, but not secrets or credentials.</summary>
    Operator = 2,

    /// <summary>Read configuration, history, and the audit log.</summary>
    Auditor = 3,

    /// <summary>Read health, history, and configuration only.</summary>
    ReadOnly = 4
}
