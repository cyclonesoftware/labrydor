namespace Labrydor.Application.Persistence;

public interface IAuditEventStore
{
    Task AppendAsync(
        AuditEvent auditEvent,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<AuditEvent>> GetRecentAsync(
        int limit,
        CancellationToken cancellationToken);
}
