using System.Net;
using System.Net.Http.Json;
using Labrydor.Application.Security;
using Labrydor.Hosting.SampleHost;

namespace Labrydor.Hosting.Tests;

[Collection(SampleHostTests.Name)]
public sealed class ModuleConsoleTests(SampleHostFixture host)
{
    private static readonly string[] ModuleLinks = ["/console/sample", "/console/sample/restricted", "/console/sample-tools"];

    [Fact]
    public async Task MenuShowsModuleLinksInOrderBesideTheBuiltInLinks()
    {
        ConsoleMenu menu = await OpenMenuAsync("/console");

        Assert.Equal(ModuleLinks, menu.Items.Select(item => item.Path).Where(path => path.StartsWith("/console/sample", StringComparison.Ordinal)));
        Assert.Contains(menu.Items, item => item is { Title: "Sample home", Path: "/console/sample" });
        Assert.Contains(menu.Items, item => item is { Title: "Sample tools", Path: "/console/sample-tools" });
        Assert.Equal(
            ["/console", "/console/workflows", "/console/watches", "/console/secrets", "/console/history",
                "/console/health", "/console/audit", "/console/diagnostics", "/console/settings", "/console/users"],
            menu.Items.Select(item => item.Path).Except(ModuleLinks));
    }

    [Fact]
    public async Task MenuShowsTheProductName()
        => Assert.Contains(SampleProduct.Name, (await OpenMenuAsync("/console")).SidebarText, StringComparison.Ordinal);

    [Theory]
    [InlineData("/console/sample", "/console/sample")]
    [InlineData("/Console/Sample/", "/console/sample")]
    [InlineData("/console/sample-tools", "/console/sample-tools")]
    [InlineData("/console", "/console")]
    [InlineData("/console/history", "/console/history")]
    public async Task OnlyTheOpenPagesLinkIsActive(string page, string activeLink)
        => Assert.Equal([activeLink], (await OpenMenuAsync(page)).ActivePaths);

    [Fact]
    public async Task NestedLinkIsActiveOnItsOwnPage()
        => Assert.Contains("/console/sample/restricted", (await OpenMenuAsync("/console/sample/restricted")).ActivePaths);

    [Theory]
    [InlineData("/console/sample", "Sample home page")]
    [InlineData("/console/sample/byfolder", "Sample folder page")]
    [InlineData("/console/sample/restricted/items/7", "Sample restricted item")]
    [InlineData("/console/sample-tools", "Sample tools page")]
    public async Task ModulePageOpensInTheConsoleLayout(string path, string heading)
    {
        using HttpClient client = host.CreateClient(LocalRole.Admin);

        string html = await client.GetStringAsync(path);

        Assert.Contains($"<h1>{heading}</h1>", html, StringComparison.Ordinal);
        Assert.NotEmpty(ConsoleMenu.Parse(html).Items);
    }

    [Fact]
    public async Task EveryModulePageAndEndpointAnswersASignedInAdmin()
    {
        using HttpClient client = host.CreateClient(LocalRole.Admin);

        foreach (string path in ModulePaths.OpenGet.Concat(ModulePaths.RestrictedGet).SelectMany(ModulePaths.Spellings))
        {
            using HttpResponseMessage response = await client.GetAsync(path);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"GET {path} returned {(int)response.StatusCode}.");
        }
    }

    [Fact]
    public async Task ModuleServicesAreRegisteredAfterTheAgentsAndSeeItsConfiguration()
    {
        using HttpClient client = host.CreateClient(LocalRole.Admin);

        ToolsRegistration? registration = await client.GetFromJsonAsync<ToolsRegistration>("/console/sample-tools/registration");

        Assert.Equal(new ToolsRegistration(true, host.DatabasePath), registration);
    }

    private async Task<ConsoleMenu> OpenMenuAsync(string page)
    {
        using HttpClient client = host.CreateClient(LocalRole.Admin);
        return ConsoleMenu.Parse(await client.GetStringAsync(page));
    }
}
