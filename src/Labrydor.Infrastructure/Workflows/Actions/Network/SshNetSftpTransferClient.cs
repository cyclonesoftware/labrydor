using Renci.SshNet;
using Renci.SshNet.Common;

namespace Labrydor.Infrastructure.Workflows.Actions.Network;

/// <summary>
/// SSH.NET-backed SFTP transport. Password authentication only for now; credentials arrive already
/// resolved from the secret store and are never logged. SSH-level failures are surfaced as
/// <see cref="IOException"/> so the calling executor maps them to its retryable transport-error result.
/// </summary>
public sealed class SshNetSftpTransferClient : ISftpTransferClient
{
    public async Task TransferAsync(SftpRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        ConnectionInfo connectionInfo = new(
            request.Host,
            request.Port,
            request.Username,
            new PasswordAuthenticationMethod(request.Username, request.Password ?? string.Empty));

        using SftpClient client = new(connectionInfo);

        try
        {
            await client.ConnectAsync(cancellationToken).ConfigureAwait(false);

            if (request.Direction == SftpDirection.Upload)
            {
                await using FileStream local = File.OpenRead(request.LocalPath);
                await Task.Run(() => client.UploadFile(local, request.RemotePath, canOverride: true), cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await using FileStream local = File.Create(request.LocalPath);
                await Task.Run(() => client.DownloadFile(request.RemotePath, local), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (SshException exception)
        {
            throw new IOException($"SFTP transfer failed: {exception.Message}", exception);
        }
        finally
        {
            if (client.IsConnected)
            {
                client.Disconnect();
            }
        }
    }
}
