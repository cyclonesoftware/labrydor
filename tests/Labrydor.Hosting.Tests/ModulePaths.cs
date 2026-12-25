namespace Labrydor.Hosting.Tests;

/// <summary>Every page and endpoint of the sample modules.</summary>
internal static class ModulePaths
{
    private static readonly string[] OpenPages =
    [
        "/console/sample",
        "/console/sample/byfolder",
        "/console/sample/anonymous",
        "/console/sample/loose",
        "/console/sample-tools"
    ];

    private static readonly string[] RestrictedPages =
    [
        "/console/sample/restricted",
        "/console/sample/restricted/items/7"
    ];

    public static readonly string[] OpenGet =
    [
        .. OpenPages,
        "/console/sample/status",
        "/console/sample/anonymous-status",
        "/console/sample/json",
        "/console/sample/files/reports/today.txt",
        "/console/sample/other/summary",
        "/console/sample/restricted-notes",
        "/console/sample-tools/registration"
    ];

    public static readonly string[] RestrictedGet =
    [
        .. RestrictedPages,
        "/console/sample/restricted/data",
        "/console/sample/restricted/json",
        "/console/sample/restricted/anonymous",
        "/console/sample/restricted/summary"
    ];

    public static readonly string[] OpenPost =
    [
        .. OpenPages,
        "/console/sample/status",
        "/console/sample/anonymous-status",
        "/console/sample/json"
    ];

    public static readonly string[] RestrictedPost = [.. RestrictedPages, "/console/sample/restricted/data"];

    /// <summary>The same address, written in ways that routing treats as equal.</summary>
    public static IEnumerable<string> Spellings(string path)
        => [path, path + "/", path.ToUpperInvariant(), path.ToUpperInvariant() + "/", path.Replace("/console/s", "/Console/S", StringComparison.Ordinal)];

    public static TheoryData<string, string> Requests(string[] get, string[] post)
    {
        TheoryData<string, string> requests = [];
        foreach (string path in get)
        {
            requests.Add("GET", path);
        }

        foreach (string path in post)
        {
            requests.Add("POST", path);
        }

        return requests;
    }
}
