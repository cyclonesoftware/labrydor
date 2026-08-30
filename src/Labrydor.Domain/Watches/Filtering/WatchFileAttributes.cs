namespace Labrydor.Domain.Watches.Filtering;

/// <summary>
/// A platform-neutral subset of file attributes a filter can match on. Infrastructure maps native
/// <c>System.IO.FileAttributes</c> into this domain enum at the trust boundary so Domain stays free
/// of platform specifics.
/// </summary>
[Flags]
public enum WatchFileAttributes
{
    None = 0,
    ReadOnly = 1 << 0,
    Hidden = 1 << 1,
    System = 1 << 2,
    Archive = 1 << 3,
    Directory = 1 << 4,
    Temporary = 1 << 5,
    ReparsePoint = 1 << 6
}
