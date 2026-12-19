using Labrydor.Application.Events;
using Labrydor.Application.Workflows;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.History;

public sealed record HistoryPage<T>(IReadOnlyList<T> Items, int Page, int PageSize, bool HasMore);

public sealed record RawEventHistoryQuery(
    WatchId? WatchId,
    DurableFilesystemEventStatus? Status,
    string? PathContains,
    DateTimeOffset? FromUtc,
    DateTimeOffset? ToUtc,
    int Page = 1,
    int PageSize = 50);

public sealed record LogicalEventHistoryQuery(
    WatchId? WatchId,
    LogicalFilesystemEventStatus? Status,
    string? PathContains,
    DateTimeOffset? FromUtc,
    DateTimeOffset? ToUtc,
    int Page = 1,
    int PageSize = 50);

public sealed record WorkflowExecutionHistoryQuery(
    WatchId? WatchId,
    ExecutionStatus? Status,
    string? PathContains,
    DateTimeOffset? FromUtc,
    DateTimeOffset? ToUtc,
    int Page = 1,
    int PageSize = 50);
