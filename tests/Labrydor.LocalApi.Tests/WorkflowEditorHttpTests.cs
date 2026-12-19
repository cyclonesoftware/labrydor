using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Labrydor.Application.LocalControl;
using Labrydor.Application.Security;
using Labrydor.LocalApi.Console;
using Labrydor.LocalApi.Pages.Console;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Labrydor.LocalApi.Tests;

public sealed class WorkflowEditorHttpTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> _factory;
    private const string Password = "workflow-editor-test-password";
    public WorkflowEditorHttpTests()
    {
        Directory.CreateDirectory(_root);
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Storage:DatabasePath", Path.Combine(_root, "agent.db"));
            builder.UseEnvironment("Development");
        });
    }

    [Fact]
    public async Task ActivationRequiresExactValidatedDraftAndExplicitConfirmation()
    {
        var (client, draft, csrf) = await OpenAsync();
        JsonElement validation = await PostAsync(client, draft, csrf, "Validate");
        Assert.True(validation.GetProperty("ok").GetBoolean(), validation.ToString());
        string proof = validation.GetProperty("reviewToken").GetString()!;
        LocalConfigurationService service = _factory.Services.GetRequiredService<LocalConfigurationService>();
        Assert.Empty((await service.GetEffectiveAsync(default)).Workflows);
        Assert.False((await PostAsync(client, draft, csrf, "Activate", proof)).GetProperty("ok").GetBoolean());
        draft.Name = "Changed after review";
        Assert.False((await PostAsync(client, draft, csrf, "Activate", proof, confirm: true)).GetProperty("ok").GetBoolean());
        draft.Name = "Guided test";
        JsonElement activated = await PostAsync(client, draft, csrf, "Activate", proof, confirm: true);
        Assert.True(activated.GetProperty("ok").GetBoolean(), activated.ToString());
        var current = await service.GetEffectiveAsync(default);
        Assert.Single(current.Workflows); Assert.Single(current.Watches);
        Assert.Equal(draft.Id, current.Workflows[0].Id.Value);
        Assert.Equal("a|b;c=d\nnext", current.Workflows[0].Actions[0].Parameters["message"]);
        Assert.False((await PostAsync(client, draft, csrf, "Activate", proof, confirm: true)).GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task RealTestRequiresConfirmationAndContainedSampleAndDoesNotActivate()
    {
        var (client, draft, csrf) = await OpenAsync();
        draft.RootPath = Path.Combine(_root, "incoming"); Directory.CreateDirectory(draft.RootPath);
        string sample = Path.Combine(draft.RootPath, "sample.txt"); await File.WriteAllTextAsync(sample, "sample");
        string outside = Path.Combine(_root, "outside.txt"); await File.WriteAllTextAsync(outside, "outside");
        draft.Steps[0].Kind = "DeleteFile"; draft.Steps[0].RiskConfirmed = true;
        draft.Steps[0].Parameters = new() { ["path"] = "{event.path}" };
        JsonElement validation = await PostAsync(client, draft, csrf, "Validate");
        string proof = validation.GetProperty("reviewToken").GetString()!;
        Assert.False((await PostAsync(client, draft, csrf, "TestRun", proof, sample: sample)).GetProperty("ok").GetBoolean());
        Assert.True(File.Exists(sample));
        Assert.False((await PostAsync(client, draft, csrf, "TestRun", proof, true, outside)).GetProperty("ok").GetBoolean());
        Assert.True(File.Exists(outside));
        JsonElement result = await PostAsync(client, draft, csrf, "TestRun", proof, true, sample);
        Assert.True(result.GetProperty("ok").GetBoolean(), result.ToString());
        Assert.True(result.GetProperty("succeeded").GetBoolean(), result.ToString());
        Assert.False(File.Exists(sample)); Assert.True(File.Exists(outside));
        Assert.False(result.GetProperty("steps")[0].TryGetProperty("message", out _));
        Assert.Empty((await _factory.Services.GetRequiredService<LocalConfigurationService>().GetEffectiveAsync(default)).Workflows);
    }

    [Fact]
    public async Task ReadOnlyUserCannotValidateTestOrActivate()
    {
        var (client, draft, csrf) = await OpenAsync();
        await _factory.Services.GetRequiredService<LocalCredentialService>().SetConsolePasswordAsync("reader", Password, LocalRole.ReadOnly, "test", default);
        string login = await client.GetStringAsync("/console/login");
        await client.PostAsync("/console/login", new FormUrlEncodedContent(new Dictionary<string,string>
        { ["UserName"] = "reader", ["Password"] = Password, ["__RequestVerificationToken"] = Token(login) }));
        string page = await client.GetStringAsync("/console/workflows/edit");
        foreach (string handler in new[] { "Validate", "TestRun", "Activate" })
        {
            using HttpResponseMessage response = await client.PostAsync($"/console/workflows/edit?handler={handler}", new FormUrlEncodedContent(new Dictionary<string,string>
            { ["EditorJson"] = JsonSerializer.Serialize(draft, WorkflowEditModel.JsonOptions), ["__RequestVerificationToken"] = Token(page) }));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal("/console/denied", response.Headers.Location!.OriginalString.ToLowerInvariant());
        }
    }

    private async Task<(HttpClient Client, WorkflowEditorDocument Draft, string Csrf)> OpenAsync()
    {
        HttpClient client = _factory.CreateClient(new() { AllowAutoRedirect = false });
        await _factory.Services.GetRequiredService<LocalCredentialService>().SetConsolePasswordAsync("admin", Password, LocalRole.Admin, "test", default);
        string login = await client.GetStringAsync("/console/login");
        using HttpResponseMessage signedIn = await client.PostAsync("/console/login", new FormUrlEncodedContent(new Dictionary<string,string>
        { ["UserName"] = "admin", ["Password"] = Password, ["__RequestVerificationToken"] = Token(login) }));
        Assert.Equal(HttpStatusCode.Redirect, signedIn.StatusCode);
        string html = await client.GetStringAsync("/console/workflows/edit");
        Match match = Regex.Match(html, "<script type=\"application/json\" id=\"workflow-bootstrap\">(.*?)</script>", RegexOptions.Singleline);
        using JsonDocument bootstrap = JsonDocument.Parse(match.Groups[1].Value);
        WorkflowEditorDocument draft = bootstrap.RootElement.GetProperty("document").Deserialize<WorkflowEditorDocument>(WorkflowEditModel.JsonOptions)!;
        draft.Name = "Guided test"; draft.WatchName = "Incoming"; draft.RootPath = _root;
        draft.Steps = [new() { Name = "Log", Kind = "WriteStructuredLog", Parameters = new() { ["message"] = "a|b;c=d\nnext" } }];
        return (client, draft, Token(html));
    }

    private static async Task<JsonElement> PostAsync(HttpClient client, WorkflowEditorDocument draft, string csrf, string handler,
        string? proof = null, bool confirm = false, string? sample = null)
    {
        using HttpResponseMessage response = await client.PostAsync($"/console/workflows/edit?handler={handler}", new FormUrlEncodedContent(new Dictionary<string,string>
        {
            ["EditorJson"] = JsonSerializer.Serialize(draft, WorkflowEditModel.JsonOptions), ["__RequestVerificationToken"] = csrf,
            ["ReviewToken"] = proof ?? "", ["ConfirmActivation"] = confirm.ToString(), ["ConfirmRealEffects"] = confirm.ToString(), ["SampleFile"] = sample ?? ""
        }));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.Clone();
    }
    private static string Token(string html) => Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*?value=\"([^\"]+)\"").Groups[1].Value;
    public void Dispose()
    {
        _factory.Dispose();
        try { Directory.Delete(_root, true); } catch (IOException) { /* A disposed SQLite handle may briefly hold the directory. */ }
    }
}
