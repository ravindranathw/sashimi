using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Forecasting;

/// <summary>How much recent history we had to work with — surfaced in the plan so a human sees it.</summary>
public enum DataSufficiency
{
    /// <summary>Enough recent resolved work (≥ ~3 months span and enough samples) to trust the rate.</summary>
    Sufficient,

    /// <summary>Thin history (&lt; ~2 months) — likely a new team; using all available data as the current rate.</summary>
    NewTeamSparse,

    /// <summary>Effectively no usable resolved history — no empirical throughput can be derived.</summary>
    Insufficient,
}

/// <summary>
/// The team's empirical delivery rate over a recent trailing window (the "check do I have enough data"
/// step). Carries the weekly throughput distribution (idle weeks included, so burstiness is visible), a
/// data-sufficiency verdict, and human-facing notes the plan surfaces. Never an estimate — only observed
/// resolution flow.
/// </summary>
public sealed record ThroughputProfile
{
    /// <summary>Resolutions per consecutive week across the window, idle weeks included.</summary>
    public IReadOnlyList<int> WeeklyThroughput { get; init; } = [];

    public double MeanPerWeek { get; init; }

    /// <summary>Resolved items that fell inside the window.</summary>
    public int SampleCount { get; init; }

    /// <summary>The trailing window actually used, in days.</summary>
    public int WindowDays { get; init; }

    /// <summary>Full span of resolved history available, in days (before windowing).</summary>
    public int HistoryDays { get; init; }

    public DataSufficiency Sufficiency { get; init; }

    /// <summary>True when the rate is dominated by idle weeks / spikes — sprint-level commitment is unsafe.</summary>
    public bool Bursty { get; init; }

    public double ZeroWeekFraction { get; init; }

    /// <summary>
    /// Multiplier the delivery forecaster applies to widen the upper tail (P85/P95) when the sample is thin
    /// (fewer than <see cref="TeamThroughputAnalyzer.MinSamples"/> resolved items in the window): 1.0 when
    /// the sample is adequate, rising toward <see cref="TeamThroughputAnalyzer.MaxSampleWiden"/> as it
    /// shrinks. A bootstrap over few observations understates real spread, so a small sample must produce a
    /// wider, more honest range rather than false precision. Only ever pushes dates later, never earlier.
    /// </summary>
    public double SampleWidenFactor { get; init; } = 1.0;

    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>True when there is a usable (non-empty, non-zero) throughput distribution to forecast from.</summary>
    public bool HasThroughput => WeeklyThroughput.Count > 0 && MeanPerWeek > 0;
}

/// <summary>
/// Measures the team's <em>current</em> throughput from a trailing 3–6 month window of resolved work — the
/// first gate of the method: "do I have enough data?". With little history it degrades to using all
/// available data (flagged as a new team) rather than fabricating a window. Deterministic and pure.
/// </summary>
public static class TeamThroughputAnalyzer
{
    private const double DaysPerWeek = 7.0;

    /// <summary>Preferred trailing window: ~6 months.</summary>
    public const int PreferredWindowDays = 183;

    /// <summary>Below this much total history we treat the team as new and use everything we have.</summary>
    public const int NewTeamThresholdDays = 60;

    /// <summary>Aim for at least this many samples in the window before calling the rate reliable.</summary>
    public const int MinSamples = 10;

    /// <summary>
    /// Cap on how much a thin sample widens the delivery forecast's upper tail — reached as the sample
    /// approaches zero. At <see cref="MinSamples"/> or more the factor is 1.0 (no widening).
    /// </summary>
    public const double MaxSampleWiden = 2.0;

    /// <summary>At or above this fraction of idle weeks the distribution is called bursty.</summary>
    public const double BurstyZeroWeekFraction = 0.4;

    /// <summary>Flag the data as stale when the newest resolution is older than this relative to <c>asOf</c>.</summary>
    public const int StaleAfterDays = 14;

    public static ThroughputProfile Analyze(
        IReadOnlyList<FlowSample> history,
        DateTimeOffset asOf,
        int preferredWindowDays = PreferredWindowDays)
    {
        ArgumentNullException.ThrowIfNull(history);

        var resolved = history
            .Where(h => h.Resolved is not null)
            .Select(h => h.Resolved!.Value)
            .OrderBy(d => d)
            .ToList();

        if (resolved.Count == 0)
        {
            return new ThroughputProfile
            {
                Sufficiency = DataSufficiency.Insufficient,
                Notes = ["No resolved history — no empirical throughput. Gather comparable completed work first."],
            };
        }

        var first = resolved[0];
        var last = resolved[^1];
        var historyDays = (int)(last - first).TotalDays;
        var notes = new List<string>();

        // Anchor the window on the team's most recent activity, not wall-clock — a live team's last 6 months,
        // and for a historical benchmark the last 6 months of the dataset. Staleness vs asOf is noted separately.
        var newTeam = historyDays < NewTeamThresholdDays;
        var windowDays = newTeam ? Math.Max(historyDays, 7) : preferredWindowDays;
        var windowStart = last.AddDays(-windowDays);

        var inWindow = resolved.Where(d => d >= windowStart).ToList();
        var weekly = Bucketize(inWindow, windowStart, last);
        var mean = weekly.Count == 0 ? 0 : weekly.Average();
        var zeroFraction = weekly.Count == 0 ? 0 : (double)weekly.Count(w => w == 0) / weekly.Count;
        var bursty = weekly.Count > 0
            && (zeroFraction >= BurstyZeroWeekFraction || StdDev(weekly) > mean);

        var sufficiency = newTeam ? DataSufficiency.NewTeamSparse : DataSufficiency.Sufficient;

        if (newTeam)
        {
            notes.Add(
                $"Only {Months(historyDays):0.#} month(s) of history — treating this as a new team and using " +
                "all available data as the current throughput. Revisit once 3–6 months have accrued.");
        }
        else
        {
            notes.Add(
                $"Throughput measured over the trailing {Months(windowDays):0.#} month(s): " +
                $"{inWindow.Count} item(s) at {mean:0.00}/week.");
        }

        var sampleWiden = SampleWiden(inWindow.Count);
        if (inWindow.Count < MinSamples)
        {
            notes.Add($"Only {inWindow.Count} resolved item(s) in the window (aim for ≥{MinSamples}) — the " +
                      $"forecast's upper tail (P85/P95) is widened ×{sampleWiden:0.0#} to reflect the " +
                      "small-sample uncertainty, not a directional read.");
        }

        if (bursty)
        {
            notes.Add(
                $"Throughput is bursty — {weekly.Count(w => w == 0)} of {weekly.Count} recent weeks resolved " +
                "nothing. Sprint-level commitment is low-confidence; prefer the release horizon.");
        }

        var staleDays = (int)(asOf - last).TotalDays;
        if (staleDays > StaleAfterDays)
        {
            notes.Add(
                $"Most recent resolved work is {Months(staleDays):0.#} month(s) before now — the rate reflects " +
                "the team's last active period, not necessarily current capacity.");
        }

        return new ThroughputProfile
        {
            WeeklyThroughput = weekly,
            MeanPerWeek = Math.Round(mean, 2),
            SampleCount = inWindow.Count,
            WindowDays = windowDays,
            HistoryDays = historyDays,
            Sufficiency = sufficiency,
            Bursty = bursty,
            ZeroWeekFraction = Math.Round(zeroFraction, 2),
            SampleWidenFactor = sampleWiden,
            Notes = notes,
        };
    }

    /// <summary>
    /// How much to widen the forecast's upper tail for a thin sample: 1.0 at or above <see cref="MinSamples"/>,
    /// ramping linearly toward <see cref="MaxSampleWiden"/> as the sample shrinks to zero. A bootstrap over
    /// few observations can't see the true spread, so the range must be widened to stay honest.
    /// </summary>
    private static double SampleWiden(int sampleCount)
    {
        if (sampleCount >= MinSamples)
        {
            return 1.0;
        }

        var missing = (double)(MinSamples - sampleCount) / MinSamples; // 0 (at MinSamples) .. 1 (at zero)
        return Math.Round(1.0 + ((MaxSampleWiden - 1.0) * missing), 2);
    }

    /// <summary>Weekly resolution counts over the fixed [start, end] span, including leading/trailing idle weeks.</summary>
    private static IReadOnlyList<int> Bucketize(IReadOnlyList<DateTimeOffset> dates, DateTimeOffset start, DateTimeOffset end)
    {
        var weeks = (int)((end - start).TotalDays / DaysPerWeek) + 1;
        if (weeks <= 0)
        {
            return [];
        }

        var buckets = new int[weeks];
        foreach (var d in dates)
        {
            var w = (int)((d - start).TotalDays / DaysPerWeek);
            if (w >= 0 && w < weeks)
            {
                buckets[w]++;
            }
        }

        return buckets;
    }

    private static double StdDev(IReadOnlyList<int> weekly)
    {
        if (weekly.Count < 2)
        {
            return 0;
        }

        var mean = weekly.Average();
        return Math.Sqrt(weekly.Sum(v => (v - mean) * (v - mean)) / weekly.Count);
    }

    private static double Months(double days) => days / 30.4;
}
