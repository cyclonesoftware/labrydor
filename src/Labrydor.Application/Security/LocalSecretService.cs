namespace Labrydor.Application.Security;

/// <summary>
/// Manages local secrets with auditing. Setting or deleting a secret is audited by name only — the value
/// is never passed to the audit writer, logs, or API responses. Reading a raw value is deliberately not
/// exposed here; only action executors resolve values through <see cref="ISecretStore"/>.
/// </summary>
public sealed class LocalSecretService
{
    private readonly ISecretStore _secretStore;
    private readonly ILocalAuditWriter _auditWriter;

    public LocalSecretService(ISecretStore secretStore, ILocalAuditWriter auditWriter)
    {
        _secretStore = secretStore ?? throw new ArgumentNullException(nameof(secretStore));
        _auditWriter = auditWriter ?? throw new ArgumentNullException(nameof(auditWriter));
    }

    public async Task SetAsync(string name, string value, string actor, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrEmpty(value);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);

        await _secretStore.SetAsync(name, value, cancellationToken).ConfigureAwait(false);
        await _auditWriter
            .RecordAsync(actor, AuditActions.SecretSet, name, previousValue: null, newValue: null, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<bool> DeleteAsync(string name, string actor, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);

        bool deleted = await _secretStore.DeleteAsync(name, cancellationToken).ConfigureAwait(false);

        if (deleted)
        {
            await _auditWriter
                .RecordAsync(actor, AuditActions.SecretDeleted, name, previousValue: null, newValue: null, cancellationToken)
                .ConfigureAwait(false);
        }

        return deleted;
    }

    public Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken)
        => _secretStore.ListNamesAsync(cancellationToken);
}
