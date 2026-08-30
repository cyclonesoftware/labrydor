namespace Labrydor.Application.Security;

/// <summary>An authenticated local caller: a named credential and the role it was granted.</summary>
public sealed record LocalPrincipal(string Name, LocalRole Role);
