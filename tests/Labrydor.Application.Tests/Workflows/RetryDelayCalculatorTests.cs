using Labrydor.Application.Workflows;

namespace Labrydor.Application.Tests.Workflows;

public sealed class RetryDelayCalculatorTests
{
    [Fact]
    public void FirstAttemptUsesInitialDelay()
    {
        WorkflowRetryOptions options = new()
        {
            InitialDelay = TimeSpan.FromSeconds(2),
            BackoffFactor = 3,
            MaxDelay = TimeSpan.FromMinutes(10)
        };

        Assert.Equal(TimeSpan.FromSeconds(2), RetryDelayCalculator.CalculateDelay(options, 1));
    }

    [Fact]
    public void BackoffGrowsExponentially()
    {
        WorkflowRetryOptions options = new()
        {
            InitialDelay = TimeSpan.FromSeconds(2),
            BackoffFactor = 2,
            MaxDelay = TimeSpan.FromMinutes(10)
        };

        Assert.Equal(TimeSpan.FromSeconds(4), RetryDelayCalculator.CalculateDelay(options, 2));
        Assert.Equal(TimeSpan.FromSeconds(8), RetryDelayCalculator.CalculateDelay(options, 3));
    }

    [Fact]
    public void DelayIsCappedAtMaxDelay()
    {
        WorkflowRetryOptions options = new()
        {
            InitialDelay = TimeSpan.FromSeconds(10),
            BackoffFactor = 10,
            MaxDelay = TimeSpan.FromSeconds(30)
        };

        Assert.Equal(TimeSpan.FromSeconds(30), RetryDelayCalculator.CalculateDelay(options, 5));
    }
}
