using Labrydor.Application.Security;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;

namespace Labrydor.Infrastructure.Workflows.Actions.Network;

/// <summary>
/// Transfers a file to or from an SFTP server. The local path is confined to the watch root, the password
/// is a secret reference redacted from results, and transport errors are retryable. When no SFTP transport
/// is registered, it fails permanently with a clear reason rather than pretending to succeed.
/// </summary>
public sealed class SftpTransferActionExecutor : IWorkflowActionExecutor
{
    private readonly ISecretStore _secretStore;
    private readonly ISftpTransferClient? _transferClient;

    public SftpTransferActionExecutor(ISecretStore secretStore, ISftpTransferClient? transferClient = null)
    {
        _secretStore = secretStore ?? throw new ArgumentNullException(nameof(secretStore));
        _transferClient = transferClient;
    }

    public WorkflowActionKind Kind => WorkflowActionKind.SftpTransfer;

    public async Task<WorkflowActionResult> ExecuteAsync(WorkflowActionContext context, CancellationToken cancellationToken)
    {
        if (_transferClient is null)
        {
            return WorkflowActionResult.Permanent(NetworkActionResultCodes.SftpUnavailable,
                "No SFTP transport is configured on this Agent.");
        }

        string? host = NetworkActionParameters.Get(context.Action, NetworkActionParameters.SftpHost);
        string? username = NetworkActionParameters.Get(context.Action, NetworkActionParameters.SftpUsername);
        string? hostKeyFingerprint = NetworkActionParameters.Get(context.Action, NetworkActionParameters.SftpHostKeyFingerprint);
        string? localPathParameter = NetworkActionParameters.Get(context.Action, NetworkActionParameters.LocalPath);
        string? remotePath = NetworkActionParameters.Get(context.Action, NetworkActionParameters.RemotePath);

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(username)
            || string.IsNullOrWhiteSpace(localPathParameter) || string.IsNullOrWhiteSpace(remotePath))
        {
            return WorkflowActionResult.Permanent(NetworkActionResultCodes.InvalidParameters,
                "'sftpHost', 'sftpUsername', 'localPath', and 'remotePath' parameters are required.");
        }

        if (string.IsNullOrWhiteSpace(hostKeyFingerprint))
        {
            return WorkflowActionResult.Permanent(NetworkActionResultCodes.InvalidParameters,
                "'sftpHostKeyFingerprint' parameter is required to verify the SFTP server identity.");
        }

        if (FilesystemActionSupport.ResolveWithinRoot(context.WatchRootPath, localPathParameter, out string localPath) is { } pathError)
        {
            return pathError;
        }

        SftpDirection direction = string.Equals(
            NetworkActionParameters.Get(context.Action, NetworkActionParameters.Direction),
            "download",
            StringComparison.OrdinalIgnoreCase)
            ? SftpDirection.Download
            : SftpDirection.Upload;

        if (direction == SftpDirection.Upload && !File.Exists(localPath))
        {
            return WorkflowActionResult.Permanent(FilesystemActionResultCodes.SourceMissing, $"Local file '{localPath}' does not exist.");
        }

        NetworkSecretResolver secrets = new(_secretStore);
        (string? password, string? passwordError) = await secrets
            .ResolveAsync(NetworkActionParameters.Get(context.Action, NetworkActionParameters.SftpPasswordSecret), treatAsSecret: true, cancellationToken)
            .ConfigureAwait(false);
        if (passwordError is not null)
        {
            return WorkflowActionResult.Permanent(NetworkActionResultCodes.SecretMissing, passwordError);
        }

        SecretRedactor redactor = secrets.CreateRedactor();

        SftpRequest request = new(
            host,
            NetworkActionParameters.GetInt(context.Action, NetworkActionParameters.SftpPort, 22),
            username,
            password,
            direction,
            localPath,
            remotePath,
            context.AttemptToken,
            hostKeyFingerprint);

        try
        {
            using ActionFileSystem fileSystem = new();
            if (direction == SftpDirection.Upload)
            {
                using FileStream input = fileSystem.OpenRead(localPath);
                await _transferClient.TransferAsync(request, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                fileSystem.CreateDirectory(Path.GetDirectoryName(localPath)!);
                // Reject linked existing targets before invoking any transport, including plugins.
                _ = fileSystem.FileExists(localPath);
                await _transferClient.TransferAsync(request, cancellationToken).ConfigureAwait(false);
            }
            string code = direction == SftpDirection.Upload ? NetworkActionResultCodes.Uploaded : NetworkActionResultCodes.Downloaded;
            return WorkflowActionResult.Succeeded(code, $"{direction} completed for '{remotePath}'.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (SftpHostKeyException exception)
        {
            return WorkflowActionResult.Permanent(NetworkActionResultCodes.HostKeyRejected, redactor.Redact(exception.Message));
        }
        catch (UnsafeFilesystemPathException exception)
        {
            return FilesystemActionSupport.MapException(exception);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or TimeoutException)
        {
            return WorkflowActionResult.Retryable(NetworkActionResultCodes.TransportError, redactor.Redact(exception.Message));
        }
    }
}
