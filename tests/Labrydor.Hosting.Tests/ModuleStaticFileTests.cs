using System.Net;
using Labrydor.Application.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Labrydor.Hosting.Tests;

/// <summary>
/// Requests a module's static files over a real connection, because the in-memory test server rewrites unusual addresses.
/// </summary>
public sealed class ModuleStaticFileTests(ModuleStaticFileTests.NetworkHost host) : IClassFixture<ModuleStaticFileTests.NetworkHost>
{
    private const string OpenFile = "/console/sample/notice.txt";
    private const string RestrictedFile = "/console/sample/restricted/notice.txt";
    private const string OpenContent = "sample open file";
    private const string RestrictedContent = "sample restricted file";

    public static TheoryData<string> OpenFileSpellings =>
    [
        OpenFile,
        "/CONSOLE/Sample/NOTICE.txt",
        "/console//sample/notice.txt",
        "//console/sample/notice.txt",
        "/console./sample/notice.txt",
        "/console/sample./notice.txt",
        "/console%5Csample/notice.txt"
    ];

    public static TheoryData<string> RestrictedFileSpellings =>
    [
        RestrictedFile,
        "/console//sample/restricted/notice.txt",
        "//console/sample/restricted/notice.txt",
        "/console./sample/restricted/notice.txt",
        "/console/sample./restricted/notice.txt",
        "/console%5Csample/restricted/notice.txt",
        "/console/sample//restricted/notice.txt",
        "/console/sample/restricted./notice.txt",
        "/console/sample%5Crestricted/notice.txt"
    ];

    [Theory]
    [MemberData(nameof(OpenFileSpellings))]
    [MemberData(nameof(RestrictedFileSpellings))]
    public async Task WithoutSignInTheFileIsNotReturned(string address)
    {
        (HttpStatusCode status, string body) = await host.GetAsync(address, role: null);
        AssertNoContent(address, status, body);
    }

    [Theory]
    [MemberData(nameof(RestrictedFileSpellings))]
    public async Task WithoutThePermissionTheRestrictedFileIsNotReturned(string address)
    {
        (HttpStatusCode status, string body) = await host.GetAsync(address, LocalRole.ReadOnly);
        AssertNoContent(address, status, body);
    }

    [Theory]
    [InlineData(OpenFile, LocalRole.ReadOnly, OpenContent)]
    [InlineData(OpenFile, LocalRole.Auditor, OpenContent)]
    [InlineData(RestrictedFile, LocalRole.Auditor, RestrictedContent)]
    public async Task WithSignInAndPermissionTheFileIsReturned(string address, LocalRole role, string content)
    {
        (HttpStatusCode status, string body) = await host.GetAsync(address, role);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(content, body.Trim());
    }

    private static void AssertNoContent(string address, HttpStatusCode status, string body)
        => Assert.False(
            body.Contains(OpenContent, StringComparison.Ordinal) || body.Contains(RestrictedContent, StringComparison.Ordinal),
            $"GET {address} returned the file ({(int)status}).");

    /// <summary>The sample host on a real port, in the Production environment that an installed host uses.</summary>
    public sealed class NetworkHost : IAsyncLifetime
    {
        private const string Password = "network-host-password";
        private const string ReceivedAddressHeader = "X-Received-Address";

        private readonly TestDirectory _directory = new();
        private readonly WebApplicationFactory<Program> _factory;
        private readonly Dictionary<LocalRole, HttpClient> _signedIn = [];
        private HttpClient? _signedOut;

        public NetworkHost()
        {
            _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(webBuilder =>
            {
                webBuilder.UseEnvironment("Production");
                webBuilder.UseSetting("Storage:DatabasePath", _directory.DatabasePath);
                webBuilder.UseSetting("LocalConsole:BootstrapAdminPassword", Password);
                webBuilder.ConfigureServices(services => services.AddTransient<IStartupFilter, ReportReceivedAddress>());
            });
            _factory.UseKestrel(0);
        }

        public async Task InitializeAsync()
        {
            try
            {
                _factory.StartServer();
                _signedOut = CreateClient();
                LocalCredentialService credentials = _factory.Services.GetRequiredService<LocalCredentialService>();
                foreach (LocalRole role in new[] { LocalRole.ReadOnly, LocalRole.Auditor })
                {
                    await credentials.SetConsolePasswordAsync(role.ToString(), Password, role, "test", CancellationToken.None);
                    _signedIn[role] = CreateClient();
                    Assert.True(await ConsoleSession.TrySignInAsync(_signedIn[role], role.ToString(), Password));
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
            _signedOut?.Dispose();
            foreach (HttpClient client in _signedIn.Values)
            {
                client.Dispose();
            }

            await _factory.DisposeAsync();
            _directory.Dispose();
        }

        /// <summary>Requests the address exactly as written, and checks that the server received it that way.</summary>
        public async Task<(HttpStatusCode Status, string Body)> GetAsync(string address, LocalRole? role)
        {
            HttpClient client = role is null ? _signedOut! : _signedIn[role.Value];
            Uri uri = new(
                client.BaseAddress!.GetLeftPart(UriPartial.Authority) + address,
                new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });

            using HttpResponseMessage response = await client.GetAsync(uri);

            Assert.Equal(address, Assert.Single(response.Headers.GetValues(ReceivedAddressHeader)));
            return (response.StatusCode, await response.Content.ReadAsStringAsync());
        }

        private HttpClient CreateClient()
            => new(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = _factory.ClientOptions.BaseAddress };

        private sealed class ReportReceivedAddress : IStartupFilter
        {
            public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
            {
                app.Use((context, nextMiddleware) =>
                {
                    context.Response.Headers[ReceivedAddressHeader] = context.Features.GetRequiredFeature<IHttpRequestFeature>().RawTarget;
                    return nextMiddleware(context);
                });
                next(app);
            };
        }
    }
}
