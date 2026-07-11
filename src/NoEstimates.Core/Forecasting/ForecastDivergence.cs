using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Forecasting;

/// <summary>
/// The result of holding the inside-view and outside-view forecasts side by side. Convergence buys
/// confidence; divergence is the signal to stop and get a human's judgement before committing to a date.
/// </summary>
public sealed record ForecastDivergence
{
    /// <summary>True when the two views disagree by at least the configured threshold.</summary>
    public required bool Diverges { get; init; }

    /// <summary>How far apart the two views are, as max/min of their compared percentiles (≥ 1). Null if uncomparable.</summary>
    public double? Ratio { get; init; }

    public double? InsideViewWorkingDays { get; init; }

    public double? OutsideViewWorkingDays { get; init; }

    /// <summary>Confidence level the two views were compared at (e.g. 85).</summary>
    public int? ComparedLevel { get; init; }

    /// <summary>Human-facing message the host agent surfaces to the reviewer.</summary>
    public required string Summary { get; init; }
}

/// <summary>
/// Compares the inside view (throughput over sliced stories) against the outside view (reference-class
/// epic durations) and flags when they diverge enough that a single number would be dishonest. The tool's
/// job here is not to pick a winner or average them — it is to detect disagreement and hand it to a human.
/// </summary>
public static class ForecastComparer
{
    /// <summary>Views that differ by this factor or more (in either direction) are flagged as divergent.</summary>
    public const double DefaultThreshold = 2.0;

    /// <summary>Levels tried, in order, when choosing a shared level to compare the two views at.</summary>
    private static readonly int[] PreferredLevels = [85, 50, 95];

    public static ForecastDivergence Compare(
        Forecast insideView,
        Forecast outsideView,
        double threshold = DefaultThreshold)
    {
        ArgumentNullException.ThrowIfNull(insideView);
        ArgumentNullException.ThrowIfNull(outsideView);

        if (PickComparable(insideView, outsideView) is not { } pick)
        {
            return new ForecastDivergence
            {
                Diverges = false,
                Summary = "The two views share no comparable confidence level with usable estimates, so they " +
                          "can't be compared. Fall back to the view that produced a range.",
            };
        }

        var (insideDays, outsideDays, level) = pick;
        var ratio = Math.Max(insideDays, outsideDays) / Math.Min(insideDays, outsideDays);
        var diverges = ratio >= threshold;

        return new ForecastDivergence
        {
            Diverges = diverges,
            Ratio = Math.Round(ratio, 2),
            InsideViewWorkingDays = insideDays,
            OutsideViewWorkingDays = outsideDays,
            ComparedLevel = level,
            Summary = BuildSummary(diverges, ratio, level, insideDays, outsideDays, outsideView.SampleSize),
        };
    }

    /// <summary>
    /// Finds a confidence level both views report with a usable (&gt; 0) working-day figure, so the ratio
    /// compares like with like. Prefers P85, then P50/P95, then any other shared level.
    /// </summary>
    private static (double Inside, double Outside, int Level)? PickComparable(Forecast inside, Forecast outside)
    {
        var levels = PreferredLevels
            .Concat(inside.Percentiles.Select(p => p.Level))
            .Distinct();

        foreach (var level in levels)
        {
            var i = inside.Percentiles.FirstOrDefault(p => p.Level == level && p.WorkingDays > 0);
            var o = outside.Percentiles.FirstOrDefault(p => p.Level == level && p.WorkingDays > 0);
            if (i is not null && o is not null)
            {
                return (i.WorkingDays!.Value, o.WorkingDays!.Value, level);
            }
        }

        return null;
    }

    private static string BuildSummary(
        bool diverges, double ratio, int level, double insideDays, double outsideDays, int outsideSampleSize)
    {
        var inside = $"inside view P{level} ≈ {insideDays:0.#} working days (your slices / throughput)";
        var outside = $"outside view P{level} ≈ {outsideDays:0.#} working days " +
                      $"({outsideSampleSize} comparable past epic(s))";

        if (!diverges)
        {
            return $"Inside and outside views agree within {ratio:0.0}× — {inside}; {outside}. " +
                   "Higher confidence in the range.";
        }

        var direction = outsideDays > insideDays
            ? "The outside view is longer, which usually means the epic is under-sliced or carries " +
              "hidden integration/scope the slices miss."
            : "The inside view is longer, which can mean this epic is unusually well-understood, or the " +
              "reference class isn't representative.";

        return $"⚠ Inside and outside views disagree by {ratio:0.0}× — {inside}; {outside}. " +
               direction + " Review the reference epics before committing to a date.";
    }
}
