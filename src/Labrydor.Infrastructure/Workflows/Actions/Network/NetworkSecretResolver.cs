using Labrydor.Application.Security;

namespace Labrydor.Infrastructure.Workflows.Actions.Network;

/// <summary>
/// Resolves an action parameter that may be a <c>secret://name</c> reference into its value using the
/// secret store, and tracks the resolved secret values so they can be redacted from results. A literal
/// (non-reference) value is returned as-is but is still tracked when it came from a credential parameter.
/// </summary>
internal sealed class NetworkSecretResolver
{
    private readonly ISecretStore _secretStore;
    private readonly List<string> _resolvedSecrets = new();

    public NetworkSecretResolver(ISecretStore secretStore)
    {
        _secretStore = secretStore ?? throw new ArgumentNullException(nameof(secretStore));
    }

    public IReadOnlyList<string> ResolvedSecrets => _resolvedSecrets;

    public SecretRedactor CreateRedactor() => new(_resolvedSecrets);

    /// <summary>
    /// Resolves <paramref name="parameterValue"/>. Returns (value, error): a missing referenced secret is an
    /// error; a null parameter yields (null, null). When <paramref name="treatAsSecret"/> is set, a literal
    /// value is also tracked for redaction.
    /// </summary>
    public async Task<(string? Value, string? Error)> ResolveAsync(
        string? parameterValue,
        bool treatAsSecret,
        CancellationToken cancellationToken)
    {
        if (parameterValue is null)
        {
            return (null, null);
        }

        if (SecretReference.TryParse(parameterValue, out SecretReference reference))
        {
            string? value = await _secretStore.GetAsync(reference.Name, cancellationToken).ConfigureAwait(false);
            if (value is null)
            {
                return (null, $"secret '{reference.Name}' was not found in the local secret store");
            }

            _resolvedSecrets.Add(value);
            return (value, null);
        }

        if (treatAsSecret)
        {
            _resolvedSecrets.Add(parameterValue);
        }

        return (parameterValue, null);
    }
}
