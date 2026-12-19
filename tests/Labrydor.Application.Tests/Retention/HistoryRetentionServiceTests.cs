using Labrydor.Application.Health;
using Labrydor.Application.Retention;
using Labrydor.Application.Tests.Reconciliation;
using Labrydor.Domain.Nodes;

namespace Labrydor.Application.Tests.Retention;

public sealed class HistoryRetentionServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task RunOnceUsesBoundedBatchesAndMaintainsStorage()
    {
        DataRetentionOptions options = new()
        {
            BatchSize = 2,
            MaxBatchesPerRun = 3,
            BatchDelayMilliseconds = 0
        };
        FakeRetentionStore store = new(
            new RetentionBatchResult(2, 0, 0, 0, 0),
            new RetentionBatchResult(1, 0, 0, 0, 0));
        HistoryRetentionService service = new(store, new MutableClock(Now), options);

        RetentionBatchResult result = await service.RunOnceAsync(CancellationToken.None);

        Assert.Equal(3, result.RawEventsDeleted);
        Assert.Equal(2, store.PruneCalls);
        Assert.Equal(1, store.MaintenanceCalls);
    }

    [Fact]
    public async Task HealthExposesCountsAndWarnsWhenRetentionIsDisabled()
    {
        DataRetentionOptions options = new() { Enabled = false };
        FakeRetentionStore store = new()
        {
            Snapshot = new RetentionSnapshot(
                10,
                Now.AddDays(-2),
                8,
                Now.AddDays(-2),
                4,
                Now.AddDays(-2),
                6,
                Now.AddDays(-2),
                3,
                Now.AddDays(-2),
                4096,
                1024,
                null,
                null)
        };
        RetentionHealthContributor contributor = new(store, options, new MutableClock(Now));

        HealthComponentSnapshot snapshot = await contributor.ContributeAsync(CancellationToken.None);

        Assert.Equal(OperationalStatus.Warning, snapshot.Status);
        Assert.Contains(snapshot.Findings, finding => finding.Code == HealthFindingCodes.RetentionDisabled);
        Assert.Equal(10, snapshot.Metrics["rawEvents"]);
        Assert.Equal(4096, snapshot.Metrics["databaseBytes"]);
    }

    private sealed class FakeRetentionStore : IHistoryRetentionStore
    {
        private readonly Queue<RetentionBatchResult> _batches;

        public FakeRetentionStore(params RetentionBatchResult[] batches)
        {
            _batches = new Queue<RetentionBatchResult>(batches);
        }

        public int PruneCalls { get; private set; }

        public int MaintenanceCalls { get; private set; }

        public RetentionSnapshot Snapshot { get; set; } = new(
            0, null, 0, null, 0, null, 0, null, 0, null, 0, 0, null, null);

        public Task<RetentionBatchResult> PruneBatchAsync(
            DateTimeOffset nowUtc,
            DataRetentionOptions options,
            CancellationToken cancellationToken)
        {
            PruneCalls++;
            return Task.FromResult(
                _batches.Count > 0
                    ? _batches.Dequeue()
                    : new RetentionBatchResult(0, 0, 0, 0, 0));
        }

        public Task<RetentionSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
            => Task.FromResult(Snapshot);

        public Task<int?> UpdateAuditRetentionDaysAsync(int auditRetentionDays, CancellationToken cancellationToken)
            => Task.FromResult<int?>(DataRetentionOptions.DefaultAuditDays);

        public Task<bool> MaintainStorageAsync(
            DateTimeOffset maintainedAtUtc,
            int incrementalVacuumPages,
            CancellationToken cancellationToken)
        {
            MaintenanceCalls++;
            return Task.FromResult(true);
        }
    }
}
