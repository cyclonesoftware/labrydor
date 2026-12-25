using System.Net;
using Labrydor.Application.LocalControl;
using Labrydor.Application.Security;
using Microsoft.Extensions.DependencyInjection;

namespace Labrydor.Hosting.Tests;

[Collection(SampleHostTests.Name)]
public sealed class ModuleNetworkAccessTests(SampleHostFixture host)
{
    private static readonly IPAddress NetworkAddress = IPAddress.Parse("192.0.2.10");

    private static readonly string[] ModuleGet = [.. ModulePaths.OpenGet, .. ModulePaths.RestrictedGet];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithConsoleNetworkAccessOffModulesAreRefusedLikeBuiltInPages(bool apiNetworkAccess)
        => await WithNetworkSettingsAsync(new(BindWebUiAllInterfaces: false, apiNetworkAccess), async () =>
        {
            foreach (LocalRole? role in new LocalRole?[] { null, LocalRole.Admin })
            {
                using HttpClient client = host.CreateClient(role, NetworkAddress);
                using HttpResponseMessage builtIn = await client.GetAsync("/console/history");
                string builtInBody = await builtIn.Content.ReadAsStringAsync();
                Assert.Equal(HttpStatusCode.Forbidden, builtIn.StatusCode);

                foreach (string path in ModuleGet.SelectMany(ModulePaths.Spellings))
                {
                    using HttpResponseMessage response = await client.GetAsync(path);
                    Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"GET {path} returned {(int)response.StatusCode}.");
                    Assert.Equal(builtInBody, await response.Content.ReadAsStringAsync());
                }
            }
        });

    [Fact]
    public async Task WithConsoleNetworkAccessOnModulesOpenAfterSignIn()
        => await WithNetworkSettingsAsync(new(BindWebUiAllInterfaces: true, BindApiAllInterfaces: false), async () =>
        {
            using HttpClient signedIn = host.CreateClient(LocalRole.Admin, NetworkAddress);
            using HttpClient signedOut = host.CreateClient(role: null, NetworkAddress);
            foreach (string path in ModuleGet)
            {
                using HttpResponseMessage opened = await signedIn.GetAsync(path);
                Assert.True(opened.StatusCode == HttpStatusCode.OK, $"GET {path} returned {(int)opened.StatusCode}.");

                using HttpResponseMessage refused = await signedOut.GetAsync(path);
                Assert.Equal("/console/login", refused.Headers.Location?.AbsolutePath);
            }
        });

    private async Task WithNetworkSettingsAsync(LocalNetworkBindingSettings settings, Func<Task> test)
    {
        LocalNetworkSettingsService service = host.Services.GetRequiredService<LocalNetworkSettingsService>();
        LocalNetworkBindingSettings original = service.Current;
        await service.SaveAsync(settings, "test", CancellationToken.None);
        try
        {
            await test();
        }
        finally
        {
            await service.SaveAsync(original, "test", CancellationToken.None);
        }
    }
}
