namespace Labrydor.Application.Configuration;

/// <summary>
/// The outcome of attempting to activate the staged configuration.
/// </summary>
/// <remarks>
/// When activation fails, the previously active configuration remains in force. The failure reason
/// explains why activation was rejected, such as a missing staged configuration or an out-of-order
/// version.
/// </remarks>
public sealed record ConfigurationActivationResult(
    bool Succeeded,
    ActiveConfiguration? Active,
    string? FailureReason)
{
    public static ConfigurationActivationResult Success(ActiveConfiguration active)
        => new(true, active, null);

    public static ConfigurationActivationResult Failure(string reason)
        => new(false, null, reason);
}
