using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Refinement;

/// <summary>
/// Surfaces backlog-grounded ideas for a draft during refinement — the "look at what similar work
/// actually needed" input that keeps the interview concrete instead of inventing scope from a title.
/// </summary>
public interface IRefinementSuggester
{
    /// <param name="draft">The in-progress draft to ground suggestions against.</param>
    /// <param name="focus">Optional lens, e.g. "acceptance criteria" or "edge cases", added as extra search terms.</param>
    /// <param name="maxResults">Cap on suggestions returned.</param>
    Task<IReadOnlyList<RefinementSuggestion>> SuggestAsync(
        RefinementDraft draft,
        string? focus = null,
        int maxResults = 8,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The raw matches behind <see cref="SuggestAsync"/> — for a story with a known
    /// <see cref="RefinementDraft.ParentKey"/>, this is the epic's own already-completed children
    /// (siblings) when any exist, else the whole-backlog search. Used to ground point estimates, so
    /// estimation reuses exactly the same "sibling first" preference as the suggestions do.
    /// </summary>
    Task<GroundingResult> FindGroundingAsync(
        RefinementDraft draft,
        string? focus = null,
        int maxResults = 10,
        CancellationToken cancellationToken = default);
}

/// <summary>The samples grounding a draft, and whether they came from the epic's own siblings.</summary>
public sealed record GroundingResult
{
    public required IReadOnlyList<FlowSample> Samples { get; init; }

    /// <summary>True when <see cref="Samples"/> came from the sibling-scoped (same-epic) search rather
    /// than the whole-backlog fallback — a much stronger basis for copying an estimate directly.</summary>
    public bool FromSibling { get; init; }
}
