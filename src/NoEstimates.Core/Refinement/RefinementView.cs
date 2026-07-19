using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Refinement;

/// <summary>What each refinement action returns: the current session, a fresh readiness verdict, and
/// whether an existing session was resumed. The MCP tool phrases the user-facing next step from this.</summary>
public sealed record RefinementView
{
    public required RefinementSession Session { get; init; }

    public required ReadinessVerdict Readiness { get; init; }

    public bool Resumed { get; init; }
}

/// <summary>The outcome of finalizing a refinement session.</summary>
public sealed record FinalizeResult
{
    public required IssueKey Key { get; init; }

    public required RefinementKind Kind { get; init; }

    /// <summary>True when an epic was seeded into the slicing pipeline (the host continues with noestimates_*).</summary>
    public bool HandedToPipeline { get; init; }

    /// <summary>The finalized story (story kind only).</summary>
    public Story? Story { get; init; }

    /// <summary>The "As a … I want … so that …" narrative (story kind only).</summary>
    public string? Narrative { get; init; }

    public string NextAction { get; init; } = "";
}
