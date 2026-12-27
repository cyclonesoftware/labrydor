using System.Net;
using System.Text.RegularExpressions;
using Labrydor.Application.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Labrydor.LocalApi.Tests;

/// <summary>Changing passwords and managing users through the console's own forms.</summary>
public sealed class ConsoleUserPagesTests : IDisposable
{
    private const string AdminPassword = "first-admin-password";
    private const string UserPassword = "first-user-password";
    private const string NewPassword = "replacement-password";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
    private readonly WebApplicationFactory<Program> _factory;

    public ConsoleUserPagesTests()
    {
        Directory.CreateDirectory(_directory);
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Storage:DatabasePath", Path.Combine(_directory, "agent.db"));
            builder.UseSetting("LocalConsole:BootstrapAdminPassword", AdminPassword);
            builder.UseEnvironment("Development");
        });
    }

    [Fact]
    public async Task UserChangesOwnPasswordAndStaysSignedInOnlyHere()
    {
        HttpClient here = await SignInAsync("admin", AdminPassword);
        HttpClient elsewhere = await SignInAsync("admin", AdminPassword);

        await PostAsync(here, "/console/password", HttpStatusCode.Redirect,
            ("CurrentPassword", AdminPassword), ("NewPassword", NewPassword), ("RepeatedPassword", NewPassword));

        Assert.Equal(HttpStatusCode.OK, (await here.GetAsync("/console")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await elsewhere.GetAsync("/console")).StatusCode);
        Assert.Null(await TrySignInAsync("admin", AdminPassword));
        Assert.NotNull(await TrySignInAsync("admin", NewPassword));
    }

    [Theory]
    [InlineData("wrong-password", NewPassword, NewPassword, "current password is not right")]
    [InlineData(AdminPassword, NewPassword, "different-password", "passwords are different")]
    [InlineData(AdminPassword, "short", "short", "at least 12 characters")]
    [InlineData(AdminPassword, AdminPassword, AdminPassword, "same as the current one")]
    public async Task RefusedPasswordChangeKeepsTheOldPassword(string current, string next, string repeated, string reason)
    {
        HttpClient client = await SignInAsync("admin", AdminPassword);

        string page = await PostAsync(client, "/console/password", HttpStatusCode.OK,
            ("CurrentPassword", current), ("NewPassword", next), ("RepeatedPassword", repeated));

        Assert.Contains(reason, page, StringComparison.Ordinal);
        Assert.NotNull(await TrySignInAsync("admin", AdminPassword));
    }

    [Fact]
    public async Task AdministratorAddsChangesAndRemovesAUser()
    {
        HttpClient admin = await SignInAsync("admin", AdminPassword);

        await PostUsersAsync(admin, "Add", HttpStatusCode.Redirect, ("name", "sam"), ("role", "Auditor"), ("password", UserPassword));
        HttpClient sam = await SignInAsync("sam", UserPassword);
        Assert.Equal(HttpStatusCode.OK, (await sam.GetAsync("/console/audit")).StatusCode);

        await PostUsersAsync(admin, "Role", HttpStatusCode.Redirect, ("name", "sam"), ("role", "ReadOnly"));
        Assert.Equal(HttpStatusCode.Redirect, (await sam.GetAsync("/console")).StatusCode);
        sam = await SignInAsync("sam", UserPassword);
        Assert.Equal("/console/denied", (await sam.GetAsync("/console/audit")).Headers.Location?.OriginalString);

        await PostUsersAsync(admin, "Password", HttpStatusCode.Redirect, ("name", "sam"), ("password", NewPassword));
        Assert.Equal(HttpStatusCode.Redirect, (await sam.GetAsync("/console")).StatusCode);
        Assert.Null(await TrySignInAsync("sam", UserPassword));
        sam = await SignInAsync("sam", NewPassword);

        await PostUsersAsync(admin, "Remove", HttpStatusCode.Redirect, ("name", "sam"));
        Assert.Equal(HttpStatusCode.Redirect, (await sam.GetAsync("/console")).StatusCode);
        Assert.Null(await TrySignInAsync("sam", NewPassword));

        string audit = await admin.GetStringAsync("/console/audit");
        Assert.All(
            [AuditActions.CredentialCreated, AuditActions.CredentialRoleChanged, AuditActions.CredentialPasswordChanged, AuditActions.CredentialRemoved],
            action => Assert.Contains(action, audit, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("", "ReadOnly", UserPassword, "Enter a user name")]
    [InlineData("ADMIN", "ReadOnly", UserPassword, "already used")]
    [InlineData("sam", "99", UserPassword, "Choose a role")]
    [InlineData("sam", "ReadOnly", "short", "at least 12 characters")]
    public async Task InvalidUserIsNotAdded(string name, string role, string password, string reason)
    {
        HttpClient admin = await SignInAsync("admin", AdminPassword);

        string page = await PostUsersAsync(admin, "Add", HttpStatusCode.OK, ("name", name), ("role", role), ("password", password));

        Assert.Contains(reason, page, StringComparison.Ordinal);
        Assert.Single(await _factory.Services.GetRequiredService<LocalUserService>().ListAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("Remove")]
    [InlineData("Role")]
    [InlineData("Password")]
    public async Task AdministratorsCannotChangeThemselvesHere(string handler)
    {
        HttpClient admin = await SignInAsync("admin", AdminPassword);

        string page = await PostUsersAsync(admin, handler, HttpStatusCode.OK, ("name", "admin"), ("role", "ReadOnly"), ("password", NewPassword));

        Assert.Contains("cannot change your own user", page, StringComparison.Ordinal);
        Assert.NotNull(await TrySignInAsync("admin", AdminPassword));
    }

    [Fact]
    public async Task TwoAdministratorsRemovingEachOtherLeaveOne()
    {
        _factory.CreateClient().Dispose();
        LocalUserService users = _factory.Services.GetRequiredService<LocalUserService>();
        await users.AddAsync("sam", LocalRole.Admin, UserPassword, "admin", CancellationToken.None);

        Task[] removals = [users.RemoveAsync("sam", "admin", CancellationToken.None), users.RemoveAsync("admin", "sam", CancellationToken.None)];
        await Assert.ThrowsAsync<LocalUserException>(() => Task.WhenAll(removals));

        Assert.Equal(LocalRole.Admin, Assert.Single(await users.ListAsync(CancellationToken.None)).Role);
    }

    [Theory]
    [InlineData(LocalRole.Operator)]
    [InlineData(LocalRole.Auditor)]
    [InlineData(LocalRole.ReadOnly)]
    public async Task OtherRolesCannotManageUsersOrTheRecoveryKey(LocalRole role)
    {
        HttpClient admin = await SignInAsync("admin", AdminPassword);
        Assert.Contains("id=\"recovery-key-reminder\"", await admin.GetStringAsync("/console"), StringComparison.Ordinal);
        await PostUsersAsync(admin, "Add", HttpStatusCode.Redirect, ("name", "sam"), ("role", role.ToString()), ("password", UserPassword));
        HttpClient sam = await SignInAsync("sam", UserPassword);

        string home = await sam.GetStringAsync("/console");
        Assert.DoesNotContain("recovery-key-reminder", home, StringComparison.Ordinal);
        Assert.DoesNotContain("/console/users", home, StringComparison.Ordinal);
        Assert.Equal("/console/denied", (await sam.GetAsync("/console/users")).Headers.Location?.OriginalString);

        await AssertDeniedAsync(sam, "/console/users?handler=Add", ("name", "eve"), ("role", "Admin"), ("password", NewPassword));
        await AssertDeniedAsync(sam, "/console/users?handler=Role", ("name", "sam"), ("role", "Admin"));
        await AssertDeniedAsync(sam, "/console/users?handler=Password", ("name", "admin"), ("password", NewPassword));
        await AssertDeniedAsync(sam, "/console/users?handler=Remove", ("name", "admin"));
        await AssertDeniedAsync(sam, "/console/settings?handler=RecoveryKey", ("RecoveryPassword", UserPassword));

        Assert.Equal(2, (await _factory.Services.GetRequiredService<LocalUserService>().ListAsync(CancellationToken.None)).Count);
        Assert.False(_factory.Services.GetRequiredService<IDatabaseRecoveryKeyStore>().Exists);
        await PostAsync(sam, "/console/password", HttpStatusCode.Redirect,
            ("CurrentPassword", UserPassword), ("NewPassword", NewPassword), ("RepeatedPassword", NewPassword));
    }

    public void Dispose()
    {
        _factory.Dispose();
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // Pooled connections can still hold the database.
        }
    }

    private static async Task AssertDeniedAsync(HttpClient client, string path, params (string Name, string Value)[] fields)
    {
        using HttpResponseMessage response = await SendAsync(client, "/console/password", path, fields);
        Assert.Equal("/console/denied", response.Headers.Location?.OriginalString);
    }

    private static Task<string> PostUsersAsync(
        HttpClient client, string handler, HttpStatusCode expected, params (string Name, string Value)[] fields)
        => PostAsync(client, "/console/users?handler=" + handler, expected, fields);

    private static async Task<string> PostAsync(
        HttpClient client, string path, HttpStatusCode expected, params (string Name, string Value)[] fields)
    {
        using HttpResponseMessage response = await SendAsync(client, path.Split('?')[0], path, fields);
        Assert.Equal(expected, response.StatusCode);
        Assert.NotEqual("/console/denied", response.Headers.Location?.OriginalString);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, string formPage, string path, (string Name, string Value)[] fields)
    {
        Match token = Regex.Match(
            await client.GetStringAsync(formPage), "name=\"__RequestVerificationToken\"[^>]*?value=\"([^\"]+)\"");
        Assert.True(token.Success, "The page has no anti-forgery token.");
        using FormUrlEncodedContent form = new(fields
            .Append(("__RequestVerificationToken", token.Groups[1].Value))
            .Select(field => KeyValuePair.Create(field.Item1, field.Item2)));
        return await client.PostAsync(path, form);
    }

    private async Task<HttpClient> SignInAsync(string name, string password)
    {
        HttpClient? client = await TrySignInAsync(name, password);
        Assert.NotNull(client);
        return client;
    }

    private async Task<HttpClient?> TrySignInAsync(string name, string password)
    {
        HttpClient client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using HttpResponseMessage response = await SendAsync(
            client, "/console/login", "/console/login", [("UserName", name), ("Password", password), ("ReturnUrl", "/console")]);
        return response.StatusCode == HttpStatusCode.Redirect ? client : null;
    }
}
