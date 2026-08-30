namespace Labrydor.Application.Security;

/// <summary>Resolves a presented management token to a local principal, or null when it is not valid.</summary>
public interface ILocalAuthenticator
{
    Task<LocalPrincipal?> AuthenticateAsync(string? presentedToken, CancellationToken cancellationToken);
}
