using System.Net;
using System.Text.RegularExpressions;

namespace Labrydor.Hosting.Tests;

/// <summary>Signs in and out through the console's own forms. Clients must keep cookies and not follow redirects.</summary>
internal static class ConsoleSession
{
    public static async Task<bool> TrySignInAsync(HttpClient client, string userName, string password)
    {
        using HttpResponseMessage response = await PostFormAsync(client, "/console/login", new()
        {
            ["UserName"] = userName,
            ["Password"] = password,
            ["ReturnUrl"] = "/console"
        });

        // A rejected password shows the form again.
        return response.StatusCode == HttpStatusCode.Redirect;
    }

    public static async Task SignOutAsync(HttpClient client)
    {
        using HttpResponseMessage response = await PostFormAsync(client, "/console/logout", [], tokenPage: "/console");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client, string path, Dictionary<string, string> fields, string? tokenPage = null)
    {
        string html = await client.GetStringAsync(tokenPage ?? path);
        Match token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(token.Success, "The console page did not include an anti-forgery token.");
        fields["__RequestVerificationToken"] = token.Groups[1].Value;

        using FormUrlEncodedContent form = new(fields);
        return await client.PostAsync(path, form);
    }
}
