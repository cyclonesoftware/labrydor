using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Labrydor.LocalApi.Console;
using Labrydor.LocalApi.Pages.Console;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Labrydor.Agent.Tests;

/// <summary>
/// Single-host smoke: the Agent process serves the console, activates a watch/workflow, and the
/// in-process engine turns a dropped file into a durable event, workflow, action, and history trace.
/// SNMP stays disabled so the suite never binds UDP 161.
/// </summary>
public sealed class AgentHostSmokeTests : IDisposable
{
    private const string AdminToken = "smoke-admin-token";
    private const string AdminPassword = "smoke-admin-password";

    private readonly string _rootDirectory;
    private readonly WebApplicationFactory<Program> _factory;

    public AgentHostSmokeTests()
    {
        _rootDirectory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_rootDirectory, "incoming"));
        string databasePath = Path.Combine(_rootDirectory, "agent.db");

        Environment.SetEnvironmentVariable("LABRYDOR_BOOTSTRAP_ADMIN_TOKEN", AdminToken);
        Environment.SetEnvironmentVariable("LABRYDOR_BOOTSTRAP_ADMIN_PASSWORD", AdminPassword);

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(webBuilder =>
        {
            webBuilder.UseSetting("Storage:DatabasePath", databasePath);
            webBuilder.UseSetting("Snmp:Enabled", "false");
            webBuilder.UseSetting("Snmp:AllowPrivilegedPort", "false");
            webBuilder.UseSetting("QueueProcessing:IntervalSeconds", "1");
            webBuilder.UseSetting("Polling:IntervalMilliseconds", "150");
            webBuilder.UseSetting("EventCorrelation:DebounceMilliseconds", "0");
            webBuilder.UseSetting("FileReadiness:InitialDelayMilliseconds", "0");
            webBuilder.UseSetting("FileReadiness:StableSizeIntervalMilliseconds", "0");
            webBuilder.UseSetting("FileReadiness:QuietPeriodMilliseconds", "0");
            webBuilder.UseEnvironment("Development");
        });
    }

    [Fact]
    public async Task ConsoleSignInAndDashboardAreServedByTheAgentHost()
    {
        HttpClient client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = true });
        await SignInAsync(client);

        HttpResponseMessage dashboard = await client.GetAsync("/console");
        Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
        string html = await dashboard.Content.ReadAsStringAsync();
        Assert.Contains("Dashboard", html, StringComparison.Ordinal);
        Assert.Contains("Agent Health", html, StringComparison.Ordinal);

        HttpResponseMessage stylesheet = await client.GetAsync("/_content/Labrydor.LocalApi/console.css");
        Assert.Equal(HttpStatusCode.OK, stylesheet.StatusCode);
        Assert.Equal("text/css", stylesheet.Content.Headers.ContentType?.MediaType);
        Assert.NotEmpty(await stylesheet.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task DroppedFileProducesEventWorkflowActionAndHistoryTrace()
    {
        HttpClient client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = true });
        await SignInAsync(client);

        string incoming = Path.Combine(_rootDirectory, "incoming");
        await CreateWorkflowAsync(client, "Log arrival");
        Guid workflowId = await ReadWorkflowIdAsync(client, "Log arrival");
        await CreateWatchAsync(client, "Incoming", incoming, "Polling", "FileCreated", workflowId.ToString());

        // First poll is a baseline snapshot and does not emit creates. Wait one interval, then drop.
        await Task.Delay(400);

        string dropped = Path.Combine(incoming, "order.csv");
        await File.WriteAllTextAsync(dropped, "id,qty\n1,2\n");

        EventTraceBody? trace = await WaitForTraceAsync(client, dropped);
        Assert.NotNull(trace);
        Assert.Contains(trace.RawEvents, evt => evt.Path.Contains("order.csv", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(trace.LogicalEvent);
        Assert.Contains("order.csv", trace.LogicalEvent.Path, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(trace.Workflow);
        Assert.Equal("Succeeded", trace.Workflow.Status);
        Assert.Contains(trace.Actions, action => action.Status == "Succeeded");

        HttpResponseMessage history = await client.GetAsync("/console/history?ViewKind=workflows");
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        string historyHtml = await history.Content.ReadAsStringAsync();
        Assert.Contains("Succeeded", historyHtml, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("LABRYDOR_BOOTSTRAP_ADMIN_TOKEN", null);
        Environment.SetEnvironmentVariable("LABRYDOR_BOOTSTRAP_ADMIN_PASSWORD", null);
        _factory.Dispose();

        if (Directory.Exists(_rootDirectory))
        {
            try
            {
                Directory.Delete(_rootDirectory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static async Task SignInAsync(HttpClient client)
    {
        HttpResponseMessage loginPage = await client.GetAsync("/console/login");
        Assert.Equal(HttpStatusCode.OK, loginPage.StatusCode);
        string html = await loginPage.Content.ReadAsStringAsync();

        using FormUrlEncodedContent form = new(new Dictionary<string, string>
        {
            ["UserName"] = "admin",
            ["Password"] = AdminPassword,
            ["ReturnUrl"] = "/console",
            ["__RequestVerificationToken"] = ReadAntiforgeryToken(html)
        });

        HttpResponseMessage signedIn = await client.PostAsync("/console/login", form);
        Assert.True((int)signedIn.StatusCode is >= 200 and < 400, $"Console sign-in failed: {(int)signedIn.StatusCode}");
    }

    private static async Task CreateWorkflowAsync(HttpClient client, string name)
    {
        string html = await client.GetStringAsync("/console/workflows/edit");
        Match match = Regex.Match(html, "<script type=\"application/json\" id=\"workflow-bootstrap\">(.*?)</script>", RegexOptions.Singleline);
        using JsonDocument bootstrap = JsonDocument.Parse(match.Groups[1].Value);
        WorkflowEditorDocument draft = bootstrap.RootElement.GetProperty("document").Deserialize<WorkflowEditorDocument>(WorkflowEditModel.JsonOptions)!;
        draft.Name = name; draft.TriggerMode = "keep";
        draft.Steps = [new() { Name = "Log arrival", Kind = "WriteStructuredLog", Parameters = new() { ["message"] = "file arrived" } }];
        Dictionary<string, string> fields = new()
        {
            ["EditorJson"] = JsonSerializer.Serialize(draft, WorkflowEditModel.JsonOptions),
            ["__RequestVerificationToken"] = ReadAntiforgeryToken(html)
        };
        using HttpResponseMessage validation = await client.PostAsync("/console/workflows/edit?handler=Validate", new FormUrlEncodedContent(fields));
        using JsonDocument checkedDraft = JsonDocument.Parse(await validation.Content.ReadAsStringAsync());
        Assert.True(checkedDraft.RootElement.GetProperty("ok").GetBoolean(), checkedDraft.RootElement.ToString());
        fields["ReviewToken"] = checkedDraft.RootElement.GetProperty("reviewToken").GetString()!;
        fields["ConfirmActivation"] = "true";
        using HttpResponseMessage activation = await client.PostAsync("/console/workflows/edit?handler=Activate", new FormUrlEncodedContent(fields));
        using JsonDocument result = JsonDocument.Parse(await activation.Content.ReadAsStringAsync());
        Assert.True(result.RootElement.GetProperty("ok").GetBoolean(), result.RootElement.ToString());
    }
    private static async Task CreateWatchAsync(
        HttpClient client,
        string name,
        string rootPath,
        string monitoringMode,
        string eventKinds,
        string workflowId)
    {
        HttpResponseMessage page = await client.GetAsync("/console/watches/edit");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        string html = await page.Content.ReadAsStringAsync();

        using FormUrlEncodedContent form = new(new Dictionary<string, string>
        {
            ["Name"] = name,
            ["RootPath"] = rootPath,
            ["MonitoringMode"] = monitoringMode,
            ["EventKinds"] = eventKinds,
            ["WorkflowId"] = workflowId,
            ["ExpectedVersion"] = ReadInputValue(html, "ExpectedVersion"),
            ["__RequestVerificationToken"] = ReadAntiforgeryToken(html)
        });

        HttpResponseMessage posted = await client.PostAsync("/console/watches/edit", form);
        Assert.True((int)posted.StatusCode is >= 200 and < 400, $"Watch apply failed: {(int)posted.StatusCode}");
        string postedHtml = await posted.Content.ReadAsStringAsync();
        Assert.DoesNotContain("class=\"message error\"", postedHtml, StringComparison.Ordinal);
        Assert.Contains(name, postedHtml, StringComparison.Ordinal);
    }

    private static async Task<Guid> ReadWorkflowIdAsync(HttpClient client, string workflowName)
    {
        HttpClient api = client;
        api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", AdminToken);
        HttpResponseMessage response = await api.GetAsync("/api/config");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        ConfigBody? body = await response.Content.ReadFromJsonAsync<ConfigBody>(JsonOptions);
        ConfigWorkflow? workflow = body?.Workflows.FirstOrDefault(candidate => candidate.Name == workflowName);
        Assert.NotNull(workflow);
        return workflow.Id;
    }

    private static async Task<EventTraceBody?> WaitForTraceAsync(HttpClient client, string path)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", AdminToken);
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(20);

        while (DateTimeOffset.UtcNow < deadline)
        {
            HttpResponseMessage raw = await client.GetAsync("/api/history/events/raw?limit=50");
            if (raw.IsSuccessStatusCode)
            {
                RawEventBody[]? events = await raw.Content.ReadFromJsonAsync<RawEventBody[]>(JsonOptions);
                RawEventBody? match = events?.FirstOrDefault(evt =>
                    evt.Path.Contains(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase));
                if (match is not null)
                {
                    HttpResponseMessage traceResponse = await client.GetAsync($"/api/history/trace/raw/{match.Id}");
                    if (traceResponse.IsSuccessStatusCode)
                    {
                        EventTraceBody? trace = await traceResponse.Content.ReadFromJsonAsync<EventTraceBody>(JsonOptions);
                        if (trace?.Workflow?.Status == "Succeeded" && trace.Actions.Any(action => action.Status == "Succeeded"))
                        {
                            return trace;
                        }
                    }
                }
            }

            await Task.Delay(250);
        }

        return null;
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static string ReadAntiforgeryToken(string html)
    {
        Match match = Regex.Match(
            html,
            """name="__RequestVerificationToken"[^>]*value="([^"]+)" """,
            RegexOptions.IgnoreCase);
        if (!match.Success)
        {
            match = Regex.Match(
                html,
                """value="([^"]+)"[^>]*name="__RequestVerificationToken" """,
                RegexOptions.IgnoreCase);
        }

        Assert.True(match.Success, "The console page did not include an anti-forgery token.");
        return match.Groups[1].Value;
    }

    private static string ReadInputValue(string html, string name)
    {
        Match match = Regex.Match(
            html,
            $"""name="{Regex.Escape(name)}"[^>]*value="([^"]*)" """,
            RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value : string.Empty;
    }

    private sealed record ConfigBody(IReadOnlyList<ConfigWorkflow> Workflows);

    private sealed record ConfigWorkflow(Guid Id, string Name);

    private sealed record RawEventBody(string Id, string Path);

    private sealed record EventTraceBody(
        IReadOnlyList<RawEventBody> RawEvents,
        LogicalEventBody? LogicalEvent,
        WorkflowBody? Workflow,
        IReadOnlyList<ActionBody> Actions);

    private sealed record LogicalEventBody(string Path);

    private sealed record WorkflowBody(string Status);

    private sealed record ActionBody(string Status);
}

