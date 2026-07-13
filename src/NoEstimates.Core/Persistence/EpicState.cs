using NoEstimates.Core.Domain;
using NoEstimates.Core.Forecasting;
using NoEstimates.Core.Slicing;
using NoEstimates.Core.Ticketing;
using NoEstimates.Core.Workflow;

namespace NoEstimates.Core.Persistence;

/// <summary>
/// The canonical, machine-readable state for one epic's planning run — the single source of truth
/// persisted to <c>epic.json</c>. The Markdown mirror and <c>phase.json</c> are regenerated from this.
/// Later milestones extend it with stories, questions, similar-work snapshot, and the forecast;
/// <see cref="SchemaVersion"/> guards forward evolution.
/// </summary>
public sealed record EpicState
{
    /// <summary>Bumped when the on-disk shape changes so old folders can be migrated/rejected.</summary>
    public int SchemaVersion { get; init; } = 1;

    public required IssueKey EpicKey { get; init; }

    public Phase Phase { get; init; } = Phase.Created;

    /// <summary>Opt-in: when true, the run may assign 1–3 points per story (never hours).</summary>
    public bool EstimatesMode { get; init; }

    /// <summary>"simple" or "needs_research" once assessed; null until then.</summary>
    public string? Complexity { get; init; }

    public string? ComplexityRationale { get; init; }

    /// <summary>Snapshot of the ticket as read from the tracker, so resume works offline.</summary>
    public Ticket? Ticket { get; init; }

    /// <summary>How much slicing context the ticket provides; Poor should trigger open questions first.</summary>
    public ContextQuality ContextQuality { get; init; }

    /// <summary>Human-readable gaps behind <see cref="ContextQuality"/> (e.g. "no description").</summary>
    public IReadOnlyList<string> ContextGaps { get; init; } = [];

    /// <summary>The criteria used for the last similar-work search (tracker-agnostic snapshot).</summary>
    public SimilarityCriteria? SimilarWorkCriteria { get; init; }

    /// <summary>Resolved similar past work, snapshotted for resume and used by the forecast.</summary>
    public IReadOnlyList<FlowSample> SimilarWork { get; init; } = [];

    /// <summary>Repositories the host agent may search and mine for git-history experts.</summary>
    public IReadOnlyList<Repo> Repos { get; init; } = [];

    /// <summary>The sliced stories with their acceptance criteria and (optional) points.</summary>
    public IReadOnlyList<Story> Stories { get; init; } = [];

    /// <summary>Open questions raised during planning, with recommended answers / candidate experts.</summary>
    public IReadOnlyList<OpenQuestion> Questions { get; init; } = [];

    /// <summary>The single reconciled empirical forecast (inside + outside view folded into one), once produced. Never hours.</summary>
    public Forecast? Forecast { get; init; }

    /// <summary>The team's recent-window throughput and data-sufficiency verdict behind the forecast; null until forecast.</summary>
    public ThroughputProfile? Throughput { get; init; }

    /// <summary>How the bottom-up (inside) and reference-class (outside) scopes were reconciled into one forecast.</summary>
    public ScopeReconciliation? Reconciliation { get; init; }

    /// <summary>Where a sprint likely cuts off at the team's recent throughput (which stories to forecast next).</summary>
    public SprintCutLine? SprintCutLine { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset UpdatedAt { get; init; }

    /// <summary>Guidance for the host agent's next step; derived from <see cref="Phase"/> on save.</summary>
    public string NextAction { get; init; } = "";
}
