using Labrydor.Application.Security;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Labrydor.LocalApi.Pages.Console;

public sealed class LoginModel : PageModel
{
    private readonly LocalCredentialService _credentials;
    private readonly InitialAdminPasswordFile _initialPassword;
    private readonly ILogger<LoginModel> _logger;

    public LoginModel(
        LocalCredentialService credentials,
        InitialAdminPasswordFile initialPassword,
        ILogger<LoginModel> logger)
    {
        _credentials = credentials ?? throw new ArgumentNullException(nameof(credentials));
        _initialPassword = initialPassword ?? throw new ArgumentNullException(nameof(initialPassword));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    [BindProperty]
    public string UserName { get; set; } = string.Empty;

    [BindProperty]
    public string Password { get; set; } = string.Empty;

    [BindProperty]
    public string? ReturnUrl { get; set; }

    public string? Message { get; private set; }

    public bool ShowInitialPasswordHint => _initialPassword.Exists;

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

        if (string.Equals(session.Principal.Name, "admin", StringComparison.OrdinalIgnoreCase))
        {
            RemoveInitialPassword();
        }

        return LocalRedirect(IsLocal(ReturnUrl) ? ReturnUrl! : "/console");
    }

    private void RemoveInitialPassword()
    {
        try
        {
            _initialPassword.Delete();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The sign-in itself succeeded; tell the operator to remove the leftover file.
            _logger.LogWarning(exception, "Could not delete {InitialPasswordPath}. Delete it manually.", _initialPassword.FilePath);
        }
    }

    private static bool IsLocal(string? url)
        => !string.IsNullOrWhiteSpace(url) && Uri.TryCreate(url, UriKind.Relative, out _);
}
