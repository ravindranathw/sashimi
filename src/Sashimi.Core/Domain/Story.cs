namespace Sashimi.Core.Domain;

/// <summary>How a story's size looks against the 1–3 day sashimi target.</summary>
public enum SizeFlag
{
    /// <summary>Not enough signal to judge (e.g. no comparable past work).</summary>
    Unknown = 0,

    /// <summary>Looks right-sized.</summary>
    Ok = 1,

    /// <summary>Likely too big — split it; see <see cref="Story.SplitSuggestions"/>.</summary>
    TooBig = 2,
}

/// <summary>What evidence grounded a proposed slice. General-knowledge slices are guesses that
/// deserve the most scrutiny in three-amigos review.</summary>
public enum StoryGrounding
{
    /// <summary>Provenance was not recorded.</summary>
    Unspecified = 0,

    /// <summary>Derived from the ticket's own description.</summary>
    TicketDescription = 1,

    /// <summary>Derived from similar past work in the backlog.</summary>
    SimilarWork = 2,

    /// <summary>Derived from the host agent's general domain knowledge — verify with a human.</summary>
    GeneralKnowledge = 3,

    /// <summary>Derived from the host agent searching the recorded repo(s) directly (structure, recent
    /// changes, existing patterns) — only set after the user opted into a deep repo dive.</summary>
    Codebase = 4,
}

/// <summary>
/// A candidate story sliced from the epic. Sized for consistency (≤1–3 days) rather than labelled
/// with hours. <see cref="Points"/> is populated only when estimates mode is on (1–3, never hours).
/// </summary>
public sealed record Story
{
    public required string Id { get; init; }

    public required string Title { get; init; }

    /// <summary>The user-value intent ("so that…") behind the story.</summary>
    public string? Intent { get; init; }

    public SizeFlag SizeFlag { get; init; } = SizeFlag.Unknown;

    /// <summary>What evidence grounded this slice, so reviewers know which stories are guesses.</summary>
    public StoryGrounding GroundedIn { get; init; }

    /// <summary>Suggested smaller stories when <see cref="SizeFlag"/> is <see cref="SizeFlag.TooBig"/>.</summary>
    public IReadOnlyList<string> SplitSuggestions { get; init; } = [];

    /// <summary>True when the title/intent names only one architecture layer (e.g. "the REST API", "the
    /// database schema") rather than a cross-layer, customer-observable capability — the horizontal-slice
    /// anti-pattern sashimi_slicing_rubric warns against. Heuristic and non-blocking: ask the human whether
    /// it's genuinely complete as-is or needs to pair with another layer to be end-to-end.</summary>
    public bool LooksLayerOnly { get; init; }

    /// <summary>Which architecture layer was named, when <see cref="LooksLayerOnly"/> is true (e.g. "API", "UI", "data", "service").</summary>
    public string? Layer { get; init; }

    /// <summary>True once a human has been asked about <see cref="SizeFlag"/> (too_big/unknown) and decided
    /// to keep the story as-is. Suppresses the repeat nudge in <see cref="Workflow.WorkflowTransitions"/> —
    /// without this, the same flag re-asks every turn even after the human already answered it. Reset to
    /// false whenever <see cref="Title"/>/<see cref="Intent"/> actually change, since new text deserves a
    /// fresh judgment rather than inheriting a stale dismissal.</summary>
    public bool SizeFlagAcknowledged { get; init; }

    /// <summary>Same as <see cref="SizeFlagAcknowledged"/>, but for <see cref="LooksLayerOnly"/>.</summary>
    public bool LayerOnlyAcknowledged { get; init; }

    public IReadOnlyList<AcceptanceCriterion> AcceptanceCriteria { get; init; } = [];

    /// <summary>Repositories relevant to this story, so a downstream coding agent knows where to look.</summary>
    public IReadOnlyList<Repo> Repos { get; init; } = [];

    /// <summary>Questions raised during refinement that are still unresolved — surfaced so a
    /// downstream coding agent asks the human rather than guesses.</summary>
    public IReadOnlyList<string> OpenQuestions { get; init; } = [];

    public bool Accepted { get; init; }

    /// <summary>1–3 points, assigned only in estimates mode. Never hours.</summary>
    public int? Points { get; init; }
}
