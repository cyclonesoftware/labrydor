using Labrydor.Application.Watches.Filtering;
using Labrydor.Domain.Watches.Filtering;

namespace Labrydor.Application.Tests.Watches.Filtering;

public sealed class WatchFilterEvaluatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 29, 12, 0, 0, TimeSpan.Zero);

    private readonly WatchFilterEvaluator _evaluator = new(new WatchFilterOptions());

    [Fact]
    public void EmptyFiltersIncludeEverything()
    {
        WatchFilterDecision decision = Evaluate(Array.Empty<WatchFilter>(), Candidate("a.txt"));
        Assert.Equal(WatchFilterOutcome.Included, decision.Outcome);
    }

    [Fact]
    public void ExcludeTakesPrecedenceOverInclude()
    {
        WatchFilter[] filters =
        {
            WatchFilter.Extension(WatchFilterEffect.Include, "csv"),
            WatchFilter.Wildcard(WatchFilterEffect.Exclude, "~*")
        };

        WatchFilterDecision decision = Evaluate(filters, Candidate("~report.csv"));

        Assert.Equal(WatchFilterOutcome.Excluded, decision.Outcome);
        Assert.Contains("Excluded by", decision.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void IncludeFiltersRequireAtLeastOneMatch()
    {
        WatchFilter[] filters = { WatchFilter.Extension(WatchFilterEffect.Include, "csv") };

        Assert.Equal(WatchFilterOutcome.Included, Evaluate(filters, Candidate("a.csv")).Outcome);

        WatchFilterDecision decision = Evaluate(filters, Candidate("a.txt"));
        Assert.Equal(WatchFilterOutcome.Excluded, decision.Outcome);
        Assert.Contains("No include filter matched", decision.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyExcludeFiltersAdmitUnmatchedCandidates()
    {
        WatchFilter[] filters = { WatchFilter.Extension(WatchFilterEffect.Exclude, "tmp") };

        Assert.Equal(WatchFilterOutcome.Included, Evaluate(filters, Candidate("a.csv")).Outcome);
        Assert.Equal(WatchFilterOutcome.Excluded, Evaluate(filters, Candidate("a.tmp")).Outcome);
    }

    [Fact]
    public void SizeFilterUsesLengthMetadata()
    {
        WatchFilter[] filters =
        {
            WatchFilter.Size(WatchFilterEffect.Include, WatchFilterComparison.GreaterThanOrEqual, 1024)
        };

        Assert.Equal(WatchFilterOutcome.Included, Evaluate(filters, Candidate("a.bin", length: 2048)).Outcome);
        Assert.Equal(WatchFilterOutcome.Excluded, Evaluate(filters, Candidate("a.bin", length: 512)).Outcome);
    }

    [Fact]
    public void SizeFilterDoesNotMatchWhenLengthUnknown()
    {
        WatchFilter[] filters =
        {
            WatchFilter.Size(WatchFilterEffect.Include, WatchFilterComparison.GreaterThan, 0)
        };

        // No length available (e.g. a deleted file): the include cannot match, so it is excluded, but
        // visibly with a reason rather than erroring.
        WatchFilterDecision decision = Evaluate(filters, Candidate("a.bin", length: null));
        Assert.Equal(WatchFilterOutcome.Excluded, decision.Outcome);
    }

    [Fact]
    public void AgeFilterComparesAgainstEvaluationTime()
    {
        WatchFilter[] filters =
        {
            WatchFilter.Age(WatchFilterEffect.Include, WatchFilterComparison.GreaterThanOrEqual, 60)
        };

        WatchFilterCandidate old = Candidate("a.txt", lastWriteTimeUtc: Now.AddMinutes(-5));
        WatchFilterCandidate fresh = Candidate("a.txt", lastWriteTimeUtc: Now.AddSeconds(-10));

        Assert.Equal(WatchFilterOutcome.Included, Evaluate(filters, old).Outcome);
        Assert.Equal(WatchFilterOutcome.Excluded, Evaluate(filters, fresh).Outcome);
    }

    [Fact]
    public void ModifiedBeforeAndAfterCompareTimestamps()
    {
        WatchFilterCandidate candidate = Candidate("a.txt", lastWriteTimeUtc: Now);

        Assert.Equal(
            WatchFilterOutcome.Included,
            Evaluate(new[] { WatchFilter.ModifiedAfter(WatchFilterEffect.Include, Now.AddHours(-1)) }, candidate).Outcome);
        Assert.Equal(
            WatchFilterOutcome.Excluded,
            Evaluate(new[] { WatchFilter.ModifiedBefore(WatchFilterEffect.Include, Now.AddHours(-1)) }, candidate).Outcome);
    }

    [Fact]
    public void AttributeFilterMatchesFlag()
    {
        WatchFilter[] filters = { WatchFilter.HasAttribute(WatchFilterEffect.Exclude, WatchFileAttributes.Hidden) };

        WatchFilterCandidate hidden = Candidate("a.txt", attributes: WatchFileAttributes.Hidden | WatchFileAttributes.Archive);
        WatchFilterCandidate visible = Candidate("a.txt", attributes: WatchFileAttributes.Archive);

        Assert.Equal(WatchFilterOutcome.Excluded, Evaluate(filters, hidden).Outcome);
        Assert.Equal(WatchFilterOutcome.Included, Evaluate(filters, visible).Outcome);
    }

    [Fact]
    public void RegexFilterMatchesRelativePath()
    {
        WatchFilter[] filters = { WatchFilter.Regex(WatchFilterEffect.Include, @"^sub\\.*\.csv$") };

        Assert.Equal(WatchFilterOutcome.Included, Evaluate(filters, Candidate(@"C:\w\sub\a.csv", @"C:\w")).Outcome);
        Assert.Equal(WatchFilterOutcome.Excluded, Evaluate(filters, Candidate(@"C:\w\top.csv", @"C:\w")).Outcome);
    }

    [Fact]
    public void RegexTimeoutSurfacesAsErrorAndDoesNotHang()
    {
        WatchFilterEvaluator evaluator = new(new WatchFilterOptions
        {
            RegexMatchTimeout = TimeSpan.FromMilliseconds(50)
        });

        // Classic catastrophic-backtracking pattern against a non-matching input.
        WatchFilter[] filters =
        {
            WatchFilter.Regex(WatchFilterEffect.Include, "^(a+)+$")
        };
        WatchFilterCandidate candidate = Candidate(new string('a', 40) + "!");

        WatchFilterDecision decision = evaluator.Evaluate(filters, candidate, Now);

        Assert.Equal(WatchFilterOutcome.Error, decision.Outcome);
        Assert.Contains("regex", decision.Reason, StringComparison.OrdinalIgnoreCase);
    }

    private WatchFilterDecision Evaluate(IReadOnlyList<WatchFilter> filters, WatchFilterCandidate candidate)
        => _evaluator.Evaluate(filters, candidate, Now);

    private static WatchFilterCandidate Candidate(
        string fileName,
        long? length = null,
        DateTimeOffset? lastWriteTimeUtc = null,
        WatchFileAttributes? attributes = null)
        => new(
            fileName,
            fileName,
            FilterPathNormalizer.GetExtension(fileName),
            length,
            lastWriteTimeUtc,
            attributes);

    private static WatchFilterCandidate Candidate(string fullPath, string root)
        => WatchFilterCandidate.Create(root, fullPath);
}
