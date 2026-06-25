using NoEstimates.Core.Domain;
using NoEstimates.Core.Forecasting;

namespace NoEstimates.Core.Tests.Forecasting;

public class ForecastingTests
{
    private static readonly DateTimeOffset Epoch = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Builds history with exactly one resolved item per week for <paramref name="weeks"/> weeks.</summary>
    private static List<FlowSample> OnePerWeek(int weeks) =>
        Enumerable.Range(0, weeks)
            .Select(i => new FlowSample
            {
                Key = IssueKey.Parse($"PROJ-{i + 1}"),
                Summary = $"item {i}",
                Resolved = Epoch.AddDays(i * 7),
                CycleTime = TimeSpan.FromDays(2),
            })
            .ToList();

    [Fact]
    public void Weekly_throughput_buckets_resolutions_by_week_including_idle_weeks()
    {
        var history = new List<FlowSample>
        {
            new() { Key = IssueKey.Parse("PR-1"), Summary = "a", Resolved = Epoch },
            new() { Key = IssueKey.Parse("PR-2"), Summary = "b", Resolved = Epoch },
            new() { Key = IssueKey.Parse("PR-3"), Summary = "c", Resolved = Epoch.AddDays(14) }, // week 2; week 1 idle
        };

        var weekly = ThroughputCalculator.WeeklyThroughput(history);

        Assert.Equal([2, 0, 1], weekly);
    }

    [Fact]
    public void Monte_carlo_when_is_deterministic_with_constant_throughput()
    {
        // One story per week, every week → finishing 5 stories always takes exactly 5 weeks.
        var input = new ForecastInput
        {
            RemainingStories = 5,
            History = OnePerWeek(12),
            Mode = ForecastMode.When,
            StartDate = Epoch,
            Iterations = 500,
        };
        var forecaster = new MonteCarloForecaster(new SystemRandomSource(seed: 123));

        var forecast = forecaster.Forecast(input);

        Assert.Equal(3, forecast.Percentiles.Count);
        Assert.All(forecast.Percentiles, p => Assert.Equal(25.0, p.WorkingDays)); // 5 weeks * 5 working days
        Assert.All(forecast.Percentiles, p => Assert.Equal(Epoch.AddDays(35), p.Date));
    }

    [Fact]
    public void Monte_carlo_percentiles_are_monotonic_when_throughput_varies()
    {
        var history = new List<FlowSample>();
        // Alternating 0 and 4 per week → high variance.
        for (var i = 0; i < 12; i++)
        {
            var count = i % 2 == 0 ? 4 : 0;
            for (var j = 0; j < count; j++)
            {
                history.Add(new FlowSample
                {
                    Key = IssueKey.Parse($"PR-{(i * 100) + j + 1}"), Summary = "x", Resolved = Epoch.AddDays(i * 7),
                });
            }
        }

        var forecaster = new MonteCarloForecaster(new SystemRandomSource(seed: 7));
        var forecast = forecaster.Forecast(new ForecastInput
        {
            RemainingStories = 20, History = history, Mode = ForecastMode.When, StartDate = Epoch, Iterations = 2000,
        });

        var byLevel = forecast.Percentiles.ToDictionary(p => p.Level, p => p.WorkingDays!.Value);
        Assert.True(byLevel[50] <= byLevel[85]);
        Assert.True(byLevel[85] <= byLevel[95]);
    }

    [Fact]
    public void Monte_carlo_how_many_counts_stories_by_target_date()
    {
        var input = new ForecastInput
        {
            RemainingStories = 0,
            History = OnePerWeek(12),
            Mode = ForecastMode.HowMany,
            StartDate = Epoch,
            TargetDate = Epoch.AddDays(28), // 4 weeks
            Iterations = 500,
        };
        var forecaster = new MonteCarloForecaster(new SystemRandomSource(seed: 1));

        var forecast = forecaster.Forecast(input);

        // Constant 1/week over 4 weeks → exactly 4 stories at every confidence level.
        Assert.All(forecast.Percentiles, p => Assert.Equal(4, p.StoryCount));
    }

    [Fact]
    public void Forecast_with_no_resolved_history_is_low_confidence_with_no_percentiles()
    {
        var noHistory = new List<FlowSample>
        {
            new() { Key = IssueKey.Parse("PR-1"), Summary = "unresolved" },
        };
        var forecaster = new MonteCarloForecaster(new SystemRandomSource(seed: 1));

        var forecast = forecaster.Forecast(new ForecastInput
        {
            RemainingStories = 3, History = noHistory, Mode = ForecastMode.When, StartDate = Epoch,
        });

        Assert.Empty(forecast.Percentiles);
        Assert.True(forecast.LowConfidence);
        Assert.NotEmpty(forecast.Caveats);
    }

    [Fact]
    public void Throughput_forecaster_divides_remaining_by_mean_throughput()
    {
        var forecast = new ThroughputForecaster().Forecast(new ForecastInput
        {
            RemainingStories = 5, History = OnePerWeek(12), Mode = ForecastMode.When, StartDate = Epoch,
        });

        var p = Assert.Single(forecast.Percentiles);
        Assert.Equal(25.0, p.WorkingDays); // 5 / 1 per week = 5 weeks = 25 working days
        Assert.Equal(1.0, forecast.ThroughputPerWeek);
    }

    [Theory]
    [InlineData(0.5, 1)]
    [InlineData(1.0, 1)]
    [InlineData(2.0, 2)]
    [InlineData(2.5, 2)]
    [InlineData(3.0, 3)]
    [InlineData(8.0, 3)]
    public void Point_estimator_maps_days_to_one_to_three(double days, int expected) =>
        Assert.Equal(expected, new CycleTimePointEstimator().PointsFromDays(days));

    [Fact]
    public void Point_estimator_caps_too_big_stories_at_three()
    {
        var story = new Story { Id = "S1", Title = "huge", SizeFlag = SizeFlag.TooBig };

        Assert.Equal(3, new CycleTimePointEstimator().EstimateStoryPoints(story, OnePerWeek(3)));
    }
}
