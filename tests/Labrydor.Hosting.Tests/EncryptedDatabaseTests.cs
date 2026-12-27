using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.Win32.SafeHandles;

namespace Labrydor.Hosting.Tests;

/// <summary>
/// The Agent's database is always encrypted, with a protected key stored beside it. When the database and the key do
/// not belong together the Agent stops and leaves every file as it was.
/// </summary>
public sealed class EncryptedDatabaseTests : IDisposable
{
    private const string AdminPassword = "original-admin-password";
    private const string NewPassword = "replacement-admin-password";
    private const string WorkflowName = "Quarterly ledger 7f3c91d2";
    private const int SqliteNotADatabase = 26;

    private static readonly string[] SearchedTexts = [WorkflowName, "CREATE TABLE", "SQLite format 3"];

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly TestDirectory _directory = new();

    public enum KeyState
    {
        Valid,
        Missing,
        Empty,
        NotJson,
        NotBase64,
        Tampered,
        FromAnotherDatabase
    }

    private string DatabasePath => _directory.DatabasePath;

    private string LogPath => DatabasePath + "-wal";

    private string KeyPath => KeyPathOf(_directory);

    [Fact]
    public async Task StoredTextIsNotReadableInTheDatabaseFiles()
    {
        // Shows that the search finds this text when a database is not encrypted.
        using (TestDirectory plain = new())
        {
            CreateUnencryptedDatabase(plain.DatabasePath);
            byte[] plainBytes = [.. ReadShared(plain.DatabasePath), .. ReadShared(plain.DatabasePath + "-wal")];
            Assert.All(SearchedTexts, text => Assert.True(ContainsText(plainBytes, text), text));
        }

        using (HostProcess agent = StartAgent())
        {
            using HttpClient client = await agent.ConnectAsync();
            await SignInAsync(client, AdminPassword);
            await CreateWorkflowAsync(client);

            AssertFilesAreUnreadable(logRequired: true);
            await agent.StopAsync();
        }

        AssertFilesAreUnreadable(logRequired: true);

        // The name really was in those files: it is still there after a restart.
        using HostProcess restarted = StartAgent();
        using HttpClient restartedClient = await restarted.ConnectAsync();
        await SignInAsync(restartedClient, AdminPassword);
        await AssertWorkflowIsListedAsync(restartedClient);
    }

    [Fact]
    public async Task DatabaseWithoutItsKeyCannotBeReadBySqlite()
    {
        await CreateEncryptedDatabaseAsync(_directory);

        using TestDirectory plain = new();
        CreateUnencryptedDatabase(plain.DatabasePath);
        Assert.Equal(1L, CountTables(plain.DatabasePath));

        using TestDirectory copy = new();
        File.Copy(DatabasePath, copy.DatabasePath);
        File.Copy(LogPath, copy.DatabasePath + "-wal");
        SqliteException exception = Assert.Throws<SqliteException>(() => CountTables(copy.DatabasePath));
        Assert.Equal(SqliteNotADatabase, exception.SqliteErrorCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FirstStartCreatesTheKeyAndTheDatabase(bool emptyDatabaseFile)
    {
        if (emptyDatabaseFile)
        {
            File.WriteAllBytes(DatabasePath, []);
        }

        await StartSignInAndKillAsync(AdminPassword);

        AssertFilesAreUnreadable(logRequired: false);
        using JsonDocument key = JsonDocument.Parse(File.ReadAllBytes(KeyPath));
        Assert.Equal(1, key.RootElement.GetProperty("version").GetInt32());
        AssertProtectedForThisMachine(Convert.FromBase64String(key.RootElement.GetProperty("protectedKey").GetString()!));
    }

    // Also the state left behind when the first start is interrupted after the key was written.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ValidKeyWithoutADatabaseIsUsedForTheNewDatabase(bool emptyDatabaseFile)
    {
        await CreateKeyWithoutDatabaseAsync(emptyDatabaseFile);
        byte[] key = File.ReadAllBytes(KeyPath);

        await StartSignInAndKillAsync(AdminPassword);
        Assert.Equal(key, File.ReadAllBytes(KeyPath));
        AssertFilesAreUnreadable(logRequired: false);

        await StartSignInAndKillAsync(AdminPassword);
        Assert.Equal(key, File.ReadAllBytes(KeyPath));
    }

    [Theory]
    [InlineData(KeyState.Missing)]
    [InlineData(KeyState.Empty)]
    [InlineData(KeyState.NotJson)]
    [InlineData(KeyState.NotBase64)]
    [InlineData(KeyState.Tampered)]
    [InlineData(KeyState.FromAnotherDatabase)]
    public async Task EncryptedDatabaseWithoutItsKeyIsRefusedAndUnchanged(KeyState keyState)
    {
        await CreateEncryptedDatabaseAsync(_directory);
        byte[] key = File.ReadAllBytes(KeyPath);
        await SetKeyStateAsync(keyState);

        await AssertRefusedWithoutChangesAsync(() => StartAgent(password: null), KeyPath);

        // With its own key back, the database opens and still knows the password.
        ReplaceFile(KeyPath, key);
        await StartSignInAndKillAsync(bootstrapPassword: null);
    }

    [Theory]
    [InlineData(KeyState.Missing)]
    [InlineData(KeyState.Valid)]
    [InlineData(KeyState.Tampered)]
    public async Task UnencryptedDatabaseIsRefusedAndUnchanged(KeyState keyState)
    {
        await CreateUnencryptedDatabaseWithKeyAsync(keyState);

        await AssertRefusedWithoutChangesAsync(() => StartAgent(password: null), DatabasePath);
    }

    [Theory]
    [InlineData(KeyState.Empty, false)]
    [InlineData(KeyState.NotJson, false)]
    [InlineData(KeyState.Tampered, false)]
    [InlineData(KeyState.Tampered, true)]
    public async Task DamagedKeyWithoutADatabaseIsRefusedAndNotReplaced(KeyState keyState, bool emptyDatabaseFile)
    {
        await CreateKeyWithoutDatabaseAsync(emptyDatabaseFile);
        await SetKeyStateAsync(keyState);

        await AssertRefusedWithoutChangesAsync(() => StartAgent(password: null), KeyPath);
    }

    [Fact]
    public async Task AgentStartsAfterItsFirstStartWasKilled()
    {
        // Some attempts end after a fixed time, others as soon as one of the files appears.
        (int DelayMilliseconds, string? FileSuffix)[] attempts =
        [
            (200, null), (400, null), (700, null), (1000, null), (1400, null),
            (0, ".key"), (0, ""), (0, "-wal")
        ];

        await Parallel.ForEachAsync(
            attempts,
            new ParallelOptions { MaxDegreeOfParallelism = 4 },
            async (attempt, _) =>
            {
                using TestDirectory directory = new();
                using (HostProcess killed = StartAgent(directory, AdminPassword))
                {
                    if (attempt.FileSuffix is null)
                    {
                        await Task.Delay(attempt.DelayMilliseconds, CancellationToken.None);
                    }
                    else
                    {
                        await WaitForFileAsync(directory.DatabasePath + attempt.FileSuffix);
                    }

                    await killed.StopAsync();
                }

                using HostProcess agent = StartAgent(directory, AdminPassword);
                using HttpClient client = await agent.ConnectAsync();
                await SignInAsync(client, AdminPassword);
            });
    }

    [Fact]
    public async Task DataAndKeySurviveAKill()
    {
        byte[] key;
        using (HostProcess agent = StartAgent())
        {
            using HttpClient client = await agent.ConnectAsync();
            await SignInAsync(client, AdminPassword);
            key = File.ReadAllBytes(KeyPath);
            await CreateWorkflowAsync(client);
            await agent.StopAsync();
        }

        using HostProcess restarted = StartAgent(password: null);
        using HttpClient restartedClient = await restarted.ConnectAsync();
        await SignInAsync(restartedClient, AdminPassword);
        await AssertWorkflowIsListedAsync(restartedClient);
        Assert.Equal(key, File.ReadAllBytes(KeyPath));
    }

    [Fact]
    public async Task ResetAdminPasswordWorksOnAnEncryptedDatabase()
    {
        await CreateEncryptedDatabaseAsync(_directory);
        byte[] key = File.ReadAllBytes(KeyPath);

        using (HostProcess reset = StartReset())
        {
            await reset.WaitForExitAsync();
            Assert.True(reset.ExitCode == 0, reset.Error);
        }

        Assert.Equal(key, File.ReadAllBytes(KeyPath));
        AssertFilesAreUnreadable(logRequired: false);

        using HostProcess agent = StartAgent(password: null);
        using HttpClient client = await agent.ConnectAsync();
        Assert.False(await ConsoleSession.TrySignInAsync(client, "admin", AdminPassword));
        await SignInAsync(client, NewPassword);
    }

    [Theory]
    [InlineData(KeyState.Missing)]
    [InlineData(KeyState.Tampered)]
    [InlineData(KeyState.FromAnotherDatabase)]
    public async Task ResetAdminPasswordWithoutTheKeyIsRefusedAndChangesNothing(KeyState keyState)
    {
        await CreateEncryptedDatabaseAsync(_directory);
        await SetKeyStateAsync(keyState);

        await AssertRefusedWithoutChangesAsync(StartReset, KeyPath);
    }

    [Fact]
    public async Task ResetAdminPasswordOnAnUnencryptedDatabaseIsRefusedAndChangesNothing()
    {
        await CreateUnencryptedDatabaseWithKeyAsync(KeyState.Missing);

        await AssertRefusedWithoutChangesAsync(StartReset, DatabasePath);
    }

    [Fact]
    public async Task KeyFileIsAccessibleOnlyToAdministratorsAndTheAgentAccount()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        await CreateEncryptedDatabaseAsync(_directory);

        FileSecurity security = new FileInfo(KeyPath).GetAccessControl();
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

    [Fact]
    public async Task KeyIsNotWrittenToTheOutputOrToOtherFiles()
    {
        const string TraceLogging = "--Logging:LogLevel:Default=Trace";
        StringBuilder output = new();

        using (HostProcess agent = StartAgent(_directory, AdminPassword, TraceLogging))
        {
            using HttpClient client = await agent.ConnectAsync();
            await SignInAsync(client, AdminPassword);
            await CreateWorkflowAsync(client);
            await agent.StopAsync();
            Assert.Matches("(trce|dbug):", agent.Output);
            output.Append(agent.Output).Append(agent.Error);
        }

        List<string> keyTexts = [.. ReadKeyTexts()];
        foreach (string file in Directory.EnumerateFiles(Path.GetDirectoryName(DatabasePath)!)
            .Where(file => !file.Equals(KeyPath, StringComparison.OrdinalIgnoreCase)))
        {
            byte[] bytes = ReadShared(file);
            Assert.All(keyTexts, text => Assert.False(ContainsText(bytes, text), $"The key is in {Path.GetFileName(file)}."));
        }

        // A key that cannot be used must not be shown in the error either.
        await SetKeyStateAsync(KeyState.Tampered);
        keyTexts.AddRange(ReadKeyTexts());
        using (HostProcess refused = StartAgent(_directory, AdminPassword, TraceLogging))
        {
            await refused.WaitForExitAsync();
            Assert.Equal(1, refused.ExitCode);
            output.Append(refused.Output).Append(refused.Error);
        }

        string allOutput = output.ToString();
        Assert.All(keyTexts, text => Assert.False(
            allOutput.Contains(text, StringComparison.OrdinalIgnoreCase), "The key is in the output."));
    }

    public void Dispose() => _directory.Dispose();

    private static string KeyPathOf(TestDirectory directory) => directory.DatabasePath + ".key";

    private static HostProcess StartAgent(TestDirectory directory, string? password, params string[] arguments)
        => HostProcess.Start(HostProcess.AgentProgram, directory.DatabasePath, input: null,
            password is null ? arguments : ["--LocalConsole:BootstrapAdminPassword=" + password, .. arguments]);

    private HostProcess StartAgent(string? password = AdminPassword) => StartAgent(_directory, password);

    private HostProcess StartReset()
        => HostProcess.Start(HostProcess.AgentProgram, DatabasePath, NewPassword, "--reset-admin-password");

    private static async Task SignInAsync(HttpClient client, string password)
        => Assert.True(await ConsoleSession.TrySignInAsync(client, "admin", password), "The sign-in was rejected.");

    private async Task StartSignInAndKillAsync(string? bootstrapPassword)
    {
        using HostProcess agent = StartAgent(bootstrapPassword);
        using HttpClient client = await agent.ConnectAsync();
        await SignInAsync(client, AdminPassword);
        await agent.StopAsync();
    }

    /// <summary>Leaves the files of a killed Agent, including changes that are still only in the write-ahead log.</summary>
    private static async Task CreateEncryptedDatabaseAsync(TestDirectory directory)
    {
        using (HostProcess agent = StartAgent(directory, AdminPassword))
        {
            using HttpClient client = await agent.ConnectAsync();
            await SignInAsync(client, AdminPassword);
            await agent.StopAsync();
        }

        Assert.NotEmpty(File.ReadAllBytes(directory.DatabasePath));
        Assert.NotEmpty(File.ReadAllBytes(directory.DatabasePath + "-wal"));
        Assert.True(File.Exists(KeyPathOf(directory)), "The Agent did not create a key file.");
    }

    private async Task CreateKeyWithoutDatabaseAsync(bool emptyDatabaseFile)
    {
        await CreateEncryptedDatabaseAsync(_directory);
        foreach (string suffix in new[] { "", "-wal", "-shm" })
        {
            File.Delete(DatabasePath + suffix);
        }

        if (emptyDatabaseFile)
        {
            File.WriteAllBytes(DatabasePath, []);
        }
    }

    private async Task CreateUnencryptedDatabaseWithKeyAsync(KeyState keyState)
    {
        if (keyState != KeyState.Missing)
        {
            await CreateKeyWithoutDatabaseAsync(emptyDatabaseFile: false);
            await SetKeyStateAsync(keyState);
        }

        CreateUnencryptedDatabase(DatabasePath);
    }

    /// <summary>Creates an ordinary SQLite database with the workflow name still in its write-ahead log.</summary>
    private static void CreateUnencryptedDatabase(string path)
    {
        using TestDirectory source = new();
        using SqliteConnection connection = Open(source.DatabasePath);
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "CREATE TABLE notes (name TEXT); PRAGMA journal_mode=WAL; INSERT INTO notes VALUES ('" + WorkflowName + "');";
        command.ExecuteNonQuery();

        // SQLite removes the log when the connection closes, so copy the files while it is open.
        File.WriteAllBytes(path, ReadShared(source.DatabasePath));
        File.WriteAllBytes(path + "-wal", ReadShared(source.DatabasePath + "-wal"));
        Assert.NotEmpty(File.ReadAllBytes(path + "-wal"));
    }

    private static long CountTables(string path)
    {
        using SqliteConnection connection = Open(path);
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table'";
        return (long)command.ExecuteScalar()!;
    }

    private static SqliteConnection Open(string path)
    {
        SqliteConnection connection = new(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    /// <summary>Changes a valid key file into the given state.</summary>
    private async Task SetKeyStateAsync(KeyState keyState)
    {
        switch (keyState)
        {
            case KeyState.Valid:
                break;
            case KeyState.Missing:
                File.Delete(KeyPath);
                break;
            case KeyState.Empty:
                ReplaceFile(KeyPath, []);
                break;
            case KeyState.NotJson:
                ReplaceFile(KeyPath, "this is not a key file"u8.ToArray());
                break;
            case KeyState.NotBase64:
                ReplaceFile(KeyPath, """{"version":1,"protectedKey":"*** not base64 ***"}"""u8.ToArray());
                break;
            case KeyState.Tampered:
                byte[] protectedKey = Convert.FromBase64String(ReadProtectedKey());
                protectedKey[^1] ^= 0xFF;
                JsonObject tampered = new() { ["version"] = 1, ["protectedKey"] = Convert.ToBase64String(protectedKey) };
                ReplaceFile(KeyPath, Encoding.UTF8.GetBytes(tampered.ToJsonString()));
                break;
            case KeyState.FromAnotherDatabase:
                using (TestDirectory other = new())
                {
                    await CreateEncryptedDatabaseAsync(other);
                    ReplaceFile(KeyPath, File.ReadAllBytes(KeyPathOf(other)));
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(keyState));
        }
    }

    private static void ReplaceFile(string path, byte[] content)
    {
        File.Delete(path);
        File.WriteAllBytes(path, content);
    }

    private string ReadProtectedKey()
    {
        using JsonDocument key = JsonDocument.Parse(File.ReadAllBytes(KeyPath));
        return key.RootElement.GetProperty("protectedKey").GetString()!;
    }

    /// <summary>The stored key value as base64, as written in the JSON file (which may escape characters), and as hex.</summary>
    private string[] ReadKeyTexts()
    {
        using JsonDocument key = JsonDocument.Parse(File.ReadAllBytes(KeyPath));
        JsonElement value = key.RootElement.GetProperty("protectedKey");
        string base64 = value.GetString()!;
        string hex = Convert.ToHexString(Convert.FromBase64String(base64));
        return [base64, value.GetRawText().Trim('"'), hex, hex.ToLowerInvariant()];
    }

    /// <summary>Checks the start of the value that Windows data protection (DPAPI) produces.</summary>
    private static void AssertProtectedForThisMachine(byte[] protectedKey)
    {
        const int FlagsOffset = 40;
        const uint LocalMachineFlag = 0x4;
        Guid provider = new("df9d8cd0-1501-11d1-8c7a-00c04fc297eb");

        Assert.True(protectedKey.Length > FlagsOffset + sizeof(uint), "The stored key is too short to be protected.");
        Assert.Equal(provider, new Guid(protectedKey.AsSpan(4, 16)));
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(protectedKey.AsSpan(FlagsOffset));
        Assert.True((flags & LocalMachineFlag) != 0, "The key is protected for one user instead of for the machine.");
    }

    private async Task AssertRefusedWithoutChangesAsync(Func<HostProcess> start, string namedPath)
    {
        string[] paths =
        [
            DatabasePath, LogPath, KeyPath,
            Path.Combine(Path.GetDirectoryName(DatabasePath)!, "initial-admin-password.txt")
        ];
        byte[]?[] before = [.. paths.Select(ReadIfExists)];

        using (HostProcess process = start())
        {
            await process.WaitForExitAsync();
            Assert.True(process.ExitCode == 1, $"Exit code {process.ExitCode}.{Environment.NewLine}{process.Error}");

            // The key path starts with the database path, so naming only the key does not count as naming the database.
            Assert.Matches(new Regex(Regex.Escape(namedPath) + @"(?!\.key)", RegexOptions.IgnoreCase), process.Error);
        }

        for (int index = 0; index < paths.Length; index++)
        {
            string name = Path.GetFileName(paths[index]);
            byte[]? after = ReadIfExists(paths[index]);
            if (before[index] is not { } expected)
            {
                Assert.True(after is null, $"{name} was created.");
                continue;
            }

            Assert.True(after is not null, $"{name} was deleted.");
            Assert.True(expected.AsSpan().SequenceEqual(after), $"{name} was changed.");
        }
    }

    private static byte[]? ReadIfExists(string path) => File.Exists(path) ? File.ReadAllBytes(path) : null;

    private void AssertFilesAreUnreadable(bool logRequired)
    {
        Assert.NotEmpty(ReadShared(DatabasePath));
        if (logRequired)
        {
            Assert.NotEmpty(ReadShared(LogPath));
        }

        foreach (string path in new[] { DatabasePath, LogPath, DatabasePath + "-shm" }.Where(File.Exists))
        {
            byte[] bytes = ReadShared(path);
            Assert.All(SearchedTexts, text => Assert.False(
                ContainsText(bytes, text), $"'{text}' is readable in {Path.GetFileName(path)}."));
        }
    }

    private static bool ContainsText(byte[] bytes, string text)
        => bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) >= 0
            || bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(text)) >= 0;

    /// <summary>
    /// Reads a file that the Agent may have open. SQLite locks a few bytes of its shared-memory file, and those are
    /// skipped; any other file must be readable completely.
    /// </summary>
    private static byte[] ReadShared(string path)
    {
        const int MostLockedBytes = 16;
        bool mayBeLocked = path.EndsWith("-shm", StringComparison.Ordinal);
        int partLength = mayBeLocked ? 8 : 64 * 1024;
        int skipped = 0;

        using SafeFileHandle file = File.OpenHandle(
            path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        byte[] bytes = new byte[RandomAccess.GetLength(file)];
        int offset = 0;
        while (offset < bytes.Length)
        {
            int length = Math.Min(partLength, bytes.Length - offset);
            try
            {
                int read = RandomAccess.Read(file, bytes.AsSpan(offset, length), offset);
                if (read == 0)
                {
                    break;
                }

                offset += read;
            }
            catch (IOException) when (mayBeLocked)
            {
                skipped += length;
                offset += length;
            }
        }

        Assert.True(skipped <= MostLockedBytes, $"{skipped} bytes of {Path.GetFileName(path)} could not be read.");
        return bytes;
    }

    private static async Task WaitForFileAsync(string path)
    {
        Stopwatch elapsed = Stopwatch.StartNew();
        while (!File.Exists(path))
        {
            Assert.True(elapsed.Elapsed < Timeout, $"{Path.GetFileName(path)} was not created.");
            await Task.Delay(1);
        }
    }

    /// <summary>Activates a workflow through the console's editor.</summary>
    private static async Task CreateWorkflowAsync(HttpClient client)
    {
        string html = await client.GetStringAsync("/console/workflows/edit");
        Match token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Match bootstrap = Regex.Match(
            html, "<script type=\"application/json\" id=\"workflow-bootstrap\">(.*?)</script>", RegexOptions.Singleline);
        Assert.True(token.Success && bootstrap.Success, "The workflow editor page was not as expected.");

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
            ["__RequestVerificationToken"] = token.Groups[1].Value
        };
        JsonNode validated = await PostWorkflowAsync(client, "Validate", fields);
        fields["ReviewToken"] = validated["reviewToken"]!.GetValue<string>();
        fields["ConfirmActivation"] = "true";
        await PostWorkflowAsync(client, "Activate", fields);

        await AssertWorkflowIsListedAsync(client);
    }

    private static async Task<JsonNode> PostWorkflowAsync(HttpClient client, string handler, Dictionary<string, string> fields)
    {
        using FormUrlEncodedContent form = new(fields);
        using HttpResponseMessage response = await client.PostAsync("/console/workflows/edit?handler=" + handler, form);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonNode result = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.True(result["ok"]!.GetValue<bool>(), result.ToJsonString());
        return result;
    }

    private static async Task AssertWorkflowIsListedAsync(HttpClient client)
        => Assert.Contains(WorkflowName, await client.GetStringAsync("/console/workflows"), StringComparison.Ordinal);
}
