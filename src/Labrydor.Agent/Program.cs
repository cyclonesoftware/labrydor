using System.Runtime.CompilerServices;
using Labrydor.Agent;
using Labrydor.Application.Configuration;
using Labrydor.Application.Events;
using Labrydor.Application.Health;
using Labrydor.Application.History;
using Labrydor.Application.LocalControl;
using Labrydor.Application.Monitoring;
using Labrydor.Application.Monitoring.Polling;
using Labrydor.Application.Persistence;
using Labrydor.Application.Reconciliation;
using Labrydor.Application.Retention;
using Labrydor.Application.Runtime;
using Labrydor.Application.Security;
using Labrydor.Application.Snmp;
using Labrydor.Application.Time;
using Labrydor.Application.Watches.Filtering;
using Labrydor.Application.Workflows;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Configuration;
using Labrydor.Infrastructure.Configuration;
using Labrydor.Infrastructure.Events;
using Labrydor.Infrastructure.LocalControl;
using Labrydor.Infrastructure.Monitoring;
using Labrydor.Infrastructure.Monitoring.Polling;
using Labrydor.Infrastructure.Persistence;
using Labrydor.Infrastructure.Reconciliation;
using Labrydor.Infrastructure.Retention;
using Labrydor.Infrastructure.Security;
using Labrydor.Infrastructure.Snmp;
using Labrydor.Infrastructure.Time;
using Labrydor.Infrastructure.Workflows;
using Labrydor.Infrastructure.Workflows.Actions;
using Labrydor.Infrastructure.Workflows.Actions.Network;
using Labrydor.LocalApi;
using Labrydor.LocalApi.Console;
using Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;
using Labrydor.Platform.Windows.Monitoring.Usn;
using IConfigurationSource = Labrydor.Application.Configuration.IConfigurationSource;

[assembly: InternalsVisibleTo("Labrydor.Agent.Tests")]

bool resetAdminPassword = args.Contains("--reset-admin-password", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(arg => arg != "--reset-admin-password").ToArray());

string ResolveDatabasePath()
{
    string configuredPath = builder.Configuration["Storage:DatabasePath"] ?? "data/labrydor-agent.db";
    return Path.IsPathRooted(configuredPath)
        ? configuredPath
        : Path.Combine(AppContext.BaseDirectory, configuredPath);
}

// Run as a Windows Service when launched by the Service Control Manager. This is a no-op when the
// Agent is run interactively or on a non-Windows host, so the same build serves both. Running as a
// service also routes lifetime logging to the Windows Event Log.
builder.Services.AddWindowsService(options => options.ServiceName = "LabrydorAgent");

builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<LabrydorRuntimeInfo>();

// Public extension catalogs. These reflect whichever plugin providers are registered with the host; with
// none installed, every capability reports as missing without any license logic. Community or Enterprise
// extensions consume the PluginSdk contracts and register providers, and the catalog updates automatically.
builder.Services.AddSingleton<Labrydor.PluginSdk.Catalog.ICapabilityCatalog, Labrydor.PluginSdk.Catalog.LocalCapabilityCatalog>();
builder.Services.AddSingleton<Labrydor.PluginSdk.Catalog.IExtensionCatalog, Labrydor.PluginSdk.Catalog.LocalExtensionCatalog>();

builder.Services.AddSingleton(new EventCorrelationOptions
{
    DebounceWindow = TimeSpan.FromMilliseconds(ReadNonNegative(builder.Configuration, "EventCorrelation:DebounceMilliseconds", 1000)),
    ReadinessRetryInterval = TimeSpan.FromMilliseconds(ReadPositive(builder.Configuration, "EventCorrelation:ReadinessRetryMilliseconds", 1000))
});
builder.Services.AddSingleton(new FileReadinessOptions
{
    InitialDelay = TimeSpan.FromMilliseconds(ReadNonNegative(builder.Configuration, "FileReadiness:InitialDelayMilliseconds", 1000)),
    StableSizeInterval = TimeSpan.FromMilliseconds(ReadNonNegative(builder.Configuration, "FileReadiness:StableSizeIntervalMilliseconds", 1000)),
    QuietPeriod = TimeSpan.FromMilliseconds(ReadNonNegative(builder.Configuration, "FileReadiness:QuietPeriodMilliseconds", 1000))
});
builder.Services.AddSingleton<ILogicalFilesystemEventStore>(_ =>
    new SqliteLogicalFilesystemEventStore(ResolveDatabasePath()));
builder.Services.AddSingleton<IFileReadinessProbe, FilesystemFileReadinessProbe>();
builder.Services.AddSingleton<FileReadinessEvaluator>();
builder.Services.AddSingleton<LogicalFilesystemEventReadinessProcessor>();
builder.Services.AddSingleton<IFilesystemEventHandler, FilesystemEventCorrelationHandler>();
builder.Services.AddSingleton<FilesystemEventQueueProcessor>();

// Watch filtering (eligibility gate) and the durable workflow engine: eligible logical events are
// dispatched into workflow executions, and actions run in order with retry, timeout, structured
// results, and bounded concurrency so an event storm cannot spawn unbounded work.
builder.Services.AddSingleton(new WatchFilterOptions());
builder.Services.AddSingleton<IWatchFilterEvaluator, WatchFilterEvaluator>();
builder.Services.AddSingleton(new WorkflowSchedulerOptions());
builder.Services.AddSingleton<KeyedConcurrencyLimiter>();

// Safe local filesystem action executors. Each confines its paths to the watch/destination roots,
// refuses to follow reparse points, prevents zip-slip on extraction, and returns structured results.
builder.Services.AddSingleton<IWorkflowActionExecutor, CopyFileActionExecutor>();
builder.Services.AddSingleton<IWorkflowActionExecutor, MoveFileActionExecutor>();
builder.Services.AddSingleton<IWorkflowActionExecutor, RenameFileActionExecutor>();
builder.Services.AddSingleton<IWorkflowActionExecutor, DeleteFileActionExecutor>();
builder.Services.AddSingleton<IWorkflowActionExecutor, CreateDirectoryActionExecutor>();
builder.Services.AddSingleton<IWorkflowActionExecutor, ZipActionExecutor>();
builder.Services.AddSingleton<IWorkflowActionExecutor, ExtractZipActionExecutor>();
builder.Services.AddSingleton<IWorkflowActionExecutor, ExecuteProcessActionExecutor>();
builder.Services.AddSingleton<IWorkflowActionExecutor, ExecutePowerShellActionExecutor>();
builder.Services.AddSingleton<IWorkflowActionExecutor, ExecuteCommandActionExecutor>();

// Local secret store (values encrypted at rest with Windows DPAPI) and audit trail, backing both the
// network actions' credential references and the Local Controller's security operations.
builder.Services.AddSingleton<IAuditEventStore>(_ => new SqliteAuditEventStore(ResolveDatabasePath()));
builder.Services.AddSingleton<ISecretStore>(_ =>
{
    if (OperatingSystem.IsWindows())
    {
        return new DpapiSecretStore(ResolveDatabasePath());
    }

    throw new PlatformNotSupportedException("The local secret store requires Windows DPAPI.");
});

// Network-facing actions. HTTP enforces allowed schemes and an SSRF guard (private targets are opt-in),
// never auto-follows redirects, and resolves credentials from secret references; email and SFTP resolve
// credentials from secrets and never log them.
builder.Services.AddSingleton<IHostAddressResolver, DnsHostAddressResolver>();
builder.Services.AddSingleton<HttpMessageHandler>(_ => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
builder.Services.AddSingleton<IStructuredLogSink, LoggerStructuredLogSink>();
builder.Services.AddSingleton<ISftpTransferClient, SshNetSftpTransferClient>();
builder.Services.AddSingleton<IWorkflowActionExecutor, HttpRequestActionExecutor>();
builder.Services.AddSingleton<IWorkflowActionExecutor, SendEmailActionExecutor>();
builder.Services.AddSingleton<IWorkflowActionExecutor, WriteStructuredLogActionExecutor>();
builder.Services.AddSingleton<IWorkflowActionExecutor>(serviceProvider =>
    new SftpTransferActionExecutor(
        serviceProvider.GetRequiredService<ISecretStore>(),
        serviceProvider.GetService<ISftpTransferClient>()));
builder.Services.AddSingleton<IWorkflowActionExecutor, SendSnmpTrapActionExecutor>();

builder.Services.AddSingleton<WorkflowActionExecutorRegistry>();
builder.Services.AddSingleton<IWorkflowExecutionStore>(_ =>
    new SqliteWorkflowExecutionStore(ResolveDatabasePath()));
builder.Services.AddSingleton<WorkflowDispatcher>();
builder.Services.AddSingleton<WorkflowExecutionRunner>();
builder.Services.AddSingleton<WorkflowPreviewService>();

// Monitoring provider abstraction plus the local Windows native providers and deterministic
// polling fallback. Automatic selection prefers USN, then ReadDirectoryChangesW, then polling
// for local paths, and skips USN for UNC paths.
// Continuity gaps flow into the reconciliation state machine: a lost or degraded continuity report
// durably marks the affected watch as needing reconciliation before it can be treated as healthy.
builder.Services.AddSingleton<IWatchReconciliationStateStore>(_ =>
    new SqliteWatchReconciliationStateStore(ResolveDatabasePath()));
builder.Services.AddSingleton<IReconciliationInventoryStore>(_ =>
    new SqliteReconciliationInventoryStore(ResolveDatabasePath()));
builder.Services.AddSingleton<IDirectoryInventoryScanner, FilesystemDirectoryInventoryScanner>();
builder.Services.AddSingleton(new ReconciliationOptions());
builder.Services.AddSingleton<IMonitorContinuityReporter, ReconciliationMonitorContinuityReporter>();
builder.Services.AddSingleton<IWatchReconciler, WatchReconciler>();
builder.Services.AddSingleton<IReconciliationTargetResolver, ConfigurationReconciliationTargetResolver>();
builder.Services.AddSingleton<WatchReconciliationCoordinator>();

// Local configuration surface backing reconciliation target resolution. Standalone Agents operate
// under local management authority; a future Enterprise integration composes the same contract.
builder.Services.AddSingleton<IManagementAuthorityProvider>(_ =>
    new StaticManagementAuthorityProvider(ManagementAuthority.Local));
builder.Services.AddSingleton<IConfigurationSource>(_ => new SqliteConfigurationSource(ResolveDatabasePath()));
builder.Services.AddSingleton<IEffectiveConfigurationReader, EffectiveConfigurationReader>();
builder.Services.AddSingleton<IConfigurationPackageValidator>(_ =>
    new ConfigurationPackageValidator(new WatchDefinitionValidator(), new WorkflowDefinitionValidator()));
builder.Services.AddSingleton<IConfigurationStager, ConfigurationStager>();
builder.Services.AddSingleton<IConfigurationActivator, ConfigurationActivator>();
builder.Services.AddSingleton<LocalConfigurationService>();

builder.Services.AddSingleton<IRawFilesystemEventSink, DurableRawFilesystemEventSink>();
builder.Services.AddSingleton<IWatchRootAccessor, FilesystemWatchRootAccessor>();
builder.Services.AddSingleton<IFilesystemMonitorSelector, FilesystemMonitorSelector>();
builder.Services.AddSingleton<ICheckpointStore>(_ => new SqliteCheckpointStore(ResolveDatabasePath()));
builder.Services.AddSingleton(new UsnJournalMonitorOptions());
builder.Services.AddSingleton<IUsnJournalReader, WindowsUsnJournalReader>();
builder.Services.AddSingleton<IFilesystemMonitor, UsnJournalFilesystemMonitor>();
builder.Services.AddSingleton(new ReadDirectoryChangesMonitorOptions());
builder.Services.AddSingleton<IReadDirectoryChangesReaderFactory, WindowsReadDirectoryChangesReaderFactory>();
builder.Services.AddSingleton<IFilesystemMonitor, ReadDirectoryChangesFilesystemMonitor>();
builder.Services.AddSingleton(new PollingMonitorOptions
{
    Interval = TimeSpan.FromMilliseconds(ReadPositive(builder.Configuration, "Polling:IntervalMilliseconds", 5000))
});
builder.Services.AddSingleton<IDirectorySnapshotStore>(_ => new SqlitePollingSnapshotStore(ResolveDatabasePath()));
builder.Services.AddSingleton<IFilesystemMonitor, PollingFilesystemMonitor>();
builder.Services.AddSingleton<IFilesystemEventStore>(serviceProvider =>
{
    IClock clock = serviceProvider.GetRequiredService<IClock>();
    return new SqliteFilesystemEventStore(ResolveDatabasePath(), clock);
});
builder.Services.AddSingleton<IWatchControlStore>(_ => new SqliteWatchControlStore(ResolveDatabasePath()));
builder.Services.AddSingleton<ILocalCredentialStore>(_ => new SqliteLocalCredentialStore(ResolveDatabasePath()));
builder.Services.AddSingleton<ILocalTokenHasher, Pbkdf2TokenHasher>();
builder.Services.AddSingleton<ILocalAuthenticator, LocalAuthenticator>();
builder.Services.AddSingleton<LocalRequestAuthorizer>();
builder.Services.AddSingleton<ILocalAuditWriter>(sp =>
    new LocalAuditWriter(sp.GetRequiredService<IAuditEventStore>(), sp.GetRequiredService<IClock>()));
builder.Services.AddSingleton<LocalCredentialService>();
builder.Services.AddSingleton<LocalSecretService>();
builder.Services.AddSingleton<WatchControlService>();
builder.Services.AddSingleton<LocalHistoryService>();
builder.Services.AddSingleton<IEventHistoryReader>(sp => sp.GetRequiredService<LocalHistoryService>());
builder.Services.AddSingleton<IExecutionHistoryReader>(sp => sp.GetRequiredService<LocalHistoryService>());
builder.Services.AddSingleton<LocalDiagnosticsService>();
builder.Services.AddOpenApi();
builder.Services.AddLabrydorLocalConsole();

DataRetentionOptions retentionOptions = new();
builder.Configuration.GetSection("Retention").Bind(retentionOptions);
retentionOptions.Validate();
builder.Services.AddSingleton(retentionOptions);
builder.Services.AddSingleton<IHistoryRetentionStore>(_ => new SqliteHistoryRetentionStore(ResolveDatabasePath()));
builder.Services.AddSingleton<HistoryRetentionService>();
builder.Services.AddSingleton<IHealthContributor, RetentionHealthContributor>();

HealthOptions healthOptions = new()
{
    QueueWarningPendingCount = ReadPositive(builder.Configuration, "Health:QueueWarningPendingCount", 100),
    QueueCriticalPendingCount = ReadPositive(builder.Configuration, "Health:QueueCriticalPendingCount", 1000),
    QueueWarningProcessingCount = ReadPositive(builder.Configuration, "Health:QueueWarningProcessingCount", 50)
};
builder.Services.AddSingleton(healthOptions);
builder.Services.AddSingleton<IHealthContributor, RuntimeHealthContributor>();
builder.Services.AddSingleton<IHealthContributor, QueueHealthContributor>();
builder.Services.AddSingleton<IHealthContributor, ReconciliationHealthContributor>();
builder.Services.AddSingleton<IHealthContributor, WatchControlHealthContributor>();
builder.Services.AddSingleton<IHealthContributor, WatchSessionHealthContributor>();
builder.Services.AddSingleton<IHealthContributor, WorkflowHealthContributor>();
builder.Services.AddSingleton<IHealthSnapshotProvider, HealthSnapshotProvider>();

SnmpOptions snmpOptions = BindSnmpOptions(builder.Configuration);
builder.Services.AddSingleton(snmpOptions);
builder.Services.AddSingleton<ISnmpMetricSource, HealthSnmpMetricSource>();
builder.Services.AddSingleton<ISnmpTrapSender, SharpSnmpTrapSender>();
builder.Services.AddSingleton<SharpSnmpAgent>();
builder.Services.AddSingleton<ISnmpAgent>(serviceProvider =>
    snmpOptions.Enabled
        ? serviceProvider.GetRequiredService<SharpSnmpAgent>()
        : new NoOpSnmpAgent());
builder.Services.AddSingleton<HealthTrapPublisher>();
builder.Services.AddSingleton<IWatchSessionManager, WatchSessionManager>();
builder.Services.AddHostedService<WatchSessionHostedService>();
builder.Services.AddHostedService<SnmpAgentHostedService>();
builder.Services.AddHostedService<RetentionHostedService>();
builder.Services.AddHostedService<Worker>();

var app = builder.Build();
// Own the database before migration, bootstrap, recovery, or monitor startup. The offline recovery
// command follows the same rule and cannot modify a running Agent's credentials/database.
AgentDatabaseOwnership acquiredOwnership;
try
{
    acquiredOwnership = AgentDatabaseOwnership.Acquire(ResolveDatabasePath());
}
catch (InvalidOperationException exception)
{
    Console.Error.WriteLine(exception.Message);
    Environment.ExitCode = 1;
    await app.DisposeAsync();
    return;
}
using AgentDatabaseOwnership databaseOwnership = acquiredOwnership;
if (resetAdminPassword)
{
    await using (app)
    {
        string password = AdminCredentialRecovery.ReadPassword();
        await AdminCredentialRecovery.ResetAsync(
            ResolveDatabasePath(), app.Services.GetRequiredService<LocalCredentialService>(), password, CancellationToken.None);
        Console.WriteLine("Admin console password reset. Previous admin API credentials and console sessions are invalid.");
    }

    return;
}

await LocalApiEndpoints.InitializeLocalApiAsync(app, ResolveDatabasePath());
app.MapLabrydorLocalApi();
app.MapLabrydorLocalConsole();
app.Run();

static int ReadPositive(IConfiguration configuration, string key, int defaultValue)
{
    string? configured = configuration[key];
    if (string.IsNullOrWhiteSpace(configured))
    {
        return defaultValue;
    }

    if (!int.TryParse(configured, out int value) || value <= 0)
    {
        throw new InvalidOperationException($"Configuration value '{key}' must be a positive integer.");
    }

    return value;
}

static int ReadNonNegative(IConfiguration configuration, string key, int defaultValue)
{
    string? configured = configuration[key];
    if (string.IsNullOrWhiteSpace(configured))
    {
        return defaultValue;
    }

    if (!int.TryParse(configured, out int value) || value < 0)
    {
        throw new InvalidOperationException($"Configuration value '{key}' must be a non-negative integer.");
    }

    return value;
}

static SnmpVersionKind ParseSnmpVersion(string? value)
    => string.Equals(value, "v3", StringComparison.OrdinalIgnoreCase)
        ? SnmpVersionKind.V3
        : SnmpVersionKind.V2c;

static SnmpOptions BindSnmpOptions(IConfiguration configuration)
{
    return new SnmpOptions
    {
        Enabled = string.Equals(configuration["Snmp:Enabled"], "true", StringComparison.OrdinalIgnoreCase),
        ListenPort = ReadPositive(configuration, "Snmp:ListenPort", 161),
        AllowPrivilegedPort = string.Equals(configuration["Snmp:AllowPrivilegedPort"], "true", StringComparison.OrdinalIgnoreCase),
        Version = ParseSnmpVersion(configuration["Snmp:Version"]),
        CommunitySecret = configuration["Snmp:CommunitySecret"],
        TrapHost = configuration["Snmp:TrapHost"],
        TrapPort = ReadPositive(configuration, "Snmp:TrapPort", 162),
        V3User = configuration["Snmp:V3User"],
        V3AuthSecret = configuration["Snmp:V3AuthSecret"],
        V3PrivSecret = configuration["Snmp:V3PrivSecret"],
        V3AuthProtocol = configuration["Snmp:V3AuthProtocol"] ?? "SHA256",
        V3PrivProtocol = configuration["Snmp:V3PrivProtocol"] ?? "AES"
    };
}

/// <summary>Exposes the Agent host to the smoke-test project.</summary>
public partial class Program;
