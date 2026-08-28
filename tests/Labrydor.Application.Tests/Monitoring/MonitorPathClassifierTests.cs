using Labrydor.Application.Monitoring;

namespace Labrydor.Application.Tests.Monitoring;

public sealed class MonitorPathClassifierTests
{
    [Theory]
    [InlineData(@"C:\Incoming")]
    [InlineData(@"D:\data\drop")]
    [InlineData(@"relative\path")]
    public void ClassifyReturnsLocalForDriveAndRelativePaths(string path)
    {
        Assert.Equal(MonitorPathKind.Local, MonitorPathClassifier.Classify(path));
    }

    [Theory]
    [InlineData(@"\\server\share")]
    [InlineData(@"\\server\share\incoming")]
    [InlineData("//server/share")]
    public void ClassifyReturnsNetworkForUncPaths(string path)
    {
        Assert.Equal(MonitorPathKind.NetworkUnc, MonitorPathClassifier.Classify(path));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ClassifyRejectsBlankPaths(string path)
    {
        Assert.Throws<ArgumentException>(() => MonitorPathClassifier.Classify(path));
    }
}
