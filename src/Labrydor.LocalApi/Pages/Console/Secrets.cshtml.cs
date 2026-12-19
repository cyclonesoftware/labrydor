using Labrydor.Application.Security;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Mvc;

namespace Labrydor.LocalApi.Pages.Console;

public sealed class SecretsModel : ConsolePageModel
{
    private readonly LocalSecretService _secrets;

    public SecretsModel(LocalRequestAuthorizer authorizer, LocalSecretService secrets)
        : base(authorizer)
    {
        _secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
    }

    [BindProperty]
    public string Name { get; set; } = string.Empty;

    [BindProperty]
    public string Value { get; set; } = string.Empty;

    public IReadOnlyList<string> Secrets { get; private set; } = Array.Empty<string>();

    public string? Message { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        IActionResult? failure = Require(LocalPermission.ManageSecrets);
        if (failure is not null)
        {
            return failure;
        }

        await LoadAsync().ConfigureAwait(false);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        IActionResult? failure = Require(LocalPermission.ManageSecrets);
        if (failure is not null)
        {
            return failure;
        }

        if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrEmpty(Value))
        {
            Message = "A name and value are required.";
            await LoadAsync().ConfigureAwait(false);
            return Page();
        }

        await _secrets.SetAsync(Name.Trim(), Value, Actor, HttpContext.RequestAborted).ConfigureAwait(false);
        return RedirectToPage(new { saved = Name.Trim() });
    }

    public async Task<IActionResult> OnPostDeleteAsync(string name)
    {
        IActionResult? failure = Require(LocalPermission.ManageSecrets);
        if (failure is not null)
        {
            return failure;
        }

        await _secrets.DeleteAsync(name, Actor, HttpContext.RequestAborted).ConfigureAwait(false);
        return RedirectToPage();
    }

    private async Task LoadAsync()
    {
        Secrets = await _secrets.ListNamesAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        if (Request.Query.TryGetValue("saved", out Microsoft.Extensions.Primitives.StringValues saved))
        {
            Message = $"Secret '{saved}' was saved. Use secret://{saved} in action fields.";
        }
    }
}
