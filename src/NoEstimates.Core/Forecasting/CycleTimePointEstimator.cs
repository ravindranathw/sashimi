using NoEstimates.Core.Domain;
using NoEstimates.Core.Slicing;

namespace NoEstimates.Core.Forecasting;

/// <summary>
/// Opt-in estimate layer for orgs not ready to drop points. Maps the cycle time of similar past work
/// to a small 1–3 point value per story (≈1 day → 1, ≈2 → 2, ≈3 → 3). Points are a courtesy for org
/// compatibility; the forecast stays throughput-based. This type can produce points, but NEVER hours.
/// </summary>
public sealed class CycleTimePointEstimator
{
    private const int DefaultPoints = 2;

    /// <summary>Maps a cycle time in days to 1–3 points (clamped).</summary>
    public int PointsFromDays(double days)
    {
        if (days <= 1.5)
        {
            return 1;
        }

        return days <= 2.5 ? 2 : 3;
    }

    /// <summary>
    /// Points for a story, grounded in the median cycle time of similar work. A story already flagged
    /// too big gets the top of the band (it should really be split first).
    /// </summary>
    public int EstimateStoryPoints(Story story, IReadOnlyList<FlowSample> history)
    {
        ArgumentNullException.ThrowIfNull(story);

        if (story.SizeFlag == SizeFlag.TooBig)
        {
            return 3;
        }

        var median = StoryHeuristics.MedianCycleDays(history);
        return median is { } days ? PointsFromDays(days) : DefaultPoints;
    }
}
