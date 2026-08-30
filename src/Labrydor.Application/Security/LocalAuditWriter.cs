using Labrydor.Application.Persistence;
using Labrydor.Application.Time;

namespace Labrydor.Application.Security;

/// <summary>
/// Default <see cref="ILocalAuditWriter"/>. Appends to the durable audit store, stamps the time from the
/// clock, and redacts known secret values from the recorded previous/new values so a secret can never end
/// up in an audit diff.
/// </summary>
public sealed class LocalAuditWriter : ILocalAuditWriter
{
    public const string SourceName = "LocalController";

    private readonly IAuditEventStore _auditEventStore;
    private readonly IClock _clock;
    private readonly SecretRedactor _redactor;

    public LocalAuditWriter(IAuditEventStore auditEventStore, IClock clock, SecretRedactor? redactor = null)
    {
        _auditEventStore = auditEventStore ?? throw new ArgumentNullException(nameof(auditEventStore));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _redactor = redactor ?? SecretRedactor.Empty;
    }

    public async Task RecordAsync(
        string actor,
        string action,
        string target,
        string? previousValue,
        string? newValue,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentException.ThrowIfNullOrWhiteSpace(target);

        AuditEvent auditEvent = new(
            Guid.NewGuid(),
            actor,
            action,
            target,
            _redactor.RedactNullable(previousValue),
            _redactor.RedactNullable(newValue),
            _clock.UtcNow,
            SourceName);

        await _auditEventStore.AppendAsync(auditEvent, cancellationToken).ConfigureAwait(false);
    }
}
