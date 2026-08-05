using Sashimi.Core.Domain;

namespace Sashimi.Core.Forecasting;

/// <summary>
/// Shared data-quality judgements so forecasters present ranges with humility (Zuill) and never
/// fabricate confidence from sparse history.
/// </summary>
internal static class ForecastDataQuality
{
    private const int MinSamples = 10;
    private const int MinWeeks = 3;

    public static bool IsLowConfidence(IReadOnlyList<int> weekly, int sampleSize)
    {
        if (sampleSize < MinSamples || weekly.Count < MinWeeks)
        {
            return true;
        }

        var mean = ThroughputCalculator.MeanPerWeek(weekly);
        // High relative variance (std dev exceeds the mean) → noisy, treat as low confidence.
        return mean > 0 && ThroughputCalculator.StdDev(weekly) > mean;
    }

    public static IReadOnlyList<string> Caveats(IReadOnlyList<int> weekly, int sampleSize)
    {
        var caveats = new List<string>();
        if (sampleSize < MinSamples)
        {
            caveats.Add($"Only {sampleSize} similar past item(s); aim for ≥{MinSamples} for a reliable forecast.");
        }

        if (weekly.Count < MinWeeks)
        {
            caveats.Add($"History spans only {weekly.Count} week(s); throughput may be unrepresentative.");
        }

        var mean = ThroughputCalculator.MeanPerWeek(weekly);
        if (mean > 0 && ThroughputCalculator.StdDev(weekly) > mean)
        {
            caveats.Add("Throughput is highly variable week to week; treat the spread as wide.");
        }

        return caveats;
    }

    /// <summary>
    /// The caveat for epic-scope questions still open at forecast time. This is a different kind of doubt
    /// from a thin sample: more history can't fix it. The forecast's only input is the story COUNT, and an
    /// unanswered "is this one epic or two?" means the count itself may be wrong — so the range is
    /// provisional no matter how good the throughput data is.
    /// </summary>
    public static string ScopeQuestionCaveat(int unresolved) =>
        $"{unresolved} epic-scope question(s) still unresolved — the story count itself may be wrong, so " +
        "treat this range as provisional until they're answered.";

    public static Forecast Insufficient(ForecastMode mode, int remaining, int sampleSize) => new()
    {
        Mode = mode,
        RemainingStoryCount = remaining,
        SampleSize = sampleSize,
        Percentiles = [],
        LowConfidence = true,
        Caveats = ["Not enough resolved similar work to forecast. Broaden the search or gather more history."],
    };
}
