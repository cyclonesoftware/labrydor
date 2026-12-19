using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Labrydor.Soak;

/// <summary>
/// Owns one Agent child process: a fresh port, a random bootstrap admin token, logs appended under the work
/// root, and a bearer-authenticated client for the Local API. The Agent remains the database's only writer.
/// </summary>
internal sealed class AgentProcess : IDisposable
{
    private readonly string _agentPath;
    private readonly string _databasePath;
    private readonly string _logDirectory;
    private readonly IReadOnlyList<string> _extraArguments;
    private Process? _process;
    private int _launches;

    public AgentProcess(string agentPath, string databasePath, string logDirectory, IReadOnlyList<string> extraArguments)
    {
        _agentPath = agentPath;
        _databasePath = databasePath;
        _logDirectory = logDirectory;
        _extraArguments = extraArguments;
        Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        Port = FreePort();
        Client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{Port}"), Timeout = TimeSpan.FromSeconds(30) };
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
    }

    public string Token { get; }

    public int Port { get; }

    public HttpClient Client { get; }

    public Process Process => _process ?? throw new InvalidOperationException("The Agent is not running.");

    public bool IsRunning => _process is { HasExited: false };

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _launches++;
        bool isDll = _agentPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
        ProcessStartInfo info = new(isDll ? "dotnet" : _agentPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(_databasePath)!
        };

        if (isDll)
        {
            info.ArgumentList.Add(_agentPath);
        }

        foreach (string argument in new[]
        {
            "--Storage:DatabasePath=" + _databasePath,
            $"--Urls=http://127.0.0.1:{Port}",
            "--Snmp:Enabled=false"
        }.Concat(_extraArguments))
        {
            info.ArgumentList.Add(argument);
        }

        info.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        info.Environment["LABRYDOR_BOOTSTRAP_ADMIN_TOKEN"] = Token;
        info.Environment.Remove("LABRYDOR_BOOTSTRAP_ADMIN_PASSWORD");
        info.Environment["Logging__EventLog__LogLevel__Default"] = "None";

        _process = Process.Start(info) ?? throw new InvalidOperationException("The Agent did not start.");
        string prefix = Path.Combine(_logDirectory, $"agent-{_launches:D2}");
        _ = PumpAsync(_process.StandardOutput, prefix + ".stdout.log");
        _ = PumpAsync(_process.StandardError, prefix + ".stderr.log");

        DateTime deadline = DateTime.UtcNow.AddSeconds(90);
        while (DateTime.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_process.HasExited)
            {
                throw new InvalidOperationException($"The Agent exited with code {_process.ExitCode} during startup. See {prefix}.stderr.log.");
            }

            try
            {
                using HttpResponseMessage response = await Client.GetAsync("/health", cancellationToken).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.OK)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
            }

            await Task.Delay(250, cancellationToken).ConfigureAwait(false);
        }

        throw new TimeoutException("The Agent did not answer /health within 90 seconds.");
    }

    /// <summary>Hard-kills the process tree: the same effect as a crash or power loss for the Agent.</summary>
    public async Task KillAsync()
    {
        if (_process is { HasExited: false })
        {
            _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync().ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        if (_process is { HasExited: false })
        {
            _process.Kill(entireProcessTree: true);
            _process.WaitForExit();
        }

        _process?.Dispose();
        Client.Dispose();
    }

    private static async Task PumpAsync(StreamReader reader, string path)
    {
        await using StreamWriter writer = new(path, append: true);
        string? line;
        while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) is not null)
        {
            await writer.WriteLineAsync(line).ConfigureAwait(false);
        }
    }

    private static int FreePort()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
