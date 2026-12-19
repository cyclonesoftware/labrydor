using Labrydor.Application.Configuration;
using Labrydor.Application.Health;
using Labrydor.Application.LocalControl;
using Labrydor.Application.Security;
using Labrydor.Application.Workflows;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Mvc;

namespace Labrydor.LocalApi.Pages.Console;

public sealed class IndexModel : ConsolePageModel
{
    private readonly IHealthSnapshotProvider _health;
    private readonly LocalConfigurationService _configuration;
    private readonly LocalHistoryService _history;

    public IndexModel(
        LocalRequestAuthorizer authorizer,
        IHealthSnapshotProvider health,
        LocalConfigurationService configuration,
        LocalHistoryService history)
        : base(authorizer)
    {
        _health = health ?? throw new ArgumentNullException(nameof(health));
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _history = history ?? throw new ArgumentNullException(nameof(history));
    }

    public string HealthStatus { get; private set; } = "Unknown";

    public string HealthClass { get; private set; } = "muted";

    public string ObservedAtUtc { get; private set; } = "not available";

    public string ConfigurationVersion { get; private set; } = "none";

    public int WatchCount { get; private set; }

    public int WorkflowCount { get; private set; }

    public string QueuePressure { get; private set; } = "Unknown";

    public long PendingRawEvents { get; private set; }

    public IReadOnlyList<WorkflowExecutionState> RecentWorkflows { get; private set; } = Array.Empty<WorkflowExecutionState>();

    public string? Message { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        IActionResult? failure = Require(LocalPermission.ViewHealth);
        if (failure is not null)
        {
            return failure;
        }

        HealthSnapshot health = await _health.GetSnapshotAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        EffectiveConfiguration configuration = await _configuration.GetEffectiveAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        Application.Events.FilesystemEventStoreSummary summary = await _history.GetEventSummaryAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        RecentWorkflows = await _history.GetRecentWorkflowsAsync(10, HttpContext.RequestAborted).ConfigureAwait(false);

        HealthStatus = health.Status.ToString();
        HealthClass = HealthStatus == "Healthy" ? "ok" : "warn";
        ObservedAtUtc = health.ObservedAtUtc.ToString("u", System.Globalization.CultureInfo.InvariantCulture);
        ConfigurationVersion = configuration.Version?.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none";
        WatchCount = configuration.Watches.Count;
        WorkflowCount = configuration.Workflows.Count;
        QueuePressure = health.QueuePressure.ToString();
        PendingRawEvents = summary.PendingCount;
        Message = "This console manages only the Agent running on this machine.";
        return Page();
    }
}
