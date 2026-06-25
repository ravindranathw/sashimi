namespace NoEstimates.Core.Workflow;

/// <summary>
/// The lifecycle phase of an epic as it moves through planning. The values are ordered to match the
/// linear #NoEstimates workflow; <see cref="WorkflowTransitions"/> defines which moves are legal
/// (including the three-amigos review self-loop and the optional points/export steps).
/// </summary>
public enum Phase
{
    /// <summary>State folder created, but the issue has not been fetched yet.</summary>
    Created = 0,

    /// <summary>The ticket has been read from the tracker and snapshotted.</summary>
    IssueFetched = 1,

    /// <summary>Complexity assessed (simple → host LLM knowledge; else research past work + code).</summary>
    ComplexityAssessed = 2,

    /// <summary>Similar resolved past work has been gathered for grounding and forecasting.</summary>
    SimilarWorkGathered = 3,

    /// <summary>Relevant repositories recorded so the host agent can search them / find experts.</summary>
    ReposRecorded = 4,

    /// <summary>The epic has been sliced into right-sized candidate stories.</summary>
    StoriesProposed = 5,

    /// <summary>Acceptance criteria drafted for the stories.</summary>
    AcceptanceCriteriaDrafted = 6,

    /// <summary>Three-amigos refinement loop: refine/verify until the user is satisfied.</summary>
    InThreeAmigosReview = 7,

    /// <summary>Stories accepted by the developer / product owner.</summary>
    StoriesAccepted = 8,

    /// <summary>Empirical, probabilistic forecast produced (P50/P85/P95). Never hours.</summary>
    Forecasted = 9,

    /// <summary>Optional 1–3 points per story assigned (only when estimates mode is on).</summary>
    PointsEstimated = 10,

    /// <summary>The plan has been exported to a document (md/txt/docx/xlsx).</summary>
    Exported = 11,

    /// <summary>Planning complete.</summary>
    Completed = 12,
}
