namespace Labrydor.Application.Monitoring;

/// <summary>
/// Classifies a watch root path as local or network (UNC/SMB) so provider selection can
/// apply the correct monitoring strategy without any Windows-specific dependency.
/// </summary>
public static class MonitorPathClassifier
{
    public static MonitorPathKind Classify(string rootPath)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            throw new ArgumentException("Monitor root path must not be blank.", nameof(rootPath));
        }

        string trimmed = rootPath.Trim();

        // A UNC path begins with two leading separators, e.g. \\server\share or //server/share.
        if (IsSeparator(trimmed[0]) && trimmed.Length > 1 && IsSeparator(trimmed[1]))
        {
            return MonitorPathKind.NetworkUnc;
        }

        return MonitorPathKind.Local;
    }

    private static bool IsSeparator(char value) => value == '\\' || value == '/';
}
