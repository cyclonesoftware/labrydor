using Labrydor.Application.Security;
using Labrydor.Application.Snmp;
using Labrydor.Infrastructure.Snmp;
using Microsoft.Extensions.Logging.Abstractions;

namespace Labrydor.Infrastructure.Tests.Snmp;

/// <summary>
/// Privileged UDP ports (including 161) must not be bound unless explicitly allowed. Tests and CI
/// hang or fail when the listener tries to bind 161 without elevation.
/// </summary>
public sealed class SharpSnmpAgentPrivilegedPortTests
{
    [Fact]
    public async Task StartAsyncDoesNotBindPrivilegedPortUnlessAllowed()
    {
        SharpSnmpAgent agent = CreateAgent(enabled: true, listenPort: 161, allowPrivilegedPort: false);

        await agent.StartAsync(CancellationToken.None);
        await agent.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task DisabledAgentDoesNotBind()
    {
        SharpSnmpAgent agent = CreateAgent(enabled: false, listenPort: 161, allowPrivilegedPort: true);

        await agent.StartAsync(CancellationToken.None);
        await agent.StopAsync(CancellationToken.None);
    }

    private static SharpSnmpAgent CreateAgent(bool enabled, int listenPort, bool allowPrivilegedPort)
    {
        SnmpOptions options = new()
        {
            Enabled = enabled,
            ListenPort = listenPort,
            AllowPrivilegedPort = allowPrivilegedPort
        };

        return new SharpSnmpAgent(
            options,
            new EmptyMetricSource(),
            new EmptySecretStore(),
            NullLogger<SharpSnmpAgent>.Instance);
    }

    private sealed class EmptyMetricSource : ISnmpMetricSource
    {
        public Task<IReadOnlyList<SnmpMetricValue>> GetMetricsAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<SnmpMetricValue>>(Array.Empty<SnmpMetricValue>());
    }

    private sealed class EmptySecretStore : ISecretStore
    {
        public Task<string?> GetAsync(string name, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public Task SetAsync(string name, string value, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> DeleteAsync(string name, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());
    }
}
