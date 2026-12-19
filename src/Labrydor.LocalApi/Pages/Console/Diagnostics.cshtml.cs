using System.Text;
using System.Text.Json;
using Labrydor.Application.LocalControl;
using Labrydor.Application.Security;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Mvc;

namespace Labrydor.LocalApi.Pages.Console;

public sealed class DiagnosticsModel : ConsolePageModel
{
    private readonly LocalDiagnosticsService _diagnostics;

    public DiagnosticsModel(LocalRequestAuthorizer authorizer, LocalDiagnosticsService diagnostics)
        : base(authorizer)
    {
        _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
    }

    public string NodeName { get; private set; } = string.Empty;

    public string Version { get; private set; } = string.Empty;

    public string HealthStatus { get; private set; } = string.Empty;

    public string QueuePressure { get; private set; } = string.Empty;

    public long PendingEvents { get; private set; }

    public long FailedEvents { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        IActionResult? failure = Require(LocalPermission.ExportDiagnostics);
        if (failure is not null)
        {
            return failure;
        }

        await LoadAsync().ConfigureAwait(false);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        IActionResult? failure = Require(LocalPermission.ExportDiagnostics);
        if (failure is not null)
        {
            return failure;
        }

        LocalDiagnosticsSnapshot snapshot = await _diagnostics.CreateAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        var export = new
        {
            snapshot.Runtime,
            Health = snapshot.Health,
            Events = snapshot.EventSummary,
            snapshot.UnresolvedReconciliations,
            SecretSafety = "Secret values are not exported."
        };
        byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(export, new JsonSerializerOptions { WriteIndented = true }));
        return File(bytes, "application/json", $"labrydor-diagnostics-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}.json");
    }

    private async Task LoadAsync()
    {
        LocalDiagnosticsSnapshot snapshot = await _diagnostics.CreateAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        NodeName = snapshot.Runtime.NodeName;
        Version = snapshot.Runtime.Version;
        HealthStatus = snapshot.Health.Status.ToString();
        QueuePressure = snapshot.Health.QueuePressure.ToString();
        PendingEvents = snapshot.EventSummary.PendingCount;
        FailedEvents = snapshot.EventSummary.FailedCount;
    }
}
