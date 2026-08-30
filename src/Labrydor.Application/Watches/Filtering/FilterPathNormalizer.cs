namespace Labrydor.Application.Watches.Filtering;

/// <summary>
/// Canonicalizes paths at the filtering trust boundary so wildcard, path, and regex matching behave
/// consistently regardless of separator style or how a provider reported the path. It never throws on
/// odd input (reserved device names, very long paths, mixed separators) — filtering must degrade to a
/// decision, not crash the worker.
/// </summary>
public static class FilterPathNormalizer
{
    /// <summary>Comparer for Windows-style, case-insensitive path matching.</summary>
    public static StringComparison Comparison => StringComparison.OrdinalIgnoreCase;

    /// <summary>
    /// Normalizes separators to backslashes and trims trailing separators. A leading UNC prefix
    /// (<c>\\</c>) is preserved. No filesystem access and no case folding occur.
    /// </summary>
    public static string Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        string working = path.Trim().Replace('/', '\\');

        bool isUnc = working.StartsWith(@"\\", StringComparison.Ordinal);
        string body = isUnc ? working[2..] : working;

        while (body.Contains(@"\\", StringComparison.Ordinal))
        {
            body = body.Replace(@"\\", @"\");
        }

        body = body.TrimEnd('\\');

        return isUnc ? @"\\" + body : body;
    }

    /// <summary>
    /// Returns the portion of <paramref name="fullPath"/> beneath <paramref name="rootPath"/>. When the
    /// path is not under the root, the normalized full path is returned so a path filter still has
    /// something deterministic to match, rather than silently matching an empty string.
    /// </summary>
    public static string GetRelativePath(string? rootPath, string? fullPath)
    {
        string normalizedFull = Normalize(fullPath);
        string normalizedRoot = Normalize(rootPath);

        if (normalizedRoot.Length == 0 || normalizedFull.Length == 0)
        {
            return normalizedFull;
        }

        if (normalizedFull.Equals(normalizedRoot, Comparison))
        {
            return string.Empty;
        }

        string rootWithSeparator = normalizedRoot + '\\';

        if (normalizedFull.StartsWith(rootWithSeparator, Comparison))
        {
            return normalizedFull[rootWithSeparator.Length..];
        }

        return normalizedFull;
    }

    /// <summary>Returns the final path segment (file or directory name).</summary>
    public static string GetName(string? path)
    {
        string normalized = Normalize(path);

        if (normalized.Length == 0)
        {
            return string.Empty;
        }

        int lastSeparator = normalized.LastIndexOf('\\');
        return lastSeparator < 0 ? normalized : normalized[(lastSeparator + 1)..];
    }

    /// <summary>Returns the extension of the final segment, without the leading dot (may be empty).</summary>
    public static string GetExtension(string? path)
    {
        string name = GetName(path);
        int lastDot = name.LastIndexOf('.');

        return lastDot <= 0 || lastDot == name.Length - 1
            ? string.Empty
            : name[(lastDot + 1)..];
    }
}
