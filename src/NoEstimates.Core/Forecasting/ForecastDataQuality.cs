using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Forecasting;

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
