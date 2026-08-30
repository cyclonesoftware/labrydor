namespace Labrydor.Application.Security;

/// <summary>
/// Records security-sensitive and configuration-change audit events for the Local Controller. Callers
/// must pass identifiers and non-secret values only; the writer additionally redacts any known secret
/// value as defense in depth.
/// </summary>
public interface ILocalAuditWriter
{
    Task RecordAsync(
        string actor,
        string action,
        string target,
        string? previousValue,
        string? newValue,
        CancellationToken cancellationToken);
}
