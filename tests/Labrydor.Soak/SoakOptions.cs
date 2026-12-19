using System.Globalization;

namespace Labrydor.Soak;

/// <summary>Command-line options. Every option is <c>--name=value</c>; defaults describe a 30-minute first pass.</summary>
internal sealed record SoakOptions
{
    public double DurationMinutes { get; init; } = 30;
    public double FilesPerSecond { get; init; } = 2;
    public double BurstEveryMinutes { get; init; } = 10;
    public int BurstSize { get; init; } = 200;
    public double KillEveryMinutes { get; init; }
    public double DrainTimeoutMinutes { get; init; } = 30;
    public int SampleSeconds { get; init; } = 30;
    public int MinFileBytes { get; init; } = 1024;
    public int MaxFileBytes { get; init; } = 65536;
    public string MonitoringMode { get; init; } = "Automatic";
    public string? AgentPath { get; init; }
    public string? WorkRoot { get; init; }
    public double MaxMemoryGrowthPercent { get; init; } = 50;
    public IReadOnlyList<string> AgentArguments { get; init; } = [];

    public static SoakOptions Parse(string[] args)
    {
        SoakOptions options = new();
        List<string> agentArguments = [];
        foreach (string arg in args)
        {
            if (!arg.StartsWith("--", StringComparison.Ordinal) || !arg.Contains('=', StringComparison.Ordinal))
            {
                throw new ArgumentException($"Unrecognized argument '{arg}'. Use --name=value.");
            }

            string[] parts = arg[2..].Split('=', 2);
            string name = parts[0].ToLowerInvariant();
            string value = parts[1];
            options = name switch
            {
                "duration-minutes" => options with { DurationMinutes = Number(name, value) },
                "files-per-second" => options with { FilesPerSecond = Number(name, value) },
                "burst-every-minutes" => options with { BurstEveryMinutes = Number(name, value) },
                "burst-size" => options with { BurstSize = (int)Number(name, value) },
                "kill-every-minutes" => options with { KillEveryMinutes = Number(name, value) },
                "drain-timeout-minutes" => options with { DrainTimeoutMinutes = Number(name, value) },
                "sample-seconds" => options with { SampleSeconds = Math.Max(1, (int)Number(name, value)) },
                "min-file-bytes" => options with { MinFileBytes = (int)Number(name, value) },
                "max-file-bytes" => options with { MaxFileBytes = (int)Number(name, value) },
                "monitoring-mode" => options with { MonitoringMode = value },
                "agent" => options with { AgentPath = value },
                "work-root" => options with { WorkRoot = value },
                "max-memory-growth-percent" => options with { MaxMemoryGrowthPercent = Number(name, value) },
                "agent-arg" => AddAgentArgument(options, agentArguments, value),
                _ => throw new ArgumentException($"Unknown option '--{name}'.")
            };
        }

        if (options.FilesPerSecond <= 0 || options.DurationMinutes <= 0 || options.MinFileBytes < 0
            || options.MaxFileBytes < options.MinFileBytes)
        {
            throw new ArgumentException("Duration and rate must be positive, and max-file-bytes must be at least min-file-bytes.");
        }

        return options with { AgentArguments = agentArguments };
    }

    private static SoakOptions AddAgentArgument(SoakOptions options, List<string> agentArguments, string value)
    {
        // Passed straight to the Agent, for example --agent-arg=--QueueProcessing:BatchSize=200.
        agentArguments.Add(value);
        return options;
    }

    private static double Number(string name, string value)
        => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) && parsed >= 0
            ? parsed
            : throw new ArgumentException($"--{name} needs a non-negative number.");
}
