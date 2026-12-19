using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Labrydor.Application.Security;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Labrydor.LocalApi.Tests;

/// <summary>
/// End-to-end proof that the local console enforces authentication and that a human sign-in issues a
/// usable session cookie over plain HTTP (the default local profile). The cookie round-trip guards the
/// regression where a "__Host-" cookie was silently dropped over HTTP, and the anonymous-redirect case
/// guards the middleware authorization backstop.
/// </summary>
public sealed class LocalConsoleAuthTests : IDisposable
{
    private const string ConsolePassword = "bootstrap-console-password-value";

    private readonly string _databaseDirectory;
    private readonly WebApplicationFactory<Program> _factory;

    public LocalConsoleAuthTests()
    {
        _databaseDirectory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_databaseDirectory);
        string databasePath = Path.Combine(_databaseDirectory, "agent.db");

        Environment.SetEnvironmentVariable("LABRYDOR_BOOTSTRAP_ADMIN_PASSWORD", ConsolePassword);

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(webBuilder =>
        {
            webBuilder.UseSetting("Storage:DatabasePath", databasePath);
            webBuilder.UseEnvironment("Development");
        });
    }

    [Fact]
    public async Task ProtectedConsolePageRedirectsAnonymousToLogin()
    {
        HttpClient client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        HttpResponseMessage response = await client.GetAsync("/console/watches");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/console/login", response.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task ConsoleLoginIssuesUsableSessionCookieOverHttp()
    {
        HttpClient client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        // Fetch the login page for the antiforgery cookie + token.
        HttpResponseMessage loginPage = await client.GetAsync("/console/login");
        Assert.Equal(HttpStatusCode.OK, loginPage.StatusCode);
        string token = ExtractAntiforgeryToken(await loginPage.Content.ReadAsStringAsync());

        FormUrlEncodedContent form = new(new Dictionary<string, string>
        {
            ["UserName"] = "admin",
            ["Password"] = ConsolePassword,
            ["ReturnUrl"] = "/console/watches",
            ["__RequestVerificationToken"] = token
        });

        HttpResponseMessage signIn = await client.PostAsync("/console/login", form);

        // A successful sign-in redirects to the return URL and sets the auth cookie. If the cookie were
        // dropped (for example a "__Host-" cookie sent over HTTP), the follow-up request below would
        // bounce back to the login page instead of returning the protected page.
        Assert.Equal(HttpStatusCode.Redirect, signIn.StatusCode);
        Assert.Equal("/console/watches", signIn.Headers.Location!.OriginalString);

        HttpResponseMessage watches = await client.GetAsync("/console/watches");
        Assert.Equal(HttpStatusCode.OK, watches.StatusCode);
    }

    [Fact]
    public async Task WrongPasswordDoesNotSignIn()
    {
        HttpClient client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        HttpResponseMessage loginPage = await client.GetAsync("/console/login");
        string token = ExtractAntiforgeryToken(await loginPage.Content.ReadAsStringAsync());

        FormUrlEncodedContent form = new(new Dictionary<string, string>
        {
            ["UserName"] = "admin",
            ["Password"] = "not-the-password",
            ["ReturnUrl"] = "/console/watches",
            ["__RequestVerificationToken"] = token
        });

        // A rejected sign-in re-renders the login page (200) and issues no session, so a protected page
        // still redirects to login.
        HttpResponseMessage signIn = await client.PostAsync("/console/login", form);
        Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);

        HttpResponseMessage watches = await client.GetAsync("/console/watches");
        Assert.Equal(HttpStatusCode.Redirect, watches.StatusCode);
        Assert.Equal("/console/login", watches.Headers.Location!.AbsolutePath);
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        Match match = Regex.Match(
            html,
            "name=\"__RequestVerificationToken\"[^>]*?value=\"([^\"]+)\"");
        Assert.True(match.Success, "The login page did not render an antiforgery token.");
        return match.Groups[1].Value;
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("rotate")]
    [InlineData("same-password")]
    [InlineData("role")]
    [InlineData("recreate")]
    public async Task ChangedConsoleCredentialRejectsExistingSession(string change)
    {
        HttpClient client = await SignInAsync();
        LocalCredentialService credentials = _factory.Services.GetRequiredService<LocalCredentialService>();
        switch (change)
        {
            case "delete":
                Assert.True(await credentials.RemoveAsync("admin", "test", CancellationToken.None));
                break;
            case "rotate":
                await credentials.SetConsolePasswordAsync("admin", "replacement-password", LocalRole.Admin, "test", CancellationToken.None);
                break;
            case "same-password":
                await credentials.SetConsolePasswordAsync("admin", ConsolePassword, LocalRole.Admin, "test", CancellationToken.None);
                break;
            case "role":
                ILocalCredentialStore store = _factory.Services.GetRequiredService<ILocalCredentialStore>();
                LocalCredential? existing = await store.GetAsync("admin", LocalCredentialKind.ConsolePassword, CancellationToken.None);
                Assert.NotNull(existing);
                await store.UpsertAsync(existing with { Role = LocalRole.ReadOnly }, CancellationToken.None);
                break;
            case "recreate":
                await credentials.RemoveAsync("admin", "test", CancellationToken.None);
                await credentials.SetConsolePasswordAsync("admin", ConsolePassword, LocalRole.Admin, "test", CancellationToken.None);
                break;
        }

        HttpResponseMessage response = await client.GetAsync("/console/watches");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/console/login", response.Headers.Location!.AbsolutePath);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), value => value.StartsWith("LabrydorConsole=;", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ApiTokenRotationDoesNotInvalidateConsoleSession()
    {
        HttpClient client = await SignInAsync();
        LocalCredentialService credentials = _factory.Services.GetRequiredService<LocalCredentialService>();
        await credentials.CreateAsync("admin", LocalRole.Admin, "test", CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/console/watches")).StatusCode);
    }

    [Fact]
    public async Task RotatedPasswordCanSignInWithANewSession()
    {
        HttpClient oldClient = await SignInAsync();
        LocalCredentialService credentials = _factory.Services.GetRequiredService<LocalCredentialService>();
        await credentials.SetConsolePasswordAsync("admin", "replacement-password", LocalRole.Admin, "test", CancellationToken.None);
        HttpClient newClient = await SignInAsync("replacement-password");
        Assert.Equal(HttpStatusCode.OK, (await newClient.GetAsync("/console/watches")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await oldClient.GetAsync("/console/watches")).StatusCode);
    }

    [Fact]
    public async Task LegacyCookieWithoutCredentialVersionIsRejected()
    {
        HttpClient client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        CookieAuthenticationOptions options = _factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(LocalConsoleExtensions.AuthenticationScheme);
        ClaimsPrincipal principal = new(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.Name, "admin"), new Claim(ClaimTypes.Role, "Admin") },
            LocalConsoleExtensions.AuthenticationScheme));
        string cookie = options.TicketDataFormat.Protect(new AuthenticationTicket(
            principal, new AuthenticationProperties { ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1) },
            LocalConsoleExtensions.AuthenticationScheme));
        client.DefaultRequestHeaders.Add("Cookie", $"LabrydorConsole={cookie}");
        HttpResponseMessage response = await client.GetAsync("/console/watches");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/console/login", response.Headers.Location!.AbsolutePath);
    }

    private async Task<HttpClient> SignInAsync(string password = ConsolePassword)
    {
        HttpClient client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        string html = await client.GetStringAsync("/console/login");
        using FormUrlEncodedContent form = new(new Dictionary<string, string>
        {
            ["UserName"] = "admin",
            ["Password"] = password,
            ["ReturnUrl"] = "/console/watches",
            ["__RequestVerificationToken"] = ExtractAntiforgeryToken(html)
        });
        Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync("/console/login", form)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/console/watches")).StatusCode);
        return client;
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("LABRYDOR_BOOTSTRAP_ADMIN_PASSWORD", null);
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
}
