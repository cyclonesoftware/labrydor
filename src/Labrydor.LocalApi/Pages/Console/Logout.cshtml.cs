using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Labrydor.LocalApi.Pages.Console;

public sealed class LogoutModel : PageModel
{
    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync()
    {
        await HttpContext.SignOutAsync(LocalConsoleExtensions.AuthenticationScheme).ConfigureAwait(false);
        return RedirectToPage();
    }
}
