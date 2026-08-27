namespace Labrydor.Application.Configuration;

/// <summary>
/// A single problem discovered while validating a configuration definition or package.
/// </summary>
/// <param name="Code">Stable machine-readable identifier for the kind of problem.</param>
/// <param name="Message">Human-readable description suitable for local administration surfaces.</param>
/// <param name="Target">Optional identifier of the offending object, such as a Watch or Workflow id.</param>
public sealed record ConfigurationValidationError(string Code, string Message, string? Target = null);
