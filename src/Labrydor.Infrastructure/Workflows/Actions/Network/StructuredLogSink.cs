using Microsoft.Extensions.Logging;

namespace Labrydor.Infrastructure.Workflows.Actions.Network;

public enum StructuredLogLevel
{
    Information = 1,
    Warning = 2,
    Error = 3
}

/// <summary>A structured log entry emitted by the write-structured-log action.</summary>
public sealed record StructuredLogEntry(
    StructuredLogLevel Level,
    string Message,
    IReadOnlyDictionary<string, string> Properties);

/// <summary>Receives structured log entries. Abstracted so the action can be tested without a real logger.</summary>
public interface IStructuredLogSink
{
    void Write(StructuredLogEntry entry);
}

/// <summary><see cref="IStructuredLogSink"/> that forwards to <see cref="ILogger"/> with a scope of properties.</summary>
public sealed class LoggerStructuredLogSink : IStructuredLogSink
{
    private readonly ILogger<LoggerStructuredLogSink> _logger;

    public LoggerStructuredLogSink(ILogger<LoggerStructuredLogSink> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public void Write(StructuredLogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        LogLevel level = entry.Level switch
        {
            StructuredLogLevel.Warning => LogLevel.Warning,
            StructuredLogLevel.Error => LogLevel.Error,
            _ => LogLevel.Information
        };

        using IDisposable? scope = _logger.BeginScope(entry.Properties);
#pragma warning disable CA2254 // Message is a caller-supplied structured-log message, not a format string.
        _logger.Log(level, "{WorkflowLogMessage}", entry.Message);
#pragma warning restore CA2254
    }
}
