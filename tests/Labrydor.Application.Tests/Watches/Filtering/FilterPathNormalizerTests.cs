using Labrydor.Application.Watches.Filtering;

namespace Labrydor.Application.Tests.Watches.Filtering;

public sealed class FilterPathNormalizerTests
{
    [Theory]
    [InlineData(@"C:\Incoming\a.txt", @"C:\Incoming\a.txt")]
    [InlineData("C:/Incoming/a.txt", @"C:\Incoming\a.txt")]
    [InlineData(@"C:\Incoming\\a.txt", @"C:\Incoming\a.txt")]
    [InlineData(@"  C:\Incoming\a.txt\  ", @"C:\Incoming\a.txt")]
    [InlineData(@"\\server\share\a.txt", @"\\server\share\a.txt")]
    public void NormalizesSeparatorsAndTrimsWithoutThrowing(string input, string expected)
    {
        Assert.Equal(expected, FilterPathNormalizer.Normalize(input));
    }

    [Fact]
    public void NormalizeHandlesReservedAndLongPathsWithoutThrowing()
    {
        string longPath = @"C:\" + new string('a', 400) + @"\file.txt";
        Assert.EndsWith(@"file.txt", FilterPathNormalizer.Normalize(longPath));
        Assert.Equal(@"CON", FilterPathNormalizer.Normalize("CON"));
    }

    [Fact]
    public void GetRelativePathStripsRootCaseInsensitively()
    {
        Assert.Equal(
            @"sub\a.txt",
            FilterPathNormalizer.GetRelativePath(@"C:\Incoming", @"c:\incoming\sub\a.txt"));
    }

    [Fact]
    public void GetRelativePathReturnsFullPathWhenNotUnderRoot()
    {
        Assert.Equal(
            @"D:\Other\a.txt",
            FilterPathNormalizer.GetRelativePath(@"C:\Incoming", @"D:\Other\a.txt"));
    }

    [Theory]
    [InlineData(@"C:\Incoming\report.csv", "report.csv")]
    [InlineData(@"C:\Incoming\sub", "sub")]
    public void GetNameReturnsFinalSegment(string path, string expected)
    {
        Assert.Equal(expected, FilterPathNormalizer.GetName(path));
    }

    [Theory]
    [InlineData(@"C:\Incoming\report.csv", "csv")]
    [InlineData(@"C:\Incoming\archive.tar.gz", "gz")]
    [InlineData(@"C:\Incoming\noext", "")]
    [InlineData(@"C:\Incoming\.hidden", "")]
    public void GetExtensionReturnsExtensionWithoutDot(string path, string expected)
    {
        Assert.Equal(expected, FilterPathNormalizer.GetExtension(path));
    }
}
