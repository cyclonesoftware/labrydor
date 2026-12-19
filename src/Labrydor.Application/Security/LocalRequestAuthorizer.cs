namespace Labrydor.Application.Security;

/// <summary>The outcome of authorizing a request: whether the caller was authenticated and permitted.</summary>
public sealed record LocalAuthorizationResult(bool IsAuthenticated, bool IsAuthorized, LocalPrincipal? Principal)
{
    public static LocalAuthorizationResult Unauthenticated { get; } = new(false, false, null);

    public static LocalAuthorizationResult Forbidden(LocalPrincipal principal) => new(true, false, principal);

    public static LocalAuthorizationResult Allowed(LocalPrincipal principal) => new(true, true, principal);
}

/// <summary>
/// The single server-side gate the Local Controller uses for every protected operation: authenticate the
/// presented token, then check the resulting role against the required permission. Authorization is never
/// decided by the caller.
/// </summary>
public sealed class LocalRequestAuthorizer
{
    private readonly ILocalAuthenticator _authenticator;

    public LocalRequestAuthorizer(ILocalAuthenticator authenticator)
    {
        _authenticator = authenticator ?? throw new ArgumentNullException(nameof(authenticator));
    }

    public async Task<LocalAuthorizationResult> AuthorizeAsync(
        string? presentedToken,
        LocalPermission permission,
        CancellationToken cancellationToken)
    {
        LocalPrincipal? principal = await _authenticator
            .AuthenticateAsync(presentedToken, cancellationToken)
            .ConfigureAwait(false);

        if (principal is null)
        {
            return LocalAuthorizationResult.Unauthenticated;
        }

        return LocalAuthorizationPolicy.IsAuthorized(principal.Role, permission)
            ? LocalAuthorizationResult.Allowed(principal)
            : LocalAuthorizationResult.Forbidden(principal);
    }

    public LocalAuthorizationResult Authorize(LocalPrincipal? principal, LocalPermission permission)
    {
        if (principal is null)
        {
            return LocalAuthorizationResult.Unauthenticated;
        }

        return LocalAuthorizationPolicy.IsAuthorized(principal.Role, permission)
            ? LocalAuthorizationResult.Allowed(principal)
            : LocalAuthorizationResult.Forbidden(principal);
    }
}
