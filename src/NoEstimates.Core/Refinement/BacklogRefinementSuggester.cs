using NoEstimates.Core.Domain;
using NoEstimates.Core.Planning;
using NoEstimates.Core.Ticketing;

namespace NoEstimates.Core.Refinement;

/// <summary>
/// Grounds refinement in real history: builds similarity terms from the current draft, queries the same
/// <see cref="IPastWorkProvider"/> the forecast uses (backlog export or Rovo), and turns the resolved
/// matches into suggestions the user can adopt. For brand-new (<see cref="RefinementOrigin.New"/>)
/// drafts the search is <b>not</b> scoped to the synthetic <c>DRAFT</c> project — that would match
/// nothing — so it searches the whole backlog; existing items stay scoped to their real project.
///
/// For a story with a known <see cref="RefinementDraft.ParentKey"/>, an already-completed sibling under
/// the very same epic is a far stronger signal than a textually-similar ticket from anywhere else in the
/// backlog — so that scope is tried first, and the whole-backlog search only runs when it comes up empty.
/// </summary>
public sealed class BacklogRefinementSuggester : IRefinementSuggester
{
    private readonly IPastWorkProvider _pastWork;

    public BacklogRefinementSuggester(IPastWorkProvider pastWork) =>
        _pastWork = pastWork ?? throw new ArgumentNullException(nameof(pastWork));

    public async Task<IReadOnlyList<RefinementSuggestion>> SuggestAsync(
        RefinementDraft draft,
        string? focus = null,
        int maxResults = 8,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var grounding = await FindGroundingAsync(draft, focus, Math.Max(maxResults, 10), cancellationToken)
            .ConfigureAwait(false);

        return grounding.Samples
            .Where(s => s.Key != draft.Key)
            .Select(ToSuggestion)
            .Take(maxResults)
            .ToList();
    }

    public async Task<GroundingResult> FindGroundingAsync(
        RefinementDraft draft,
        string? focus = null,
        int maxResults = 10,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var probe = new Ticket
        {
            Key = draft.Key,
            Summary = BuildSearchText(draft),
            Labels = draft.Labels.ToList(),
            Components = draft.Components.ToList(),
        };

        var focusTerms = SplitTerms(focus);
        var criteria = SimilarityCriteriaFactory.FromTicket(probe, focusTerms, maxResults: maxResults) with
        {
            // Don't scope a brand-new draft to its synthetic DRAFT project — search the whole backlog.
            ProjectKey = draft.Origin == RefinementOrigin.Existing ? draft.Key.ProjectKey : null,
        };

        if (draft.Kind == RefinementKind.Story && draft.ParentKey is { } parentKey)
        {
            var siblings = await _pastWork
                .FindSimilarWorkAsync(criteria with { ParentKey = parentKey }, cancellationToken)
                .ConfigureAwait(false);
            if (siblings.Count > 0)
            {
                return new GroundingResult { Samples = siblings, FromSibling = true };
            }
        }

        var samples = await _pastWork.FindSimilarWorkAsync(criteria, cancellationToken).ConfigureAwait(false);
        return new GroundingResult { Samples = samples, FromSibling = false };
    }

    private static RefinementSuggestion ToSuggestion(FlowSample sample) => new()
    {
        Text = Clean(sample.Summary),
        SourceKey = sample.Key.Value,
        SourceSummary = Clean(sample.Summary),
        Relevance = sample.SimilarityScore,
    };

    private static string BuildSearchText(RefinementDraft draft)
    {
        var parts = new List<string> { draft.Title };
        if (draft.Kind == RefinementKind.Epic)
        {
            if (!string.IsNullOrWhiteSpace(draft.Goal))
            {
                parts.Add(draft.Goal!);
            }

            parts.AddRange(draft.Scope);
        }
        else if (!string.IsNullOrWhiteSpace(draft.IWant))
        {
            parts.Add(draft.IWant!);
        }

        return string.Join(" ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    private static IReadOnlyList<string> SplitTerms(string? focus) =>
        string.IsNullOrWhiteSpace(focus)
            ? []
            : focus.Split([' ', ',', ';', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(w => w.Length > 3)
                .Select(w => w.ToLowerInvariant())
                .ToList();

    private static string Clean(string summary) => summary.Trim().Trim('"').Trim();
}
