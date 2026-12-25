using System.Net;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Labrydor.LocalApi.Console;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Labrydor.LocalApi.Tests;

/// <summary>
/// A fresh install has no console account, so the first start must hand an administrator a way to sign in
/// without exposing the password to other local users.
/// </summary>
public sealed class InitialAdminPasswordTests : IDisposable
{
    private const string PasswordVariable = "LABRYDOR_BOOTSTRAP_ADMIN_PASSWORD";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
    private readonly string _databasePath;
    private readonly InitialAdminPasswordFile _file;

    public InitialAdminPasswordTests()
    {
        Directory.CreateDirectory(_root);
        _databasePath = Path.Combine(_root, "agent.db");
        _file = new InitialAdminPasswordFile(_databasePath);
        Environment.SetEnvironmentVariable(PasswordVariable, null);
    }

    [Fact]
    public async Task FirstRunPasswordSignsInOnceThenFileIsRemovedAndAccountSurvivesRestart()
    {
        string password;
        using (WebApplicationFactory<Program> first = CreateFactory())
        {
            HttpClient client = CreateClient(first);
            Assert.Contains(InitialAdminPasswordFile.FileName, await client.GetStringAsync("/console/login"), StringComparison.Ordinal);
            password = (await File.ReadAllTextAsync(_file.FilePath)).Trim();

            Assert.Equal(HttpStatusCode.OK, (await SignInAsync(client, "wrong-password")).StatusCode);
            Assert.True(_file.Exists, "A failed sign-in must not remove the only copy of the password.");

            Assert.Equal(HttpStatusCode.Redirect, (await SignInAsync(client, password)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/console/watches")).StatusCode);
            Assert.False(_file.Exists);
        }

        using WebApplicationFactory<Program> restarted = CreateFactory();
        HttpClient second = CreateClient(restarted);
        Assert.DoesNotContain(InitialAdminPasswordFile.FileName, await second.GetStringAsync("/console/login"), StringComparison.Ordinal);
        Assert.False(_file.Exists);
        Assert.Equal(HttpStatusCode.Redirect, (await SignInAsync(second, password)).StatusCode);
    }

    [Fact]
    public async Task RestartBeforeFirstSignInKeepsTheSamePassword()
    {
        using (WebApplicationFactory<Program> first = CreateFactory())
        {
            await CreateClient(first).GetStringAsync("/console/login");
        }

        string password = await File.ReadAllTextAsync(_file.FilePath);
        using WebApplicationFactory<Program> restarted = CreateFactory();
        HttpClient client = CreateClient(restarted);
        await client.GetStringAsync("/console/login");
        Assert.Equal(password, await File.ReadAllTextAsync(_file.FilePath));
        Assert.Equal(HttpStatusCode.Redirect, (await SignInAsync(client, password.Trim())).StatusCode);
    }

    [Fact]
    public async Task ConfiguredBootstrapPasswordDoesNotGenerateAFile()
    {
        Environment.SetEnvironmentVariable(PasswordVariable, "configured-password");
        using WebApplicationFactory<Program> factory = CreateFactory();
        HttpClient client = CreateClient(factory);
        Assert.Equal(HttpStatusCode.Redirect, (await SignInAsync(client, "configured-password")).StatusCode);
        Assert.False(_file.Exists);
    }

    [Fact]
    public void FileIsReadableOnlyByAdministratorsAndTheAgentAccount()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string first = _file.Create();
        string second = _file.Create();
        Assert.NotEqual(first, second);

        FileSecurity security = new FileInfo(_file.FilePath).GetAccessControl();
        Assert.True(security.AreAccessRulesProtected);
        using WindowsIdentity current = WindowsIdentity.GetCurrent();
        SecurityIdentifier[] allowed =
        [
            new(WellKnownSidType.LocalSystemSid, null),
            new(WellKnownSidType.BuiltinAdministratorsSid, null),
            current.User!
        ];
        foreach (FileSystemAccessRule rule in security.GetAccessRules(
            includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)))
        {
            Assert.Contains((SecurityIdentifier)rule.IdentityReference, allowed);
        }
    }

    private WebApplicationFactory<Program> CreateFactory()
        => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Storage:DatabasePath", _databasePath);
            builder.UseEnvironment("Development");
        });

    private static HttpClient CreateClient(WebApplicationFactory<Program> factory)
        => factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static async Task<HttpResponseMessage> SignInAsync(HttpClient client, string password)
    {
        string html = await client.GetStringAsync("/console/login");
        Match token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*?value=\"([^\"]+)\"");
        Assert.True(token.Success, "The login page did not render an antiforgery token.");
        using FormUrlEncodedContent form = new(new Dictionary<string, string>
        {
            ["UserName"] = "admin",
            ["Password"] = password,
            ["__RequestVerificationToken"] = token.Groups[1].Value
        });
        return await client.PostAsync("/console/login", form);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(PasswordVariable, null);
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { /* SQLite may briefly hold the file. */ }
    }
}
