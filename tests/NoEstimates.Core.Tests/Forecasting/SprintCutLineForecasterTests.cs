using NoEstimates.Core.Forecasting;

namespace NoEstimates.Core.Tests.Forecasting;

public class SprintCutLineForecasterTests
{
    [Fact]
    public void Steady_throughput_gives_a_firm_cut_line()
    {
        // Exactly 2/week every week → a 2-week sprint always holds 4 stories at every confidence.
        var steady = new ThroughputProfile
        {
            WeeklyThroughput = [2],
            MeanPerWeek = 2.0,
            SampleCount = 20,
            Sufficiency = DataSufficiency.Sufficient,
        };
        var forecaster = new SprintCutLineForecaster(new SystemRandomSource(seed: 1));

        var cut = forecaster.Compute(steady, sprintLengthWeeks: 2, iterations: 1000);

        Assert.Equal(4, cut.CommitStories);
        Assert.Equal(4, cut.LikelyStories);
        Assert.Equal(4, cut.StretchStories);
        Assert.False(cut.LowConfidence);
    }

    [Fact]
    public void Bursty_throughput_yields_a_zero_safe_commit_and_low_confidence()
    {
        // Mostly idle weeks with occasional spikes → a 2-week window often lands on all-zeros.
        var bursty = new ThroughputProfile
        {
            WeeklyThroughput = [0, 0, 0, 0, 0, 0, 15, 0, 0, 8, 0, 0],
            MeanPerWeek = 1.9,
            SampleCount = 23,
            Sufficiency = DataSufficiency.Sufficient,
            Bursty = true,
        };
        var forecaster = new SprintCutLineForecaster(new SystemRandomSource(seed: 5));

        var cut = forecaster.Compute(bursty, sprintLengthWeeks: 2, iterations: 5000);

        Assert.Equal(0, cut.CommitStories);       // P85-safe is zero on this data
        Assert.True(cut.LowConfidence);
        Assert.Contains("release horizon", cut.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Cut_line_is_monotonic_commit_le_likely_le_stretch()
    {
        var profile = new ThroughputProfile
        {
            WeeklyThroughput = [0, 1, 2, 3, 1, 0, 4, 2],
            MeanPerWeek = 1.6,
            SampleCount = 13,
            Sufficiency = DataSufficiency.Sufficient,
        };
        var forecaster = new SprintCutLineForecaster(new SystemRandomSource(seed: 9));

        var cut = forecaster.Compute(profile, sprintLengthWeeks: 2, iterations: 5000);

        Assert.True(cut.CommitStories <= cut.LikelyStories);
        Assert.True(cut.LikelyStories <= cut.StretchStories);
    }

    [Fact]
    public void No_throughput_cannot_compute_a_cut_line()
    {
        var forecaster = new SprintCutLineForecaster(new SystemRandomSource(seed: 1));

        var cut = forecaster.Compute(new ThroughputProfile { Sufficiency = DataSufficiency.Insufficient });

        Assert.True(cut.LowConfidence);
        Assert.Equal(0, cut.LikelyStories);
    }
}
