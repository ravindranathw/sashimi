namespace NoEstimates.Core.Forecasting;

/// <summary>
/// Where a sprint likely cuts off: how many sliced stories the team can complete in one sprint at its
/// recent throughput. A safe commit (P85), a coin-flip likely (P50), and an optimistic stretch (P15),
/// derived by bootstrapping the sprint-length window over recent weekly throughput. This is what tells you
/// which stories to forecast next — not the whole epic.
/// </summary>
public sealed record SprintCutLine
{
    public int SprintLengthWeeks { get; init; }

    /// <summary>Stories you can commit to with ~85% confidence (the P15 of the count distribution).</summary>
    public int CommitStories { get; init; }

    /// <summary>Coin-flip likely stories (P50).</summary>
    public int LikelyStories { get; init; }

    /// <summary>Optimistic stretch (P85 of the count distribution).</summary>
    public int StretchStories { get; init; }

    public bool LowConfidence { get; init; }

    public required string Summary { get; init; }
}

/// <summary>
/// Computes the <see cref="SprintCutLine"/> by resampling the team's recent weekly throughput across a
/// sprint-length window. Deterministic under a seeded <see cref="IRandomSource"/>.
/// </summary>
public sealed class SprintCutLineForecaster
{
    private readonly IRandomSource _random;

    public SprintCutLineForecaster(IRandomSource random) =>
        _random = random ?? throw new ArgumentNullException(nameof(random));

    public SprintCutLine Compute(ThroughputProfile throughput, int sprintLengthWeeks = 2, int iterations = 10_000)
    {
        ArgumentNullException.ThrowIfNull(throughput);
        var weeks = Math.Max(1, sprintLengthWeeks);

        if (!throughput.HasThroughput)
        {
            return new SprintCutLine
            {
                SprintLengthWeeks = weeks,
                LowConfidence = true,
                Summary = "No recent throughput — a sprint cut-line can't be computed. Gather flow history first.",
            };
        }

        var weekly = throughput.WeeklyThroughput;
        var trials = Math.Max(1, iterations);
        var counts = new int[trials];
        for (var i = 0; i < trials; i++)
        {
            var total = 0;
            for (var w = 0; w < weeks; w++)
            {
                total += weekly[_random.Next(weekly.Count)];
            }

            counts[i] = total;
        }

        Array.Sort(counts);

        // "At least X" ⇒ higher confidence is the LOWER count. Commit = P85-safe = 15th percentile.
        var commit = Percentile(counts, 15);
        var likely = Percentile(counts, 50);
        var stretch = Percentile(counts, 85);
        var lowConfidence = throughput.Bursty
            || throughput.Sufficiency != DataSufficiency.Sufficient
            || commit == 0;

        return new SprintCutLine
        {
            SprintLengthWeeks = weeks,
            CommitStories = commit,
            LikelyStories = likely,
            StretchStories = stretch,
            LowConfidence = lowConfidence,
            Summary = BuildSummary(weeks, commit, likely, stretch, throughput.Bursty),
        };
    }

    private static string BuildSummary(int weeks, int commit, int likely, int stretch, bool bursty)
    {
        if (commit == 0)
        {
            var tail = bursty
                ? " Throughput is too bursty to promise even one story per sprint — forecast at the release horizon instead."
                : " Recent throughput won't reliably deliver a full story per sprint.";
            return $"A {weeks}-week sprint holds ~{likely} story(ies) on a coin-flip (P50), but the safe (P85) " +
                   $"commitment is 0." + tail;
        }

        return $"A {weeks}-week sprint holds ~{likely} story(ies) (P50); commit {commit} safely (P85), " +
               $"stretch {stretch} (optimistic).";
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
