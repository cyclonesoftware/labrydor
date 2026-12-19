namespace Labrydor.Infrastructure.Workflows.Actions.Network;

public enum SftpDirection
{
    Upload = 1,
    Download = 2
}

/// <summary>A single SFTP transfer. The password is resolved from a secret before this is built.</summary>
public sealed record SftpRequest(
    string Host,
    int Port,
    string Username,
    string? Password,
    SftpDirection Direction,
    string LocalPath,
    string RemotePath,
    string? IdempotencyToken = null);

/// <summary>
/// Performs an SFTP transfer through a replaceable transport implementation. The executor reports a
/// clear, structured failure when no client is registered.
/// </summary>
public interface ISftpTransferClient
{
    Task TransferAsync(SftpRequest request, CancellationToken cancellationToken);
}
