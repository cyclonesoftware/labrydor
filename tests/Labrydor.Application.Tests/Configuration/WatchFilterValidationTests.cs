using Labrydor.Application.Configuration;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Watches.Filtering;

namespace Labrydor.Application.Tests.Configuration;

public sealed class WatchFilterValidationTests
{
    private readonly WatchDefinitionValidator _validator = new();

    [Fact]
    public void ValidFiltersPass()
    {
        ConfigurationValidationResult result = Validate(
            WatchFilter.Extension(WatchFilterEffect.Include, "csv"),
            WatchFilter.Size(WatchFilterEffect.Exclude, WatchFilterComparison.LessThan, 10),
            WatchFilter.Regex(WatchFilterEffect.Include, @"^data\\.*"),
            WatchFilter.ModifiedAfter(WatchFilterEffect.Include, DateTimeOffset.UnixEpoch),
            WatchFilter.HasAttribute(WatchFilterEffect.Exclude, WatchFileAttributes.Hidden));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void WildcardFilterRequiresPattern()
    {
        ConfigurationValidationResult result = Validate(
            new WatchFilter(WatchFilterEffect.Include, WatchFilterKind.NameWildcard, pattern: "  "));

        Assert.Contains(result.Errors, e => e.Code == ConfigurationErrorCodes.WatchFilterPatternRequired);
    }

    [Fact]
    public void InvalidRegexIsReported()
    {
        ConfigurationValidationResult result = Validate(
            WatchFilter.Regex(WatchFilterEffect.Include, "("));

        Assert.Contains(result.Errors, e => e.Code == ConfigurationErrorCodes.WatchFilterRegexInvalid);
    }

    [Fact]
    public void SizeFilterRequiresComparisonAndNonNegativeThreshold()
    {
        ConfigurationValidationResult result = Validate(
            new WatchFilter(WatchFilterEffect.Include, WatchFilterKind.SizeBytes, comparison: null, threshold: -1));

        Assert.Contains(result.Errors, e => e.Code == ConfigurationErrorCodes.WatchFilterComparisonRequired);
        Assert.Contains(result.Errors, e => e.Code == ConfigurationErrorCodes.WatchFilterThresholdInvalid);
    }

    [Fact]
    public void TimestampAndAttributeFiltersRequireTheirOperands()
    {
        ConfigurationValidationResult result = Validate(
            new WatchFilter(WatchFilterEffect.Include, WatchFilterKind.ModifiedAfter),
            new WatchFilter(WatchFilterEffect.Exclude, WatchFilterKind.Attribute, attribute: WatchFileAttributes.None));

        Assert.Contains(result.Errors, e => e.Code == ConfigurationErrorCodes.WatchFilterTimestampRequired);
        Assert.Contains(result.Errors, e => e.Code == ConfigurationErrorCodes.WatchFilterAttributeRequired);
    }

    private ConfigurationValidationResult Validate(params WatchFilter[] filters)
        => _validator.Validate(new WatchDefinition(
            WatchId.New(),
            "Incoming",
            @"C:\Incoming",
            WatchMonitoringMode.Automatic,
            new[] { FilesystemEventKind.FileCreated },
            workflowId: null,
            ConfigurationObjectOwnership.LocalOwned,
            filters));
}
