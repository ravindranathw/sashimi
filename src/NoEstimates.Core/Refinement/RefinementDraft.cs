using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Refinement;

/// <summary>Whether a refinement session is authoring an epic (feeds the slicing pipeline) or a
/// single user story (ends at a well-formed, INVEST-shaped story).</summary>
public enum RefinementKind
{
    Epic = 0,
    Story = 1,
}

/// <summary>Where the item being refined came from.</summary>
public enum RefinementOrigin
{
    /// <summary>Authored from scratch (a bare name); gets a locally-allocated DRAFT key.</summary>
    New = 0,

    /// <summary>Fetched from a tracker/backlog by its real key, then enriched.</summary>
    Existing = 1,
}

/// <summary>Lifecycle of a refinement session.</summary>
public enum RefinementStatus
{
    /// <summary>Still gathering context through the host-driven interview.</summary>
    Drafting = 0,

    /// <summary>Enough context captured — an epic has been handed to the pipeline, or a story finalized.</summary>
    Ready = 1,
}

/// <summary>One question the host asked the user and the answer captured, so the interview is resumable.</summary>
public sealed record QaEntry
{
    public required string Question { get; init; }

    public string? Answer { get; init; }
}

/// <summary>
/// The working document a refinement session builds up through conversation. Common fields apply to
/// both kinds; the epic- and story-specific blocks are populated per <see cref="Kind"/>. Purely data —
/// materialization into a <see cref="Ticket"/> / <see cref="Domain.Story"/> lives in
/// <see cref="RefinementMaterializer"/>, and readiness in <see cref="RefinementReadiness"/>.
/// </summary>
public sealed record RefinementDraft
{
    public required RefinementKind Kind { get; init; }

    public RefinementOrigin Origin { get; init; } = RefinementOrigin.New;

    public required IssueKey Key { get; init; }

    /// <summary>The working title / summary.</summary>
    public string Title { get; init; } = "";

    /// <summary>Free-text description the user supplied directly (merged into the composed description).</summary>
    public string? Description { get; init; }

    public IReadOnlyList<string> Labels { get; init; } = [];

    public IReadOnlyList<string> Components { get; init; } = [];

    /// <summary>The interview transcript, so a session can be resumed mid-conversation.</summary>
    public IReadOnlyList<QaEntry> QaLog { get; init; } = [];

    /// <summary>Repositories relevant to this item, so the host can search them and a downstream
    /// coding agent knows where to look. Recorded after asking the human — never guessed.</summary>
    public IReadOnlyList<Repo> Repos { get; init; } = [];

    /// <summary>Questions raised during the interview that are still unresolved — the human didn't
    /// know, or nothing relevant was found in the repo(s). Rides along into the finalized artifact so
    /// a downstream coding agent knows what to ask about instead of guessing.</summary>
    public IReadOnlyList<string> OpenQuestions { get; init; } = [];

    public RefinementStatus Status { get; init; } = RefinementStatus.Drafting;

    // --- Epic-specific ------------------------------------------------------------------------

    /// <summary>The outcome the epic exists to achieve ("so that…" at epic scale).</summary>
    public string? Goal { get; init; }

    /// <summary>Capabilities that are in scope.</summary>
    public IReadOnlyList<string> Scope { get; init; } = [];

    /// <summary>Explicitly out of scope — bounds the slicer.</summary>
    public IReadOnlyList<string> NonGoals { get; init; } = [];

    /// <summary>Known constraints (tech, compliance, sequencing).</summary>
    public IReadOnlyList<string> Constraints { get; init; } = [];

    // --- Story-specific -----------------------------------------------------------------------

    /// <summary>The parent epic this story belongs to, if any. Auto-detected from the tracker's
    /// Parent/Epic Link field when refining an existing ticket; otherwise supplied by the human via
    /// a patch once asked (see <see cref="RefinementReadiness"/>). Null is fine — refinement then
    /// falls back to searching the whole backlog for similar work, same as before this existed.</summary>
    public IssueKey? ParentKey { get; init; }

    /// <summary>The role in "As a &lt;role&gt;".</summary>
    public string? AsA { get; init; }

    /// <summary>The capability in "I want &lt;capability&gt;".</summary>
    public string? IWant { get; init; }

    /// <summary>The benefit in "so that &lt;benefit&gt;".</summary>
    public string? SoThat { get; init; }

    public IReadOnlyList<string> AcceptanceCriteria { get; init; } = [];
}
