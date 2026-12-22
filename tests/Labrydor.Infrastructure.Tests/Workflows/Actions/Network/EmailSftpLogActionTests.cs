using System.Net.Mail;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;
using Labrydor.Infrastructure.Workflows.Actions.Network;

namespace Labrydor.Infrastructure.Tests.Workflows.Actions.Network;

public sealed class EmailSftpLogActionTests : IDisposable
{
    private readonly string _watchRoot;

    public EmailSftpLogActionTests()
    {
        _watchRoot = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_watchRoot);
    }

    [Fact]
    public async Task SendEmailResolvesPasswordSecretAndSucceeds()
    {
        InMemorySecretStore secrets = new InMemorySecretStore().Add("smtp-pw", "hunter2");
        FakeEmailSender sender = new();
        SendEmailActionExecutor executor = new(secrets, sender);

        WorkflowActionResult result = await executor.ExecuteAsync(
            NetworkActionTestSupport.Context(WorkflowActionKind.SendEmail, _watchRoot, Path.Combine(_watchRoot, "a.txt"),
                ("from", "agent@node.local"),
                ("to", "ops@example.com"),
                ("smtpHost", "smtp.example.com"),
                ("smtpUsername", "agent"),
                ("smtpPasswordSecret", "secret://smtp-pw")),
            CancellationToken.None);

        Assert.Equal("EmailSent", result.ResultCode);
        Assert.Equal("hunter2", sender.LastRequest!.Password);
    }

    [Fact]
    public async Task SendEmailTransportFailureIsRetryableAndRedacted()
    {
        InMemorySecretStore secrets = new InMemorySecretStore().Add("smtp-pw", "hunter2");
        FakeEmailSender sender = new(new SmtpException("auth failed for hunter2"));
        SendEmailActionExecutor executor = new(secrets, sender);

        WorkflowActionResult result = await executor.ExecuteAsync(
            NetworkActionTestSupport.Context(WorkflowActionKind.SendEmail, _watchRoot, Path.Combine(_watchRoot, "a.txt"),
                ("from", "a@b.c"),
                ("to", "d@e.f"),
                ("smtpHost", "smtp.example.com"),
                ("smtpPasswordSecret", "secret://smtp-pw")),
            CancellationToken.None);

        Assert.Equal(WorkflowActionOutcome.RetryableFailure, result.Outcome);
        Assert.DoesNotContain("hunter2", result.Message!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendEmailMissingParametersFailsPermanently()
    {
        SendEmailActionExecutor executor = new(new InMemorySecretStore(), new FakeEmailSender());

        WorkflowActionResult result = await executor.ExecuteAsync(
            NetworkActionTestSupport.Context(WorkflowActionKind.SendEmail, _watchRoot, Path.Combine(_watchRoot, "a.txt"),
                ("from", "a@b.c")),
            CancellationToken.None);

        Assert.Equal("InvalidParameters", result.ResultCode);
    }

    [Fact]
    public async Task SftpWithoutTransportReportsUnavailable()
    {
        SftpTransferActionExecutor executor = new(new InMemorySecretStore(), transferClient: null);

        WorkflowActionResult result = await executor.ExecuteAsync(
            NetworkActionTestSupport.Context(WorkflowActionKind.SftpTransfer, _watchRoot, Path.Combine(_watchRoot, "a.txt"),
                ("sftpHost", "sftp.example.com"),
                ("sftpUsername", "agent"),
                ("localPath", "a.txt"),
                ("remotePath", "/incoming/a.txt")),
            CancellationToken.None);

        Assert.Equal("SftpTransportUnavailable", result.ResultCode);
    }

    [Fact]
    public async Task SftpUploadConfinesLocalPathAndResolvesPassword()
    {
        await File.WriteAllTextAsync(Path.Combine(_watchRoot, "a.txt"), "data");
        InMemorySecretStore secrets = new InMemorySecretStore().Add("sftp-pw", "s3cr3t");
        FakeSftpTransferClient client = new();
        SftpTransferActionExecutor executor = new(secrets, client);

        WorkflowActionResult result = await executor.ExecuteAsync(
            NetworkActionTestSupport.Context(WorkflowActionKind.SftpTransfer, _watchRoot, Path.Combine(_watchRoot, "a.txt"),
                ("sftpHost", "sftp.example.com"),
                ("sftpUsername", "agent"),
                ("sftpPasswordSecret", "secret://sftp-pw"),
                ("sftpHostKeyFingerprint", "SHA256:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA="),
                ("localPath", "a.txt"),
                ("remotePath", "/incoming/a.txt")),
            CancellationToken.None);

        Assert.Equal("Uploaded", result.ResultCode);
        Assert.Equal("s3cr3t", client.LastRequest!.Password);
        Assert.Equal("SHA256:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=", client.LastRequest.HostKeyFingerprint);
    }

    [Fact]
    public async Task SftpWithoutHostKeyFingerprintFailsPermanently()
    {
        SftpTransferActionExecutor executor = new(new InMemorySecretStore(), new FakeSftpTransferClient());

        WorkflowActionResult result = await executor.ExecuteAsync(
            NetworkActionTestSupport.Context(WorkflowActionKind.SftpTransfer, _watchRoot, Path.Combine(_watchRoot, "a.txt"),
                ("sftpHost", "sftp.example.com"),
                ("sftpUsername", "agent"),
                ("localPath", "a.txt"),
                ("remotePath", "/incoming/a.txt")),
            CancellationToken.None);

        Assert.Equal(WorkflowActionOutcome.PermanentFailure, result.Outcome);
        Assert.Equal("InvalidParameters", result.ResultCode);
    }

    [Fact]
    public async Task SftpHostKeyRejectionFailsPermanently()
    {
        await File.WriteAllTextAsync(Path.Combine(_watchRoot, "a.txt"), "data");
        FakeSftpTransferClient client = new(new SftpHostKeyException("Untrusted host key"));
        SftpTransferActionExecutor executor = new(new InMemorySecretStore(), client);

        WorkflowActionResult result = await executor.ExecuteAsync(
            NetworkActionTestSupport.Context(WorkflowActionKind.SftpTransfer, _watchRoot, Path.Combine(_watchRoot, "a.txt"),
                ("sftpHost", "sftp.example.com"),
                ("sftpUsername", "agent"),
                ("sftpHostKeyFingerprint", "SHA256:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA="),
                ("localPath", "a.txt"),
                ("remotePath", "/incoming/a.txt")),
            CancellationToken.None);

        Assert.Equal(WorkflowActionOutcome.PermanentFailure, result.Outcome);
        Assert.Equal("HostKeyRejected", result.ResultCode);
    }

    [Fact]
    public void SftpVerifyHostKeyAcceptsMatchingSha256AndRejectsMismatch()
    {
        byte[] hostKey = "ssh-ed25519-test-host-key"u8.ToArray();
        byte[] hash = System.Security.Cryptography.SHA256.HashData(hostKey);
        string base64 = Convert.ToBase64String(hash);
        string base64Unpadded = base64.TrimEnd('=');
        string hex = Convert.ToHexString(hash);

        Assert.True(SshNetSftpTransferClient.VerifyHostKey("SHA256:" + base64, hostKey));
        Assert.True(SshNetSftpTransferClient.VerifyHostKey("SHA256:" + base64Unpadded, hostKey));
        Assert.True(SshNetSftpTransferClient.VerifyHostKey(hex, hostKey));
        Assert.False(SshNetSftpTransferClient.VerifyHostKey("SHA256:" + base64, "wrong-key"u8.ToArray()));
        Assert.False(SshNetSftpTransferClient.VerifyHostKey("not-a-valid-fingerprint", hostKey));
        Assert.False(SshNetSftpTransferClient.VerifyHostKey(string.Empty, hostKey));
    }

    [Fact]
    public async Task SftpUploadRejectsLocalPathEscapingRoot()
    {
        SftpTransferActionExecutor executor = new(new InMemorySecretStore(), new FakeSftpTransferClient());

        WorkflowActionResult result = await executor.ExecuteAsync(
            NetworkActionTestSupport.Context(WorkflowActionKind.SftpTransfer, _watchRoot, Path.Combine(_watchRoot, "a.txt"),
                ("sftpHost", "sftp.example.com"),
                ("sftpUsername", "agent"),
                ("sftpHostKeyFingerprint", "SHA256:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA="),
                ("localPath", @"..\outside.txt"),
                ("remotePath", "/incoming/a.txt")),
            CancellationToken.None);

        Assert.Equal("PathNotAllowed", result.ResultCode);
    }

    [Fact]
    public async Task WriteStructuredLogRecordsEntry()
    {
        RecordingStructuredLogSink sink = new();
        WriteStructuredLogActionExecutor executor = new(sink);

        WorkflowActionResult result = await executor.ExecuteAsync(
            NetworkActionTestSupport.Context(WorkflowActionKind.WriteStructuredLog, _watchRoot, Path.Combine(_watchRoot, "a.txt"),
                ("level", "warning"),
                ("message", "processed file")),
            CancellationToken.None);

        Assert.Equal("LogWritten", result.ResultCode);
        StructuredLogEntry entry = Assert.Single(sink.Entries);
        Assert.Equal(StructuredLogLevel.Warning, entry.Level);
        Assert.Equal("processed file", entry.Message);
        Assert.True(entry.Properties.ContainsKey("path"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_watchRoot))
        {
            Directory.Delete(_watchRoot, recursive: true);
        }
    }
}
