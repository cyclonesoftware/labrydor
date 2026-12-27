using Labrydor.Application.LocalControl;
using Labrydor.Application.Security;
using Labrydor.Infrastructure.Persistence;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Mvc;

namespace Labrydor.LocalApi.Pages.Console;

public sealed class SettingsModel : ConsolePageModel
{
    private readonly ConsoleSettingsProvider _settingsProvider;
    private readonly LocalCredentialService _credentials;
    private readonly DatabaseRecoveryKeyService? _recoveryKeys;
    private readonly LocalNetworkSettingsService? _networkSettings;

    public SettingsModel(
        LocalRequestAuthorizer authorizer,
        ConsoleSettingsProvider settingsProvider,
        LocalCredentialService credentials,
        LocalNetworkSettingsService? networkSettings = null,
        DatabaseRecoveryKeyService? recoveryKeys = null)
        : base(authorizer)
    {
        _settingsProvider = settingsProvider ?? throw new ArgumentNullException(nameof(settingsProvider));
        _credentials = credentials ?? throw new ArgumentNullException(nameof(credentials));
        _networkSettings = networkSettings;
        _recoveryKeys = recoveryKeys;
    }

    public ConsoleRuntimeSettings Settings { get; private set; } = new(string.Empty, string.Empty, string.Empty, string.Empty);

    public IReadOnlyList<LocalCredential> Credentials { get; private set; } = Array.Empty<LocalCredential>();

    [BindProperty]
    public bool BindWebUiAllInterfaces { get; set; }

    [BindProperty]
    public bool BindApiAllInterfaces { get; set; }

    [BindProperty]
    public int ListenPort { get; set; } = 5075;

    [BindProperty]
    public string? RecoveryPassword { get; set; }

    public bool CanManageRecoveryKey { get; private set; }

    public bool HasRecoveryKey { get; private set; }

    /// <summary>The key that was just created. It is part of this one response and is not stored.</summary>
    public string? NewRecoveryKey { get; private set; }

    public string? Message { get; private set; }

    public string? ErrorMessage { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        IActionResult? failure = Require(LocalPermission.ViewConfiguration);
        if (failure is not null)
        {
            return failure;
        }

        await LoadAsync().ConfigureAwait(false);
        return Page();
    }

    public async Task<IActionResult> OnPostNetworkAsync()
    {
        IActionResult? failure = Require(LocalPermission.ManageConfiguration);
        if (failure is not null)
        {
            return failure;
        }

        if (_networkSettings is null)
        {
            ErrorMessage = "Network binding persistence is not configured on this host.";
            await LoadAsync().ConfigureAwait(false);
            return Page();
        }

        if (ListenPort is < 1 or > 65535)
        {
            ErrorMessage = "Listen port must be between 1 and 65535.";
            await LoadAsync().ConfigureAwait(false);
            return Page();
        }

        await _networkSettings.SaveAsync(
            new LocalNetworkBindingSettings(BindWebUiAllInterfaces, BindApiAllInterfaces, ListenPort),
            Actor,
            HttpContext.RequestAborted).ConfigureAwait(false);

        return RedirectToPage(new { savedNetwork = true });
    }

    public async Task<IActionResult> OnPostRecoveryKeyAsync()
    {
        IActionResult? failure = Require(LocalPermission.ManageCredentials);
        if (failure is not null)
        {
            return failure;
        }

        Response.Headers.CacheControl = "no-store";
        if (_recoveryKeys is null)
        {
            ErrorMessage = "Recovery keys are not available on this host.";
        }
        else
        {
            try
            {
                NewRecoveryKey = await _recoveryKeys
                    .CreateAsync(Actor, RecoveryPassword ?? string.Empty, HttpContext.RequestAborted).ConfigureAwait(false);
                ErrorMessage = NewRecoveryKey is null ? "The password is not right. No recovery key was created." : null;
            }
            catch (Exception exception) when (exception is AgentDatabaseUnreadableException or IOException or UnauthorizedAccessException)
            {
                ErrorMessage = $"No recovery key was created. {exception.Message}";
            }
        }

        // The other forms on this page did not post their values, so show the saved ones.
        ModelState.Clear();
        await LoadAsync().ConfigureAwait(false);
        return Page();
    }

    private async Task LoadAsync()
    {
        CanManageRecoveryKey = _recoveryKeys is not null
            && Principal is { } principal
            && LocalAuthorizationPolicy.IsAuthorized(principal.Role, LocalPermission.ManageCredentials);
        HasRecoveryKey = CanManageRecoveryKey && _recoveryKeys!.Exists;
        Settings = _settingsProvider.GetSettings();
        Credentials = await _credentials.ListAsync(HttpContext.RequestAborted).ConfigureAwait(false);

        if (_networkSettings is not null)
        {
            LocalNetworkBindingSettings current = await _networkSettings.GetAsync(HttpContext.RequestAborted).ConfigureAwait(false);
            BindWebUiAllInterfaces = current.BindWebUiAllInterfaces;
            BindApiAllInterfaces = current.BindApiAllInterfaces;
            ListenPort = current.ListenPort;
        }

        if (Request.Query.ContainsKey("savedNetwork"))
        {
            Message = "Network binding saved. Restart the Labrydor Agent service/process for listener address or port changes (0.0.0.0 vs 127.0.0.1) to take effect.";
        }
    }
}
