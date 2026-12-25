using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

// These tests hand bootstrap credentials to the host through process-wide environment variables, and each
// class clears them on dispose. Running classes in parallel lets one clear another's before its host starts.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Labrydor.LocalApi.Tests;

/// <summary>
/// End-to-end proof that the Local API enforces authentication and authorization server-side: health is
/// open, everything under /api requires a valid token, and permissions are enforced per role.
/// </summary>
public sealed class LocalApiAuthTests : IDisposable
{
    private const string AdminToken = "bootstrap-admin-token-value";

    private readonly string _databaseDirectory;
    private readonly WebApplicationFactory<Program> _factory;

    public LocalApiAuthTests()
    {
        _databaseDirectory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_databaseDirectory);
        string databasePath = Path.Combine(_databaseDirectory, "agent.db");

        Environment.SetEnvironmentVariable("LABRYDOR_BOOTSTRAP_ADMIN_TOKEN", AdminToken);

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(webBuilder =>
        {
            webBuilder.UseSetting("Storage:DatabasePath", databasePath);
            webBuilder.UseEnvironment("Development");
        });
    }

    [Fact]
    public async Task HealthIsPublic()
    {
        HttpClient client = _factory.CreateClient();
        HttpResponseMessage response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ApiRequiresAuthentication()
    {
        HttpClient client = _factory.CreateClient();
        HttpResponseMessage response = await client.GetAsync("/api/config");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AdminTokenIsAccepted()
    {
        HttpClient client = CreateClient(AdminToken);
        HttpResponseMessage response = await client.GetAsync("/api/config");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task InsufficientRoleIsForbidden()
    {
        HttpClient admin = CreateClient(AdminToken);
        HttpResponseMessage created = await admin.PostAsJsonAsync("/api/credentials", new { name = "viewer", role = "ReadOnly" });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);

        CredentialResponse? credential = await created.Content.ReadFromJsonAsync<CredentialResponse>();
        HttpClient viewer = CreateClient(credential!.Token);

        // ReadOnly can view configuration but must not manage secrets.
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/config")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/api/secrets")).StatusCode);
    }

    private HttpClient CreateClient(string token)
    {
        HttpClient client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("LABRYDOR_BOOTSTRAP_ADMIN_TOKEN", null);
        _factory.Dispose();

        if (Directory.Exists(_databaseDirectory))
        {
            try
            {
                Directory.Delete(_databaseDirectory, recursive: true);
            }
            catch (IOException)
            {
                // The database file may still be held briefly; ignore cleanup races in tests.
            }
        }
    }

    private sealed record CredentialResponse(string Name, string Role, string Token);
}
