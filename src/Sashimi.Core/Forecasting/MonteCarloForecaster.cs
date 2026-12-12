using Sashimi.Core.Domain;

namespace Sashimi.Core.Forecasting;

/// <summary>
/// Probabilistic forecast via a Monte Carlo bootstrap over observed weekly throughput. "When" mode
/// resamples weeks until the remaining stories are done and reports the distribution of elapsed weeks;
/// "HowMany" mode sums sampled weekly throughput across the window to the target date. Output is
/// P50/P85/P95 in working days / dates (When) or story counts (HowMany) — never hours.
/// </summary>
public sealed class MonteCarloForecaster : IForecaster
{
    /// <summary>Upper bound on simulation runs, since the number can come from an agent.</summary>
    public const int MaxIterations = 100_000;

    private const double WorkingDaysPerWeek = 5.0;
    private const int MaxWeeksPerTrial = 5_200; // ~100 years — a runaway guard, never hit with real data

    private readonly IRandomSource _random;

    public MonteCarloForecaster(IRandomSource random) =>
        _random = random ?? throw new ArgumentNullException(nameof(random));

    public Forecast Forecast(ForecastInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var weekly = ThroughputCalculator.WeeklyThroughput(input.History);
        if (weekly.Count == 0 || weekly.Sum() == 0)
        {
            return ForecastDataQuality.Insufficient(input.Mode, input.RemainingStories, input.History.Count);
        }

        var iterations = Math.Clamp(input.Iterations, 1, MaxIterations);
        var percentiles = input.Mode == ForecastMode.HowMany
            ? ForecastHowMany(input, weekly, iterations)
            : ForecastWhen(input, weekly, iterations);

        return new Forecast
        {
            Mode = input.Mode,
            RemainingStoryCount = input.RemainingStories,
            SampleSize = input.History.Count,
            ThroughputPerWeek = Math.Round(ThroughputCalculator.MeanPerWeek(weekly), 2),
            Percentiles = percentiles,
            LowConfidence = ForecastDataQuality.IsLowConfidence(weekly, input.History.Count),
            Caveats = ForecastDataQuality.Caveats(weekly, input.History.Count),
        };
    }

    private IReadOnlyList<ForecastPercentile> ForecastWhen(
        ForecastInput input, IReadOnlyList<int> weekly, int iterations)
    {
        var weeksToFinish = new int[iterations];
        for (var i = 0; i < iterations; i++)
        {
            var done = 0;
            var weeks = 0;
            while (done < input.RemainingStories && weeks < MaxWeeksPerTrial)
            {
                done += weekly[_random.Next(weekly.Count)];
                weeks++;
            }

            weeksToFinish[i] = weeks;
        }

        Array.Sort(weeksToFinish);
        return input.ConfidenceLevels
            .Select(level =>
            {
                var weeks = Percentile(weeksToFinish, level);
                return new ForecastPercentile
                {
                    Level = level,
                    WorkingDays = Math.Round(weeks * WorkingDaysPerWeek, 1),
                    Date = input.StartDate?.AddDays(weeks * 7),
                };
            })
            .ToList();
    }

    private IReadOnlyList<ForecastPercentile> ForecastHowMany(
        ForecastInput input, IReadOnlyList<int> weekly, int iterations)
    {
        var start = input.StartDate ?? throw new InvalidOperationException("HowMany mode needs a start date.");
        var target = input.TargetDate ?? throw new InvalidOperationException("HowMany mode needs a target date.");
        var weeksAvailable = Math.Max(0, (int)Math.Ceiling((target - start).TotalDays / 7.0));

        var counts = new int[iterations];
        for (var i = 0; i < iterations; i++)
        {
            var total = 0;
            for (var w = 0; w < weeksAvailable; w++)
            {
                total += weekly[_random.Next(weekly.Count)];
            }

            counts[i] = total;
        }

        Array.Sort(counts);
        return input.ConfidenceLevels
            .Select(level => new ForecastPercentile
            {
                Level = level,
                // For "how many", higher confidence = the count you'll *at least* hit, so invert.
                StoryCount = Percentile(counts, 100 - level),
            })
            .ToList();
    }

    /// <summary>The value at the given confidence level from an ascending-sorted sample.</summary>
    private static int Percentile(int[] sortedAscending, int level)
    {
        if (sortedAscending.Length == 0)
        {
            return 0;
        }

        var clampedLevel = Math.Clamp(level, 0, 100);
        var rank = (int)Math.Ceiling(clampedLevel / 100.0 * sortedAscending.Length);
        var index = Math.Clamp(rank - 1, 0, sortedAscending.Length - 1);
        return sortedAscending[index];
    }
}
