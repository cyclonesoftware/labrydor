using Labrydor.Application.Security;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Mvc;

namespace Labrydor.LocalApi.Pages.Console;

public sealed class SettingsModel : ConsolePageModel
{
    private readonly ConsoleSettingsProvider _settingsProvider;
    private readonly LocalCredentialService _credentials;

    public SettingsModel(
        LocalRequestAuthorizer authorizer,
        ConsoleSettingsProvider settingsProvider,
        LocalCredentialService credentials)
        : base(authorizer)
    {
        _settingsProvider = settingsProvider ?? throw new ArgumentNullException(nameof(settingsProvider));
        _credentials = credentials ?? throw new ArgumentNullException(nameof(credentials));
    }

    public ConsoleRuntimeSettings Settings { get; private set; } = new(string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);

    public IReadOnlyList<LocalCredential> Credentials { get; private set; } = Array.Empty<LocalCredential>();

    public async Task<IActionResult> OnGetAsync()
    {
        IActionResult? failure = Require(LocalPermission.ViewConfiguration);
        if (failure is not null)
        {
            return failure;
        }

        Settings = _settingsProvider.GetSettings();
        Credentials = await _credentials.ListAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        return Page();
    }
}
