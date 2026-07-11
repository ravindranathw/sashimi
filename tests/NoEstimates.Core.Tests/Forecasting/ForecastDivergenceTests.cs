using NoEstimates.Core.Domain;
using NoEstimates.Core.Forecasting;

namespace NoEstimates.Core.Tests.Forecasting;

public class ForecastDivergenceTests
{
    private static Forecast WithP85(double workingDays, int sampleSize = 8) => new()
    {
        Mode = ForecastMode.When,
        SampleSize = sampleSize,
        Percentiles = [new ForecastPercentile { Level = 85, WorkingDays = workingDays }],
    };

    [Fact]
    public void Flags_divergence_when_views_disagree_past_the_threshold()
    {
        var divergence = ForecastComparer.Compare(insideView: WithP85(10), outsideView: WithP85(40));

        Assert.True(divergence.Diverges);
        Assert.Equal(4.0, divergence.Ratio);
        Assert.Equal(85, divergence.ComparedLevel);
        Assert.Contains("disagree", divergence.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Does_not_flag_when_views_agree_within_the_threshold()
    {
        var divergence = ForecastComparer.Compare(insideView: WithP85(10), outsideView: WithP85(15));

        Assert.False(divergence.Diverges);
        Assert.Equal(1.5, divergence.Ratio);
        Assert.Contains("agree", divergence.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Ratio_is_symmetric_when_the_inside_view_is_the_longer_one()
    {
        var divergence = ForecastComparer.Compare(insideView: WithP85(40), outsideView: WithP85(10));

        Assert.True(divergence.Diverges);
        Assert.Equal(4.0, divergence.Ratio);
    }

    [Fact]
    public void Uncomparable_when_no_shared_usable_level()
    {
        var insideOnlyP50 = new Forecast
        {
            Mode = ForecastMode.When,
            Percentiles = [new ForecastPercentile { Level = 50, WorkingDays = 10 }],
        };
        var outsideOnlyP95 = new Forecast
        {
            Mode = ForecastMode.When,
            Percentiles = [new ForecastPercentile { Level = 95, WorkingDays = 40 }],
        };

        var divergence = ForecastComparer.Compare(insideOnlyP50, outsideOnlyP95);

        Assert.False(divergence.Diverges);
        Assert.Null(divergence.Ratio);
        Assert.Contains("can't be compared", divergence.Summary, StringComparison.OrdinalIgnoreCase);
    }
}
