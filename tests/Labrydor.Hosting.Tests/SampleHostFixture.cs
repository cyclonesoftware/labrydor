using System.Net;
using Labrydor.Application.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.Extensions.DependencyInjection;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Labrydor.Hosting.Tests;

/// <summary>One running sample host, with a signed-in console user for each role.</summary>
public sealed class SampleHostFixture : IAsyncLifetime
{
    private const string Password = "sample-host-password";

    private readonly TestDirectory _directory = new();
    private readonly Dictionary<LocalRole, CookieContainer> _sessions = [];
    private readonly WebApplicationFactory<Program> _factory;

    public SampleHostFixture()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(webBuilder =>
        {
            webBuilder.UseSetting("Storage:DatabasePath", _directory.DatabasePath);
            webBuilder.UseSetting("LocalConsole:BootstrapAdminPassword", Password);
        });
    }

    public string DatabasePath => _directory.DatabasePath;

    public IServiceProvider Services => _factory.Services;

    public async Task InitializeAsync()
    {
        try
        {
            LocalCredentialService credentials = Services.GetRequiredService<LocalCredentialService>();
            foreach (LocalRole role in Enum.GetValues<LocalRole>())
            {
                await credentials.SetConsolePasswordAsync(UserName(role), Password, role, "test", CancellationToken.None);
                _sessions[role] = new CookieContainer();
                using HttpClient client = CreateClient(role);
                Assert.True(await ConsoleSession.TrySignInAsync(client, UserName(role), Password));
            }
        }
        catch
        {
            // xUnit does not dispose a fixture that failed to initialize.
            await DisposeAsync();
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        _directory.Dispose();
    }

    /// <summary>
    /// Creates a client that does not follow redirects. It is signed in when <paramref name="role"/> is given.
    /// <paramref name="serverAddress"/> is the server address the request arrives on; the default counts as local.
    /// </summary>
    public HttpClient CreateClient(LocalRole? role = null, IPAddress? serverAddress = null)
        => CreateClient(role is null ? new CookieContainer() : _sessions[role.Value], serverAddress);

    /// <summary>Signs in separately, so the test can sign out without affecting others.</summary>
    public async Task<HttpClient> CreateSeparatelySignedInClientAsync(LocalRole role)
    {
        HttpClient client = CreateClient(new CookieContainer(), serverAddress: null);
        Assert.True(await ConsoleSession.TrySignInAsync(client, UserName(role), Password));
        return client;
    }

    private HttpClient CreateClient(CookieContainer cookies, IPAddress? serverAddress)
        => new(new CookieContainerHandler(cookies)
        {
            InnerHandler = _factory.Server.CreateHandler(context =>
                context.Connection.LocalIpAddress = serverAddress ?? IPAddress.Loopback)
        })
        {
            BaseAddress = new Uri("http://localhost")
        };

    private static string UserName(LocalRole role) => role.ToString().ToLowerInvariant();
}

[CollectionDefinition(Name)]
public sealed class SampleHostTests : ICollectionFixture<SampleHostFixture>
{
    public const string Name = "Sample host";
}
