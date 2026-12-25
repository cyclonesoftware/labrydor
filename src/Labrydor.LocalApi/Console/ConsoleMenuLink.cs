using Labrydor.Application.Security;

namespace Labrydor.LocalApi.Console;

/// <summary>
/// A console menu link added by a host module.
/// </summary>
/// <param name="Title">Text shown in the menu.</param>
/// <param name="Path">Absolute path of the page. It must be <c>/console/{module id}</c> or below it.</param>
/// <param name="RequiredPermission">
/// Permission needed to see the link and to open <paramref name="Path"/> and everything below it. When null, any
/// signed-in user may.
/// </param>
public sealed record ConsoleMenuLink(string Title, string Path, LocalPermission? RequiredPermission = null);
