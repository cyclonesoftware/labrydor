using System.ComponentModel;
using System.Diagnostics;

namespace Labrydor.Infrastructure.Workflows.Actions;

internal sealed class ExternalProcessLauncher
{
    public async Task<ExternalProcessLaunchResult> RunAsync(
        ExternalProcessLaunchRequest request,
        CancellationToken cancellationToken)
    {
        ProcessStartInfo startInfo = new()
        {
            FileName = request.Executable,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        if (!string.IsNullOrWhiteSpace(request.WorkingDirectory))
        {
            startInfo.WorkingDirectory = request.WorkingDirectory;
        }

        if (request.RawArguments is not null)
        {
            // cmd.exe does not use the C runtime's quoting rules, so ArgumentList's \" escaping corrupts its
            // command line. The caller supplies the exact command line instead.
            startInfo.Arguments = request.RawArguments;
        }
        else
        {
            foreach (string argument in request.Arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }
        }

        foreach (KeyValuePair<string, string> entry in request.Environment)
        {
            startInfo.Environment[entry.Key] = entry.Value;
        }

        using Process process = new() { StartInfo = startInfo };
        LimitedProcessOutput stdout = new(request.OutputLimitChars);
        LimitedProcessOutput stderr = new(request.OutputLimitChars);

        try
        {
            process.Start();
        }
        catch (Exception exception) when (exception is Win32Exception or FileNotFoundException or InvalidOperationException)
        {
            throw new ProcessLaunchException(exception.Message, exception);
        }

        Task stdoutTask = ReadOutputAsync(process.StandardOutput, stdout, cancellationToken);
        Task stderrTask = ReadOutputAsync(process.StandardError, stderr, cancellationToken);

        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            TryKillProcessTree(process);
            await WaitForExitAfterKillAsync(process).ConfigureAwait(false);
            throw;
        }

        await Task.WhenAll(stdoutTask, stderrTask).ConfigureAwait(false);

        return new ExternalProcessLaunchResult(
            process.ExitCode,
            stdout.ToString(),
            stderr.ToString(),
            stdout.WasTruncated,
            stderr.WasTruncated);
    }

    private static async Task ReadOutputAsync(
        StreamReader reader,
        LimitedProcessOutput output,
        CancellationToken cancellationToken)
    {
        char[] buffer = new char[1024];

        while (true)
        {
            int read = await reader
                .ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)
                .ConfigureAwait(false);

            if (read == 0)
            {
                break;
            }

            output.Append(buffer.AsSpan(0, read));
        }
    }

    private static void TryKillProcessTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
        }
        catch (Win32Exception)
        {
        }
    }

    private static async Task WaitForExitAfterKillAsync(Process process)
    {
        try
        {
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
        }
    }
}

internal sealed class ProcessLaunchException : Exception
{
    public ProcessLaunchException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
