using System.Net;
using System.Text.Json;
using Labrydor.Application.Security;
using Labrydor.Hosting.SampleHost;

namespace Labrydor.Hosting.Tests;

[Collection(SampleHostTests.Name)]
public sealed class ModuleContentTests(SampleHostFixture host)
{
    [Fact]
    public async Task ModulePageUsesTheViewStartAndPartialInItsOwnFolder()
    {
        using HttpClient client = host.CreateClient(LocalRole.ReadOnly);

        string html = WebUtility.HtmlDecode(await client.GetStringAsync("/console/sample/notes"));

        Assert.Contains("<p>Note set by the module's view start</p>", html, StringComparison.Ordinal);
        Assert.NotEmpty(ConsoleMenu.Parse(html).Items);
    }

    [Fact]
    public async Task ModuleEndpointsAreNotInTheOpenApiDocument()
    {
        using HttpClient client = host.CreateClient();

        string json = await client.GetStringAsync("/openapi/v1.json");

        using JsonDocument document = JsonDocument.Parse(json);
        string[] paths = [.. document.RootElement.GetProperty("paths").EnumerateObject().Select(path => path.Name)];
        Assert.Contains("/api/config", paths);
        Assert.DoesNotContain(paths, path => path.StartsWith("/console", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(nameof(SampleStatus), json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConsoleStylesheetLoadsWithoutSignIn()
    {
        using HttpClient client = host.CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/_content/Labrydor.LocalApi/console.css");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/css", response.Content.Headers.ContentType?.MediaType);
    }
}
