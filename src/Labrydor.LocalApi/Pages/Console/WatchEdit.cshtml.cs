using Labrydor.Application.Configuration;
using Labrydor.Application.LocalControl;
using Labrydor.Application.Security;
using Labrydor.Application.Watches.Filtering;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Watches.Filtering;
using Labrydor.Domain.Workflows;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Labrydor.LocalApi.Pages.Console;

public sealed class WatchEditModel : ConsolePageModel
{
    private readonly LocalConfigurationService _configuration;
    private readonly IWatchFilterEvaluator _filters;

    public WatchEditModel(
        LocalRequestAuthorizer authorizer,
        LocalConfigurationService configuration,
        IWatchFilterEvaluator filters)
        : base(authorizer)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _filters = filters ?? throw new ArgumentNullException(nameof(filters));
    }

    [BindProperty(SupportsGet = true)]
    public Guid? Id { get; set; }

    [BindProperty]
    public long? ExpectedVersion { get; set; }

    [BindProperty]
    public string Name { get; set; } = string.Empty;

    [BindProperty]
    public string RootPath { get; set; } = string.Empty;

    [BindProperty]
    public string MonitoringMode { get; set; } = WatchMonitoringMode.Automatic.ToString();

    [BindProperty]
    public string EventKinds { get; set; } = "FileCreated,FileModified,FileRenamed";

    [BindProperty]
    public string? WorkflowId { get; set; }

    [BindProperty]
    public string? FiltersText { get; set; }

    [BindProperty]
    public string? SamplePath { get; set; }

    public string Heading => Id.HasValue ? "Edit Watch" : "New Watch";

    public string? Message { get; private set; }

    public bool IsError { get; private set; }

    public List<SelectListItem> MonitoringModes { get; private set; } = new();

    public List<SelectListItem> WorkflowOptions { get; private set; } = new();

    public async Task<IActionResult> OnGetAsync()
    {
        IActionResult? failure = Require(LocalPermission.ViewConfiguration);
        if (failure is not null)
        {
            return failure;
        }

        EffectiveConfiguration current = await LoadOptionsAsync().ConfigureAwait(false);
        ExpectedVersion = current.Version?.Value;

        if (Id is { } id)
        {
            WatchDefinition? watch = current.Watches.FirstOrDefault(candidate => candidate.Id.Value == id);
            if (watch is null)
            {
                return NotFound();
            }

            Name = watch.Name;
            RootPath = watch.RootPath;
            MonitoringMode = watch.MonitoringMode.ToString();
            EventKinds = string.Join(",", watch.EventKinds);
            WorkflowId = watch.WorkflowId?.Value.ToString();
            FiltersText = ConsoleConfigurationEditor.RenderFilters(watch.Filters);
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        IActionResult? failure = Require(LocalPermission.ManageConfiguration);
        if (failure is not null)
        {
            return failure;
        }

        EffectiveConfiguration current = await LoadOptionsAsync().ConfigureAwait(false);
        try
        {
            WatchDefinition watch = BuildWatch();
            List<WatchDefinition> watches = current.Watches.Where(candidate => candidate.Id != watch.Id).Append(watch).ToList();
            ConfigurationPackage package = ConsoleConfigurationEditor.CreatePackage(current, watches, current.Workflows);
            ConfigurationApplyResult result = await _configuration
                .ApplyChangesAsync(package, ExpectedVersion is { } version ? new ConfigurationVersion(version) : null, Actor, HttpContext.RequestAborted)
                .ConfigureAwait(false);

            if (result.Succeeded)
            {
                return RedirectToPage("/Console/Watches");
            }

            IsError = true;
            Message = result.FailureReason ?? ConsoleConfigurationEditor.DescribeValidation(result.Validation);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            IsError = true;
            Message = exception.Message;
        }

        return Page();
    }

    public async Task<IActionResult> OnPostTestAccessAsync()
    {
        IActionResult? failure = Require(LocalPermission.ViewConfiguration);
        if (failure is not null)
        {
            return failure;
        }

        await LoadOptionsAsync().ConfigureAwait(false);
        string resolved = Path.GetFullPath(string.IsNullOrWhiteSpace(RootPath) ? "." : RootPath);
        bool exists = Directory.Exists(resolved);
        Message = exists ? $"Accessible: {resolved}" : $"Denied or missing: {resolved}";
        IsError = !exists;
        return Page();
    }

    public async Task<IActionResult> OnPostTestFilterAsync()
    {
        IActionResult? failure = Require(LocalPermission.ViewConfiguration);
        if (failure is not null)
        {
            return failure;
        }

        await LoadOptionsAsync().ConfigureAwait(false);
        try
        {
            IReadOnlyList<WatchFilter> watchFilters = ConsoleConfigurationEditor.ParseFilters(FiltersText);
            string sample = string.IsNullOrWhiteSpace(SamplePath) ? Path.Combine(RootPath, "sample.txt") : SamplePath;
            WatchFilterCandidate candidate = WatchFilterCandidate.Create(RootPath, sample);
            WatchFilterDecision decision = _filters.Evaluate(watchFilters, candidate, DateTimeOffset.UtcNow);
            Message = $"{decision.Outcome}: {decision.Reason}";
            IsError = decision.Outcome == WatchFilterOutcome.Error;
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            IsError = true;
            Message = exception.Message;
        }

        return Page();
    }

    private WatchDefinition BuildWatch()
    {
        WatchId id = new(Id ?? Guid.NewGuid());
        WatchMonitoringMode mode = Enum.Parse<WatchMonitoringMode>(MonitoringMode, ignoreCase: true);
        IReadOnlyList<FilesystemEventKind> kinds = EventKinds
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(kind => Enum.Parse<FilesystemEventKind>(kind, ignoreCase: true))
            .ToList();
        WorkflowId? workflowId = Guid.TryParse(WorkflowId, out Guid parsedWorkflowId) ? new WorkflowId(parsedWorkflowId) : null;
        return new WatchDefinition(id, Name, RootPath, mode, kinds, workflowId, ConfigurationObjectOwnership.LocalOwned, ConsoleConfigurationEditor.ParseFilters(FiltersText));
    }

    private async Task<EffectiveConfiguration> LoadOptionsAsync()
    {
        EffectiveConfiguration current = await _configuration.GetEffectiveAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        MonitoringModes = Enum.GetValues<WatchMonitoringMode>().Select(mode => new SelectListItem(mode.ToString(), mode.ToString())).ToList();
        WorkflowOptions = new List<SelectListItem> { new("None", string.Empty) };
        WorkflowOptions.AddRange(current.Workflows.Select(workflow => new SelectListItem(workflow.Name, workflow.Id.Value.ToString())));
        return current;
    }
}
