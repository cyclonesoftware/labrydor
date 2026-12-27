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
using Labrydor.Infrastructure.Time;
using Labrydor.Infrastructure.Workflows;
using Labrydor.Infrastructure.Workflows.Actions;
using Labrydor.Infrastructure.Workflows.Actions.Network;
using Labrydor.LocalApi;
using Labrydor.LocalApi.Console;
using Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;
using Labrydor.Platform.Windows.Monitoring.Usn;
using IConfigurationSource = Labrydor.Application.Configuration.IConfigurationSource;

namespace Labrydor.Hosting;

/// <summary>
/// Registers everything a single Agent needs. The order matters: some services, such as monitors and action
/// executors, are used in the order they are registered. The database path is read when a service is created, so that
/// settings added while the host is being built still count.
/// </summary>
internal static class AgentServices
{
    public static void Add(IServiceCollection services, IConfiguration configuration, Func<string> databasePath)
    {
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<LabrydorRuntimeInfo>();

        // Public extension catalogs. These reflect whichever plugin providers are registered with the host; with
        // none installed, every capability reports as missing without any license logic. Extensions
        // consume the PluginSdk contracts and register providers, and the catalog updates automatically.
        services.AddSingleton<Labrydor.PluginSdk.Catalog.ICapabilityCatalog, Labrydor.PluginSdk.Catalog.LocalCapabilityCatalog>();
        services.AddSingleton<Labrydor.PluginSdk.Catalog.IExtensionCatalog, Labrydor.PluginSdk.Catalog.LocalExtensionCatalog>();

        AddEventProcessing(services, configuration, databasePath);
        AddWorkflowActions(services, databasePath);
        AddWorkflowEngine(services, databasePath);
        AddReconciliation(services, databasePath);
        AddConfiguration(services, databasePath);
        AddMonitoring(services, configuration, databasePath);
        AddLocalManagement(services, databasePath);
        AddRetentionAndHealth(services, configuration, databasePath);
        AddBackgroundServices(services);
    }

    private static void AddEventProcessing(IServiceCollection services, IConfiguration configuration, Func<string> databasePath)
    {
        services.AddSingleton(new EventCorrelationOptions
        {
            DebounceWindow = TimeSpan.FromMilliseconds(ReadNonNegative(configuration, "EventCorrelation:DebounceMilliseconds", 1000)),
            ReadinessRetryInterval = TimeSpan.FromMilliseconds(ReadPositive(configuration, "EventCorrelation:ReadinessRetryMilliseconds", 1000))
        });
        services.AddSingleton(new FileReadinessOptions
        {
            InitialDelay = TimeSpan.FromMilliseconds(ReadNonNegative(configuration, "FileReadiness:InitialDelayMilliseconds", 1000)),
            StableSizeInterval = TimeSpan.FromMilliseconds(ReadNonNegative(configuration, "FileReadiness:StableSizeIntervalMilliseconds", 1000)),
            QuietPeriod = TimeSpan.FromMilliseconds(ReadNonNegative(configuration, "FileReadiness:QuietPeriodMilliseconds", 1000)),
            RequireExclusiveAccess = configuration.GetValue<bool>("FileReadiness:RequireExclusiveAccess")
        });
        services.AddSingleton<ILogicalFilesystemEventStore>(_ =>
            new SqliteLogicalFilesystemEventStore(databasePath()));
        services.AddSingleton<IFileReadinessProbe, FilesystemFileReadinessProbe>();
        services.AddSingleton<FileReadinessEvaluator>();
        services.AddSingleton<LogicalFilesystemEventReadinessProcessor>();
        services.AddSingleton<IFilesystemEventHandler, FilesystemEventCorrelationHandler>();
        services.AddSingleton<FilesystemEventQueueProcessor>();

        // Watch filtering (eligibility gate) and the durable workflow engine: eligible logical events are
        // dispatched into workflow executions, and actions run in order with retry, timeout, structured
        // results, and bounded concurrency so an event storm cannot spawn unbounded work.
        services.AddSingleton(new WatchFilterOptions());
        services.AddSingleton<IWatchFilterEvaluator, WatchFilterEvaluator>();
        services.AddSingleton(new WorkflowSchedulerOptions());
        services.AddSingleton<KeyedConcurrencyLimiter>();
    }

    private static void AddWorkflowActions(IServiceCollection services, Func<string> databasePath)
    {
        // Safe local filesystem action executors. Each confines its paths to the watch/destination roots,
        // refuses to follow reparse points, prevents zip-slip on extraction, and returns structured results.
        services.AddSingleton<IWorkflowActionExecutor, CopyFileActionExecutor>();
        services.AddSingleton<IWorkflowActionExecutor, MoveFileActionExecutor>();
        services.AddSingleton<IWorkflowActionExecutor, RenameFileActionExecutor>();
        services.AddSingleton<IWorkflowActionExecutor, DeleteFileActionExecutor>();
        services.AddSingleton<IWorkflowActionExecutor, CreateDirectoryActionExecutor>();
        services.AddSingleton<IWorkflowActionExecutor, ZipActionExecutor>();
        services.AddSingleton<IWorkflowActionExecutor, ExtractZipActionExecutor>();
        services.AddSingleton<IWorkflowActionExecutor, ExecuteProcessActionExecutor>();
        services.AddSingleton<IWorkflowActionExecutor, ExecutePowerShellActionExecutor>();
        services.AddSingleton<IWorkflowActionExecutor, ExecuteCommandActionExecutor>();

        // Local secret store (values encrypted at rest with Windows DPAPI) and audit trail, backing both the
        // network actions' credential references and the Local Controller's security operations.
        services.AddSingleton<IAuditEventStore>(_ => new SqliteAuditEventStore(databasePath()));
        services.AddSingleton<ISecretStore>(_ =>
        {
            if (OperatingSystem.IsWindows())
            {
                return new DpapiSecretStore(databasePath());
            }

            throw new PlatformNotSupportedException("The local secret store requires Windows DPAPI.");
        });

        // Network-facing actions. HTTP enforces allowed schemes and an SSRF guard (private targets are opt-in),
        // never auto-follows redirects, and resolves credentials from secret references; email and SFTP resolve
        // credentials from secrets and never log them.
        services.AddSingleton<IHostAddressResolver, DnsHostAddressResolver>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddSingleton<IStructuredLogSink, LoggerStructuredLogSink>();
        services.AddSingleton<ISftpTransferClient, SshNetSftpTransferClient>();
        services.AddSingleton<IWorkflowActionExecutor>(serviceProvider =>
            new HttpRequestActionExecutor(
                serviceProvider.GetRequiredService<ISecretStore>(),
                serviceProvider.GetRequiredService<IHostAddressResolver>()));
        services.AddSingleton<IWorkflowActionExecutor, SendEmailActionExecutor>();
        services.AddSingleton<IWorkflowActionExecutor, WriteStructuredLogActionExecutor>();
        services.AddSingleton<IWorkflowActionExecutor>(serviceProvider =>
            new SftpTransferActionExecutor(
                serviceProvider.GetRequiredService<ISecretStore>(),
                serviceProvider.GetService<ISftpTransferClient>()));
    }

    private static void AddWorkflowEngine(IServiceCollection services, Func<string> databasePath)
    {
        services.AddSingleton<WorkflowActionExecutorRegistry>();
        services.AddSingleton<IWorkflowExecutionStore>(_ =>
            new SqliteWorkflowExecutionStore(databasePath()));
        services.AddSingleton<WorkflowDispatcher>();
        services.AddSingleton<WorkflowExecutionRunner>();
        services.AddSingleton<WorkflowPreviewService>();
    }

    private static void AddReconciliation(IServiceCollection services, Func<string> databasePath)
    {
        // Monitoring provider abstraction plus the local Windows native providers and deterministic
        // polling fallback. Automatic selection prefers USN, then ReadDirectoryChangesW, then polling
        // for local paths, and skips USN for UNC paths.
        // Continuity gaps flow into the reconciliation state machine: a lost or degraded continuity report
        // durably marks the affected watch as needing reconciliation before it can be treated as healthy.
        services.AddSingleton<IWatchReconciliationStateStore>(_ =>
            new SqliteWatchReconciliationStateStore(databasePath()));
        services.AddSingleton<IReconciliationInventoryStore>(_ =>
            new SqliteReconciliationInventoryStore(databasePath()));
        services.AddSingleton<IDirectoryInventoryScanner, FilesystemDirectoryInventoryScanner>();
        services.AddSingleton(new ReconciliationOptions());
        services.AddSingleton<IMonitorContinuityReporter, ReconciliationMonitorContinuityReporter>();
        services.AddSingleton<IWatchReconciler, WatchReconciler>();
        services.AddSingleton<IReconciliationTargetResolver, ConfigurationReconciliationTargetResolver>();
        services.AddSingleton<WatchReconciliationCoordinator>();
    }

    private static void AddConfiguration(IServiceCollection services, Func<string> databasePath)
    {
        // Local configuration surface backing reconciliation target resolution. Standalone Agents operate
        // under local management authority; another host can supply a different authority through the same contract.
        services.AddSingleton<IManagementAuthorityProvider>(_ =>
            new StaticManagementAuthorityProvider(ManagementAuthority.Local));
        services.AddSingleton<IConfigurationSource>(_ => new SqliteConfigurationSource(databasePath()));
        services.AddSingleton<IEffectiveConfigurationReader, EffectiveConfigurationReader>();
        services.AddSingleton<IConfigurationPackageValidator>(_ =>
            new ConfigurationPackageValidator(new WatchDefinitionValidator(), new WorkflowDefinitionValidator()));
        services.AddSingleton<IConfigurationStager, ConfigurationStager>();
        services.AddSingleton<IConfigurationActivator, ConfigurationActivator>();
        services.AddSingleton<LocalConfigurationService>();
    }

    private static void AddMonitoring(IServiceCollection services, IConfiguration configuration, Func<string> databasePath)
    {
        services.AddSingleton<IRawFilesystemEventSink, DurableRawFilesystemEventSink>();
        services.AddSingleton<IWatchRootAccessor, FilesystemWatchRootAccessor>();
        services.AddSingleton<IFilesystemMonitorSelector, FilesystemMonitorSelector>();
        services.AddSingleton<ICheckpointStore>(_ => new SqliteCheckpointStore(databasePath()));
        services.AddSingleton(new UsnJournalMonitorOptions());
        services.AddSingleton<IUsnJournalReader, WindowsUsnJournalReader>();
        services.AddSingleton<IFilesystemMonitor, UsnJournalFilesystemMonitor>();
        services.AddSingleton(new ReadDirectoryChangesMonitorOptions());
        services.AddSingleton<IReadDirectoryChangesReaderFactory, WindowsReadDirectoryChangesReaderFactory>();
        services.AddSingleton<IFilesystemMonitor>(serviceProvider =>
            new ReadDirectoryChangesFilesystemMonitor(
                serviceProvider.GetRequiredService<IReadDirectoryChangesReaderFactory>(),
                serviceProvider.GetRequiredService<ReadDirectoryChangesMonitorOptions>(),
                serviceProvider.GetRequiredService<IClock>(),
                new SqlitePollingSnapshotStore(
                    databasePath(),
                    ReadDirectoryChangesFilesystemMonitor.SnapshotProviderName)));
        services.AddSingleton(new PollingMonitorOptions
        {
            Interval = TimeSpan.FromMilliseconds(ReadPositive(configuration, "Polling:IntervalMilliseconds", 5000))
        });
        services.AddSingleton<IDirectorySnapshotStore>(_ => new SqlitePollingSnapshotStore(databasePath()));
        services.AddSingleton<IFilesystemMonitor, PollingFilesystemMonitor>();
        services.AddSingleton<IFilesystemEventStore>(serviceProvider =>
        {
            IClock clock = serviceProvider.GetRequiredService<IClock>();
            return new SqliteFilesystemEventStore(databasePath(), clock);
        });
    }

    private static void AddLocalManagement(IServiceCollection services, Func<string> databasePath)
    {
        services.AddSingleton<IWatchControlStore>(_ => new SqliteWatchControlStore(databasePath()));
        services.AddSingleton<ILocalNetworkSettingsStore>(_ => new SqliteLocalNetworkSettingsStore(databasePath()));
        services.AddSingleton<LocalNetworkSettingsService>();
        services.AddSingleton<ILocalCredentialStore>(_ => new SqliteLocalCredentialStore(databasePath()));
        services.AddSingleton<ILocalTokenHasher, Pbkdf2TokenHasher>();
        services.AddSingleton<ILocalAuthenticator, LocalAuthenticator>();
        services.AddSingleton<LocalRequestAuthorizer>();
        services.AddSingleton<ILocalAuditWriter>(sp =>
            new LocalAuditWriter(sp.GetRequiredService<IAuditEventStore>(), sp.GetRequiredService<IClock>()));
        services.AddSingleton<LocalCredentialService>();
        services.AddSingleton<LocalUserService>();
        services.AddSingleton<IDatabaseRecoveryKeyStore>(_ => new AgentDatabaseRecovery(databasePath()));
        services.AddSingleton<DatabaseRecoveryKeyService>();
        services.AddSingleton<LocalSecretService>();
        services.AddSingleton<WatchControlService>();
        services.AddSingleton<LocalHistoryService>();
        services.AddSingleton<IEventHistoryReader>(sp => sp.GetRequiredService<LocalHistoryService>());
        services.AddSingleton<IExecutionHistoryReader>(sp => sp.GetRequiredService<LocalHistoryService>());
        services.AddSingleton<LocalDiagnosticsService>();
        services.AddOpenApi();
        services.AddLabrydorLocalConsole();
        services.AddSingleton(_ => new InitialAdminPasswordFile(databasePath()));
    }

    private static void AddRetentionAndHealth(IServiceCollection services, IConfiguration configuration, Func<string> databasePath)
    {
        DataRetentionOptions retentionOptions = new();
        configuration.GetSection("Retention").Bind(retentionOptions);
        retentionOptions.Validate();
        services.AddSingleton(retentionOptions);
        services.AddSingleton<IHistoryRetentionStore>(_ => new SqliteHistoryRetentionStore(databasePath()));
        services.AddSingleton<HistoryRetentionService>();
        services.AddSingleton<IHealthContributor, RetentionHealthContributor>();

        HealthOptions healthOptions = new()
        {
            QueueWarningPendingCount = ReadPositive(configuration, "Health:QueueWarningPendingCount", 100),
            QueueCriticalPendingCount = ReadPositive(configuration, "Health:QueueCriticalPendingCount", 1000),
            QueueWarningProcessingCount = ReadPositive(configuration, "Health:QueueWarningProcessingCount", 50)
        };
        services.AddSingleton(healthOptions);
        services.AddSingleton<IHealthContributor, RuntimeHealthContributor>();
        services.AddSingleton<IHealthContributor, QueueHealthContributor>();
        services.AddSingleton<IHealthContributor, ReconciliationHealthContributor>();
        services.AddSingleton<IHealthContributor, WatchControlHealthContributor>();
        services.AddSingleton<IHealthContributor, WatchSessionHealthContributor>();
        services.AddSingleton<IHealthContributor, WorkflowHealthContributor>();
        services.AddSingleton<IHealthSnapshotProvider, HealthSnapshotProvider>();
    }

    private static void AddBackgroundServices(IServiceCollection services)
    {
        services.AddSingleton<IWatchSessionManager, WatchSessionManager>();
        services.AddHostedService<WatchSessionHostedService>();
        services.AddHostedService<RetentionHostedService>();
        services.AddHostedService<Worker>();
    }

    private static int ReadPositive(IConfiguration configuration, string key, int defaultValue)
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

    private static int ReadNonNegative(IConfiguration configuration, string key, int defaultValue)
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
}
