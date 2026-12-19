using Labrydor.Application.Configuration;
using Labrydor.Application.LocalControl;
using Labrydor.Application.Security;
using Labrydor.Domain.Configuration;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Mvc;

namespace Labrydor.LocalApi.Pages.Console;

public sealed class WorkflowsModel : ConsolePageModel
{
    private readonly LocalConfigurationService _configuration;
    private EffectiveConfiguration? _current;

    public WorkflowsModel(LocalRequestAuthorizer authorizer, LocalConfigurationService configuration)
        : base(authorizer)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
    }

    public IReadOnlyList<WorkflowDefinition> Workflows { get; private set; } = Array.Empty<WorkflowDefinition>();
    [BindProperty(SupportsGet = true)] public Guid? Activated { get; set; }
    public string? ActivatedName => Workflows.FirstOrDefault(workflow => workflow.Id.Value == Activated)?.Name;
    public IEnumerable<WatchDefinition> WatchesFor(Guid workflowId)
        => _current?.Watches.Where(watch => watch.WorkflowId?.Value == workflowId) ?? [];

    public async Task<IActionResult> OnGetAsync()
    {
        IActionResult? failure = Require(LocalPermission.ViewConfiguration);
        if (failure is not null)
        {
            return failure;
        }

        _current = await _configuration.GetEffectiveAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        Workflows = _current.Workflows;
        return Page();
    }

    public int WatchUsage(Guid workflowId)
        => _current?.Watches.Count(watch => watch.WorkflowId?.Value == workflowId) ?? 0;
}
