using Labrydor.Application.Security;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Mvc;

namespace Labrydor.LocalApi.Pages.Console;

/// <summary>Lets administrators add, change and remove console users.</summary>
public sealed class UsersModel(LocalRequestAuthorizer authorizer, LocalUserService users) : ConsolePageModel(authorizer)
{
    public IReadOnlyList<LocalCredential> Users { get; private set; } = [];

    public string? EnteredName { get; private set; }

    public LocalRole EnteredRole { get; private set; } = LocalRole.ReadOnly;

    public string? Message { get; private set; }

    public string? ErrorMessage { get; private set; }

    public async Task<IActionResult> OnGetAsync(string? done)
    {
        IActionResult? failure = Require(LocalPermission.ManageCredentials);
        if (failure is not null)
        {
            return failure;
        }

        Message = done switch
        {
            "added" => "The user was added.",
            "role" => "The role was saved.",
            "password" => "The password was set.",
            "removed" => "The user was removed.",
            _ => null
        };
        Users = await users.ListAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        return Page();
    }

    public Task<IActionResult> OnPostAddAsync(string name, LocalRole role, string password)
    {
        EnteredName = name;
        EnteredRole = role;
        return ChangeAsync("added", cancellation => users.AddAsync(name, role, password, Actor, cancellation));
    }

    public Task<IActionResult> OnPostRoleAsync(string name, LocalRole role)
        => ChangeAsync("role", cancellation => users.ChangeRoleAsync(name, role, Actor, cancellation));

    public Task<IActionResult> OnPostPasswordAsync(string name, string password)
        => ChangeAsync("password", cancellation => users.ResetPasswordAsync(name, password, Actor, cancellation));

    public Task<IActionResult> OnPostRemoveAsync(string name)
        => ChangeAsync("removed", cancellation => users.RemoveAsync(name, Actor, cancellation));

    private async Task<IActionResult> ChangeAsync(string done, Func<CancellationToken, Task> change)
    {
        IActionResult? failure = Require(LocalPermission.ManageCredentials);
        if (failure is not null)
        {
            return failure;
        }

        try
        {
            await change(HttpContext.RequestAborted).ConfigureAwait(false);
            return RedirectToPage(new { done });
        }
        catch (LocalUserException exception)
        {
            ErrorMessage = exception.Message;
            Users = await users.ListAsync(HttpContext.RequestAborted).ConfigureAwait(false);
            return Page();
        }
    }
}
