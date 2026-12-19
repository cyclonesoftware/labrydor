using Labrydor.Application.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Labrydor.LocalApi.Console;

public abstract class ConsolePageModel : PageModel
{
    private readonly LocalRequestAuthorizer _authorizer;

    protected ConsolePageModel(LocalRequestAuthorizer authorizer)
    {
        _authorizer = authorizer ?? throw new ArgumentNullException(nameof(authorizer));
    }

    public LocalPrincipal? Principal => ConsolePrincipal.FromClaims(User);

    public IActionResult? Require(LocalPermission permission)
    {
        LocalAuthorizationResult result = _authorizer.Authorize(Principal, permission);
        if (!result.IsAuthenticated)
        {
            return RedirectToPage("/Console/Login", new { returnUrl = Request.Path + Request.QueryString });
        }

        return result.IsAuthorized ? null : RedirectToPage("/Console/Denied");
    }

    protected string Actor => Principal?.Name ?? "console";
}
