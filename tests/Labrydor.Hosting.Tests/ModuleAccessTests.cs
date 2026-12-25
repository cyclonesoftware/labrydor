using System.Net;
using System.Net.Http.Json;
using Labrydor.Application.Security;
using Labrydor.Hosting.SampleHost;

namespace Labrydor.Hosting.Tests;

[Collection(SampleHostTests.Name)]
public sealed class ModuleAccessTests(SampleHostFixture host)
{
    private const string RestrictedLink = "/console/sample/restricted";

    public static TheoryData<string, string> AllRequests => ModulePaths.Requests(
        [.. ModulePaths.OpenGet, .. ModulePaths.RestrictedGet],
        [.. ModulePaths.OpenPost, .. ModulePaths.RestrictedPost]);

    public static TheoryData<string, string> RestrictedRequests
        => ModulePaths.Requests(ModulePaths.RestrictedGet, ModulePaths.RestrictedPost);

    [Theory]
    [MemberData(nameof(AllRequests))]
    public async Task WithoutSignInEveryRequestIsSentToSignIn(string method, string path)
    {
        using HttpClient client = host.CreateClient();
        await AssertSentToSignInAsync(client, method, path);
    }

    [Fact]
    public async Task AfterSignOutEveryRequestIsSentToSignIn()
    {
        using HttpClient client = await host.CreateSeparatelySignedInClientAsync(LocalRole.Admin);
        using (HttpResponseMessage before = await client.GetAsync("/console/sample"))
        {
            Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        }

        await ConsoleSession.SignOutAsync(client);

        foreach (object[] request in AllRequests)
        {
            await AssertSentToSignInAsync(client, (string)request[0], (string)request[1]);
        }
    }

    [Theory]
    [InlineData(LocalRole.Admin, true)]
    [InlineData(LocalRole.Auditor, true)]
    [InlineData(LocalRole.Operator, false)]
    [InlineData(LocalRole.ReadOnly, false)]
    public async Task RestrictedLinkIsShownOnlyWithItsPermission(LocalRole role, bool shown)
    {
        using HttpClient client = host.CreateClient(role);

        foreach (string page in new[] { "/console", "/console/sample" })
        {
            ConsoleMenu menu = ConsoleMenu.Parse(await client.GetStringAsync(page));
            Assert.Equal(shown, menu.Items.Any(item => item.Path == RestrictedLink));
            Assert.Contains(menu.Items, item => item.Path == "/console/sample");
        }
    }

    [Theory]
    [MemberData(nameof(RestrictedRequests))]
    public async Task WithoutThePermissionEverythingAtOrBelowTheLinkIsRefused(string method, string path)
    {
        foreach (LocalRole role in new[] { LocalRole.Operator, LocalRole.ReadOnly })
        {
            using HttpClient client = host.CreateClient(role);
            foreach (string spelling in ModulePaths.Spellings(path))
            {
                using HttpResponseMessage response = await SendAsync(client, method, spelling);
                Assert.True(
                    response.StatusCode == HttpStatusCode.Forbidden || RedirectsTo(response, "/console/denied"),
                    $"{role} {method} {spelling}: {Describe(response)}");
            }
        }
    }

    [Fact]
    public async Task WithThePermissionTheRestrictedPathsOpen()
    {
        using HttpClient client = host.CreateClient(LocalRole.Auditor);

        foreach (string path in ModulePaths.RestrictedGet)
        {
            using HttpResponseMessage response = await client.GetAsync(path);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"GET {path}: {Describe(response)}");
        }

        using HttpResponseMessage posted = await SendAsync(client, "POST", "/console/sample/restricted/data");
        Assert.Equal(HttpStatusCode.OK, posted.StatusCode);
    }

    [Fact]
    public async Task PathsOutsideTheRestrictedLinkOpenForAnySignedInUser()
    {
        using HttpClient client = host.CreateClient(LocalRole.ReadOnly);

        foreach (string path in ModulePaths.OpenGet)
        {
            using HttpResponseMessage response = await client.GetAsync(path);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"GET {path}: {Describe(response)}");
        }
    }

    private static async Task AssertSentToSignInAsync(HttpClient client, string method, string path)
    {
        foreach (string spelling in ModulePaths.Spellings(path))
        {
            using HttpResponseMessage response = await SendAsync(client, method, spelling);
            Assert.True(RedirectsTo(response, "/console/login"), $"{method} {spelling}: {Describe(response)}");
        }
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string method, string path)
    {
        using HttpRequestMessage request = new(new HttpMethod(method), path);
        if (method == "POST" && path.TrimEnd('/').EndsWith("/json", StringComparison.OrdinalIgnoreCase))
        {
            request.Content = JsonContent.Create(new SampleStatus("posted"));
        }

        return await client.SendAsync(request);
    }

    private static bool RedirectsTo(HttpResponseMessage response, string path)
        => response.StatusCode == HttpStatusCode.Redirect
            && response.Headers.Location is { } location
            && new Uri(new Uri("http://localhost"), location) is { Host: "localhost" } target
            && target.AbsolutePath == path;

    private static string Describe(HttpResponseMessage response)
        => $"{(int)response.StatusCode} {response.Headers.Location}";
}
