namespace NoEstimates.Core.Export;

/// <summary>
/// A flat, presentation-ready view of a plan, decoupled from <c>EpicState</c> so every exporter renders
/// the same shape. Built by <see cref="ReportModelBuilder"/>.
/// </summary>
public sealed record ReportModel
{
    public required string EpicKey { get; init; }

    public required string Title { get; init; }

    public string Phase { get; init; } = "";

    public bool EstimatesMode { get; init; }

    public string? Complexity { get; init; }

    public string? TicketDescription { get; init; }

    public int SimilarWorkCount { get; init; }

    public IReadOnlyList<ReportStory> Stories { get; init; } = [];

    public IReadOnlyList<ReportQuestion> Questions { get; init; } = [];

    public ReportForecast? Forecast { get; init; }

    public DateTimeOffset GeneratedAt { get; init; }
}

public sealed record ReportStory
{
    public required string Id { get; init; }

    public required string Title { get; init; }

    public string? Intent { get; init; }

    public string SizeFlag { get; init; } = "";

    /// <summary>What grounded the slice ("GeneralKnowledge" marks a guess); null when not recorded.</summary>
    public string? GroundedIn { get; init; }

    public int? Points { get; init; }

    public bool Accepted { get; init; }

    public IReadOnlyList<ReportCriterion> AcceptanceCriteria { get; init; } = [];

    public IReadOnlyList<string> SplitSuggestions { get; init; } = [];
}

public sealed record ReportCriterion
{
    public required string Id { get; init; }

    public required string Text { get; init; }

    public string Status { get; init; } = "";

    public string? VerifiedBy { get; init; }
}

public sealed record ReportQuestion
{
    public required string Id { get; init; }

    public required string Question { get; init; }

    public bool Resolved { get; init; }

    public string? Answer { get; init; }

    public string? RelayMessage { get; init; }

    public IReadOnlyList<string> CandidateExperts { get; init; } = [];
}

public sealed record ReportForecast
{
    public string Mode { get; init; } = "";

    public int RemainingStories { get; init; }

    public double? ThroughputPerWeek { get; init; }

    public int SampleSize { get; init; }

    public bool LowConfidence { get; init; }

    public IReadOnlyList<ReportPercentile> Percentiles { get; init; } = [];

    public IReadOnlyList<string> Caveats { get; init; } = [];
}

public sealed record ReportPercentile
{
    public int Level { get; init; }

    public double? WorkingDays { get; init; }

    public string? Date { get; init; }

    public int? StoryCount { get; init; }
}
