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
    string RemotePath);

/// <summary>
/// Performs an SFTP transfer. This is an abstraction with no default implementation shipped: a concrete
/// transport is deliberately deferred until a maintained SSH library without an outstanding high-severity
/// advisory is available. The executor reports a clear, structured failure when no client is registered.
/// </summary>
public interface ISftpTransferClient
{
    Task TransferAsync(SftpRequest request, CancellationToken cancellationToken);
}
