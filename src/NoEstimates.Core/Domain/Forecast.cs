namespace NoEstimates.Core.Domain;

/// <summary>What a forecast answers: a delivery date for all stories, or a count by a target date.</summary>
public enum ForecastMode
{
    /// <summary>"When will the remaining stories be done?"</summary>
    When = 0,

    /// <summary>"How many stories can be done by the target date?"</summary>
    HowMany = 1,
}

/// <summary>A single confidence point in a forecast (e.g. P85 → 18 working days / a date).</summary>
public sealed record ForecastPercentile
{
    /// <summary>Confidence level in [0, 100], e.g. 50, 85, 95.</summary>
    public required int Level { get; init; }

    /// <summary>Working days to completion (When mode). Null in HowMany mode.</summary>
    public double? WorkingDays { get; init; }

    /// <summary>Projected completion date (When mode), when an anchor date was supplied.</summary>
    public DateTimeOffset? Date { get; init; }

    /// <summary>Stories deliverable by the target date (HowMany mode). Null in When mode.</summary>
    public int? StoryCount { get; init; }
}

/// <summary>
/// An empirical, probabilistic delivery forecast — never an hour estimate. Produced from story-count
/// throughput and a Monte Carlo bootstrap over similar past work. Carries data-quality caveats so the
/// host agent presents ranges with appropriate humility.
/// </summary>
public sealed record Forecast
{
    public required ForecastMode Mode { get; init; }

    public int RemainingStoryCount { get; init; }

    /// <summary>Number of historical samples the forecast was built from.</summary>
    public int SampleSize { get; init; }

    /// <summary>Throughput used (stories per week), when applicable.</summary>
    public double? ThroughputPerWeek { get; init; }

    public IReadOnlyList<ForecastPercentile> Percentiles { get; init; } = [];

    /// <summary>True when history is too sparse / too noisy to be confident (n &lt; ~10 or high variance).</summary>
    public bool LowConfidence { get; init; }

    public IReadOnlyList<string> Caveats { get; init; } = [];

    public DateTimeOffset GeneratedAt { get; init; }
}
