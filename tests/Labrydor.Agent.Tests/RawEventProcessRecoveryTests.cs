using System.Diagnostics;
using Labrydor.Application.Events;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Events;
using Labrydor.Infrastructure.Time;
using Microsoft.Data.Sqlite;

namespace Labrydor.Agent.Tests;

public sealed class RawEventProcessRecoveryTests
{
    [Fact]
    public async Task KilledAgentReclaimsBatchAndRejectsConcurrentAgentWithoutDuplicateCorrelation()
    {
        const int eventCount = 512;
        string directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string database = Path.Combine(directory, "agent.db");
        SqliteFilesystemEventStore raw = new(database, new SystemClock());
        await raw.InitializeAsync(CancellationToken.None);
        WatchId watch = WatchId.New();
        for (int i = 0; i < eventCount; i++)
        {
            await raw.EnqueueAsync(new NewFilesystemEvent(watch, FilesystemEventKind.FileDeleted,
                Path.Combine(directory, $"input-{i}.txt"), null, DateTimeOffset.UtcNow), CancellationToken.None);
        }

        try
        {
            using (AgentProcess first = StartAgent(database, directory, eventCount))
            {
                await WaitUntil(async () => (await raw.GetSummaryAsync(CancellationToken.None)).ProcessingCount > 0,
                    first, "Agent did not claim the raw batch.");
                await first.KillAsync();
            }
            Assert.True((await raw.GetSummaryAsync(CancellationToken.None)).ProcessingCount > 0,
                "Crash injection must leave actual in-flight raw claims to exercise recovery.");

            using (AgentProcess recovered = StartAgent(database, directory, eventCount))
            {
                await WaitUntil(async () => (await raw.GetSummaryAsync(CancellationToken.None)).ProcessedCount == eventCount,
                    recovered, "Restart did not drain all abandoned claims.");
                using AgentProcess duplicate = StartAgent(database, directory, eventCount);
                using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(20));
                try { await duplicate.Process.WaitForExitAsync(timeout.Token); }
                catch (OperationCanceledException)
                {
                    await duplicate.KillAsync();
                    Assert.Fail("Second Agent did not exit: " + await duplicate.Error + await duplicate.Output);
                }
                Assert.NotEqual(0, duplicate.Process.ExitCode);
                Assert.Contains("exclusive Agent database ownership", await duplicate.Error, StringComparison.Ordinal);
                await recovered.KillAsync();
            }

            using (AgentProcess restarted = StartAgent(database, directory, eventCount))
            {
                await WaitUntil(() => Task.FromResult(File.Exists(database + ".owner.lock")), restarted,
                    "Ownership sidecar missing.");
                // Wait for a complete subsequent worker cycle, then verify no completed work was replayed.
                await Task.Delay(1500);
                Assert.False(restarted.Process.HasExited, await restarted.ErrorIfExited());
                Assert.Equal(eventCount, (await raw.GetSummaryAsync(CancellationToken.None)).ProcessedCount);
                await restarted.KillAsync();
            }

            SqliteLogicalFilesystemEventStore logical = new(database);
            Assert.Equal(eventCount, (await logical.GetRecentAsync(eventCount + 1, CancellationToken.None)).Count);
            await using SqliteConnection connection = new($"Data Source={database}");
            await connection.OpenAsync();
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM logical_filesystem_event_sources;";
            Assert.Equal(eventCount, Convert.ToInt32(await command.ExecuteScalarAsync()));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    private static AgentProcess StartAgent(string database, string directory, int batchSize)
    {
        ProcessStartInfo info = new("dotnet")
        {
            WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (string argument in new[]
        {
            typeof(Program).Assembly.Location, "--Storage:DatabasePath=" + database,
            "--Urls=http://127.0.0.1:0", "--Snmp:Enabled=false", "--Retention:Enabled=false",
            "--QueueProcessing:BatchSize=" + batchSize, "--QueueProcessing:IntervalSeconds=1",
            "--EventCorrelation:DebounceMilliseconds=0", "--FileReadiness:InitialDelayMilliseconds=0"
        }) { info.ArgumentList.Add(argument); }
        info.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        info.Environment["Logging__EventLog__LogLevel__Default"] = "None";
        info.Environment.Remove("LABRYDOR_BOOTSTRAP_ADMIN_TOKEN");
        info.Environment.Remove("LABRYDOR_BOOTSTRAP_ADMIN_PASSWORD");
        return new AgentProcess(Process.Start(info)!);
    }

    private static async Task WaitUntil(Func<Task<bool>> condition, AgentProcess child, string failure)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            Assert.False(child.Process.HasExited, await child.ErrorIfExited());
            if (await condition()) { return; }
            await Task.Delay(10);
        }
        Assert.Fail(failure);
    }

    private sealed class AgentProcess : IDisposable
    {
        public Process Process { get; }
        public Task<string> Output { get; }
        public Task<string> Error { get; }
        public AgentProcess(Process process)
        {
            Process = process;
            Output = process.StandardOutput.ReadToEndAsync();
            Error = process.StandardError.ReadToEndAsync();
        }
        public Task<string> ErrorIfExited() => Process.HasExited ? Error : Task.FromResult(string.Empty);
        public async Task KillAsync()
        {
            if (!Process.HasExited) { Process.Kill(entireProcessTree: true); }
            await Process.WaitForExitAsync();
            await Task.WhenAll(Output, Error);
        }
        public void Dispose()
        {
            if (!Process.HasExited) { Process.Kill(entireProcessTree: true); Process.WaitForExit(); }
            Process.Dispose();
        }
    }
}
