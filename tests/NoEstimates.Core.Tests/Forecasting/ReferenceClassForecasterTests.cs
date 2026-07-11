using NoEstimates.Core.Domain;
using NoEstimates.Core.Forecasting;

namespace NoEstimates.Core.Tests.Forecasting;

public class ReferenceClassForecasterTests
{
    private static readonly DateTimeOffset Epoch = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Throughput history of exactly one resolved story per week for <paramref name="weeks"/> weeks.</summary>
    private static List<FlowSample> OnePerWeek(int weeks) =>
        Enumerable.Range(0, weeks)
            .Select(i => new FlowSample
            {
                Key = IssueKey.Parse($"HIST-{i + 1}"),
                Summary = $"h{i}",
                Resolved = Epoch.AddDays(i * 7),
            })
            .ToList();

    private static IReadOnlyList<EpicOutcome> Epics(params int[] storyCounts) =>
        storyCounts.Select((c, i) => new EpicOutcome
        {
            Key = IssueKey.Parse($"PROJ-{i + 1}"),
            Summary = $"epic {i}",
            StoryCount = c,
        }).ToList();

    [Fact]
    public void Bootstraps_scope_from_the_reference_class_through_throughput()
    {
        // Every comparable epic delivered 5 stories, and throughput is a steady 1/week → always 5 weeks.
        var forecast = new ReferenceClassForecaster(new SystemRandomSource(seed: 1))
            .Forecast(Epics(5, 5, 5, 5, 5), OnePerWeek(12), Epoch, iterations: 500);

        Assert.Equal(5, forecast.SampleSize);
        Assert.Equal(5, forecast.RemainingStoryCount); // median reference story count
        Assert.All(forecast.Percentiles, p => Assert.Equal(25.0, p.WorkingDays)); // 5 weeks * 5 working days
    }

    [Fact]
    public void Wider_reference_scope_pushes_later_percentiles_out()
    {
        // Scope varies 2..10 stories; at 1/week the P95 (a bigger epic) must sit past the P50.
        var forecast = new ReferenceClassForecaster(new SystemRandomSource(seed: 7))
            .Forecast(Epics(2, 4, 6, 8, 10), OnePerWeek(12), Epoch, iterations: 5000);

        var byLevel = forecast.Percentiles.ToDictionary(p => p.Level, p => p.WorkingDays!.Value);
        Assert.True(byLevel[50] <= byLevel[85]);
        Assert.True(byLevel[85] <= byLevel[95]);
        Assert.Contains(forecast.Caveats, c => c.Contains("2–10 stories", StringComparison.Ordinal));
    }

    [Fact]
    public void No_comparable_epics_is_low_confidence_with_no_percentiles()
    {
        var forecast = new ReferenceClassForecaster(new SystemRandomSource(seed: 1))
            .Forecast([], OnePerWeek(12));

        Assert.Empty(forecast.Percentiles);
        Assert.True(forecast.LowConfidence);
        Assert.Contains(forecast.Caveats, c => c.Contains("No comparable", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void No_throughput_history_cannot_project_a_pace()
    {
        var forecast = new ReferenceClassForecaster(new SystemRandomSource(seed: 1))
            .Forecast(Epics(3, 5, 8), throughputHistory: []);

        Assert.Empty(forecast.Percentiles);
        Assert.True(forecast.LowConfidence);
        Assert.Contains(forecast.Caveats, c => c.Contains("throughput", StringComparison.OrdinalIgnoreCase));
    }
}
