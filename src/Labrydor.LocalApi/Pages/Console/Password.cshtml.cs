using Labrydor.Application.Security;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace Labrydor.LocalApi.Pages.Console;

/// <summary>Lets every signed-in user change their own password.</summary>
public sealed class PasswordModel(LocalRequestAuthorizer authorizer, LocalUserService users) : ConsolePageModel(authorizer)
{
    [BindProperty]
    public string? CurrentPassword { get; set; }

    [BindProperty]
    public string? NewPassword { get; set; }

    [BindProperty]
    public string? RepeatedPassword { get; set; }

    public bool Changed { get; private set; }

    public string? ErrorMessage { get; private set; }

    public IActionResult OnGet(bool changed = false)
    {
        Changed = changed;

        // Every role has this permission.
        return Require(LocalPermission.ViewHealth) ?? Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        IActionResult? failure = Require(LocalPermission.ViewHealth);
        if (failure is not null)
        {
            return failure;
        }

        if (NewPassword != RepeatedPassword)
        {
            ErrorMessage = "The two new passwords are different.";
            return Page();
        }

        try
        {
            LocalConsoleSession session = await users.ChangeOwnPasswordAsync(
                Actor, CurrentPassword ?? string.Empty, NewPassword ?? string.Empty, HttpContext.RequestAborted).ConfigureAwait(false);

            // The old session ended with the old password.
            await HttpContext.SignInAsync(LocalConsoleExtensions.AuthenticationScheme, ConsolePrincipal.Create(session)).ConfigureAwait(false);
            return RedirectToPage(new { changed = true });
        }
        catch (LocalUserException exception)
        {
            ErrorMessage = exception.Message;
            return Page();
        }
    }
}
