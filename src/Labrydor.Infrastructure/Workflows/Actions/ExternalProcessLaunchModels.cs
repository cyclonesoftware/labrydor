namespace Labrydor.Infrastructure.Workflows.Actions;

internal sealed record ExternalProcessLaunchRequest(
    string Executable,
    IReadOnlyList<string> Arguments,
    string? WorkingDirectory,
    IReadOnlyDictionary<string, string> Environment,
    int OutputLimitChars,
    string? RawArguments = null);

internal sealed record ExternalProcessLaunchResult(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    bool StandardOutputTruncated,
    bool StandardErrorTruncated);
