using Labrydor.Application.Health;
using Labrydor.Application.Snmp;
using Labrydor.Application.Workflows;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Events;
using Labrydor.Domain.Nodes;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;
using Labrydor.Application.Events;

namespace Labrydor.Application.Tests.Snmp;

public sealed class SnmpObservabilityTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 30, 19, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TrapPayloadIdentifiesNodeWatchWorkflowActionPathAndError()
    {
        WorkflowActionContext context = CreateContext(@"C:\Incoming\order.csv");

        SnmpTrapRequest trap = LabrydorTrapFactory.ActionFailed("lab-node-1", context, "Copy failed: access denied");

        Assert.Equal(LabrydorMib.Trap.ActionFailed, trap.TrapOid);
        Assert.Equal("lab-node-1", trap.NodeName);
        Assert.Equal(context.WatchId.ToString(), trap.WatchId);
        Assert.Equal(context.WorkflowId.ToString(), trap.WorkflowId);
        Assert.Equal(context.Action.Id.ToString(), trap.ActionId);
        Assert.Equal(@"C:\Incoming\order.csv", trap.Path);
        Assert.Equal("Copy failed: access denied", trap.Error);
        Assert.Equal(context.TriggerEvent.CorrelationId, trap.CorrelationId);

        IReadOnlyList<SnmpVarBind> binds = trap.CreateVarBinds();
        Assert.Contains(binds, bind => bind.Oid == LabrydorMib.Trap.NodeName && bind.Value == "lab-node-1");
        Assert.Contains(binds, bind => bind.Oid == LabrydorMib.Trap.WatchId && bind.Value == context.WatchId.ToString());
        Assert.Contains(binds, bind => bind.Oid == LabrydorMib.Trap.WorkflowId && bind.Value == context.WorkflowId.ToString());
        Assert.Contains(binds, bind => bind.Oid == LabrydorMib.Trap.ActionId && bind.Value == context.Action.Id.ToString());
        Assert.Contains(binds, bind => bind.Oid == LabrydorMib.Trap.Path && bind.Value == @"C:\Incoming\order.csv");
        Assert.Contains(binds, bind => bind.Oid == LabrydorMib.Trap.Error && bind.Value == "Copy failed: access denied");
    }

    [Fact]
    public void WorkflowFailedTrapKeepsTheSameContextShape()
    {
        SnmpTrapRequest trap = LabrydorTrapFactory.WorkflowFailed(
            "lab-node-1",
            "watch-1",
            "workflow-1",
            "action-1",
            @"C:\Incoming\order.csv",
            "timed out",
            "corr-1");

        Assert.Equal(LabrydorMib.Trap.WorkflowFailed, trap.TrapOid);
        Assert.Equal("lab-node-1", trap.NodeName);
        Assert.Equal("watch-1", trap.WatchId);
        Assert.Equal("workflow-1", trap.WorkflowId);
        Assert.Equal("action-1", trap.ActionId);
        Assert.Equal(@"C:\Incoming\order.csv", trap.Path);
        Assert.Equal("timed out", trap.Error);
        Assert.Equal("corr-1", trap.CorrelationId);
    }

    [Fact]
    public void HealthTrapDifferIsSilentOnHealthyStartup()
    {
        HealthSnapshot healthy = Snapshot(OperationalStatus.Healthy, QueuePressureLevel.None);

        IReadOnlyList<SnmpTrapRequest> traps = HealthTrapDiffer.Diff("node", previous: null, healthy);

        Assert.Empty(traps);
    }

    [Fact]
    public void HealthTrapDifferEmitsQueuePressureWhenDepthCrossesWarning()
    {
        HealthSnapshot previous = Snapshot(OperationalStatus.Healthy, QueuePressureLevel.None);
        HealthSnapshot current = Snapshot(
            OperationalStatus.Warning,
            QueuePressureLevel.Warning,
            new HealthComponentSnapshot(
                HealthSnapshotProvider.QueueComponentName,
                OperationalStatus.Warning,
                "queue warning",
                new[] { new HealthFinding(HealthFindingCodes.QueuePressureWarning, OperationalStatus.Warning, "pending 120") },
                new Dictionary<string, long> { ["pending"] = 120 }));

        IReadOnlyList<SnmpTrapRequest> traps = HealthTrapDiffer.Diff("node", previous, current);

        Assert.Contains(traps, trap => trap.TrapOid == LabrydorMib.Trap.HealthChanged);
        Assert.Contains(traps, trap => trap.TrapOid == LabrydorMib.Trap.QueuePressure);
        Assert.All(traps, trap => Assert.Equal("node", trap.NodeName));
    }

    [Fact]
    public void HealthTrapDifferEmitsWatchUnhealthyForNewFailedReconciliation()
    {
        WatchId watchId = WatchId.New();
        HealthSnapshot previous = Snapshot(OperationalStatus.Healthy, QueuePressureLevel.None);
        HealthSnapshot current = Snapshot(
            OperationalStatus.Failed,
            QueuePressureLevel.None,
            new HealthComponentSnapshot(
                ReconciliationHealthContributor.ComponentName,
                OperationalStatus.Failed,
                "failed",
                new[]
                {
                    new HealthFinding(
                        HealthFindingCodes.ReconciliationFailed,
                        OperationalStatus.Failed,
                        "Watch root is not available.",
                        watchId.ToString())
                },
                new Dictionary<string, long> { ["failed"] = 1 }));

        IReadOnlyList<SnmpTrapRequest> traps = HealthTrapDiffer.Diff("node", previous, current);

        SnmpTrapRequest watchTrap = Assert.Single(traps, trap => trap.TrapOid == LabrydorMib.Trap.WatchUnhealthy);
        Assert.Equal(watchId.ToString(), watchTrap.WatchId);
        Assert.Equal("Watch root is not available.", watchTrap.Error);
    }

    [Fact]
    public void MetricSourceExposesNodeWatchQueueAndActionScalars()
    {
        HealthSnapshot snapshot = Snapshot(
            OperationalStatus.Warning,
            QueuePressureLevel.Warning,
            new HealthComponentSnapshot(
                HealthSnapshotProvider.QueueComponentName,
                OperationalStatus.Warning,
                "queue",
                Array.Empty<HealthFinding>(),
                new Dictionary<string, long>
                {
                    ["pending"] = 120,
                    ["processing"] = 2,
                    ["processed"] = 50,
                    ["failed"] = 1
                }),
            new HealthComponentSnapshot(
                WatchControlHealthContributor.ComponentName,
                OperationalStatus.Healthy,
                "watches",
                Array.Empty<HealthFinding>(),
                new Dictionary<string, long>
                {
                    ["configured"] = 3,
                    ["paused"] = 1,
                    ["active"] = 2
                }),
            new HealthComponentSnapshot(
                WorkflowHealthContributor.ComponentName,
                OperationalStatus.Warning,
                "workflows",
                Array.Empty<HealthFinding>(),
                new Dictionary<string, long>
                {
                    ["running"] = 1,
                    ["failed"] = 4,
                    ["waitingRetry"] = 2,
                    ["actionsSucceeded"] = 9,
                    ["actionsFailed"] = 4
                }));

        IReadOnlyList<SnmpMetricValue> metrics = HealthSnmpMetricSource.Map(snapshot);

        Assert.Equal("lab-node", Value(metrics, LabrydorMib.Node.Name));
        Assert.Equal(((int)OperationalStatus.Warning).ToString(), Value(metrics, LabrydorMib.Node.Status));
        Assert.Equal("120", Value(metrics, LabrydorMib.Queue.Pending));
        Assert.Equal("1", Value(metrics, LabrydorMib.Queue.Pressure));
        Assert.Equal("3", Value(metrics, LabrydorMib.Watches.Configured));
        Assert.Equal("4", Value(metrics, LabrydorMib.Workflows.Failed));
        Assert.Equal("4", Value(metrics, LabrydorMib.Workflows.ActionsFailed));
    }

    [Fact]
    public void GetComposerReturnsNoSuchObjectForUnknownOids()
    {
        IReadOnlyList<SnmpMetricValue> metrics = new[]
        {
            new SnmpMetricValue(LabrydorMib.Queue.Pending, "queuePending", SnmpValueType.Gauge, "7")
        };

        IReadOnlyList<SnmpVarBind> binds = SnmpResponseComposer.ComposeGet(
            new[] { LabrydorMib.Queue.Pending, "1.3.6.1.4.1.61123.9.9.0" },
            metrics);

        Assert.Equal("7", binds[0].Value);
        Assert.Equal(SnmpResponseComposer.NoSuchObject, binds[1].Value);
    }

    [Fact]
    public void GetNextWalksTheMibInOidOrder()
    {
        IReadOnlyList<SnmpMetricValue> metrics = new[]
        {
            new SnmpMetricValue(LabrydorMib.Queue.Pending, "pending", SnmpValueType.Gauge, "1"),
            new SnmpMetricValue(LabrydorMib.Queue.Failed, "failed", SnmpValueType.Gauge, "2")
        };

        IReadOnlyList<SnmpVarBind> binds = SnmpResponseComposer.ComposeGetNext(new[] { LabrydorMib.Queue.Pending }, metrics);

        Assert.Equal(LabrydorMib.Queue.Failed, binds[0].Oid);
        Assert.Equal("2", binds[0].Value);
    }

    private static string Value(IReadOnlyList<SnmpMetricValue> metrics, string oid)
        => Assert.Single(metrics, metric => metric.Oid == oid).Value;

    private static HealthSnapshot Snapshot(
        OperationalStatus status,
        QueuePressureLevel pressure,
        params HealthComponentSnapshot[] components)
    {
        return new HealthSnapshot("lab-node", "0.1.0-test", status, pressure, Now, components);
    }

    private static WorkflowActionContext CreateContext(string path)
    {
        LogicalFilesystemEventId logicalId = LogicalFilesystemEventId.New();
        LogicalFilesystemEvent trigger = new(
            logicalId,
            FilesystemEventId.New(),
            WatchId.New(),
            FilesystemEventKind.FileCreated,
            path,
            null,
            Now,
            Now,
            LogicalFilesystemEventStatus.Dispatched,
            path.ToUpperInvariant(),
            logicalId.ToString());

        return new WorkflowActionContext(
            WorkflowExecutionId.New(),
            WorkflowId.New(),
            trigger.WatchId,
            @"C:\Incoming",
            new WorkflowActionDefinition(WorkflowActionId.New(), 1, "copy", WorkflowActionKind.CopyFile),
            trigger,
            1);
    }
}
