using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Forecasting;

/// <summary>
/// Derives weekly story-count throughput from resolved past work — the empirical basis for both the
/// throughput forecast (Duarte) and the Monte Carlo bootstrap. Idle weeks (zero resolutions within the
/// observed span) are kept, so the distribution reflects real flow, not just the busy weeks.
/// </summary>
public static class ThroughputCalculator
{
    private const double DaysPerWeek = 7.0;

    /// <summary>
    /// Throughput per consecutive week across the span of resolved work, including zero weeks. Empty
    /// when no sample has a resolution date.
    /// </summary>
    public static IReadOnlyList<int> WeeklyThroughput(IReadOnlyList<FlowSample> history)
    {
        ArgumentNullException.ThrowIfNull(history);

        var resolved = history
            .Where(h => h.Resolved is not null)
            .Select(h => h.Resolved!.Value)
            .OrderBy(d => d)
            .ToList();

        if (resolved.Count == 0)
        {
            return [];
        }

        var start = resolved[0];
        var lastWeek = (int)((resolved[^1] - start).TotalDays / DaysPerWeek);
        var weeks = new int[lastWeek + 1];
        foreach (var date in resolved)
        {
            var week = (int)((date - start).TotalDays / DaysPerWeek);
            weeks[week]++;
        }

        return weeks;
    }

    public static double MeanPerWeek(IReadOnlyList<int> weeklyThroughput) =>
        weeklyThroughput.Count == 0 ? 0 : weeklyThroughput.Average();

    public static double StdDev(IReadOnlyList<int> weeklyThroughput)
    {
        if (weeklyThroughput.Count < 2)
        {
            return 0;
        }

        var mean = weeklyThroughput.Average();
        var variance = weeklyThroughput.Sum(v => (v - mean) * (v - mean)) / weeklyThroughput.Count;
        return Math.Sqrt(variance);
    }
}
