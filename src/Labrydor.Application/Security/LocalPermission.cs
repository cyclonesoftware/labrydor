namespace Labrydor.Application.Security;

/// <summary>Discrete permissions the Local Controller checks before performing an operation.</summary>
public enum LocalPermission
{
    ViewHealth = 1,
    ViewHistory = 2,
    ViewConfiguration = 3,
    ManageConfiguration = 4,
    PauseResumeWatch = 5,
    ExportDiagnostics = 6,
    ManageSecrets = 7,
    ViewAudit = 8,
    ManageCredentials = 9
}
