using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Forecasting;

/// <summary>
/// The central, non-probabilistic forecast (Duarte): remaining story count ÷ mean weekly throughput.
/// Reported as working days (5 per week). Used as the headline number and in the explanation; the
/// probabilistic spread comes from <see cref="MonteCarloForecaster"/>.
/// </summary>
public sealed class ThroughputForecaster : IForecaster
{
    private const double WorkingDaysPerWeek = 5.0;

    public Forecast Forecast(ForecastInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var weekly = ThroughputCalculator.WeeklyThroughput(input.History);
        var mean = ThroughputCalculator.MeanPerWeek(weekly);

        if (mean <= 0)
        {
            return ForecastDataQuality.Insufficient(input.Mode, input.RemainingStories, input.History.Count);
        }

        var weeksNeeded = input.RemainingStories / mean;
        var percentile = new ForecastPercentile
        {
            Level = 50,
            WorkingDays = Math.Round(weeksNeeded * WorkingDaysPerWeek, 1),
            Date = input.StartDate?.AddDays(weeksNeeded * 7),
        };

        return new Forecast
        {
            Mode = input.Mode,
            RemainingStoryCount = input.RemainingStories,
            SampleSize = input.History.Count,
            ThroughputPerWeek = Math.Round(mean, 2),
            Percentiles = [percentile],
            LowConfidence = ForecastDataQuality.IsLowConfidence(weekly, input.History.Count),
            Caveats = ForecastDataQuality.Caveats(weekly, input.History.Count),
        };
    }
}
