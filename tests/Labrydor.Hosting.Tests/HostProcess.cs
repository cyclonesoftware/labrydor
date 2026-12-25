using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace Labrydor.Hosting.Tests;

/// <summary>A host program running as its own process. Disposing it stops the process.</summary>
internal sealed class HostProcess : IDisposable
{
    public static readonly string AgentProgram = typeof(HostProcess).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(attribute => attribute.Key == "AgentProgramPath").Value!;

    public static readonly string SampleProgram = typeof(Program).Assembly.Location;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly Process _process;
    private readonly StringBuilder _output = new();
    private readonly StringBuilder _error = new();
    private readonly TaskCompletionSource<Uri> _address = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private HostProcess(ProcessStartInfo startInfo)
    {
        _process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        _process.OutputDataReceived += (_, line) => ReadOutput(line.Data);
        _process.ErrorDataReceived += (_, line) => Append(_error, line.Data);
        _process.Exited += (_, _) => _address.TrySetException(new InvalidOperationException("The process stopped before it was listening."));
        _process.Start();
        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();
    }

    public int ExitCode => _process.ExitCode;

    public string Output => Read(_output);

    public string Error => Read(_error);

    public static HostProcess Start(string program, string databasePath, string? input = null, params string[] arguments)
    {
        Assert.True(File.Exists(program), $"Build the solution first: '{program}' does not exist.");
        ProcessStartInfo startInfo = new("dotnet")
        {
            WorkingDirectory = Path.GetDirectoryName(databasePath)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        string[] allArguments =
        [
            program, "--contentRoot=" + Path.GetDirectoryName(program), "--Storage:DatabasePath=" + databasePath,
            "--Urls=http://127.0.0.1:0", .. arguments
        ];
        foreach (string argument in allArguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        startInfo.Environment["DOTNET_ENVIRONMENT"] = "Production";
        startInfo.Environment["Logging__EventLog__LogLevel__Default"] = "None";
        startInfo.Environment.Remove("LABRYDOR_BOOTSTRAP_ADMIN_TOKEN");
        startInfo.Environment.Remove("LABRYDOR_BOOTSTRAP_ADMIN_PASSWORD");

        HostProcess host = new(startInfo);
        if (input is not null)
        {
            host._process.StandardInput.WriteLine(input);
        }

        host._process.StandardInput.Close();
        return host;
    }

    /// <summary>Waits until the host accepts requests, and returns a client that keeps cookies and does not follow redirects.</summary>
    public async Task<HttpClient> ConnectAsync()
    {
        try
        {
            Uri address = await _address.Task.WaitAsync(Timeout);
            return new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = address };
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException)
        {
            throw new InvalidOperationException($"{exception.Message}{Environment.NewLine}{Error}{Output}", exception);
        }
    }

    public async Task WaitForExitAsync()
    {
        using CancellationTokenSource timeout = new(Timeout);
        await _process.WaitForExitAsync(timeout.Token);
    }

    public async Task StopAsync()
    {
        _process.Kill(entireProcessTree: true);
        await WaitForExitAsync();
    }

    public void Dispose()
    {
        if (!_process.HasExited)
        {
            _process.Kill(entireProcessTree: true);
            _process.WaitForExit();
        }

        _process.Dispose();
    }

    private void ReadOutput(string? line)
    {
        Append(_output, line);
        Match listening = Regex.Match(line ?? string.Empty, @"Now listening on: (http://\S+)");
        if (listening.Success)
        {
            _address.TrySetResult(new Uri(listening.Groups[1].Value));
        }
    }

    private static void Append(StringBuilder text, string? line)
    {
        lock (text)
        {
            text.AppendLine(line);
        }
    }

    private static string Read(StringBuilder text)
    {
        lock (text)
        {
            return text.ToString();
        }
    }
}
