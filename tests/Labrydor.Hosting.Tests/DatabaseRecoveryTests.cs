using System.Net;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Labrydor.Hosting.Tests;

/// <summary>
/// An administrator can create a recovery key in the console. With it, the database and its key file can be used again
/// after Windows can no longer open the key file, for example on a replacement computer.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DatabaseRecoveryTests : IClassFixture<DatabaseRecoveryTests.PreparedDatabase>, IDisposable
{
    private const string AdminPassword = "original-admin-password";
    private const string WorkflowName = "Quarterly ledger 7f3c91d2";
    private const string TraceLogging = "--Logging:LogLevel:Default=Trace";
    private const string ReminderId = "recovery-key-reminder";
    private const string KeyId = "recovery-key";
    private const string CreatedAction = "database.recovery-key-created";
    private const string RecoveredAction = "database.recovered";

    private const string MailSecret = "mail-relay-login";
    private const string MailSecretValue = "mail-value-51c07e";
    private const string UploadSecret = "upload-server-login";
    private const string UploadSecretValue = "upload-value-93ab4d";

    private static readonly string[] ConsolePages =
    [
        "/console", "/console/workflows", "/console/workflows/edit", "/console/watches", "/console/watches/edit",
        "/console/secrets", "/console/history", "/console/health", "/console/audit", "/console/diagnostics",
        "/console/settings"
    ];

    private readonly PreparedDatabase _prepared;
    private readonly TestDirectory _directory = new();

    public DatabaseRecoveryTests(PreparedDatabase prepared) => _prepared = prepared;

    public enum Refusal
    {
        ReplacedKey,
        ReplacedKeyWhileTheKeyFileStillOpens,
        OneCharacterChanged,
        KeyOfAnotherDatabase,
        NoInput,
        EmptyKey,
        KeyTooShort,
        KeyTooLong,
        KeyWithInvalidCharacter,
        KeyFileWithoutRecovery,
        KeyFileMissing,
        DatabaseMissing
    }

    private string DatabasePath => _directory.DatabasePath;

    private string KeyPath => KeyPathOf(_directory);

    [Fact]
    public void CreatedKeyHasTheDocumentedFormAndIsShownOnce()
    {
        // Eight groups of four characters, without the letters that are easily confused with digits.
        Assert.All(
            [_prepared.ReplacedRecoveryKey, _prepared.RecoveryKey],
            key => Assert.Matches("^[0-9A-HJKMNP-TV-Z]{4}(-[0-9A-HJKMNP-TV-Z]{4}){7}$", key));
        Assert.NotEqual(_prepared.ReplacedRecoveryKey, _prepared.RecoveryKey);
        Assert.True(_prepared.CreationWasNotStored, "The response with the key may be stored: it needs Cache-Control: no-store.");

        Assert.Contains("<h1>Settings</h1>", _prepared.SettingsPageAfterCreation, StringComparison.Ordinal);
        Assert.False(HasElement(_prepared.SettingsPageAfterCreation, KeyId), "The settings page shows the key again.");
        AssertContainsNoKey(_prepared.SettingsPageAfterCreation);
    }

    [Fact]
    public void CreatingAKeyOnlyAddsTheRecoveryPropertyToTheKeyFile()
    {
        Assert.False(ParseKeyFile(_prepared.OriginalKeyFile).ContainsKey("recovery"));

        foreach (byte[] keyFile in new[] { _prepared.FirstKeyFile, _prepared.KeyFile })
        {
            JsonObject content = ParseKeyFile(keyFile);
            Assert.True(content.Remove("recovery", out JsonNode? recovery), "The key file has no 'recovery' property.");
            Assert.NotNull(recovery);
            Assert.True(JsonNode.DeepEquals(ParseKeyFile(_prepared.OriginalKeyFile), content), "Another property was changed.");
        }

        AssertAccessIsRestricted(KeyPathOf(_prepared.Directory));
    }

    [Fact]
    public void RecoveryKeyIsNotStoredInReadableForm()
    {
        string folder = Path.GetDirectoryName(_prepared.Directory.DatabasePath)!;
        string[] files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories);
        Assert.Contains(_prepared.Directory.DatabasePath, files);
        Assert.Contains(KeyPathOf(_prepared.Directory), files);
        Assert.All(files, file =>
        {
            byte[] bytes = File.ReadAllBytes(file);
            AssertContainsNoKey(Encoding.Latin1.GetString(bytes));
            AssertContainsNoKey(Encoding.Unicode.GetString(bytes));
            AssertContainsNoKey(Encoding.Unicode.GetString(bytes.AsSpan(Math.Min(1, bytes.Length))));
        });

        // The database is encrypted, so also look at what is stored inside it.
        string rows = string.Join('\n', ReadRows(_prepared.Directory, _prepared.DatabaseKey));
        Assert.Contains(WorkflowName, rows, StringComparison.Ordinal);
        AssertContainsNoKey(rows);
    }

    [Fact]
    public void CreatingAKeyIsAudited()
    {
        Assert.False(HasAuditEntry(_prepared.AuditPageBeforeCreation, "admin", CreatedAction));
        Assert.True(
            HasAuditEntry(_prepared.AuditPageAfterCreation, "admin", CreatedAction), "The audit page does not show the new key.");
        AssertContainsNoKey(_prepared.AuditPageAfterCreation);
    }

    [Fact]
    public void CreatingAKeyDoesNotWriteItToTheOutput()
    {
        Assert.Matches("(trce|dbug):", _prepared.CreationOutput);
        AssertContainsNoKey(_prepared.CreationOutput);

        // Shows that the check finds a key in each of the forms it could be written in.
        string key = _prepared.RecoveryKey;
        string databaseKey = Convert.ToHexString(_prepared.DatabaseKey);
        Assert.All(
            [
                key, key.ToLowerInvariant(), key.Replace("-", "", StringComparison.Ordinal),
                key.Replace('-', ' '), databaseKey, databaseKey.ToLowerInvariant()
            ],
            text => Assert.True(ContainsAnyKey($"info: Key '{text}'.")));
    }

    [Fact]
    public async Task ReminderIsShownToAnAdministratorUntilAKeyExists()
    {
        using HostProcess agent = StartAgent(_directory, AdminPassword);
        using HttpClient client = await agent.ConnectAsync();
        Assert.False(HasElement(await client.GetStringAsync("/console/login"), ReminderId), "The reminder is shown before sign-in.");

        await SignInAsync(client);
        foreach (string page in ConsolePages)
        {
            Assert.True(HasElement(await client.GetStringAsync(page), ReminderId), $"{page} does not show the reminder.");
        }

        await CreateRecoveryKeyAsync(client);
        foreach (string page in ConsolePages)
        {
            Assert.False(HasElement(await client.GetStringAsync(page), ReminderId), $"{page} still shows the reminder.");
        }
    }

    [Fact]
    public async Task KeyIsOnlyCreatedForASignedInAdministratorWithTheirPassword()
    {
        using HostProcess agent = StartAgent(_directory, AdminPassword);
        using HttpClient client = await agent.ConnectAsync();
        byte[] keyFile = File.ReadAllBytes(KeyPath);

        using (HttpResponseMessage anonymous = await PostRecoveryKeyAsync(client, AdminPassword, tokenPage: "/console/login"))
        {
            await AssertNoKeyWasCreatedAsync(anonymous);
        }

        await SignInAsync(client);
        foreach (string password in new[] { "not-the-password", "", " ", AdminPassword + "x", AdminPassword.ToUpperInvariant() })
        {
            using HttpResponseMessage refused = await PostRecoveryKeyAsync(client, password);
            Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
            await AssertNoKeyWasCreatedAsync(refused);
        }

        using (HttpResponseMessage forged = await PostRecoveryKeyAsync(client, AdminPassword, tokenPage: null))
        {
            await AssertNoKeyWasCreatedAsync(forged);
        }

        Assert.True(HasElement(await client.GetStringAsync("/console"), ReminderId), "The reminder is gone without a key.");

        // The same request with the right password does create one.
        await CreateRecoveryKeyAsync(client);
        Assert.NotEqual(keyFile, File.ReadAllBytes(KeyPath));

        async Task AssertNoKeyWasCreatedAsync(HttpResponseMessage response)
        {
            Assert.False(HasElement(await response.Content.ReadAsStringAsync(), KeyId), "The response shows a key.");
            Assert.Equal(keyFile, File.ReadAllBytes(KeyPath));
        }
    }

    [Fact]
    public async Task AgentStillStartsNormallyAfterKeysWereCreated()
    {
        CopyPreparedDatabase();

        await AssertAgentHasItsDataAsync();

        Assert.Equal(_prepared.KeyFile, File.ReadAllBytes(KeyPath));
    }

    [Fact]
    public async Task RecoveryMakesTheDatabaseUsableAgainWithAllItsData()
    {
        CopyPreparedDatabase();
        MakeKeyFileForeign(KeyPath);
        using (HostProcess refused = StartAgent(_directory, password: null))
        {
            await refused.WaitForExitAsync();
            Assert.Equal(1, refused.ExitCode);
        }

        string output = await RecoverSuccessfullyAsync(_prepared.RecoveryKey);

        Assert.DoesNotContain(MailSecret, output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(UploadSecret, output, StringComparison.OrdinalIgnoreCase);
        AssertAccessIsRestricted(KeyPath);

        List<string> rowsBefore = ReadRows(_prepared.Directory, _prepared.DatabaseKey);
        Assert.NotEmpty(rowsBefore);
        Assert.Empty(rowsBefore.Except(ReadRows(_directory, _prepared.DatabaseKey)));

        string audit = await AssertAgentHasItsDataAsync();
        Assert.False(HasAuditEntry(_prepared.AuditPageAfterCreation, "local-recovery", RecoveredAction));
        Assert.True(HasAuditEntry(audit, "local-recovery", RecoveredAction), "The audit page does not show the recovery.");
        Assert.True(HasAuditEntry(audit, "admin", CreatedAction), "The earlier audit entries are gone.");
        AssertContainsNoKey(audit);

        // The recovery key is not used up.
        MakeKeyFileForeign(KeyPath);
        await RecoverSuccessfullyAsync(_prepared.RecoveryKey);
    }

    [Fact]
    public async Task RecoveryKeyMayBeTypedInLowerCaseWithSpacesOrWithoutDashes()
    {
        string key = _prepared.RecoveryKey;
        string[] inputs =
        [
            key.ToLowerInvariant(),
            key.Replace("-", "", StringComparison.Ordinal),
            key.Replace('-', ' '),
            "  " + key.Replace("-", " - ", StringComparison.Ordinal).ToLowerInvariant() + "  "
        ];

        CopyPreparedDatabase();
        foreach (string input in inputs)
        {
            MakeKeyFileForeign(KeyPath);
            await RecoverSuccessfullyAsync(input, trace: false);
        }
    }

    [Fact]
    public async Task OnlySecretsThatWindowsCannotDecryptAreListedForReentry()
    {
        CopyPreparedDatabase();
        DamageSecret(MailSecret);
        MakeKeyFileForeign(KeyPath);

        string output = await RecoverSuccessfullyAsync(_prepared.RecoveryKey, trace: false);
        Assert.Contains(MailSecret, output, StringComparison.Ordinal);
        Assert.DoesNotContain(UploadSecret, output, StringComparison.OrdinalIgnoreCase);

        using (HostProcess agent = StartAgent(_directory, password: null))
        {
            using HttpClient client = await agent.ConnectAsync();
            await SignInAsync(client);
            await SaveSecretAsync(client, MailSecret, MailSecretValue);
            await agent.StopAsync();
        }

        // Once it has been entered again, it is no longer listed.
        MakeKeyFileForeign(KeyPath);
        output = await RecoverSuccessfullyAsync(_prepared.RecoveryKey, trace: false);
        Assert.DoesNotContain(MailSecret, output, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(Refusal.ReplacedKey)]
    [InlineData(Refusal.ReplacedKeyWhileTheKeyFileStillOpens)]
    [InlineData(Refusal.OneCharacterChanged)]
    [InlineData(Refusal.KeyOfAnotherDatabase)]
    [InlineData(Refusal.NoInput)]
    [InlineData(Refusal.EmptyKey)]
    [InlineData(Refusal.KeyTooShort)]
    [InlineData(Refusal.KeyTooLong)]
    [InlineData(Refusal.KeyWithInvalidCharacter)]
    [InlineData(Refusal.KeyFileWithoutRecovery)]
    [InlineData(Refusal.KeyFileMissing)]
    [InlineData(Refusal.DatabaseMissing)]
    public async Task RecoveryIsRefusedAndChangesNothing(Refusal refusal)
    {
        CopyPreparedDatabase();
        if (refusal != Refusal.ReplacedKeyWhileTheKeyFileStillOpens)
        {
            MakeKeyFileForeign(KeyPath);
        }

        string key = _prepared.RecoveryKey;
        string? input = key;
        switch (refusal)
        {
            case Refusal.ReplacedKey:
            case Refusal.ReplacedKeyWhileTheKeyFileStillOpens:
                input = _prepared.ReplacedRecoveryKey;
                break;
            case Refusal.OneCharacterChanged:
                input = (key[0] == '7' ? '8' : '7') + key[1..];
                break;
            case Refusal.KeyOfAnotherDatabase:
                using (TestDirectory other = new())
                {
                    using HostProcess agent = StartAgent(other, AdminPassword);
                    using HttpClient client = await agent.ConnectAsync();
                    await SignInAsync(client);
                    input = await CreateRecoveryKeyAsync(client);
                    await agent.StopAsync();
                    File.WriteAllBytes(KeyPath, File.ReadAllBytes(KeyPathOf(other)));
                    MakeKeyFileForeign(KeyPath);
                }

                break;
            case Refusal.NoInput:
                input = null;
                break;
            case Refusal.EmptyKey:
                input = "";
                break;
            case Refusal.KeyTooShort:
                input = key[..^1];
                break;
            case Refusal.KeyTooLong:
                input = key + "7";
                break;
            case Refusal.KeyWithInvalidCharacter:
                input = key[..^1] + "*";
                break;
            case Refusal.KeyFileWithoutRecovery:
                File.WriteAllBytes(KeyPath, _prepared.OriginalKeyFile);
                MakeKeyFileForeign(KeyPath);
                break;
            case Refusal.KeyFileMissing:
                File.Delete(KeyPath);
                break;
            case Refusal.DatabaseMissing:
                File.Delete(DatabasePath);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(refusal));
        }

        await AssertRecoveryIsRefusedAsync(_directory, input);
    }

    [Fact]
    public async Task RecoveryIsRefusedWhenTheRecoveryContentWasChanged()
    {
        List<(string Change, JsonNode? Recovery)> changes =
        [
            ("removed content", new JsonObject()), ("null", null), ("text", JsonValue.Create("text")), ("list", new JsonArray())
        ];
        JsonNode original = ParseKeyFile(_prepared.KeyFile)["recovery"]!;
        int valueCount = Values(original).Count();
        Assert.True(valueCount > 0, "The 'recovery' property has no content.");
        for (int index = 0; index < valueCount; index++)
        {
            // Each value in turn, so that no part of the content can be changed unnoticed.
            JsonObject holder = new() { ["recovery"] = original.DeepClone() };
            JsonValue value = Values(holder["recovery"]!).ElementAt(index);
            string path = value.GetPath();
            value.ReplaceWith(Changed(value));
            Assert.False(JsonNode.DeepEquals(original, holder["recovery"]), $"{path} was not changed.");
            changes.Add((path, holder["recovery"]!.DeepClone()));
        }

        await Parallel.ForEachAsync(
            changes,
            new ParallelOptions { MaxDegreeOfParallelism = 4 },
            async (change, _) =>
            {
                using TestDirectory directory = new();
                _prepared.CopyTo(directory);
                JsonObject keyFile = ParseKeyFile(_prepared.KeyFile);
                keyFile["recovery"] = change.Recovery;
                File.WriteAllText(KeyPathOf(directory), keyFile.ToJsonString());
                MakeKeyFileForeign(KeyPathOf(directory));

                await AssertRecoveryIsRefusedAsync(directory, _prepared.RecoveryKey, "Changed: " + change.Change);
            });
    }

    [Fact]
    public async Task RecoveryIsRefusedWhileTheAgentRuns()
    {
        CopyPreparedDatabase();
        using HostProcess agent = StartAgent(_directory, password: null);
        using HttpClient client = await agent.ConnectAsync();
        await SignInAsync(client);

        await AssertRecoveryIsRefusedAsync(_directory, _prepared.RecoveryKey);

        await AssertDataIsShownAsync(client);
        await SaveSecretAsync(client, "saved-after-refusal", "any-value");
    }

    public void Dispose() => _directory.Dispose();

    private static string KeyPathOf(TestDirectory directory) => directory.DatabasePath + ".key";

    private static HostProcess StartAgent(TestDirectory directory, string? password, params string[] arguments)
        => HostProcess.Start(HostProcess.AgentProgram, directory.DatabasePath, input: null,
            password is null ? arguments : ["--LocalConsole:BootstrapAdminPassword=" + password, .. arguments]);

    private static async Task SignInAsync(HttpClient client)
        => Assert.True(await ConsoleSession.TrySignInAsync(client, "admin", AdminPassword), "The sign-in was rejected.");

    private void CopyPreparedDatabase() => _prepared.CopyTo(_directory);

    /// <summary>Starts the Agent normally, checks that its data is there, and returns the audit page.</summary>
    private async Task<string> AssertAgentHasItsDataAsync()
    {
        using HostProcess agent = StartAgent(_directory, password: null);
        using HttpClient client = await agent.ConnectAsync();
        await SignInAsync(client);
        await AssertDataIsShownAsync(client);
        string audit = await client.GetStringAsync("/console/audit");
        await agent.StopAsync();
        return audit;
    }

    private static async Task AssertDataIsShownAsync(HttpClient client)
    {
        string workflows = await client.GetStringAsync("/console/workflows");
        Assert.Contains(WorkflowName, workflows, StringComparison.Ordinal);
        Assert.False(HasElement(workflows, ReminderId), "The reminder is shown although a recovery key exists.");
        string secrets = await client.GetStringAsync("/console/secrets");
        Assert.Contains(MailSecret, secrets, StringComparison.Ordinal);
        Assert.Contains(UploadSecret, secrets, StringComparison.Ordinal);
    }

    /// <summary>Runs the recovery command, and checks that its output shows no key and no secret value.</summary>
    private async Task<(int ExitCode, string Output, string Error)> RecoverAsync(TestDirectory directory, string? input, bool trace)
    {
        string[] arguments = trace ? ["--recover-database", TraceLogging] : ["--recover-database"];
        using HostProcess process = HostProcess.Start(HostProcess.AgentProgram, directory.DatabasePath, input, arguments);
        await process.WaitForExitAsync();

        string all = process.Output + process.Error;
        AssertContainsNoKey(all);
        if (Normalize(input ?? "").Length > 0)
        {
            Assert.False(Normalize(all).Contains(Normalize(input!), StringComparison.OrdinalIgnoreCase), "The entered key is in the output.");
        }

        Assert.DoesNotContain(MailSecretValue, all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(UploadSecretValue, all, StringComparison.OrdinalIgnoreCase);
        return (process.ExitCode, process.Output, process.Error);
    }

    private async Task<string> RecoverSuccessfullyAsync(string input, bool trace = true)
    {
        Assert.Null(TryUnprotectDatabaseKey(File.ReadAllBytes(KeyPath)));

        (int exitCode, string output, string error) = await RecoverAsync(_directory, input, trace);

        Assert.True(exitCode == 0, $"Exit code {exitCode}.{Environment.NewLine}{error}");
        Assert.Equal(_prepared.DatabaseKey, TryUnprotectDatabaseKey(File.ReadAllBytes(KeyPath)));
        return output;
    }

    private async Task AssertRecoveryIsRefusedAsync(TestDirectory directory, string? input, string description = "")
    {
        string[] paths = [directory.DatabasePath, directory.DatabasePath + "-wal", KeyPathOf(directory)];
        byte[]?[] before = [.. paths.Select(ReadIfExists)];

        (int exitCode, _, string error) = await RecoverAsync(directory, input, trace: true);

        Assert.True(exitCode == 1, $"{description} Exit code {exitCode}.{Environment.NewLine}{error}");
        Assert.False(string.IsNullOrWhiteSpace(error), $"{description} The refusal was not explained.");
        Assert.DoesNotContain("Unhandled exception", error, StringComparison.OrdinalIgnoreCase);
        for (int index = 0; index < paths.Length; index++)
        {
            byte[]? after = ReadIfExists(paths[index]);
            bool unchanged = before[index] is { } expected
                ? after is not null && expected.AsSpan().SequenceEqual(after)
                : after is null;
            Assert.True(unchanged, $"{description} {Path.GetFileName(paths[index])} was changed, created or deleted.");
        }
    }

    /// <summary>Reads a file that a running Agent may have open.</summary>
    private static byte[]? ReadIfExists(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using MemoryStream content = new();
        file.CopyTo(content);
        return content.ToArray();
    }

    private void AssertContainsNoKey(string text)
        => Assert.False(ContainsAnyKey(text), "The text contains a recovery key or the database key.");

    private bool ContainsAnyKey(string text)
    {
        string normalized = Normalize(text);
        return new[] { _prepared.ReplacedRecoveryKey, _prepared.RecoveryKey, Convert.ToHexString(_prepared.DatabaseKey) }
            .Any(key => normalized.Contains(Normalize(key), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Removes what may separate the groups of a key.</summary>
    private static string Normalize(string text) => Regex.Replace(text, @"[\s-]", "");

    private static bool HasElement(string html, string id) => Regex.IsMatch(html, $"<[a-z][^>]*\\sid=[\"']{id}[\"']");

    private static bool HasAuditEntry(string html, string actor, string action)
        => Regex.Matches(html, "<tr>.*?</tr>", RegexOptions.Singleline).Any(row =>
            row.Value.Contains($"<td>{actor}</td>", StringComparison.Ordinal)
            && row.Value.Contains($"<td>{action}</td>", StringComparison.Ordinal));

    private static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client, string path, Dictionary<string, string> fields, string? tokenPage)
    {
        if (tokenPage is not null)
        {
            fields["__RequestVerificationToken"] = ReadToken(await client.GetStringAsync(tokenPage));
        }

        using FormUrlEncodedContent form = new(fields);
        return await client.PostAsync(path, form);
    }

    private static string ReadToken(string html)
    {
        Match token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(token.Success, "The console page did not include an anti-forgery token.");
        return token.Groups[1].Value;
    }

    private static Task<HttpResponseMessage> PostRecoveryKeyAsync(
        HttpClient client, string password, string? tokenPage = "/console/settings")
        => PostFormAsync(client, "/console/settings?handler=RecoveryKey", new() { ["RecoveryPassword"] = password }, tokenPage);

    private static async Task<string> CreateRecoveryKeyAsync(HttpClient client)
    {
        using HttpResponseMessage response = await PostRecoveryKeyAsync(client, AdminPassword);
        return await ReadRecoveryKeyAsync(response);
    }

    private static async Task<string> ReadRecoveryKeyAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Match key = Regex.Match(await response.Content.ReadAsStringAsync(), "<code id=\"recovery-key\">([^<]+)</code>");
        Assert.True(key.Success, "The response does not show a recovery key.");
        return key.Groups[1].Value;
    }

    private static async Task SaveSecretAsync(HttpClient client, string name, string value)
    {
        using HttpResponseMessage response = await PostFormAsync(
            client, "/console/secrets", new() { ["Name"] = name, ["Value"] = value }, "/console/secrets");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains(name, await client.GetStringAsync("/console/secrets"), StringComparison.Ordinal);
    }

    /// <summary>Activates a workflow through the console's editor.</summary>
    private static async Task CreateWorkflowAsync(HttpClient client)
    {
        string html = await client.GetStringAsync("/console/workflows/edit");
        Match bootstrap = Regex.Match(
            html, "<script type=\"application/json\" id=\"workflow-bootstrap\">(.*?)</script>", RegexOptions.Singleline);
        Assert.True(bootstrap.Success, "The workflow editor page was not as expected.");

        JsonNode workflow = JsonNode.Parse(bootstrap.Groups[1].Value)!["document"]!;
        workflow["name"] = WorkflowName;
        workflow["triggerMode"] = "keep";
        workflow["steps"] = new JsonArray(new JsonObject
        {
            ["name"] = "Log arrival",
            ["kind"] = "WriteStructuredLog",
            ["parameters"] = new JsonObject { ["message"] = "file arrived" }
        });

        Dictionary<string, string> fields = new()
        {
            ["EditorJson"] = workflow.ToJsonString(),
            ["__RequestVerificationToken"] = ReadToken(html)
        };
        JsonNode validated = await PostWorkflowAsync(client, "Validate", fields);
        fields["ReviewToken"] = validated["reviewToken"]!.GetValue<string>();
        fields["ConfirmActivation"] = "true";
        await PostWorkflowAsync(client, "Activate", fields);
    }

    private static async Task<JsonNode> PostWorkflowAsync(HttpClient client, string handler, Dictionary<string, string> fields)
    {
        using HttpResponseMessage response = await PostFormAsync(
            client, "/console/workflows/edit?handler=" + handler, fields, tokenPage: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonNode result = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.True(result["ok"]!.GetValue<bool>(), result.ToJsonString());
        return result;
    }

    private static JsonObject ParseKeyFile(byte[] content) => JsonNode.Parse(content)!.AsObject();

    /// <summary>
    /// Damages the part of the key file that Windows protects, as if the file came from another computer. Writes into
    /// the existing file, so its access list stays the same.
    /// </summary>
    private static void MakeKeyFileForeign(string path)
    {
        JsonObject content = ParseKeyFile(File.ReadAllBytes(path));
        byte[] protectedKey = Convert.FromBase64String(content["protectedKey"]!.GetValue<string>());
        for (int index = 1; index <= 4; index++)
        {
            protectedKey[^index] ^= 0xFF;
        }

        content["protectedKey"] = Convert.ToBase64String(protectedKey);
        File.WriteAllText(path, content.ToJsonString());
        Assert.Null(TryUnprotectDatabaseKey(File.ReadAllBytes(path)));
    }

    /// <summary>The database key, or null when Windows on this computer cannot open it.</summary>
    private static byte[]? TryUnprotectDatabaseKey(byte[] keyFile)
    {
        byte[] protectedKey = Convert.FromBase64String(ParseKeyFile(keyFile)["protectedKey"]!.GetValue<string>());
        try
        {
            return ProtectedData.Unprotect(
                protectedKey, Encoding.UTF8.GetBytes("Labrydor.AgentDatabaseKey.v1"), DataProtectionScope.LocalMachine);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private static IEnumerable<JsonValue> Values(JsonNode? node) => node switch
    {
        JsonObject content => content.SelectMany(property => Values(property.Value)),
        JsonArray items => items.SelectMany(Values),
        JsonValue value => [value],
        _ => []
    };

    private static JsonNode Changed(JsonValue value)
    {
        if (value.TryGetValue(out string? text))
        {
            byte[] bytes = new byte[text.Length];
            if (Convert.TryFromBase64String(text, bytes, out int length) && length > 0)
            {
                bytes[length / 2] ^= 0x01;
                return JsonValue.Create(Convert.ToBase64String(bytes, 0, length));
            }

            return JsonValue.Create(text + "x");
        }

        return value.TryGetValue(out bool flag) ? JsonValue.Create(!flag) : JsonValue.Create(value.GetValue<long>() + 1);
    }

    private void DamageSecret(string name)
    {
        using SqliteConnection connection = OpenDatabase(DatabasePath, _prepared.DatabaseKey);
        using SqliteCommand read = connection.CreateCommand();
        read.CommandText = "SELECT protected_value FROM local_secrets WHERE name = $name";
        read.Parameters.AddWithValue("$name", name);
        byte[] value = Assert.IsType<byte[]>(read.ExecuteScalar());
        value[^1] ^= 0xFF;

        using SqliteCommand write = connection.CreateCommand();
        write.CommandText = "UPDATE local_secrets SET protected_value = $value WHERE name = $name";
        write.Parameters.AddWithValue("$value", value);
        write.Parameters.AddWithValue("$name", name);
        Assert.Equal(1, write.ExecuteNonQuery());
    }

    private static SqliteConnection OpenDatabase(string path, byte[] key)
    {
        SqliteConnection connection = new(new SqliteConnectionStringBuilder
        {
            DataSource = "file:" + Uri.EscapeDataString(Path.GetFullPath(path)) + "?cipher=sqlcipher&legacy=4",
            Password = $"x'{Convert.ToHexString(key)}'",
            Pooling = false
        }.ToString());
        connection.Open();
        return connection;
    }

    /// <summary>Every stored row as text. Reads a copy, because closing a database can change its files.</summary>
    private static List<string> ReadRows(TestDirectory directory, byte[] key)
    {
        using TestDirectory copy = new();
        CopyDatabaseFiles(directory, copy);
        using SqliteConnection connection = OpenDatabase(copy.DatabasePath, key);

        List<string> tables = [];
        using (SqliteCommand command = connection.CreateCommand())
        {
            command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'";
            using SqliteDataReader reader = command.ExecuteReader();
            while (reader.Read())
            {
                tables.Add(reader.GetString(0));
            }
        }

        List<string> rows = [];
        foreach (string table in tables)
        {
            using SqliteCommand command = connection.CreateCommand();
#pragma warning disable CA2100 // The table names come from the test's own database.
            command.CommandText = $"SELECT * FROM \"{table}\"";
#pragma warning restore CA2100
            using SqliteDataReader reader = command.ExecuteReader();
            while (reader.Read())
            {
                object[] values = new object[reader.FieldCount];
                reader.GetValues(values);
                rows.Add(table + "|" + string.Join('|', values.Select(
                    value => value is byte[] bytes ? Convert.ToHexString(bytes) + "|" + Encoding.Latin1.GetString(bytes) : value.ToString())));
            }
        }

        return rows;
    }

    private static void CopyDatabaseFiles(TestDirectory source, TestDirectory target)
    {
        File.Copy(source.DatabasePath, target.DatabasePath);
        if (File.Exists(source.DatabasePath + "-wal"))
        {
            File.Copy(source.DatabasePath + "-wal", target.DatabasePath + "-wal");
        }
    }

    private static void AssertAccessIsRestricted(string path)
    {
        FileSecurity security = new FileInfo(path).GetAccessControl();
        Assert.True(security.AreAccessRulesProtected, "The key file inherits access from its folder.");

        using WindowsIdentity current = WindowsIdentity.GetCurrent();
        HashSet<string> expected =
        [
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null).Value,
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null).Value,
            current.User!.Value
        ];
        HashSet<string> actual = [];
        foreach (FileSystemAccessRule rule in security.GetAccessRules(
            includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)))
        {
            Assert.Equal(AccessControlType.Allow, rule.AccessControlType);
            actual.Add(rule.IdentityReference.Value);
        }

        Assert.True(expected.SetEquals(actual), "Accounts with access: " + string.Join(", ", actual));
    }

    /// <summary>
    /// The files of a stopped Agent for which two recovery keys were created, the second replacing the first. The tests
    /// only read these files and work on copies.
    /// </summary>
    public sealed class PreparedDatabase : IAsyncLifetime, IDisposable
    {
        internal TestDirectory Directory { get; } = new();

        internal string ReplacedRecoveryKey { get; private set; } = "";

        internal string RecoveryKey { get; private set; } = "";

        internal byte[] DatabaseKey { get; private set; } = [];

        internal byte[] OriginalKeyFile { get; private set; } = [];

        internal byte[] FirstKeyFile { get; private set; } = [];

        internal byte[] KeyFile { get; private set; } = [];

        internal bool CreationWasNotStored { get; private set; }

        internal string SettingsPageAfterCreation { get; private set; } = "";

        internal string AuditPageBeforeCreation { get; private set; } = "";

        internal string AuditPageAfterCreation { get; private set; } = "";

        internal string CreationOutput { get; private set; } = "";

        public async Task InitializeAsync()
        {
            string keyPath = KeyPathOf(Directory);
            using HostProcess agent = StartAgent(Directory, AdminPassword, TraceLogging);
            using HttpClient client = await agent.ConnectAsync();
            await SignInAsync(client);
            await CreateWorkflowAsync(client);
            await SaveSecretAsync(client, MailSecret, MailSecretValue);
            OriginalKeyFile = File.ReadAllBytes(keyPath);
            DatabaseKey = TryUnprotectDatabaseKey(OriginalKeyFile)
                ?? throw new InvalidOperationException("The new key file cannot be opened on this computer.");
            AuditPageBeforeCreation = await client.GetStringAsync("/console/audit");

            using (HttpResponseMessage response = await PostRecoveryKeyAsync(client, AdminPassword))
            {
                ReplacedRecoveryKey = await ReadRecoveryKeyAsync(response);
                CreationWasNotStored = response.Headers.CacheControl?.NoStore == true;
            }

            SettingsPageAfterCreation = await client.GetStringAsync("/console/settings");
            FirstKeyFile = File.ReadAllBytes(keyPath);

            RecoveryKey = await CreateRecoveryKeyAsync(client);
            KeyFile = File.ReadAllBytes(keyPath);

            // The running Agent can still write and read its database.
            await SaveSecretAsync(client, UploadSecret, UploadSecretValue);
            await AssertDataIsShownAsync(client);
            AuditPageAfterCreation = await client.GetStringAsync("/console/audit");

            await agent.StopAsync();
            CreationOutput = agent.Output + agent.Error;
        }

        public Task DisposeAsync() => Task.CompletedTask;

        public void Dispose() => Directory.Dispose();

        /// <summary>Copies the database and its key file, including the access list of the key file.</summary>
        internal void CopyTo(TestDirectory target)
        {
            CopyDatabaseFiles(Directory, target);
            Assert.NotEmpty(File.ReadAllBytes(target.DatabasePath + "-wal"));

            string keyPath = KeyPathOf(target);
            File.WriteAllBytes(keyPath, KeyFile);
            FileSecurity security = new();
            security.SetSecurityDescriptorBinaryForm(
                new FileInfo(KeyPathOf(Directory)).GetAccessControl().GetSecurityDescriptorBinaryForm(),
                AccessControlSections.Access);
            new FileInfo(keyPath).SetAccessControl(security);
        }
    }
}
