namespace Labrydor.Application.Security;

/// <summary>An authenticated console identity and its non-secret credential revision.</summary>
public sealed record LocalConsoleSession(LocalPrincipal Principal, string CredentialVersion);
