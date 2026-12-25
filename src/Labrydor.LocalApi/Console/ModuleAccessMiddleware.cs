using Labrydor.Application.Security;
using Microsoft.AspNetCore.Authentication;

namespace Labrydor.LocalApi.Console;

/// <summary>
/// Protects everything below a module's path. It checks the path rather than the endpoint's own settings, so a page
/// that forgets to require sign-in, or allows anonymous access, is still protected.
/// </summary>
internal sealed class ModuleAccessMiddleware(RequestDelegate next, ConsoleCustomization customization, LocalRequestAuthorizer authorizer)
{
    public async Task InvokeAsync(HttpContext context)
    {
        PathString path = context.Request.Path;
        if (!customization.Areas.Any(area => path.StartsWithSegments(area.Path)))
        {
            await next(context);
            return;
        }

        LocalPrincipal? principal = ConsolePrincipal.FromClaims(context.User);
        if (principal is null)
        {
            // Without an endpoint, cookie sign-in redirects. For JSON endpoints it would answer 401 instead.
            context.SetEndpoint(null);
            await context.ChallengeAsync(LocalConsoleExtensions.AuthenticationScheme);
        }
        else if (!customization.PermissionsFor(path).All(p => authorizer.Authorize(principal, p).IsAuthorized))
        {
            context.SetEndpoint(null);
            await context.ForbidAsync(LocalConsoleExtensions.AuthenticationScheme);
        }
        else
        {
            await next(context);
        }
    }
}
