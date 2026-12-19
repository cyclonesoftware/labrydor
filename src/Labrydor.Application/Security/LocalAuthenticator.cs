namespace Labrydor.Application.Security;

/// <summary>
/// Authenticates a bearer token against the local credential store. Every stored credential is checked
/// with a constant-time comparison so a caller cannot distinguish "no such credential" from "wrong token"
/// by timing.
/// </summary>
public sealed class LocalAuthenticator : ILocalAuthenticator
{
    private readonly ILocalCredentialStore _credentialStore;
    private readonly ILocalTokenHasher _tokenHasher;

    public LocalAuthenticator(ILocalCredentialStore credentialStore, ILocalTokenHasher tokenHasher)
    {
        _credentialStore = credentialStore ?? throw new ArgumentNullException(nameof(credentialStore));
        _tokenHasher = tokenHasher ?? throw new ArgumentNullException(nameof(tokenHasher));
    }

    public async Task<LocalPrincipal?> AuthenticateAsync(string? presentedToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(presentedToken))
        {
            return null;
        }

        IReadOnlyList<LocalCredential> credentials = await _credentialStore
            .GetAllAsync(cancellationToken)
            .ConfigureAwait(false);

        LocalPrincipal? matched = null;

        foreach (LocalCredential credential in credentials)
        {
            if (credential.Kind != LocalCredentialKind.ApiToken)
            {
                continue;
            }

            if (_tokenHasher.Verify(presentedToken, credential.Salt, credential.TokenHash))
            {
                matched = new LocalPrincipal(credential.Name, credential.Role);
            }
        }

        return matched;
    }
}
