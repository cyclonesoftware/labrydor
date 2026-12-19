using System.Globalization;
using Labrydor.Application.Events;
using Labrydor.Application.History;
using Labrydor.Application.LocalControl;
using Labrydor.Application.Security;
using Labrydor.Application.Workflows;
using Labrydor.Domain.Watches;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace Labrydor.LocalApi.Pages.Console;

public sealed class HistoryModel : ConsolePageModel
{
    private readonly LocalHistoryService _history;

    public HistoryModel(LocalRequestAuthorizer authorizer, LocalHistoryService history)
        : base(authorizer)
    {
        _history = history ?? throw new ArgumentNullException(nameof(history));
    }

    [BindProperty(SupportsGet = true)]
    public string ViewKind { get; set; } = "raw";

    [BindProperty(SupportsGet = true)]
    public string? WatchId { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Status { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? PathContains { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateTimeOffset? FromUtc { get; set; }

    [BindProperty(SupportsGet = true)]
    public DateTimeOffset? ToUtc { get; set; }

    [BindProperty(SupportsGet = true)]
    public int PageNumber { get; set; } = 1;

    public string Title { get; private set; } = "Raw events";

    public IReadOnlyList<string> Headings { get; private set; } = Array.Empty<string>();

    public IReadOnlyList<IReadOnlyList<string>> Rows { get; private set; } = Array.Empty<IReadOnlyList<string>>();

    public bool HasMore { get; private set; }

    public string? Message { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        IActionResult? failure = Require(LocalPermission.ViewHistory);
        if (failure is not null)
        {
            return failure;
        }

        try
        {
            WatchId? watchId = ParseWatchId();
            switch (ViewKind)
            {
                case "logical":
                    await LoadLogicalAsync(watchId).ConfigureAwait(false);
                    break;
                case "workflows":
                    await LoadWorkflowsAsync(watchId).ConfigureAwait(false);
                    break;
                default:
                    await LoadRawAsync(watchId).ConfigureAwait(false);
                    break;
            }
        }
        catch (FormatException exception)
        {
            Message = exception.Message;
            Rows = Array.Empty<IReadOnlyList<string>>();
            Headings = Array.Empty<string>();
        }

        return Page();
    }

    public string PageLink(int page)
    {
        Dictionary<string, string?> values = new()
        {
            ["viewKind"] = ViewKind,
            ["watchId"] = WatchId,
            ["status"] = Status,
            ["pathContains"] = PathContains,
            ["fromUtc"] = FromUtc?.ToString("O", CultureInfo.InvariantCulture),
            ["toUtc"] = ToUtc?.ToString("O", CultureInfo.InvariantCulture),
            ["page"] = page.ToString(CultureInfo.InvariantCulture)
        };

        return QueryHelpers.AddQueryString("/console/history", values);
    }

    private async Task LoadRawAsync(WatchId? watchId)
    {
        DurableFilesystemEventStatus? status = ParseStatus<DurableFilesystemEventStatus>();
        HistoryPage<DurableFilesystemEvent> result = await _history
            .QueryRawEventsAsync(new RawEventHistoryQuery(watchId, status, PathContains, FromUtc, ToUtc, PageNumber), HttpContext.RequestAborted)
            .ConfigureAwait(false);

        Title = "Raw events";
        PageNumber = result.Page;
        HasMore = result.HasMore;
        Headings = ["Status", "Kind", "Path", "Watch", "Observed", "Error"];
        Rows = result.Items
            .Select(item => (IReadOnlyList<string>)[item.Status.ToString(), item.Kind.ToString(), item.Path, item.WatchId.ToString(), item.ObservedAtUtc.ToString("u", CultureInfo.InvariantCulture), item.LastError ?? string.Empty])
            .ToList();
    }

    private async Task LoadLogicalAsync(WatchId? watchId)
    {
        LogicalFilesystemEventStatus? status = ParseStatus<LogicalFilesystemEventStatus>();
        HistoryPage<LogicalFilesystemEvent> result = await _history
            .QueryLogicalEventsAsync(new LogicalEventHistoryQuery(watchId, status, PathContains, FromUtc, ToUtc, PageNumber), HttpContext.RequestAborted)
            .ConfigureAwait(false);

        Title = "Logical events";
        PageNumber = result.Page;
        HasMore = result.HasMore;
        Headings = ["Status", "Kind", "Path", "Watch", "Observed", "Correlation"];
        Rows = result.Items
            .Select(item => (IReadOnlyList<string>)[item.Status.ToString(), item.Kind.ToString(), item.Path, item.WatchId.ToString(), item.ObservedAtUtc.ToString("u", CultureInfo.InvariantCulture), item.CorrelationId ?? string.Empty])
            .ToList();
    }

    private async Task LoadWorkflowsAsync(WatchId? watchId)
    {
        ExecutionStatus? status = ParseStatus<ExecutionStatus>();
        HistoryPage<WorkflowExecutionState> result = await _history
            .QueryWorkflowExecutionsAsync(new WorkflowExecutionHistoryQuery(watchId, status, PathContains, FromUtc, ToUtc, PageNumber), HttpContext.RequestAborted)
            .ConfigureAwait(false);

        Title = "Workflow executions";
        PageNumber = result.Page;
        HasMore = result.HasMore;
        Headings = ["Status", "Workflow", "Watch", "Updated", "Retries", "Error"];
        Rows = result.Items
            .Select(item => (IReadOnlyList<string>)[item.Status.ToString(), item.WorkflowId.ToString(), item.WatchId.ToString(), item.UpdatedAtUtc.ToString("u", CultureInfo.InvariantCulture), item.RetryCount.ToString(CultureInfo.InvariantCulture), item.LastError ?? string.Empty])
            .ToList();
    }

    private WatchId? ParseWatchId()
        => Guid.TryParse(WatchId, out Guid parsed) ? new WatchId(parsed) :
            string.IsNullOrWhiteSpace(WatchId) ? null : throw new FormatException("Watch ID must be a GUID.");

    private TEnum? ParseStatus<TEnum>()
        where TEnum : struct, Enum
        => Enum.TryParse(Status, ignoreCase: true, out TEnum parsed) ? parsed :
            string.IsNullOrWhiteSpace(Status) ? null : throw new FormatException($"Status is not valid for {typeof(TEnum).Name}.");
}
