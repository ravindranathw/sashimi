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
}
