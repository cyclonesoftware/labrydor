namespace Labrydor.LocalApi.Console;

public sealed record ConsoleRuntimeSettings(
    string DatabasePath,
    string HealthQueueWarningPendingCount,
    string HealthQueueCriticalPendingCount,
    string HealthQueueWarningProcessingCount,
    string SnmpEnabled,
    string SnmpListenPort,
    string SnmpVersion,
    string RetentionEnabled = "",
    string RetentionIntervalHours = "",
    string RetentionBatchSize = "",
    string RawEventRetentionDays = "",
    string LogicalEventRetentionDays = "",
    string WorkflowRetentionDays = "",
    string ActionRetentionDays = "",
    string AuditRetentionDays = "");

public sealed class ConsoleSettingsProvider
{
    private readonly IConfiguration _configuration;

    public ConsoleSettingsProvider(IConfiguration configuration)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
    }

    public ConsoleRuntimeSettings GetSettings()
        => new(
            _configuration["Storage:DatabasePath"] ?? "data/labrydor-agent.db",
            _configuration["Health:QueueWarningPendingCount"] ?? "100",
            _configuration["Health:QueueCriticalPendingCount"] ?? "1000",
            _configuration["Health:QueueWarningProcessingCount"] ?? "50",
            _configuration["Snmp:Enabled"] ?? "false",
            _configuration["Snmp:ListenPort"] ?? "161",
            _configuration["Snmp:Version"] ?? "v2c",
            _configuration["Retention:Enabled"] ?? "true",
            _configuration["Retention:IntervalHours"] ?? "6",
            _configuration["Retention:BatchSize"] ?? "500",
            _configuration["Retention:RawEventDays"] ?? "30",
            _configuration["Retention:LogicalEventDays"] ?? "30",
            _configuration["Retention:WorkflowExecutionDays"] ?? "30",
            _configuration["Retention:ActionExecutionDays"] ?? "30",
            _configuration["Retention:AuditDays"] ?? "365");
}
