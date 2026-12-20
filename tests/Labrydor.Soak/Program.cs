using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Labrydor.Soak;
using Microsoft.Data.Sqlite;

// Sustained soak harness for the Labrydor Agent. It runs the real Agent host, configures one watch whose
// workflow moves each arriving file into a processed folder, offers a steady file stream plus bursts
// (optionally hard-killing the Agent on a schedule), samples resource use, then drains and verifies that
// every written file was delivered exactly once. Exit code 0 means every check passed.

SoakOptions options;
try
{
    options = SoakOptions.Parse(args);
}
catch (ArgumentException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 2;
}

string agentPath = options.AgentPath ?? DefaultAgentPath();
if (!File.Exists(agentPath))
{
    Console.Error.WriteLine($"Agent not found at {agentPath}. Build the solution in Release or pass --agent=<path>.");
    return 2;
}

string root = options.WorkRoot ?? Path.Combine(Path.GetTempPath(), "LabrydorSoak", DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
string incoming = Path.Combine(root, "incoming");
string processed = Path.Combine(root, "processed");
string agentDirectory = Path.Combine(root, "agent");
foreach (string directory in new[] { incoming, processed, agentDirectory })
{
    Directory.CreateDirectory(directory);
}

// Run from a private copy so a long soak never locks the build output, and the binaries under test
// cannot change mid-run.
string agentCopy = Path.Combine(root, "agent-bin");
CopyDirectory(Path.GetDirectoryName(Path.GetFullPath(agentPath))!, agentCopy);
agentPath = Path.Combine(agentCopy, Path.GetFileName(agentPath));

string database = Path.Combine(agentDirectory, "labrydor-agent.db");
string samplesPath = Path.Combine(root, "samples.csv");
Console.WriteLine($"Soak work root: {root}");
Console.WriteLine($"Agent: {agentPath}");
Console.WriteLine($"Duration {options.DurationMinutes} min, {options.FilesPerSecond}/s steady, burst {options.BurstSize} every {options.BurstEveryMinutes} min, kill every {(options.KillEveryMinutes > 0 ? options.KillEveryMinutes + " min" : "never")}");

using CancellationTokenSource abort = new();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; abort.Cancel(); };

using AgentProcess agent = new(agentPath, database, root, options.AgentArguments);
List<string> failures = [];
List<Sample> samples = [];
int restarts = 0;
Stopwatch elapsed = Stopwatch.StartNew();
FileProducer producer = new(incoming, options);
TimeSpan? drainTime = null;

try
{
    await agent.StartAsync(abort.Token);
    await ConfigureAsync(agent.Client, incoming, processed, options.MonitoringMode, abort.Token);

    // A watch's first scan is its baseline: files that exist before the session starts are not new.
    // Wait for the session to settle so every file the producer writes is a genuine arrival.
    DateTime settleDeadline = DateTime.UtcNow.AddSeconds(90);
    string settled;
    while ((settled = await ReadHealthStatusAsync(abort.Token)) != "Healthy" && DateTime.UtcNow < settleDeadline)
    {
        await Task.Delay(500, abort.Token);
    }

    if (settled != "Healthy")
    {
        throw new TimeoutException($"The watch did not report Healthy within 90 seconds (last status: {settled}).");
    }

    await Task.Delay(TimeSpan.FromSeconds(6), abort.Token);
    Console.WriteLine($"Agent ready on port {agent.Port}; watch active.");

    await File.WriteAllTextAsync(samplesPath, Sample.Header + Environment.NewLine, abort.Token);
    using CancellationTokenSource sampling = CancellationTokenSource.CreateLinkedTokenSource(abort.Token);
    Task sampler = SampleLoopAsync(sampling.Token);

    TimeSpan duration = TimeSpan.FromMinutes(options.DurationMinutes);
    Task produce = producer.RunAsync(duration, abort.Token);
    if (options.KillEveryMinutes > 0)
    {
        TimeSpan killInterval = TimeSpan.FromMinutes(options.KillEveryMinutes);
        TimeSpan nextKill = killInterval;
        while (!produce.IsCompleted)
        {
            await Task.WhenAny(produce, Task.Delay(1000, abort.Token));
            if (!produce.IsCompleted && elapsed.Elapsed >= nextKill)
            {
                Console.WriteLine($"[{Clock()}] Hard-killing the Agent (restart {restarts + 1}).");
                await agent.KillAsync();
                await agent.StartAsync(abort.Token);
                restarts++;
                nextKill += killInterval;
            }
        }
    }

    await produce;
    Console.WriteLine($"[{Clock()}] Production finished: {producer.Written} files written, {producer.WriteFailures} write failures. Draining...");

    Stopwatch drain = Stopwatch.StartNew();
    TimeSpan drainLimit = TimeSpan.FromMinutes(options.DrainTimeoutMinutes);
    while (drain.Elapsed < drainLimit)
    {
        if (!agent.IsRunning)
        {
            failures.Add($"Agent exited unexpectedly during drain (exit code {agent.Process.ExitCode}).");
            break;
        }

        if (CountFiles(processed) >= producer.Written && CountFiles(incoming) == 0)
        {
            drainTime = drain.Elapsed;
            break;
        }

        await Task.Delay(2000, abort.Token);
    }

    // Allow one more worker cycle so terminal statuses are persisted before the final read.
    await Task.Delay(TimeSpan.FromSeconds(12), abort.Token);
    await sampling.CancelAsync();
    await sampler;
    await RecordSampleAsync(CancellationToken.None);
}
catch (Exception exception) when (exception is InvalidOperationException or TimeoutException or HttpRequestException or OperationCanceledException)
{
    failures.Add("Harness aborted: " + exception.Message);
}
finally
{
    if (!agent.IsRunning && failures.Count == 0)
    {
        failures.Add("Agent was not running at the end of the soak.");
    }

    await agent.KillAsync();
    SqliteConnection.ClearAllPools();
}

// Delivery: compare file names written with file names delivered.
HashSet<string> written = new(producer.Names, StringComparer.OrdinalIgnoreCase);
HashSet<string> delivered = new(Directory.EnumerateFiles(processed).Select(Path.GetFileName)!, StringComparer.OrdinalIgnoreCase);
string[] missing = written.Except(delivered).Order(StringComparer.Ordinal).ToArray();
string[] unexpected = delivered.Except(written).Order(StringComparer.Ordinal).ToArray();
string[] leftover = Directory.EnumerateFiles(incoming).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;

if (drainTime is null)
{
    failures.Add($"Backlog did not drain within {options.DrainTimeoutMinutes} minutes.");
}

if (missing.Length > 0)
{
    failures.Add($"{missing.Length} written file(s) were never delivered (first: {missing[0]}).");
}

if (unexpected.Length > 0)
{
    failures.Add($"{unexpected.Length} unexpected file(s) in the processed folder (first: {unexpected[0]}).");
}

if (leftover.Length > 0)
{
    failures.Add($"{leftover.Length} file(s) left in the incoming folder (first: {leftover[0]}).");
}

if (producer.WriteFailures > 0)
{
    failures.Add($"{producer.WriteFailures} file write(s) failed in the producer.");
}

Dictionary<string, Dictionary<string, long>> statuses = [];
try
{
    statuses = DatabaseAudit.Read(database);
    long failedWorkflows = statuses["workflow_executions"].GetValueOrDefault("Failed");
    long openWorkflows = statuses["workflow_executions"].Where(pair => pair.Key is "Pending" or "Running" or "WaitingForRetry").Sum(pair => pair.Value);
    if (failedWorkflows > 0)
    {
        failures.Add($"{failedWorkflows} workflow execution(s) ended Failed.");
    }

    if (openWorkflows > 0)
    {
        failures.Add($"{openWorkflows} workflow execution(s) never reached a terminal status.");
    }
}
catch (SqliteException exception)
{
    failures.Add("Database audit failed: " + exception.Message);
}

MemoryTrend trend = MemoryTrend.From(samples);
if (trend.GrowthPercent is { } growth && growth > options.MaxMemoryGrowthPercent)
{
    failures.Add($"Working set grew {growth:F0}% from the second quarter to the last quarter of the run (limit {options.MaxMemoryGrowthPercent}%).");
}

var summary = new
{
    Passed = failures.Count == 0,
    Failures = failures,
    Options = options,
    WorkRoot = root,
    ElapsedMinutes = Math.Round(elapsed.Elapsed.TotalMinutes, 1),
    Written = written.Count,
    Delivered = delivered.Count,
    Missing = missing.Length,
    Unexpected = unexpected.Length,
    LeftInIncoming = leftover.Length,
    Restarts = restarts,
    DrainSeconds = drainTime is { } d ? Math.Round(d.TotalSeconds) : (double?)null,
    PeakBacklog = samples.Count == 0 ? 0 : samples.Max(sample => sample.Written - sample.Delivered),
    WorkingSetMb = new { Start = trend.Start, Peak = trend.Peak, End = trend.End, trend.GrowthPercent },
    PeakHandles = samples.Count == 0 ? 0 : samples.Max(sample => sample.Handles),
    DatabaseMb = samples.Count == 0 ? 0 : samples[^1].DatabaseMb,
    Statuses = statuses,
    MissingSample = missing.Take(20)
};

string json = JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true });
await File.WriteAllTextAsync(Path.Combine(root, "summary.json"), json);
Console.WriteLine(json);
Console.WriteLine(failures.Count == 0 ? "SOAK PASSED" : "SOAK FAILED");
return failures.Count == 0 ? 0 : 1;

string Clock() => elapsed.Elapsed.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);

async Task SampleLoopAsync(CancellationToken cancellationToken)
{
    try
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await RecordSampleAsync(cancellationToken);
            await Task.Delay(TimeSpan.FromSeconds(options.SampleSeconds), cancellationToken);
        }
    }
    catch (OperationCanceledException)
    {
    }
}

async Task RecordSampleAsync(CancellationToken cancellationToken)
{
    if (!agent.IsRunning)
    {
        return;
    }

    Process process = agent.Process;
    process.Refresh();
    string health = await ReadHealthStatusAsync(cancellationToken);
    Sample sample = new(
        elapsed.Elapsed.TotalSeconds,
        process.WorkingSet64 / 1048576.0,
        process.PrivateMemorySize64 / 1048576.0,
        process.HandleCount,
        process.Threads.Count,
        producer.Written,
        CountFiles(processed),
        CountFiles(incoming),
        DatabaseSizeMb(),
        restarts,
        health);
    samples.Add(sample);
    await File.AppendAllTextAsync(samplesPath, sample.ToCsv() + Environment.NewLine, CancellationToken.None);
    Console.WriteLine($"[{Clock()}] written {sample.Written}, delivered {sample.Delivered}, backlog {sample.Written - sample.Delivered}, ws {sample.WorkingSetMb:F0} MB, handles {sample.Handles}, db {sample.DatabaseMb:F1} MB, health {health}");
}

async Task<string> ReadHealthStatusAsync(CancellationToken cancellationToken)
{
    try
    {
        using JsonDocument document = JsonDocument.Parse(await agent.Client.GetStringAsync("/api/health", cancellationToken));
        foreach (JsonProperty property in document.RootElement.EnumerateObject())
        {
            if (property.Name.Equals("status", StringComparison.OrdinalIgnoreCase))
            {
                return property.Value.ToString();
            }
        }

        return "unknown";
    }
    catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
    {
        return "unreachable";
    }
}

double DatabaseSizeMb()
    => new[] { database, database + "-wal" }.Where(File.Exists).Sum(path => new FileInfo(path).Length) / 1048576.0;

static int CountFiles(string directory) => Directory.EnumerateFiles(directory).Count();

static void CopyDirectory(string source, string destination)
{
    foreach (string directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
    {
        Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
    }

    Directory.CreateDirectory(destination);
    foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
    {
        File.Copy(file, Path.Combine(destination, Path.GetRelativePath(source, file)), overwrite: true);
    }
}

static async Task ConfigureAsync(HttpClient client, string incoming, string processed, string monitoringMode, CancellationToken cancellationToken)
{
    Guid workflowId = Guid.NewGuid();
    var package = new
    {
        version = 1,
        watches = new[]
        {
            new
            {
                id = (Guid?)Guid.NewGuid(),
                name = "Soak incoming",
                rootPath = incoming,
                monitoringMode,
                eventKinds = new[] { "FileCreated" },
                workflowId = (Guid?)workflowId,
                filters = Array.Empty<object>()
            }
        },
        workflows = new[]
        {
            new
            {
                id = (Guid?)workflowId,
                name = "Soak move to processed",
                actions = new[]
                {
                    new
                    {
                        id = (Guid?)Guid.NewGuid(),
                        order = 1,
                        name = "Move arrival",
                        kind = "MoveFile",
                        parameters = new Dictionary<string, string>
                        {
                            ["source"] = "{event.path}",
                            ["destinationDirectory"] = processed,
                            ["overwrite"] = "Fail"
                        }
                    }
                }
            }
        }
    };

    using HttpResponseMessage staged = await client.PostAsJsonAsync("/api/config/stage", package, cancellationToken);
    if (!staged.IsSuccessStatusCode)
    {
        throw new InvalidOperationException($"Staging failed ({(int)staged.StatusCode}): {await staged.Content.ReadAsStringAsync(cancellationToken)}");
    }

    using HttpResponseMessage activated = await client.PostAsync("/api/config/activate", content: null, cancellationToken);
    if (!activated.IsSuccessStatusCode)
    {
        throw new InvalidOperationException($"Activation failed ({(int)activated.StatusCode}): {await activated.Content.ReadAsStringAsync(cancellationToken)}");
    }
}

static string DefaultAgentPath()
{
    DirectoryInfo? directory = new(AppContext.BaseDirectory);
    while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Labrydor.sln")))
    {
        directory = directory.Parent;
    }

    return directory is null
        ? "Labrydor.Agent.dll"
        : Path.Combine(directory.FullName, "src", "Labrydor.Agent", "bin", "Release", "net10.0", "Labrydor.Agent.dll");
}

internal sealed record Sample(
    double ElapsedSeconds,
    double WorkingSetMb,
    double PrivateMb,
    int Handles,
    int Threads,
    int Written,
    int Delivered,
    int Incoming,
    double DatabaseMb,
    int Restarts,
    string Health)
{
    public const string Header = "elapsed_s,working_set_mb,private_mb,handles,threads,written,delivered,incoming,db_mb,restarts,health";

    public string ToCsv()
    {
        StringBuilder builder = new();
        builder.AppendJoin(',',
            ElapsedSeconds.ToString("F0", CultureInfo.InvariantCulture),
            WorkingSetMb.ToString("F1", CultureInfo.InvariantCulture),
            PrivateMb.ToString("F1", CultureInfo.InvariantCulture),
            Handles.ToString(CultureInfo.InvariantCulture),
            Threads.ToString(CultureInfo.InvariantCulture),
            Written.ToString(CultureInfo.InvariantCulture),
            Delivered.ToString(CultureInfo.InvariantCulture),
            Incoming.ToString(CultureInfo.InvariantCulture),
            DatabaseMb.ToString("F2", CultureInfo.InvariantCulture),
            Restarts.ToString(CultureInfo.InvariantCulture),
            Health);
        return builder.ToString();
    }
}

/// <summary>
/// Compares the median working set of the run's second quarter (after warm-up) with its last quarter.
/// Restarts reset memory, so this is only meaningful for runs without scheduled kills.
/// </summary>
internal sealed record MemoryTrend(double Start, double Peak, double End, double? GrowthPercent)
{
    public static MemoryTrend From(IReadOnlyList<Sample> samples)
    {
        if (samples.Count == 0)
        {
            return new MemoryTrend(0, 0, 0, null);
        }

        double peak = samples.Max(sample => sample.WorkingSetMb);
        if (samples.Count < 8 || samples.Any(sample => sample.Restarts > 0))
        {
            return new MemoryTrend(Math.Round(samples[0].WorkingSetMb), Math.Round(peak), Math.Round(samples[^1].WorkingSetMb), null);
        }

        int quarter = samples.Count / 4;
        double baseline = Median(samples.Skip(quarter).Take(quarter));
        double final = Median(samples.Skip(samples.Count - quarter));
        return new MemoryTrend(Math.Round(baseline), Math.Round(peak), Math.Round(final), Math.Round((final - baseline) / baseline * 100, 1));
    }

    private static double Median(IEnumerable<Sample> window)
    {
        double[] values = window.Select(sample => sample.WorkingSetMb).Order().ToArray();
        return values.Length == 0 ? 0 : values[values.Length / 2];
    }
}
