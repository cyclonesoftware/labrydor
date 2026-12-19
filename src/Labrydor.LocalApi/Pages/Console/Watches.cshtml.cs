using Labrydor.Application.Configuration;
using Labrydor.Application.LocalControl;
using Labrydor.Application.Security;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Mvc;

namespace Labrydor.LocalApi.Pages.Console;

public sealed record WatchRow(WatchDefinition Definition, string WorkflowName, bool Paused);

public sealed class WatchesModel : ConsolePageModel
{
    private readonly LocalConfigurationService _configuration;
    private readonly WatchControlService _control;

    public WatchesModel(
        LocalRequestAuthorizer authorizer,
        LocalConfigurationService configuration,
        WatchControlService control)
        : base(authorizer)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _control = control ?? throw new ArgumentNullException(nameof(control));
    }

    public IReadOnlyList<WatchRow> Watches { get; private set; } = Array.Empty<WatchRow>();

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

    public async Task<IActionResult> OnPostToggleAsync(Guid id, bool pause)
    {
        IActionResult? failure = Require(LocalPermission.PauseResumeWatch);
        if (failure is not null)
        {
            return failure;
        }

        WatchId watchId = new(id);
        if (pause)
        {
            await _control.PauseAsync(watchId, Actor, HttpContext.RequestAborted).ConfigureAwait(false);
        }
        else
        {
            await _control.ResumeAsync(watchId, Actor, HttpContext.RequestAborted).ConfigureAwait(false);
        }

        return RedirectToPage();
    }

    private async Task LoadAsync()
    {
        EffectiveConfiguration configuration = await _configuration.GetEffectiveAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        IReadOnlyList<WatchControlState> states = await _control.GetAllAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        Dictionary<Guid, bool> pausedByWatch = states.ToDictionary(state => state.WatchId.Value, state => state.Paused);
        Dictionary<Guid, string> workflowNames = configuration.Workflows.ToDictionary(workflow => workflow.Id.Value, workflow => workflow.Name);

        Watches = configuration.Watches
            .Select(watch => new WatchRow(
                watch,
                watch.WorkflowId is { } workflowId && workflowNames.TryGetValue(workflowId.Value, out string? name) ? name : "None",
                pausedByWatch.TryGetValue(watch.Id.Value, out bool paused) && paused))
            .ToList();
    }
}
