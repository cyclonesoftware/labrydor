using Labrydor.Application.Health;
using Labrydor.Application.Security;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Mvc;

namespace Labrydor.LocalApi.Pages.Console;

public sealed class HealthModel : ConsolePageModel
{
    private readonly IHealthSnapshotProvider _health;

    public HealthModel(LocalRequestAuthorizer authorizer, IHealthSnapshotProvider health)
        : base(authorizer)
    {
        _health = health ?? throw new ArgumentNullException(nameof(health));
    }

    public IReadOnlyList<HealthComponentSnapshot> Components { get; private set; } = Array.Empty<HealthComponentSnapshot>();

    public string ObservedAtUtc { get; private set; } = "not available";

    public async Task<IActionResult> OnGetAsync()
    {
        IActionResult? failure = Require(LocalPermission.ViewHealth);
        if (failure is not null)
        {
            return failure;
        }

        HealthSnapshot snapshot = await _health.GetSnapshotAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        Components = snapshot.Components;
        ObservedAtUtc = snapshot.ObservedAtUtc.ToString("u", System.Globalization.CultureInfo.InvariantCulture);
        return Page();
    }
}
