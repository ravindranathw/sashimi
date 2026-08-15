using Sashimi.Core.Domain;
using Sashimi.Core.Persistence;
using Sashimi.Core.Slicing;

namespace Sashimi.Mcp;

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

    /// <summary>"Poor" flags a ticket too thin to slice from; see <see cref="ContextGaps"/>.</summary>
    public string? ContextQuality { get; init; }

    public IReadOnlyList<string> ContextGaps { get; init; } = [];

    public string? Summary { get; init; }

    public int SimilarWorkCount { get; init; }

    public int RepoCount { get; init; }

    public IReadOnlyList<StoryView> Stories { get; init; } = [];

    public IReadOnlyList<QuestionView> Questions { get; init; } = [];

    public ForecastView? Forecast { get; init; }

    /// <summary>The team's recent-window throughput + data-sufficiency verdict behind the forecast.</summary>
    public ThroughputView? Throughput { get; init; }

    /// <summary>How the bottom-up and reference-class scopes were reconciled; <see cref="ReconciliationView.FlagForHuman"/> asks for review.</summary>
    public ReconciliationView? Reconciliation { get; init; }

    /// <summary>Where a sprint likely cuts off at the team's recent throughput.</summary>
    public SprintCutLineView? SprintCutLine { get; init; }

    public static StateView FromState(EpicState s) => new()
    {
        EpicKey = s.EpicKey.Value,
        Phase = s.Phase.ToString(),
        NextAction = s.NextAction,
        EstimatesMode = s.EstimatesMode,
        Complexity = s.Complexity,
        ContextQuality = s.ContextQuality == Core.Slicing.ContextQuality.Unknown ? null : s.ContextQuality.ToString(),
        ContextGaps = s.ContextGaps,
        Summary = s.Ticket?.Summary,
        SimilarWorkCount = s.SimilarWork.Count,
        RepoCount = s.Repos.Count,
        Stories = s.Stories.Select(st => new StoryView
        {
            Id = st.Id,
            Title = st.Title,
            Intent = st.Intent,
            SizeFlag = st.SizeFlag.ToString(),
            GroundedIn = st.GroundedIn == StoryGrounding.Unspecified ? null : st.GroundedIn.ToString(),
            Points = st.Points,
            Accepted = st.Accepted,
            SplitSuggestions = st.SplitSuggestions,
            LooksLayerOnly = st.LooksLayerOnly,
            Layer = st.Layer,
            SizeFlagAcknowledged = st.SizeFlagAcknowledged,
            LayerOnlyAcknowledged = st.LayerOnlyAcknowledged,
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
        Forecast = ToForecastView(s.Forecast),
        Throughput = s.Throughput is { } t ? new ThroughputView
        {
            MeanPerWeek = t.MeanPerWeek,
            SampleCount = t.SampleCount,
            WindowDays = t.WindowDays,
            Sufficiency = t.Sufficiency.ToString(),
            Bursty = t.Bursty,
            Notes = t.Notes,
        } : null,
        Reconciliation = s.Reconciliation is { } r ? new ReconciliationView
        {
            BottomUpCount = r.BottomUpCount,
            ReferenceClassMedian = r.ReferenceClassMedian,
            ReferenceClassSize = r.ReferenceClassSize,
            ReconciledScope = r.ReconciledAnchor,
            Diverges = r.Diverges,
            Ratio = r.Ratio,
            FlagForHuman = r.FlagForHuman,
            Summary = r.Summary,
        } : null,
        SprintCutLine = s.SprintCutLine is { } c ? new SprintCutLineView
        {
            SprintLengthWeeks = c.SprintLengthWeeks,
            CommitStories = c.CommitStories,
            LikelyStories = c.LikelyStories,
            StretchStories = c.StretchStories,
            LowConfidence = c.LowConfidence,
            Summary = c.Summary,
        } : null,
    };

    private static ForecastView? ToForecastView(Core.Domain.Forecast? f) => f is null ? null : new ForecastView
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
    };
}

public sealed record StoryView
{
    public required string Id { get; init; }

    public required string Title { get; init; }

    public string? Intent { get; init; }

    public string SizeFlag { get; init; } = "";

    /// <summary>What grounded the slice; "GeneralKnowledge" marks a guess a human should verify.</summary>
    public string? GroundedIn { get; init; }

    public int? Points { get; init; }

    public bool Accepted { get; init; }

    public IReadOnlyList<string> SplitSuggestions { get; init; } = [];

    /// <summary>True when the title/intent names only one architecture layer rather than a cross-layer,
    /// customer-observable capability — the horizontal-slice anti-pattern. Non-blocking.</summary>
    public bool LooksLayerOnly { get; init; }

    /// <summary>Which layer was named, when <see cref="LooksLayerOnly"/> is true (e.g. "API", "UI").</summary>
    public string? Layer { get; init; }

    /// <summary>True once a human has confirmed the size flag is fine as-is — the next-action nudge for
    /// it stops repeating.</summary>
    public bool SizeFlagAcknowledged { get; init; }

    /// <summary>Same as <see cref="SizeFlagAcknowledged"/>, but for <see cref="LooksLayerOnly"/>.</summary>
    public bool LayerOnlyAcknowledged { get; init; }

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

public sealed record ThroughputView
{
    public double MeanPerWeek { get; init; }

    public int SampleCount { get; init; }

    public int WindowDays { get; init; }

    /// <summary>"Sufficient", "NewTeamSparse", or "Insufficient".</summary>
    public string Sufficiency { get; init; } = "";

    /// <summary>True when the rate is dominated by idle weeks / spikes — sprint commitment is unsafe.</summary>
    public bool Bursty { get; init; }

    public IReadOnlyList<string> Notes { get; init; } = [];
}

public sealed record ReconciliationView
{
    public int BottomUpCount { get; init; }

    public int? ReferenceClassMedian { get; init; }

    public int ReferenceClassSize { get; init; }

    /// <summary>The reconciled central scope the single forecast was built around.</summary>
    public int ReconciledScope { get; init; }

    public bool Diverges { get; init; }

    public double? Ratio { get; init; }

    /// <summary>True when the two views disagree enough that a human should confirm the scope.</summary>
    public bool FlagForHuman { get; init; }

    public string Summary { get; init; } = "";
}

/// <summary>
/// A single ticket fetched for use as an explicit reference (see sashimi_get_reference_ticket) —
/// distinct from <see cref="StateView"/>, which projects an in-progress planning run.
/// </summary>
public sealed record TicketView
{
    public required string Key { get; init; }

    public required string Summary { get; init; }

    /// <summary>Full description text; acceptance criteria is typically embedded here as prose.</summary>
    public string? Description { get; init; }

    public string Status { get; init; } = "";

    public bool IsResolved { get; init; }

    public IReadOnlyList<string> Labels { get; init; } = [];

    public IReadOnlyList<string> Components { get; init; } = [];

    public static TicketView FromTicket(Ticket t) => new()
    {
        Key = t.Key.Value,
        Summary = t.Summary,
        Description = t.Description,
        Status = t.Status,
        IsResolved = t.IsResolved,
        Labels = t.Labels,
        Components = t.Components,
    };
}

public sealed record SprintCutLineView
{
    public int SprintLengthWeeks { get; init; }

    public int CommitStories { get; init; }

    public int LikelyStories { get; init; }

    public int StretchStories { get; init; }

    public bool LowConfidence { get; init; }

    public string Summary { get; init; } = "";
}
