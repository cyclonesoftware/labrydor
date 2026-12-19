using Labrydor.Application.Security;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Labrydor.LocalApi.Pages.Console;

public sealed class LoginModel : PageModel
{
    private readonly LocalCredentialService _credentials;

    public LoginModel(LocalCredentialService credentials)
    {
        _credentials = credentials ?? throw new ArgumentNullException(nameof(credentials));
    }

    [BindProperty]
    public string UserName { get; set; } = string.Empty;

    [BindProperty]
    public string Password { get; set; } = string.Empty;

    [BindProperty]
    public string? ReturnUrl { get; set; }

    public string? Message { get; private set; }

    public void OnGet(string? returnUrl)
    {
        ReturnUrl = string.IsNullOrWhiteSpace(returnUrl) ? "/console" : returnUrl;
    }

    public async Task<IActionResult> OnPostAsync()
    {
        LocalConsoleSession? session = await _credentials
            .AuthenticateConsoleSessionAsync(UserName, Password, HttpContext.RequestAborted)
            .ConfigureAwait(false);

        if (session is null)
        {
            Message = "The user name or password was not accepted.";
            ReturnUrl = string.IsNullOrWhiteSpace(ReturnUrl) ? "/console" : ReturnUrl;
            return Page();
        }

        await HttpContext.SignInAsync(
            LocalConsoleExtensions.AuthenticationScheme,
            ConsolePrincipal.Create(session)).ConfigureAwait(false);

        return LocalRedirect(IsLocal(ReturnUrl) ? ReturnUrl! : "/console");
    }

    private static bool IsLocal(string? url)
        => !string.IsNullOrWhiteSpace(url) && Uri.TryCreate(url, UriKind.Relative, out _);
}
