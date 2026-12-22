using System.Security.Cryptography;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace Labrydor.Infrastructure.Workflows.Actions.Network;

/// <summary>
/// SSH.NET-backed SFTP transport. Password authentication only for now; credentials arrive already
/// resolved from the secret store and are never logged. Server identity is verified against a configured
/// SHA-256 host key fingerprint before authentication proceeds.
/// </summary>
public sealed class SshNetSftpTransferClient : ISftpTransferClient
{
    public async Task TransferAsync(SftpRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.HostKeyFingerprint))
        {
            throw new SftpHostKeyException("An SFTP host key SHA-256 fingerprint is required.");
        }

        ConnectionInfo connectionInfo = new(
            request.Host,
            request.Port,
            request.Username,
            new PasswordAuthenticationMethod(request.Username, request.Password ?? string.Empty));

        using SftpClient client = new(connectionInfo);
        bool hostKeyRejected = false;
        client.HostKeyReceived += (_, args) =>
        {
            bool trusted = VerifyHostKey(request.HostKeyFingerprint, args.HostKey);
            args.CanTrust = trusted;
            if (!trusted)
            {
                hostKeyRejected = true;
            }
        };

        try
        {
            using ActionFileSystem fileSystem = new();
            await client.ConnectAsync(cancellationToken).ConfigureAwait(false);

            if (request.Direction == SftpDirection.Upload)
            {
                string remoteTemporaryPath = TemporaryPath(request.RemotePath, request.IdempotencyToken);
                await using FileStream local = fileSystem.OpenRead(request.LocalPath);
                await Task.Run(() => client.UploadFile(local, remoteTemporaryPath, canOverride: true), cancellationToken).ConfigureAwait(false);
                await Task.Run(() => ReplaceRemoteFile(client, remoteTemporaryPath, request.RemotePath), cancellationToken).ConfigureAwait(false);
            }
            else
            {
                string localTemporaryPath = TemporaryPath(request.LocalPath, request.IdempotencyToken);
                fileSystem.CreateDirectory(Path.GetDirectoryName(request.LocalPath)!);
                fileSystem.DeleteFile(localTemporaryPath);
                await using FileStream local = fileSystem.CreateNew(localTemporaryPath);
                await Task.Run(() => client.DownloadFile(request.RemotePath, local), cancellationToken).ConfigureAwait(false);
                await local.FlushAsync(cancellationToken).ConfigureAwait(false);
                local.Close();
                fileSystem.MoveFile(localTemporaryPath, request.LocalPath, overwrite: true);
            }
        }
        catch (SshException exception) when (hostKeyRejected)
        {
            throw new SftpHostKeyException(
                $"SFTP server '{request.Host}:{request.Port}' presented an untrusted host key.",
                exception);
        }
        catch (SshException exception)
        {
            if (hostKeyRejected)
            {
                throw new SftpHostKeyException(
                    $"SFTP server '{request.Host}:{request.Port}' presented an untrusted host key.",
                    exception);
            }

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

    internal static bool VerifyHostKey(string expectedFingerprint, byte[]? hostKey)
    {
        if (string.IsNullOrWhiteSpace(expectedFingerprint) || hostKey is null || hostKey.Length == 0)
        {
            return false;
        }

        if (!TryDecodeSha256Fingerprint(expectedFingerprint, out byte[] expectedDigest))
        {
            return false;
        }

        byte[] actualDigest = SHA256.HashData(hostKey);
        return CryptographicOperations.FixedTimeEquals(expectedDigest, actualDigest);
    }

    private static bool TryDecodeSha256Fingerprint(string fingerprint, out byte[] digest)
    {
        digest = Array.Empty<byte>();
        string normalized = fingerprint.Trim();
        if (normalized.StartsWith("SHA256:", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized["SHA256:".Length..].Trim();
        }

        if (normalized.Length == 64 && normalized.All(Uri.IsHexDigit))
        {
            try
            {
                digest = Convert.FromHexString(normalized);
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        int remainder = normalized.Length % 4;
        if (remainder == 2)
        {
            normalized += "==";
        }
        else if (remainder == 3)
        {
            normalized += "=";
        }

        try
        {
            byte[] decoded = Convert.FromBase64String(normalized);
            if (decoded.Length == SHA256.HashSizeInBytes)
            {
                digest = decoded;
                return true;
            }
        }
        catch (FormatException)
        {
        }

        return false;
    }

    private static string TemporaryPath(string finalPath, string? token)
        => FilesystemActionSupport.StagingPath(finalPath, string.IsNullOrWhiteSpace(token) ? "unkeyed" : token);

    private static void ReplaceRemoteFile(SftpClient client, string temporaryPath, string finalPath)
    {
        if (client.Exists(finalPath))
        {
            client.DeleteFile(finalPath);
        }

        client.RenameFile(temporaryPath, finalPath);
    }
}
