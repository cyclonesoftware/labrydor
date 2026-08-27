using Labrydor.Domain.Common;
using Labrydor.Domain.Configuration;

namespace Labrydor.Domain.Tests.Configuration;

public sealed class ConfigurationVersionTests
{
    [Fact]
    public void InitialVersionIsOne()
    {
        Assert.Equal(1, ConfigurationVersion.Initial.Value);
    }

    [Fact]
    public void NextReturnsIncrementedVersion()
    {
        ConfigurationVersion next = ConfigurationVersion.Initial.Next();

        Assert.Equal(2, next.Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ConstructorRejectsNonPositiveVersions(long value)
    {
        Assert.Throws<DomainValidationException>(() => new ConfigurationVersion(value));
    }

    [Fact]
    public void VersionsAreOrdered()
    {
        ConfigurationVersion first = new(1);
        ConfigurationVersion second = new(2);

        Assert.True(first < second);
        Assert.True(second > first);
        Assert.True(first <= new ConfigurationVersion(1));
        Assert.True(second >= new ConfigurationVersion(2));
    }

    [Fact]
    public void EqualVersionsCompareEqual()
    {
        Assert.Equal(new ConfigurationVersion(5), new ConfigurationVersion(5));
        Assert.Equal(0, new ConfigurationVersion(5).CompareTo(new ConfigurationVersion(5)));
    }
}
