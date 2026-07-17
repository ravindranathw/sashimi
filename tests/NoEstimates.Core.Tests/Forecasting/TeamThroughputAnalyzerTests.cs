using NoEstimates.Core.Domain;
using NoEstimates.Core.Forecasting;

namespace NoEstimates.Core.Tests.Forecasting;

public class TeamThroughputAnalyzerTests
{
    private static readonly DateTimeOffset AsOf = new(2024, 7, 1, 0, 0, 0, TimeSpan.Zero);

    private static FlowSample Resolved(int id, DateTimeOffset when) => new()
    {
        Key = IssueKey.Parse($"PR-{id + 1}"),
        Summary = "x",
        Resolved = when,
    };

    /// <summary>n items evenly spread one-per-week ending at <paramref name="end"/>.</summary>
    private static List<FlowSample> OnePerWeekEnding(int weeks, DateTimeOffset end) =>
        Enumerable.Range(0, weeks).Select(i => Resolved(i, end.AddDays(-7 * i))).ToList();

    [Fact]
    public void No_resolved_history_is_insufficient()
    {
        var profile = TeamThroughputAnalyzer.Analyze(
            [new FlowSample { Key = IssueKey.Parse("PR-1"), Summary = "unresolved" }], AsOf);

        Assert.Equal(DataSufficiency.Insufficient, profile.Sufficiency);
        Assert.False(profile.HasThroughput);
        Assert.NotEmpty(profile.Notes);
    }

    [Fact]
    public void Thin_history_is_flagged_as_a_new_team_and_uses_all_data()
    {
        // Three weeks of data only → well under the 60-day new-team threshold.
        var history = OnePerWeekEnding(3, AsOf);

        var profile = TeamThroughputAnalyzer.Analyze(history, AsOf);

        Assert.Equal(DataSufficiency.NewTeamSparse, profile.Sufficiency);
        Assert.True(profile.HasThroughput);
        Assert.Contains(profile.Notes, n => n.Contains("new team", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Ample_steady_history_is_sufficient_and_not_bursty()
    {
        var history = OnePerWeekEnding(30, AsOf); // ~7 months, one per week

        var profile = TeamThroughputAnalyzer.Analyze(history, AsOf);

        Assert.Equal(DataSufficiency.Sufficient, profile.Sufficiency);
        Assert.False(profile.Bursty);
        Assert.Equal(1.0, profile.MeanPerWeek);
    }

    [Fact]
    public void Only_the_trailing_window_counts_toward_throughput()
    {
        // 60 weeks of one-per-week history, but a ~6-month window should see ~26 items, not 60.
        var history = OnePerWeekEnding(60, AsOf);

        var profile = TeamThroughputAnalyzer.Analyze(history, AsOf);

        Assert.Equal(DataSufficiency.Sufficient, profile.Sufficiency);
        Assert.InRange(profile.SampleCount, 25, 27);
        Assert.True(profile.HistoryDays > profile.WindowDays);
    }

    [Fact]
    public void Bursty_history_with_many_idle_weeks_is_flagged()
    {
        // Two big batch-close weeks inside a 6-month window, everything else idle.
        var history = new List<FlowSample>();
        for (var i = 0; i < 15; i++)
        {
            history.Add(Resolved(i, AsOf.AddDays(-30)));       // a spike ~1 month ago
        }

        for (var i = 0; i < 8; i++)
        {
            history.Add(Resolved(100 + i, AsOf.AddDays(-120))); // a spike ~4 months ago
        }

        var profile = TeamThroughputAnalyzer.Analyze(history, AsOf);

        Assert.True(profile.Bursty);
        Assert.True(profile.ZeroWeekFraction >= TeamThroughputAnalyzer.BurstyZeroWeekFraction);
        Assert.Contains(profile.Notes, n => n.Contains("bursty", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Ample_sample_does_not_widen_the_forecast()
    {
        var history = OnePerWeekEnding(30, AsOf); // ~26 items in the window, ≥ MinSamples

        var profile = TeamThroughputAnalyzer.Analyze(history, AsOf);

        Assert.True(profile.SampleCount >= TeamThroughputAnalyzer.MinSamples);
        Assert.Equal(1.0, profile.SampleWidenFactor);
    }

    [Fact]
    public void Thin_sample_widens_the_forecast_tail()
    {
        // Five resolved items across ~4 months: enough span to not be a "new team", but far fewer than
        // MinSamples in the window — the bootstrap can't see the true spread, so the tail must widen.
        var history = new List<FlowSample>
        {
            Resolved(0, AsOf),
            Resolved(1, AsOf.AddDays(-30)),
            Resolved(2, AsOf.AddDays(-60)),
            Resolved(3, AsOf.AddDays(-90)),
            Resolved(4, AsOf.AddDays(-120)),
        };

        var profile = TeamThroughputAnalyzer.Analyze(history, AsOf);

        Assert.True(profile.SampleCount < TeamThroughputAnalyzer.MinSamples);
        Assert.True(profile.SampleWidenFactor > 1.0);
        Assert.InRange(profile.SampleWidenFactor, 1.0, TeamThroughputAnalyzer.MaxSampleWiden);
        Assert.Contains(profile.Notes, n => n.Contains("widened", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Stale_data_relative_to_now_is_noted()
    {
        var history = OnePerWeekEnding(30, AsOf.AddYears(-2)); // last activity two years before asOf

        var profile = TeamThroughputAnalyzer.Analyze(history, AsOf);

        Assert.Contains(profile.Notes, n => n.Contains("current capacity", StringComparison.OrdinalIgnoreCase));
    }
}
