namespace Labrydor.Application.Security;

/// <summary>Distinguishes API bearer tokens from human console password credentials.</summary>
public enum LocalCredentialKind
{
    ApiToken = 1,
    ConsolePassword = 2
}
