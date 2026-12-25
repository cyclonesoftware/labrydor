using Labrydor.Application.Retention;
using Labrydor.Application.Security;

namespace Labrydor.Agent;

public sealed class RetentionHostedService : BackgroundService
{
    private readonly HistoryRetentionService _retention;
    private readonly IHistoryRetentionStore _store;
    private readonly ILocalAuditWriter _auditWriter;
    private readonly DataRetentionOptions _options;
    private readonly ILogger<RetentionHostedService> _logger;

    public RetentionHostedService(
        HistoryRetentionService retention,
        IHistoryRetentionStore store,
        ILocalAuditWriter auditWriter,
        DataRetentionOptions options,
        ILogger<RetentionHostedService> logger)
    {
        _retention = retention ?? throw new ArgumentNullException(nameof(retention));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _auditWriter = auditWriter ?? throw new ArgumentNullException(nameof(auditWriter));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        int? previousAuditDays = await _store
            .UpdateAuditRetentionDaysAsync(_options.AuditDays, stoppingToken)
            .ConfigureAwait(false);
        if (previousAuditDays is not null && _options.AuditDays < previousAuditDays.Value)
        {
            _logger.LogWarning(
                "Audit retention was lowered from {PreviousDays} days to {CurrentDays} days",
                previousAuditDays,
                _options.AuditDays);
            await _auditWriter.RecordAsync(
                "system",
                "AuditRetentionLowered",
                "Retention:AuditDays",
                previousAuditDays.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                _options.AuditDays.ToString(System.Globalization.CultureInfo.InvariantCulture),
                stoppingToken).ConfigureAwait(false);
        }

        if (!_options.Enabled)
        {
            _logger.LogWarning("History retention is disabled; local history growth is unbounded");
            return;
        }

        await Task.Delay(TimeSpan.FromMinutes(_options.InitialDelayMinutes), stoppingToken).ConfigureAwait(false);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                RetentionBatchResult result = await _retention.RunOnceAsync(stoppingToken).ConfigureAwait(false);
                if (result.TotalDeleted > 0)
                {
                    _logger.LogInformation(
                        "Retention pruned {RawEvents} raw events, {LogicalEvents} logical events, {Workflows} workflows, {Actions} actions, and {AuditEvents} audit events",
                        result.RawEventsDeleted,
                        result.LogicalEventsDeleted,
                        result.WorkflowExecutionsDeleted,
                        result.ActionExecutionsDeleted,
                        result.AuditEventsDeleted);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "History retention maintenance failed; the next interval will retry");
            }

            await Task.Delay(TimeSpan.FromHours(_options.IntervalHours), stoppingToken).ConfigureAwait(false);
        }
    }
}
