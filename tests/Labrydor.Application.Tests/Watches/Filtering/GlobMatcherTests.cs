using Labrydor.Application.Watches.Filtering;

namespace Labrydor.Application.Tests.Watches.Filtering;

public sealed class GlobMatcherTests
{
    [Theory]
    [InlineData("*.csv", "report.csv", true)]
    [InlineData("*.csv", "report.txt", false)]
    [InlineData("report.???", "report.csv", true)]
    [InlineData("report.???", "report.tsv", true)]
    [InlineData("report.???", "report.tx", false)]
    [InlineData("data-*", "data-2026.csv", true)]
    [InlineData("*", "anything", true)]
    [InlineData("a*b*c", "axxbyyc", true)]
    [InlineData("a*b*c", "axxbyy", false)]
    [InlineData("exact", "exact", true)]
    public void MatchesGlobPatterns(string pattern, string input, bool expected)
    {
        Assert.Equal(expected, GlobMatcher.IsMatch(pattern, input));
    }

    [Fact]
    public void MatchingIsCaseInsensitive()
    {
        Assert.True(GlobMatcher.IsMatch("*.CSV", "Report.csv"));
        Assert.True(GlobMatcher.IsMatch("REPORT.*", "report.csv"));
    }
}
