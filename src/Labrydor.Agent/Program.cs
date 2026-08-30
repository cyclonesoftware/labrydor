using Labrydor.Agent;
using Labrydor.Application.Configuration;
using Labrydor.Application.Events;
using Labrydor.Application.Monitoring;
using Labrydor.Application.Monitoring.Polling;
using Labrydor.Application.Persistence;
using Labrydor.Application.Reconciliation;
using Labrydor.Application.Runtime;
using Labrydor.Application.Security;
using Labrydor.Application.Time;
using Labrydor.Application.Watches.Filtering;
using Labrydor.Application.Workflows;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Configuration;
using Labrydor.Infrastructure.Events;
using Labrydor.Infrastructure.Monitoring.Polling;
using Labrydor.Infrastructure.Persistence;
using Labrydor.Infrastructure.Reconciliation;
using Labrydor.Infrastructure.Security;
using Labrydor.Infrastructure.Time;
using Labrydor.Infrastructure.Workflows;
using Labrydor.Infrastructure.Workflows.Actions;
using Labrydor.Infrastructure.Workflows.Actions.Network;
using Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;
using Labrydor.Platform.Windows.Monitoring.Usn;

var builder = Host.CreateApplicationBuilder(args);

string ResolveDatabasePath()
{
    string configuredPath = builder.Configuration["Storage:DatabasePath"] ?? "data/labrydor-agent.db";
    return Path.IsPathRooted(configuredPath)
        ? configuredPath
        : Path.Combine(AppContext.BaseDirectory, configuredPath);
}

builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<LabrydorRuntimeInfo>();
builder.Services.AddSingleton(new EventCorrelationOptions());
builder.Services.AddSingleton(new FileReadinessOptions());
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
// credentials from secrets and never log them. SFTP has no bundled transport (deferred) and reports so.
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

builder.Services.AddSingleton<WorkflowActionExecutorRegistry>();
builder.Services.AddSingleton<IWorkflowExecutionStore>(_ =>
    new SqliteWorkflowExecutionStore(ResolveDatabasePath()));
builder.Services.AddSingleton<WorkflowDispatcher>();
builder.Services.AddSingleton<WorkflowExecutionRunner>();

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
builder.Services.AddSingleton<Labrydor.Application.Configuration.IConfigurationSource>(
    _ => new InMemoryConfigurationSource());
builder.Services.AddSingleton<IEffectiveConfigurationReader, EffectiveConfigurationReader>();

builder.Services.AddSingleton<IRawFilesystemEventSink, DurableRawFilesystemEventSink>();
builder.Services.AddSingleton<IFilesystemMonitorSelector, FilesystemMonitorSelector>();
builder.Services.AddSingleton<ICheckpointStore>(_ => new SqliteCheckpointStore(ResolveDatabasePath()));
builder.Services.AddSingleton(new UsnJournalMonitorOptions());
builder.Services.AddSingleton<IUsnJournalReader, WindowsUsnJournalReader>();
builder.Services.AddSingleton<IFilesystemMonitor, UsnJournalFilesystemMonitor>();
builder.Services.AddSingleton(new ReadDirectoryChangesMonitorOptions());
builder.Services.AddSingleton<IReadDirectoryChangesReaderFactory, WindowsReadDirectoryChangesReaderFactory>();
builder.Services.AddSingleton<IFilesystemMonitor, ReadDirectoryChangesFilesystemMonitor>();
builder.Services.AddSingleton(new PollingMonitorOptions());
builder.Services.AddSingleton<IDirectorySnapshotStore>(_ => new SqlitePollingSnapshotStore(ResolveDatabasePath()));
builder.Services.AddSingleton<IFilesystemMonitor, PollingFilesystemMonitor>();
builder.Services.AddSingleton<IFilesystemEventStore>(serviceProvider =>
{
    IClock clock = serviceProvider.GetRequiredService<IClock>();
    return new SqliteFilesystemEventStore(ResolveDatabasePath(), clock);
});
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
