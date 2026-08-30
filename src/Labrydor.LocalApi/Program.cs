using Labrydor.Application.Configuration;
using Labrydor.Application.Events;
using Labrydor.Application.Health;
using Labrydor.Application.History;
using Labrydor.Application.LocalControl;
using Labrydor.Application.Persistence;
using Labrydor.Application.Reconciliation;
using Labrydor.Application.Runtime;
using Labrydor.Application.Security;
using Labrydor.Application.Snmp;
using Labrydor.Application.Time;
using Labrydor.Application.Workflows;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Events;
using Labrydor.Domain.Nodes;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Events;
using Labrydor.Infrastructure.LocalControl;
using Labrydor.Infrastructure.Persistence;
using Labrydor.Infrastructure.Reconciliation;
using Labrydor.Infrastructure.Security;
using Labrydor.Infrastructure.Time;
using Labrydor.Infrastructure.Workflows;
using Labrydor.LocalApi.Contracts;
using IConfigurationSource = Labrydor.Application.Configuration.IConfigurationSource;

var builder = WebApplication.CreateBuilder(args);

string databasePath = ResolveDatabasePath(builder.Configuration);

builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<LabrydorRuntimeInfo>();
builder.Services.AddOpenApi();

// Security: secret store, credential store, hashing, authentication, and the single server-side
// authorization gate the endpoints use.
builder.Services.AddSingleton<IAuditEventStore>(_ => new SqliteAuditEventStore(databasePath));
builder.Services.AddSingleton<ISecretStore>(_ =>
{
    if (OperatingSystem.IsWindows())
    {
        return new DpapiSecretStore(databasePath);
    }

    throw new PlatformNotSupportedException("The local secret store requires Windows DPAPI.");
});
builder.Services.AddSingleton<ILocalCredentialStore>(_ => new SqliteLocalCredentialStore(databasePath));
builder.Services.AddSingleton<ILocalTokenHasher, Pbkdf2TokenHasher>();
builder.Services.AddSingleton<ILocalAuthenticator, LocalAuthenticator>();
builder.Services.AddSingleton<LocalRequestAuthorizer>();
builder.Services.AddSingleton<ILocalAuditWriter>(sp =>
    new LocalAuditWriter(sp.GetRequiredService<IAuditEventStore>(), sp.GetRequiredService<IClock>()));
builder.Services.AddSingleton<LocalCredentialService>();
builder.Services.AddSingleton<LocalSecretService>();

// Local configuration lifecycle (view/validate/stage/activate) over a single shared source.
builder.Services.AddSingleton<IManagementAuthorityProvider>(_ => new StaticManagementAuthorityProvider(ManagementAuthority.Local));
builder.Services.AddSingleton<IConfigurationSource>(_ => new InMemoryConfigurationSource());
builder.Services.AddSingleton<IEffectiveConfigurationReader, EffectiveConfigurationReader>();
builder.Services.AddSingleton<IConfigurationPackageValidator>(_ =>
    new ConfigurationPackageValidator(new WatchDefinitionValidator(), new WorkflowDefinitionValidator()));
builder.Services.AddSingleton<IConfigurationStager, ConfigurationStager>();
builder.Services.AddSingleton<IConfigurationActivator, ConfigurationActivator>();
builder.Services.AddSingleton<LocalConfigurationService>();

// History, diagnostics, health, and watch control.
builder.Services.AddSingleton<IWorkflowExecutionStore>(_ => new SqliteWorkflowExecutionStore(databasePath));
builder.Services.AddSingleton<IFilesystemEventStore>(sp => new SqliteFilesystemEventStore(databasePath, sp.GetRequiredService<IClock>()));
builder.Services.AddSingleton<ILogicalFilesystemEventStore>(_ => new SqliteLogicalFilesystemEventStore(databasePath));
builder.Services.AddSingleton<IWatchReconciliationStateStore>(_ => new SqliteWatchReconciliationStateStore(databasePath));
builder.Services.AddSingleton<IWatchControlStore>(_ => new SqliteWatchControlStore(databasePath));
builder.Services.AddSingleton(new HealthOptions());
builder.Services.AddSingleton<IHealthContributor, RuntimeHealthContributor>();
builder.Services.AddSingleton<IHealthContributor, QueueHealthContributor>();
builder.Services.AddSingleton<IHealthContributor, ReconciliationHealthContributor>();
builder.Services.AddSingleton<IHealthContributor, WatchControlHealthContributor>();
builder.Services.AddSingleton<IHealthContributor, WorkflowHealthContributor>();
builder.Services.AddSingleton<IHealthSnapshotProvider, HealthSnapshotProvider>();
builder.Services.AddSingleton<ISnmpMetricSource, HealthSnmpMetricSource>();
builder.Services.AddSingleton<LocalHistoryService>();
builder.Services.AddSingleton<IEventHistoryReader>(sp => sp.GetRequiredService<LocalHistoryService>());
builder.Services.AddSingleton<IExecutionHistoryReader>(sp => sp.GetRequiredService<LocalHistoryService>());
builder.Services.AddSingleton<LocalDiagnosticsService>();
builder.Services.AddSingleton<WatchControlService>();

var app = builder.Build();

await InitializeAsync(app);

app.MapOpenApi();
app.UseHttpsRedirection();

// Health is the only unauthenticated endpoint; everything under /api requires a valid token.
app.MapGet("/health", (LabrydorRuntimeInfo runtimeInfo) =>
    runtimeInfo.CreateSnapshot(Environment.MachineName, NodeComponent.LocalController, OperationalStatus.Healthy));

app.MapGet("/api/config", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalConfigurationService svc) =>
{
    (LocalPrincipal? _, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ViewConfiguration);
    if (failure is not null)
    {
        return failure;
    }

    EffectiveConfiguration configuration = await svc.GetEffectiveAsync(ctx.RequestAborted);
    return Results.Ok(ConfigurationRequestMapper.ToResponse(configuration));
});

app.MapPost("/api/config/validate", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalConfigurationService svc, PackageRequest request) =>
{
    (LocalPrincipal? _, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ManageConfiguration);
    if (failure is not null)
    {
        return failure;
    }

    if (!TryMap(request, out ConfigurationPackage package, out IResult? badRequest))
    {
        return badRequest!;
    }

    ConfigurationValidationResult result = svc.Validate(package);
    return Results.Ok(new { result.IsValid, Errors = result.Errors.Select(e => new { e.Code, e.Message, e.Target }) });
});

app.MapPost("/api/config/stage", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalConfigurationService svc, PackageRequest request) =>
{
    (LocalPrincipal? principal, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ManageConfiguration);
    if (failure is not null)
    {
        return failure;
    }

    if (!TryMap(request, out ConfigurationPackage package, out IResult? badRequest))
    {
        return badRequest!;
    }

    ConfigurationStagingResult result = await svc.StageAsync(package, principal!.Name, ctx.RequestAborted);
    return result.Succeeded
        ? Results.Ok(new { result.Succeeded })
        : Results.BadRequest(new { result.Succeeded, Errors = result.Validation.Errors.Select(e => new { e.Code, e.Message, e.Target }) });
});

app.MapPost("/api/config/activate", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalConfigurationService svc) =>
{
    (LocalPrincipal? principal, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ManageConfiguration);
    if (failure is not null)
    {
        return failure;
    }

    ConfigurationActivationResult result = await svc.ActivateAsync(principal!.Name, ctx.RequestAborted);
    return result.Succeeded
        ? Results.Ok(new { result.Succeeded, Version = result.Active!.Version.Value })
        : Results.BadRequest(new { result.Succeeded, result.FailureReason });
});

app.MapGet("/api/watches", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalConfigurationService config, WatchControlService control) =>
{
    (LocalPrincipal? _, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ViewConfiguration);
    if (failure is not null)
    {
        return failure;
    }

    EffectiveConfiguration configuration = await config.GetEffectiveAsync(ctx.RequestAborted);
    IReadOnlyList<WatchControlState> controlStates = await control.GetAllAsync(ctx.RequestAborted);
    Dictionary<Guid, bool> pausedByWatch = controlStates.ToDictionary(s => s.WatchId.Value, s => s.Paused);

    return Results.Ok(configuration.Watches.Select(watch => new
    {
        Id = watch.Id.Value,
        watch.Name,
        watch.RootPath,
        Paused = pausedByWatch.TryGetValue(watch.Id.Value, out bool paused) && paused
    }));
});

app.MapPost("/api/watches/{id:guid}/pause", (HttpContext ctx, LocalRequestAuthorizer authz, WatchControlService control, Guid id) =>
    SetWatchPaused(ctx, authz, control, id, pause: true));

app.MapPost("/api/watches/{id:guid}/resume", (HttpContext ctx, LocalRequestAuthorizer authz, WatchControlService control, Guid id) =>
    SetWatchPaused(ctx, authz, control, id, pause: false));

app.MapGet("/api/health", async (HttpContext ctx, LocalRequestAuthorizer authz, IHealthSnapshotProvider health) =>
{
    (LocalPrincipal? _, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ViewHealth);
    if (failure is not null)
    {
        return failure;
    }

    HealthSnapshot snapshot = await health.GetSnapshotAsync(ctx.RequestAborted);
    return Results.Ok(ToHealthResponse(snapshot));
});

app.MapGet("/api/history/workflows", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalHistoryService history, int? limit) =>
{
    (LocalPrincipal? _, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ViewHistory);
    if (failure is not null)
    {
        return failure;
    }

    var executions = await history.GetRecentWorkflowsAsync(limit ?? 50, ctx.RequestAborted);
    return Results.Ok(executions.Select(ToWorkflowResponse));
});

app.MapGet("/api/history/workflows/{id:guid}", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalHistoryService history, Guid id) =>
{
    (LocalPrincipal? _, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ViewHistory);
    if (failure is not null)
    {
        return failure;
    }

    EventTrace? trace = await history.TraceWorkflowExecutionAsync(new WorkflowExecutionId(id), ctx.RequestAborted);
    return trace is null ? Results.NotFound() : Results.Ok(ToTraceResponse(trace));
});

app.MapGet("/api/history/events", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalHistoryService history) =>
{
    (LocalPrincipal? _, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ViewHistory);
    if (failure is not null)
    {
        return failure;
    }

    return Results.Ok(await history.GetEventSummaryAsync(ctx.RequestAborted));
});

app.MapGet("/api/history/events/raw", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalHistoryService history, int? limit) =>
{
    (LocalPrincipal? _, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ViewHistory);
    if (failure is not null)
    {
        return failure;
    }

    IReadOnlyList<DurableFilesystemEvent> events = await history.GetRecentRawEventsAsync(limit ?? 50, ctx.RequestAborted);
    return Results.Ok(events.Select(ToRawEventResponse));
});

app.MapGet("/api/history/events/logical", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalHistoryService history, int? limit) =>
{
    (LocalPrincipal? _, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ViewHistory);
    if (failure is not null)
    {
        return failure;
    }

    IReadOnlyList<LogicalFilesystemEvent> events = await history.GetRecentLogicalEventsAsync(limit ?? 50, ctx.RequestAborted);
    return Results.Ok(events.Select(ToLogicalEventResponse));
});

app.MapGet("/api/history/trace/raw/{id:guid}", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalHistoryService history, Guid id) =>
{
    (LocalPrincipal? _, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ViewHistory);
    if (failure is not null)
    {
        return failure;
    }

    EventTrace? trace = await history.TraceRawEventAsync(new FilesystemEventId(id), ctx.RequestAborted);
    return trace is null ? Results.NotFound() : Results.Ok(ToTraceResponse(trace));
});

app.MapGet("/api/history/trace/logical/{id:guid}", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalHistoryService history, Guid id) =>
{
    (LocalPrincipal? _, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ViewHistory);
    if (failure is not null)
    {
        return failure;
    }

    EventTrace? trace = await history.TraceLogicalEventAsync(new LogicalFilesystemEventId(id), ctx.RequestAborted);
    return trace is null ? Results.NotFound() : Results.Ok(ToTraceResponse(trace));
});

app.MapGet("/api/audit", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalHistoryService history, int? limit) =>
{
    (LocalPrincipal? _, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ViewAudit);
    if (failure is not null)
    {
        return failure;
    }

    var audit = await history.GetRecentAuditAsync(limit ?? 100, ctx.RequestAborted);
    return Results.Ok(audit.Select(a => new { a.Actor, a.Action, a.Target, a.RecordedAtUtc, a.Source }));
});

app.MapGet("/api/diagnostics", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalDiagnosticsService diagnostics) =>
{
    (LocalPrincipal? _, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ExportDiagnostics);
    if (failure is not null)
    {
        return failure;
    }

    LocalDiagnosticsSnapshot snapshot = await diagnostics.CreateAsync(ctx.RequestAborted);
    return Results.Ok(new
    {
        snapshot.Runtime.Version,
        snapshot.Runtime.NodeName,
        snapshot.Runtime.Status,
        Health = ToHealthResponse(snapshot.Health),
        Events = snapshot.EventSummary,
        UnresolvedReconciliations = snapshot.UnresolvedReconciliations.Count
    });
});

app.MapGet("/api/secrets", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalSecretService secrets) =>
{
    (LocalPrincipal? _, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ManageSecrets);
    if (failure is not null)
    {
        return failure;
    }

    return Results.Ok(await secrets.ListNamesAsync(ctx.RequestAborted));
});

app.MapPut("/api/secrets/{name}", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalSecretService secrets, string name, SecretRequest request) =>
{
    (LocalPrincipal? principal, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ManageSecrets);
    if (failure is not null)
    {
        return failure;
    }

    if (string.IsNullOrEmpty(request.Value))
    {
        return Results.BadRequest(new { Error = "A non-empty 'value' is required." });
    }

    await secrets.SetAsync(name, request.Value, principal!.Name, ctx.RequestAborted);
    return Results.NoContent();
});

app.MapDelete("/api/secrets/{name}", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalSecretService secrets, string name) =>
{
    (LocalPrincipal? principal, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ManageSecrets);
    if (failure is not null)
    {
        return failure;
    }

    bool deleted = await secrets.DeleteAsync(name, principal!.Name, ctx.RequestAborted);
    return deleted ? Results.NoContent() : Results.NotFound();
});

app.MapPost("/api/credentials", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalCredentialService credentials, CredentialRequest request) =>
{
    (LocalPrincipal? principal, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ManageCredentials);
    if (failure is not null)
    {
        return failure;
    }

    if (string.IsNullOrWhiteSpace(request.Name) || !Enum.TryParse(request.Role, ignoreCase: true, out LocalRole role))
    {
        return Results.BadRequest(new { Error = "A 'name' and a valid 'role' are required." });
    }

    string token = await credentials.CreateAsync(request.Name, role, principal!.Name, ctx.RequestAborted);
    return Results.Ok(new { request.Name, Role = role.ToString(), Token = token });
});

app.MapDelete("/api/credentials/{name}", async (HttpContext ctx, LocalRequestAuthorizer authz, LocalCredentialService credentials, string name) =>
{
    (LocalPrincipal? principal, IResult? failure) = await Authorize(ctx, authz, LocalPermission.ManageCredentials);
    if (failure is not null)
    {
        return failure;
    }

    bool removed = await credentials.RemoveAsync(name, principal!.Name, ctx.RequestAborted);
    return removed ? Results.NoContent() : Results.NotFound();
});

app.Run();
return;

static string ResolveDatabasePath(IConfiguration configuration)
{
    string configuredPath = configuration["Storage:DatabasePath"] ?? "data/labrydor-agent.db";
    return Path.IsPathRooted(configuredPath) ? configuredPath : Path.Combine(AppContext.BaseDirectory, configuredPath);
}

static async Task InitializeAsync(WebApplication app)
{
    string path = ResolveDatabasePath(app.Configuration);
    await new SqliteLocalDatabaseMigrator(path).MigrateAsync(CancellationToken.None);

    // One-time bootstrap: if there are no credentials yet, an operator can seed the first admin via an
    // environment variable so the authenticated API becomes usable without shipping a default password.
    ILocalCredentialStore credentialStore = app.Services.GetRequiredService<ILocalCredentialStore>();
    IReadOnlyList<LocalCredential> existing = await credentialStore.GetAllAsync(CancellationToken.None);
    string? bootstrapToken = Environment.GetEnvironmentVariable("LABRYDOR_BOOTSTRAP_ADMIN_TOKEN");

    if (existing.Count == 0 && !string.IsNullOrWhiteSpace(bootstrapToken))
    {
        ILocalTokenHasher hasher = app.Services.GetRequiredService<ILocalTokenHasher>();
        string salt = hasher.CreateSalt();
        await credentialStore.UpsertAsync(
            new LocalCredential("admin", LocalRole.Admin, hasher.Hash(bootstrapToken, salt), salt, DateTimeOffset.UtcNow),
            CancellationToken.None);
    }
}

static async Task<(LocalPrincipal? Principal, IResult? Failure)> Authorize(
    HttpContext context,
    LocalRequestAuthorizer authorizer,
    LocalPermission permission)
{
    string? token = ExtractBearerToken(context);
    LocalAuthorizationResult result = await authorizer.AuthorizeAsync(token, permission, context.RequestAborted);

    if (!result.IsAuthenticated)
    {
        return (null, Results.StatusCode(StatusCodes.Status401Unauthorized));
    }

    if (!result.IsAuthorized)
    {
        return (null, Results.StatusCode(StatusCodes.Status403Forbidden));
    }

    return (result.Principal, null);
}

static string? ExtractBearerToken(HttpContext context)
{
    string? header = context.Request.Headers.Authorization;
    const string prefix = "Bearer ";
    return header is not null && header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
        ? header[prefix.Length..].Trim()
        : null;
}

static async Task<IResult> SetWatchPaused(HttpContext ctx, LocalRequestAuthorizer authz, WatchControlService control, Guid id, bool pause)
{
    (LocalPrincipal? principal, IResult? failure) = await Authorize(ctx, authz, LocalPermission.PauseResumeWatch);
    if (failure is not null)
    {
        return failure;
    }

    WatchId watchId = new(id);
    if (pause)
    {
        await control.PauseAsync(watchId, principal!.Name, ctx.RequestAborted);
    }
    else
    {
        await control.ResumeAsync(watchId, principal!.Name, ctx.RequestAborted);
    }

    return Results.NoContent();
}

static bool TryMap(PackageRequest request, out ConfigurationPackage package, out IResult? badRequest)
{
    try
    {
        package = ConfigurationRequestMapper.ToPackage(request);
        badRequest = null;
        return true;
    }
    catch (Exception exception) when (exception is ArgumentException or FormatException or Labrydor.Domain.Common.DomainValidationException)
    {
        package = ConfigurationPackage.Empty;
        badRequest = Results.BadRequest(new { Error = exception.Message });
        return false;
    }
}

static object ToHealthResponse(HealthSnapshot snapshot) => new
{
    snapshot.NodeName,
    snapshot.Version,
    Status = snapshot.Status.ToString(),
    QueuePressure = snapshot.QueuePressure.ToString(),
    snapshot.ObservedAtUtc,
    Components = snapshot.Components.Select(component => new
    {
        component.Name,
        Status = component.Status.ToString(),
        component.Summary,
        Findings = component.Findings.Select(finding => new
        {
            finding.Code,
            Status = finding.Status.ToString(),
            finding.Message,
            finding.Target
        }),
        component.Metrics
    })
};

static object ToWorkflowResponse(WorkflowExecutionState execution) => new
{
    Id = execution.Id.ToString(),
    WorkflowId = execution.WorkflowId.ToString(),
    WatchId = execution.WatchId.ToString(),
    LogicalEventId = execution.LogicalEventId.ToString(),
    Status = execution.Status.ToString(),
    execution.RetryCount,
    execution.UpdatedAtUtc,
    execution.LastError
};

static object ToRawEventResponse(DurableFilesystemEvent filesystemEvent) => new
{
    Id = filesystemEvent.Id.ToString(),
    WatchId = filesystemEvent.WatchId.ToString(),
    Kind = filesystemEvent.Kind.ToString(),
    filesystemEvent.Path,
    filesystemEvent.PreviousPath,
    Status = filesystemEvent.Status.ToString(),
    filesystemEvent.ObservedAtUtc,
    filesystemEvent.LastError
};

static object ToLogicalEventResponse(LogicalFilesystemEvent logicalEvent) => new
{
    Id = logicalEvent.Id.ToString(),
    RawEventId = logicalEvent.RawEventId?.ToString(),
    WatchId = logicalEvent.WatchId.ToString(),
    Kind = logicalEvent.Kind.ToString(),
    logicalEvent.Path,
    logicalEvent.CorrelationId,
    Status = logicalEvent.Status.ToString(),
    logicalEvent.ObservedAtUtc
};

static object ToTraceResponse(EventTrace trace) => new
{
    RawEvents = trace.RawEvents.Select(ToRawEventResponse),
    LogicalEvent = trace.LogicalEvent is null ? null : ToLogicalEventResponse(trace.LogicalEvent),
    Workflow = trace.WorkflowExecution is null ? null : ToWorkflowResponse(trace.WorkflowExecution),
    Actions = trace.Actions.Select(action => new
    {
        Id = action.Id.ToString(),
        ActionId = action.ActionId.ToString(),
        Status = action.Status.ToString(),
        action.Attempt,
        action.ResultCode,
        action.Error,
        action.UpdatedAtUtc
    })
};

public sealed record SecretRequest(string Value);

public sealed record CredentialRequest(string Name, string Role);

/// <summary>Exposes the API host to the test project.</summary>
public partial class Program;
