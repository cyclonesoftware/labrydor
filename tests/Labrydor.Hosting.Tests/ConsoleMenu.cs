using System.Net;
using System.Text.RegularExpressions;

namespace Labrydor.Hosting.Tests;

internal sealed record ConsoleMenuItem(string Title, string Path, bool IsActive);

/// <summary>The console menu as rendered in a page.</summary>
internal sealed class ConsoleMenu
{
    private ConsoleMenu(string sidebarHtml, IReadOnlyList<ConsoleMenuItem> items)
    {
        SidebarText = ToText(sidebarHtml);
        Items = items;
    }

    public string SidebarText { get; }

    public IReadOnlyList<ConsoleMenuItem> Items { get; }

    public IEnumerable<string> ActivePaths => Items.Where(item => item.IsActive).Select(item => item.Path);

    public static ConsoleMenu Parse(string html)
    {
        Match sidebar = Regex.Match(html, "<aside class=\"sidebar\">(.*?)</aside>", RegexOptions.Singleline);
        Match menu = Regex.Match(sidebar.Value, "<nav\\b.*?</nav>", RegexOptions.Singleline);
        Assert.True(menu.Success, "The page does not use the console layout.");

        List<ConsoleMenuItem> items = [];
        foreach (Match link in Regex.Matches(menu.Value, "<a\\b([^>]*)>(.*?)</a>", RegexOptions.Singleline))
        {
            string attributes = link.Groups[1].Value;
            items.Add(new ConsoleMenuItem(
                ToText(link.Groups[2].Value),
                WebUtility.HtmlDecode(Regex.Match(attributes, "href=\"([^\"]*)\"").Groups[1].Value),
                Regex.IsMatch(attributes, "class=\"([^\"]*\\s)?active(\\s[^\"]*)?\"")));
        }

        return new ConsoleMenu(sidebar.Value, items);
    }

    private static string ToText(string html)
        => Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]*>", " ")), "\\s+", " ").Trim();
}
