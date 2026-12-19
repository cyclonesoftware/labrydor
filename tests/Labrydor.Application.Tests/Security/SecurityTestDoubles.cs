using Labrydor.Application.Persistence;
using Labrydor.Application.Security;

namespace Labrydor.Application.Tests.Security;

internal sealed class InMemorySecretStore : ISecretStore
{
    public Dictionary<string, string> Secrets { get; } = new(StringComparer.Ordinal);

    public Task<string?> GetAsync(string name, CancellationToken cancellationToken)
        => Task.FromResult(Secrets.TryGetValue(name, out string? value) ? value : null);

    public Task SetAsync(string name, string value, CancellationToken cancellationToken)
    {
        Secrets[name] = value;
        return Task.CompletedTask;
    }

    public Task<bool> DeleteAsync(string name, CancellationToken cancellationToken)
        => Task.FromResult(Secrets.Remove(name));

    public Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<string>>(Secrets.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList());
}

internal sealed class InMemoryLocalCredentialStore : ILocalCredentialStore
{
    public List<LocalCredential> Credentials { get; } = new();

    public Task UpsertAsync(LocalCredential credential, CancellationToken cancellationToken)
    {
        Credentials.RemoveAll(existing => existing.Name == credential.Name && existing.Kind == credential.Kind);
        Credentials.Add(credential);
        return Task.CompletedTask;
    }

    public Task<bool> RemoveAsync(string name, CancellationToken cancellationToken)
        => Task.FromResult(Credentials.RemoveAll(existing => existing.Name == name) > 0);

    public Task<LocalCredential?> GetAsync(string name, CancellationToken cancellationToken)
        => Task.FromResult(Credentials.FirstOrDefault(existing => existing.Name == name));

    public Task<LocalCredential?> GetAsync(string name, LocalCredentialKind kind, CancellationToken cancellationToken)
        => Task.FromResult(Credentials.FirstOrDefault(existing => existing.Name == name && existing.Kind == kind));

    public Task<IReadOnlyList<LocalCredential>> GetAllAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<LocalCredential>>(Credentials.ToList());
}

internal sealed class RecordingAuditEventStore : IAuditEventStore
{
    public List<AuditEvent> Events { get; } = new();

    public Task AppendAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
    {
        Events.Add(auditEvent);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<AuditEvent>> GetRecentAsync(int limit, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<AuditEvent>>(Events.AsEnumerable().Reverse().Take(limit).ToList());
}

internal sealed class RecordingAuditWriter : ILocalAuditWriter
{
    public List<(string Actor, string Action, string Target, string? Previous, string? New)> Records { get; } = new();

    public Task RecordAsync(string actor, string action, string target, string? previousValue, string? newValue, CancellationToken cancellationToken)
    {
        Records.Add((actor, action, target, previousValue, newValue));
        return Task.CompletedTask;
    }
}
