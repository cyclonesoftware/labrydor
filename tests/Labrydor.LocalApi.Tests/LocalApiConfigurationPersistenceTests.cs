using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Labrydor.Application.Configuration.Serialization;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Labrydor.LocalApi.Tests;

public sealed class LocalApiConfigurationPersistenceTests : IDisposable
{
    private const string AdminToken = "bootstrap-admin-token-value";

    private readonly string _databaseDirectory;
    private readonly string _databasePath;

    public LocalApiConfigurationPersistenceTests()
    {
        _databaseDirectory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_databaseDirectory);
        _databasePath = Path.Combine(_databaseDirectory, "agent.db");
        Environment.SetEnvironmentVariable("LABRYDOR_BOOTSTRAP_ADMIN_TOKEN", AdminToken);
    }

    [Fact]
    public async Task StagedAndActivatedConfigurationSurvivesHostRestart()
    {
        Guid watchId = Guid.NewGuid();
        Guid workflowId = Guid.NewGuid();
        ConfigurationPackageDocument package = new(
            1,
            new[]
            {
                new WatchDocument(
                    watchId,
                    "Incoming",
                    @"C:\Incoming",
                    nameof(WatchMonitoringMode.Automatic),
                    new[] { nameof(FilesystemEventKind.FileCreated) },
                    workflowId,
                    Array.Empty<FilterDocument>())
            },
            new[]
            {
                new WorkflowDocument(
                    workflowId,
                    "Import",
                    new[]
                    {
                        new ActionDocument(Guid.NewGuid(), 1, "Log", nameof(WorkflowActionKind.WriteStructuredLog), new Dictionary<string, string>
                        {
                            ["message"] = "seen"
                        })
                    })
            });

        using (WebApplicationFactory<Program> first = CreateFactory())
        {
            HttpClient client = CreateClient(first);
            HttpResponseMessage staged = await client.PostAsJsonAsync("/api/config/stage", package);
            Assert.Equal(HttpStatusCode.OK, staged.StatusCode);

            HttpResponseMessage activated = await client.PostAsync("/api/config/activate", content: null);
            Assert.Equal(HttpStatusCode.OK, activated.StatusCode);
        }

        using WebApplicationFactory<Program> restarted = CreateFactory();
        HttpClient restartedClient = CreateClient(restarted);
        HttpResponseMessage viewed = await restartedClient.GetAsync("/api/config");
        Assert.Equal(HttpStatusCode.OK, viewed.StatusCode);

        EffectiveConfigurationBody? body = await viewed.Content.ReadFromJsonAsync<EffectiveConfigurationBody>();
        Assert.NotNull(body);
        Assert.Equal(1, body.Version);
        Assert.Contains(body.Watches, watch => watch.Id == watchId && watch.Name == "Incoming");
        Assert.Contains(body.Workflows, workflow => workflow.Id == workflowId && workflow.Name == "Import");
    }

    [Fact]
    public async Task OutOfOrderActivationLeavesTheLastActiveConfiguration()
    {
        using WebApplicationFactory<Program> factory = CreateFactory();
        HttpClient client = CreateClient(factory);

        ConfigurationPackageDocument v2 = new(2, Array.Empty<WatchDocument>(), Array.Empty<WorkflowDocument>());
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/config/stage", v2)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/config/activate", content: null)).StatusCode);

        ConfigurationPackageDocument v1 = new(1, Array.Empty<WatchDocument>(), Array.Empty<WorkflowDocument>());
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/config/stage", v1)).StatusCode);
        HttpResponseMessage refused = await client.PostAsync("/api/config/activate", content: null);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        EffectiveConfigurationBody? body = await (await client.GetAsync("/api/config")).Content.ReadFromJsonAsync<EffectiveConfigurationBody>();
        Assert.Equal(2, body!.Version);
    }

    private WebApplicationFactory<Program> CreateFactory()
        => new WebApplicationFactory<Program>().WithWebHostBuilder(webBuilder =>
        {
            webBuilder.UseSetting("Storage:DatabasePath", _databasePath);
            webBuilder.UseEnvironment("Development");
        });

    private static HttpClient CreateClient(WebApplicationFactory<Program> factory)
    {
        HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", AdminToken);
        return client;
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("LABRYDOR_BOOTSTRAP_ADMIN_TOKEN", null);
        if (Directory.Exists(_databaseDirectory))
        {
            try
            {
                Directory.Delete(_databaseDirectory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    private sealed record EffectiveConfigurationBody(
        string Authority,
        long? Version,
        WatchBody[] Watches,
        WorkflowBody[] Workflows);

    private sealed record WatchBody(Guid Id, string Name, string RootPath, string MonitoringMode, int FilterCount);

    private sealed record WorkflowBody(Guid Id, string Name, int ActionCount);
}
