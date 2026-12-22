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
    public List<string> SelectedEventKinds { get; set; } = new() { "FileCreated" };

    [BindProperty]
    public string? EventKinds { get; set; }

    [BindProperty]
    public string? WorkflowId { get; set; }

    [BindProperty]
    public string? IncludePatterns { get; set; }

    [BindProperty]
    public string? ExcludePatterns { get; set; }

    [BindProperty]
    public string? FiltersText { get; set; }

    [BindProperty]
    public string? SamplePath { get; set; }

    public string Heading => Id.HasValue ? "Edit Watch" : "New Watch";

    public string? Message { get; private set; }

    public bool IsError { get; private set; }

    public List<SelectListItem> MonitoringModes { get; private set; } = new();

    public List<SelectListItem> WorkflowOptions { get; private set; } = new();

    public IReadOnlyList<(string Value, string Label)> EventKindOptions { get; } =
    [
        ("FileCreated", "File Created"),
        ("FileModified", "File Modified"),
        ("FileDeleted", "File Deleted"),
        ("FileRenamed", "File Renamed"),
        ("FileDone", "File Done"),
        ("DirectoryCreated", "Directory Created"),
        ("DirectoryModified", "Directory Modified"),
        ("DirectoryDeleted", "Directory Deleted"),
        ("DirectoryRenamed", "Directory Renamed")
    ];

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
            SelectedEventKinds = watch.EventKinds.Select(kind => kind.ToString()).ToList();
            WorkflowId = watch.WorkflowId?.Value.ToString();
            IncludePatterns = string.Join('\n', watch.Filters
                .Where(filter => filter.Kind == WatchFilterKind.NameWildcard && filter.Effect == WatchFilterEffect.Include)
                .Select(filter => filter.Pattern));
            ExcludePatterns = string.Join('\n', watch.Filters
                .Where(filter => filter.Kind == WatchFilterKind.NameWildcard && filter.Effect == WatchFilterEffect.Exclude)
                .Select(filter => filter.Pattern));
            IReadOnlyList<WatchFilter> advancedFilters = watch.Filters
                .Where(filter => filter.Kind != WatchFilterKind.NameWildcard)
                .ToList();
            FiltersText = ConsoleConfigurationEditor.RenderFilters(advancedFilters);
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
            IReadOnlyList<WatchFilter> watchFilters = BuildFilters();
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
        IEnumerable<string> rawKinds = SelectedEventKinds.Count > 0
            ? SelectedEventKinds
            : (EventKinds ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        IReadOnlyList<FilesystemEventKind> kinds = rawKinds
            .Where(kind => !string.IsNullOrWhiteSpace(kind))
            .Select(kind => Enum.Parse<FilesystemEventKind>(kind, ignoreCase: true))
            .Distinct()
            .ToList();
        WorkflowId? workflowId = Guid.TryParse(WorkflowId, out Guid parsedWorkflowId) ? new WorkflowId(parsedWorkflowId) : null;
        return new WatchDefinition(id, Name, RootPath, mode, kinds, workflowId, ConfigurationObjectOwnership.LocalOwned, BuildFilters());
    }

    private IReadOnlyList<WatchFilter> BuildFilters()
    {
        List<WatchFilter> filters = new();
        AddWildcardPatterns(filters, IncludePatterns, WatchFilterEffect.Include);
        AddWildcardPatterns(filters, ExcludePatterns, WatchFilterEffect.Exclude);
        filters.AddRange(ConsoleConfigurationEditor.ParseFilters(FiltersText));
        return filters;
    }

    private static void AddWildcardPatterns(List<WatchFilter> filters, string? text, WatchFilterEffect effect)
    {
        foreach (string pattern in (text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            filters.Add(new WatchFilter(effect, WatchFilterKind.NameWildcard, pattern));
        }
    }

    private async Task<EffectiveConfiguration> LoadOptionsAsync()
    {
        EffectiveConfiguration current = await _configuration.GetEffectiveAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        MonitoringModes = new List<SelectListItem>
        {
            new("Automatic (recommended)", WatchMonitoringMode.Automatic.ToString()),
            new("USN Journal", WatchMonitoringMode.UsnJournal.ToString()),
            new("ReadDirectoryChanges", WatchMonitoringMode.ReadDirectoryChanges.ToString()),
            new("Polling", WatchMonitoringMode.Polling.ToString())
        };
        WorkflowOptions = new List<SelectListItem> { new("None", string.Empty) };
        WorkflowOptions.AddRange(current.Workflows.Select(workflow => new SelectListItem(workflow.Name, workflow.Id.Value.ToString())));
        return current;
    }
}
