using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Forecasting;

/// <summary>
/// The outside-view (reference-class) forecaster, kept strictly in #NoEstimates currency: story count and
/// throughput. Where the inside view trusts the stories <em>we</em> sliced, this bootstraps the scope from
/// how many stories comparable past epics <em>actually</em> turned out to need, then runs the same Monte
/// Carlo over observed weekly throughput. Each trial draws a comparable epic's real story count and
/// resamples weekly throughput until that many stories are done — so the forecast carries both the "how
/// big is this really" uncertainty (from the reference class) and the delivery-pace uncertainty (from
/// history). This is the Kahneman–Flyvbjerg outside view expressed the Duarte/Magennis way.
/// </summary>
public sealed class ReferenceClassForecaster
{
    private const double WorkingDaysPerWeek = 5.0;
    private const int MaxWeeksPerTrial = 5_200; // ~100 years — a runaway guard, never hit with real data

    /// <summary>Below this many comparable epics the class is too thin to read as anything but directional.</summary>
    public const int MinClassSize = 5;

    private readonly IRandomSource _random;

    public ReferenceClassForecaster(IRandomSource random) =>
        _random = random ?? throw new ArgumentNullException(nameof(random));

    public Forecast Forecast(
        IReadOnlyList<EpicOutcome> comparableEpics,
        IReadOnlyList<FlowSample> throughputHistory,
        DateTimeOffset? startDate = null,
        int iterations = 10_000,
        IReadOnlyList<int>? confidenceLevels = null)
    {
        ArgumentNullException.ThrowIfNull(comparableEpics);
        ArgumentNullException.ThrowIfNull(throughputHistory);

        var levels = confidenceLevels is { Count: > 0 } ? confidenceLevels : [50, 85, 95];

        var counts = comparableEpics.Select(e => e.StoryCount).Where(c => c > 0).ToList();
        var weekly = ThroughputCalculator.WeeklyThroughput(throughputHistory);

        if (counts.Count == 0 || weekly.Count == 0 || weekly.Sum() == 0)
        {
            return new Forecast
            {
                Mode = ForecastMode.When,
                SampleSize = counts.Count,
                LowConfidence = true,
                Caveats = counts.Count == 0
                    ? ["No comparable completed epics were found — the outside view is unavailable."]
                    : ["No throughput history — the outside view can't project a delivery pace."],
            };
        }

        var trials = Math.Max(1, iterations);
        var weeksToFinish = new int[trials];
        for (var i = 0; i < trials; i++)
        {
            // The scope itself is uncertain: draw how many stories a comparable epic really needed.
            var storyCount = counts[_random.Next(counts.Count)];

            var done = 0;
            var weeks = 0;
            while (done < storyCount && weeks < MaxWeeksPerTrial)
            {
                done += weekly[_random.Next(weekly.Count)];
                weeks++;
            }

            weeksToFinish[i] = weeks;
        }

        Array.Sort(weeksToFinish);
        var percentiles = levels
            .Select(level =>
            {
                var weeks = Percentile(weeksToFinish, level);
                return new ForecastPercentile
                {
                    Level = level,
                    WorkingDays = Math.Round(weeks * WorkingDaysPerWeek, 1),
                    Date = startDate?.AddDays(weeks * 7),
                };
            })
            .ToList();

        return new Forecast
        {
            Mode = ForecastMode.When,
            RemainingStoryCount = Median(counts),
            SampleSize = counts.Count,
            ThroughputPerWeek = Math.Round(ThroughputCalculator.MeanPerWeek(weekly), 2),
            Percentiles = percentiles,
            LowConfidence = counts.Count < MinClassSize || ForecastDataQuality.IsLowConfidence(weekly, throughputHistory.Count),
            Caveats = BuildCaveats(counts),
        };
    }

    /// <summary>The weeks value at the given confidence level from an ascending-sorted sample.</summary>
    private static int Percentile(int[] sortedAscending, int level)
    {
        if (sortedAscending.Length == 0)
        {
            return 0;
        }

        var rank = (int)Math.Ceiling(Math.Clamp(level, 0, 100) / 100.0 * sortedAscending.Length);
        return sortedAscending[Math.Clamp(rank - 1, 0, sortedAscending.Length - 1)];
    }

    private static int Median(IReadOnlyList<int> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        return sorted[sorted.Count / 2];
    }

    private static IReadOnlyList<string> BuildCaveats(IReadOnlyList<int> counts)
    {
        var min = counts.Min();
        var max = counts.Max();
        var caveats = new List<string>
        {
            $"Outside view: scope bootstrapped from {counts.Count} comparable past epic(s) that delivered " +
            $"{min}–{max} stories (median {Median(counts)}); throughput from your own history.",
        };

        if (counts.Count < MinClassSize)
        {
            caveats.Add(
                $"Only {counts.Count} comparable epic(s) — treat the outside view as directional, not a commitment.");
        }

        return caveats;
    }
}
