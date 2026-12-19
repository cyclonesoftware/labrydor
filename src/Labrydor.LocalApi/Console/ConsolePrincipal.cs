using System.Security.Claims;
using Labrydor.Application.Security;

namespace Labrydor.LocalApi.Console;

public static class ConsolePrincipal
{
    public const string CredentialVersionClaim = "labrydor:credential-version";

    public static ClaimsPrincipal Create(LocalConsoleSession session)
    {
        Claim[] claims =
        {
            new(ClaimTypes.Name, session.Principal.Name),
            new(ClaimTypes.Role, session.Principal.Role.ToString()),
            new(CredentialVersionClaim, session.CredentialVersion)
        };

        return new ClaimsPrincipal(new ClaimsIdentity(claims, LocalConsoleExtensions.AuthenticationScheme));
    }

    public static LocalPrincipal? FromClaims(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        string? name = principal.FindFirstValue(ClaimTypes.Name);
        string? role = principal.FindFirstValue(ClaimTypes.Role);

        return string.IsNullOrWhiteSpace(name) || !Enum.TryParse(role, out LocalRole parsedRole)
            ? null
            : new LocalPrincipal(name, parsedRole);
    }
}
