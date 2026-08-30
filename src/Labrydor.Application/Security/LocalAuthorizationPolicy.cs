namespace Labrydor.Application.Security;

/// <summary>
/// Maps local roles to the permissions they hold. Authorization is deny-by-default: a role is authorized
/// only for the permissions explicitly granted here.
/// </summary>
public static class LocalAuthorizationPolicy
{
    private static readonly IReadOnlyDictionary<LocalRole, IReadOnlySet<LocalPermission>> Grants =
        new Dictionary<LocalRole, IReadOnlySet<LocalPermission>>
        {
            [LocalRole.Admin] = new HashSet<LocalPermission>(Enum.GetValues<LocalPermission>()),
            [LocalRole.Operator] = new HashSet<LocalPermission>
            {
                LocalPermission.ViewHealth,
                LocalPermission.ViewHistory,
                LocalPermission.ViewConfiguration,
                LocalPermission.ManageConfiguration,
                LocalPermission.PauseResumeWatch,
                LocalPermission.ExportDiagnostics
            },
            [LocalRole.Auditor] = new HashSet<LocalPermission>
            {
                LocalPermission.ViewHealth,
                LocalPermission.ViewHistory,
                LocalPermission.ViewConfiguration,
                LocalPermission.ExportDiagnostics,
                LocalPermission.ViewAudit
            },
            [LocalRole.ReadOnly] = new HashSet<LocalPermission>
            {
                LocalPermission.ViewHealth,
                LocalPermission.ViewHistory,
                LocalPermission.ViewConfiguration
            }
        };

    public static bool IsAuthorized(LocalRole role, LocalPermission permission)
        => Grants.TryGetValue(role, out IReadOnlySet<LocalPermission>? permissions)
            && permissions.Contains(permission);
}
