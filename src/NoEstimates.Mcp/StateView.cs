using NoEstimates.Core.Persistence;

namespace NoEstimates.Mcp;

/// <summary>
/// Compact, primitives-only projection of <see cref="EpicState"/> returned by tools, so the host LLM
/// can read the phase and drive the next step. Contains no hour fields — by design.
/// </summary>
public sealed record StateView
{
    public required string EpicKey { get; init; }

    public required string Phase { get; init; }

    public required string NextAction { get; init; }

    public bool EstimatesMode { get; init; }

    public string? Complexity { get; init; }

    public string? Summary { get; init; }

    public int SimilarWorkCount { get; init; }

    public int RepoCount { get; init; }

    public IReadOnlyList<StoryView> Stories { get; init; } = [];

    public IReadOnlyList<QuestionView> Questions { get; init; } = [];

    public ForecastView? Forecast { get; init; }

    public static StateView FromState(EpicState s) => new()
    {
        EpicKey = s.EpicKey.Value,
        Phase = s.Phase.ToString(),
        NextAction = s.NextAction,
        EstimatesMode = s.EstimatesMode,
        Complexity = s.Complexity,
        Summary = s.Ticket?.Summary,
        SimilarWorkCount = s.SimilarWork.Count,
        RepoCount = s.Repos.Count,
        Stories = s.Stories.Select(st => new StoryView
        {
            Id = st.Id,
            Title = st.Title,
            Intent = st.Intent,
            SizeFlag = st.SizeFlag.ToString(),
            Points = st.Points,
            Accepted = st.Accepted,
            SplitSuggestions = st.SplitSuggestions,
            AcceptanceCriteria = st.AcceptanceCriteria
                .Select(ac => new CriterionView { Id = ac.Id, Text = ac.Text, Status = ac.Status.ToString(), VerifiedBy = ac.VerifiedBy })
                .ToList(),
        }).ToList(),
        Questions = s.Questions.Select(q => new QuestionView
        {
            Id = q.Id,
            Question = q.Question,
            StoryId = q.StoryId,
            Resolved = q.Resolved,
            Answer = q.Answer,
            RelayMessage = q.RelayMessage,
            CandidateExperts = q.CandidateExperts.Select(e => $"{e.Name} ({e.Reason})").ToList(),
        }).ToList(),
        Forecast = s.Forecast is { } f ? new ForecastView
        {
            Mode = f.Mode.ToString(),
            RemainingStories = f.RemainingStoryCount,
            ThroughputPerWeek = f.ThroughputPerWeek,
            SampleSize = f.SampleSize,
            LowConfidence = f.LowConfidence,
            Caveats = f.Caveats,
            Percentiles = f.Percentiles.Select(p => new PercentileView
            {
                Level = p.Level,
                WorkingDays = p.WorkingDays,
                Date = p.Date?.ToString("yyyy-MM-dd"),
                StoryCount = p.StoryCount,
            }).ToList(),
        } : null,
    };
}

public sealed record StoryView
{
    public required string Id { get; init; }

    public required string Title { get; init; }

    public string? Intent { get; init; }

    public string SizeFlag { get; init; } = "";

    public int? Points { get; init; }

    public bool Accepted { get; init; }

    public IReadOnlyList<string> SplitSuggestions { get; init; } = [];

    public IReadOnlyList<CriterionView> AcceptanceCriteria { get; init; } = [];
}

public sealed record CriterionView
{
    public required string Id { get; init; }

    public required string Text { get; init; }

    public string Status { get; init; } = "";

    public string? VerifiedBy { get; init; }
}

public sealed record QuestionView
{
    public required string Id { get; init; }

    public required string Question { get; init; }

    public string? StoryId { get; init; }

    public bool Resolved { get; init; }

    public string? Answer { get; init; }

    public string? RelayMessage { get; init; }

    public IReadOnlyList<string> CandidateExperts { get; init; } = [];
}

public sealed record ForecastView
{
    public string Mode { get; init; } = "";

    public int RemainingStories { get; init; }

    public double? ThroughputPerWeek { get; init; }

    public int SampleSize { get; init; }

    public bool LowConfidence { get; init; }

    public IReadOnlyList<PercentileView> Percentiles { get; init; } = [];

    public IReadOnlyList<string> Caveats { get; init; } = [];
}

public sealed record PercentileView
{
    public int Level { get; init; }

    public double? WorkingDays { get; init; }

    public string? Date { get; init; }

    public int? StoryCount { get; init; }
}
