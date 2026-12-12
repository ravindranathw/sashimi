using Sashimi.Core.Domain;

namespace Sashimi.Core.Forecasting;

/// <summary>
/// The outcome of reconciling the inside view's scope (the stories we sliced, bottom-up) with the outside
/// view's scope (how many stories comparable epics actually needed). Anchored on the bottom-up count but
/// pulled toward — and widened by — the reference class when the two disagree, so the single forecast is
/// honest precisely when the lenses conflict.
/// </summary>
public sealed record ScopeReconciliation
{
    public int BottomUpCount { get; init; }

    public int? ReferenceClassMedian { get; init; }

    public int ReferenceClassSize { get; init; }

    /// <summary>The reconciled central scope the single Monte Carlo forecasts around.</summary>
    public int ReconciledAnchor { get; init; }

    public bool Diverges { get; init; }

    /// <summary>How far the two views' scopes differ (max/min, ≥ 1); null when there is no outside view.</summary>
    public double? Ratio { get; init; }

    /// <summary>Multiplier applied to the reference-class spread — 1 when they agree, larger when they diverge.</summary>
    public double WidenFactor { get; init; }

    /// <summary>True when the disagreement is large enough that a human should confirm the scope.</summary>
    public bool FlagForHuman { get; init; }

    public required string Summary { get; init; }
}

/// <summary>
/// Reconciles bottom-up (inside) and reference-class (outside) scope into one central estimate + a spread
/// multiplier, replacing the old "detect divergence and stop" behaviour with "blend into a single, honest,
/// wider-when-they-disagree forecast". Deterministic and pure.
/// </summary>
public static class ScopeReconciler
{
    /// <summary>At or above this scope ratio the two views are treated as diverging.</summary>
    public const double DivergeThreshold = 2.0;

    /// <summary>Cap on how much divergence widens the spread, so one outlier epic can't explode the range.</summary>
    public const double MaxWiden = 3.0;

    public static ScopeReconciliation Reconcile(int bottomUpCount, IReadOnlyList<int> referenceClassCounts)
    {
        ArgumentNullException.ThrowIfNull(referenceClassCounts);

        var counts = referenceClassCounts.Where(c => c > 0).OrderBy(c => c).ToList();

        if (counts.Count == 0 || bottomUpCount <= 0)
        {
            return new ScopeReconciliation
            {
                BottomUpCount = bottomUpCount,
                ReferenceClassSize = counts.Count,
                ReconciledAnchor = bottomUpCount,
                WidenFactor = 1.0,
                Summary = counts.Count == 0
                    ? "No comparable past epics — forecasting bottom-up from the sliced stories only " +
                      "(no outside view to cross-check scope)."
                    : "No stories sliced yet — nothing to forecast.",
            };
        }

        var median = counts[counts.Count / 2];
        var ratio = (double)Math.Max(bottomUpCount, median) / Math.Min(bottomUpCount, median);
        var diverges = ratio >= DivergeThreshold;

        // Agree → trust our slicing. Disagree → pull the centre toward the reference class (geometric mean)
        // and widen the spread, so the range reflects the genuine scope uncertainty.
        var anchor = diverges
            ? (int)Math.Round(Math.Sqrt((double)bottomUpCount * median), MidpointRounding.AwayFromZero)
            : bottomUpCount;
        var widen = diverges ? Math.Min(ratio, MaxWiden) : 1.0;

        return new ScopeReconciliation
        {
            BottomUpCount = bottomUpCount,
            ReferenceClassMedian = median,
            ReferenceClassSize = counts.Count,
            ReconciledAnchor = Math.Max(1, anchor),
            Diverges = diverges,
            Ratio = Math.Round(ratio, 2),
            WidenFactor = widen,
            FlagForHuman = diverges,
            Summary = BuildSummary(bottomUpCount, median, counts.Count, anchor, diverges, ratio),
        };
    }

    private static string BuildSummary(int n, int median, int classSize, int anchor, bool diverges, double ratio)
    {
        if (!diverges)
        {
            return $"Inside and outside views agree on scope (you sliced {n}; {classSize} comparable epic(s) " +
                   $"≈ {median}). Forecasting around {n} stories.";
        }

        return $"⚠ Scope disagreement ({ratio:0.0}×): you sliced {n}, but {classSize} comparable epic(s) " +
               $"actually needed ≈ {median}. Reconciled to ≈ {anchor} and widened the range. " +
               "A human should confirm the scope — the slices may under-cover the epic.";
    }
}

/// <summary>
/// The single, reconciled Monte Carlo the method calls for: one forecast that folds together scope
/// uncertainty (inside vs outside view, via <see cref="ScopeReconciler"/>) and delivery-pace uncertainty
/// (the team's recent weekly throughput). Each trial draws a plausible remaining-story count — centred on
/// the reconciled anchor, spread by the reference class — then resamples recent weekly throughput until
/// that many stories are done. Reports P50/P85/P95 working days / dates. Never hours.
/// </summary>
public sealed class ReconciledForecaster
{
    private const double WorkingDaysPerWeek = 5.0;
    private const int MaxWeeksPerTrial = 5_200;

    private readonly IRandomSource _random;

    public ReconciledForecaster(IRandomSource random) =>
        _random = random ?? throw new ArgumentNullException(nameof(random));

    public (Forecast Forecast, ScopeReconciliation Reconciliation) Forecast(
        int bottomUpCount,
        IReadOnlyList<int> referenceClassCounts,
        ThroughputProfile throughput,
        DateTimeOffset? startDate = null,
        int iterations = 10_000,
        IReadOnlyList<int>? confidenceLevels = null)
    {
        ArgumentNullException.ThrowIfNull(referenceClassCounts);
        ArgumentNullException.ThrowIfNull(throughput);

        var levels = confidenceLevels is { Count: > 0 } ? confidenceLevels : [50, 85, 95];
        var reconciliation = ScopeReconciler.Reconcile(bottomUpCount, referenceClassCounts);
        var weekly = throughput.WeeklyThroughput;

        if (!throughput.HasThroughput || weekly.Sum() == 0 || reconciliation.ReconciledAnchor <= 0)
        {
            var forecast = new Forecast
            {
                Mode = ForecastMode.When,
                RemainingStoryCount = reconciliation.ReconciledAnchor,
                SampleSize = throughput.SampleCount,
                ThroughputPerWeek = throughput.MeanPerWeek > 0 ? throughput.MeanPerWeek : null,
                Percentiles = [],
                LowConfidence = true,
                Caveats = Caveats(reconciliation, throughput,
                    "Not enough recent throughput to forecast a delivery pace."),
            };
            return (forecast, reconciliation);
        }

        var counts = referenceClassCounts.Where(c => c > 0).ToList();
        var median = reconciliation.ReferenceClassMedian;
        var trials = Math.Clamp(iterations, 1, MonteCarloForecaster.MaxIterations);
        var weeksToFinish = new int[trials];

        for (var i = 0; i < trials; i++)
        {
            var scope = DrawScope(reconciliation, counts, median);
            var done = 0;
            var weeks = 0;
            while (done < scope && weeks < MaxWeeksPerTrial)
            {
                done += weekly[_random.Next(weekly.Count)];
                weeks++;
            }

            weeksToFinish[i] = weeks;
        }

        Array.Sort(weeksToFinish);

        // A bootstrap over a thin sample under-represents the tail. Widen the upper percentiles away from the
        // P50 anchor by the sample-size factor so a small sample yields an honestly wider range. This only
        // ever pushes a date LATER (weeks below P50 keep a zero delta), never more optimistic.
        var medianWeeks = Percentile(weeksToFinish, 50);
        var widen = throughput.SampleWidenFactor;
        var percentiles = levels
            .Select(level =>
            {
                var weeks = Percentile(weeksToFinish, level);
                var widened = weeks + (int)Math.Round(
                    Math.Max(0, weeks - medianWeeks) * (widen - 1.0), MidpointRounding.AwayFromZero);
                return new ForecastPercentile
                {
                    Level = level,
                    WorkingDays = Math.Round(widened * WorkingDaysPerWeek, 1),
                    Date = startDate?.AddDays(widened * 7),
                };
            })
            .ToList();

        var result = new Forecast
        {
            Mode = ForecastMode.When,
            RemainingStoryCount = reconciliation.ReconciledAnchor,
            SampleSize = throughput.SampleCount,
            ThroughputPerWeek = throughput.MeanPerWeek,
            Percentiles = percentiles,
            LowConfidence = reconciliation.FlagForHuman || throughput.Bursty
                || throughput.Sufficiency != DataSufficiency.Sufficient
                || throughput.SampleWidenFactor > 1.0,
            Caveats = Caveats(reconciliation, throughput, null),
        };

        return (result, reconciliation);
    }

    /// <summary>
    /// Draws a plausible remaining-story count: the reconciled anchor scaled by a reference-class relative
    /// size (count/median), with the deviation from 1 stretched by the widen factor when the views diverged.
    /// Falls back to the anchor when there is no usable reference class.
    /// </summary>
    private int DrawScope(ScopeReconciliation reconciliation, IReadOnlyList<int> counts, int? median)
    {
        if (counts.Count == 0 || median is not { } m || m <= 0)
        {
            return reconciliation.ReconciledAnchor;
        }

        var drawn = counts[_random.Next(counts.Count)];
        var relative = (double)drawn / m;
        var widened = 1.0 + ((relative - 1.0) * reconciliation.WidenFactor);
        return Math.Max(1, (int)Math.Round(reconciliation.ReconciledAnchor * widened, MidpointRounding.AwayFromZero));
    }

    private static IReadOnlyList<string> Caveats(
        ScopeReconciliation reconciliation, ThroughputProfile throughput, string? leading)
    {
        var caveats = new List<string>();
        if (leading is not null)
        {
            caveats.Add(leading);
        }

        caveats.Add(reconciliation.Summary);
        caveats.AddRange(throughput.Notes);
        return caveats;
    }

    private static int Percentile(int[] sortedAscending, int level)
    {
        if (sortedAscending.Length == 0)
        {
            return 0;
        }

        var rank = (int)Math.Ceiling(Math.Clamp(level, 0, 100) / 100.0 * sortedAscending.Length);
        return sortedAscending[Math.Clamp(rank - 1, 0, sortedAscending.Length - 1)];
    }
}
