using NoEstimates.Core.Domain;
using NoEstimates.Core.Ticketing;

namespace NoEstimates.Core.Planning;

/// <summary>
/// Builds <see cref="ReferenceClassCriteria"/> for the outside-view forecast from a target epic. Reuses the
/// same term/label/component extraction as the inside-view <see cref="SimilarityCriteriaFactory"/> so both
/// lenses judge "comparable" the same way, and always excludes the target epic itself to avoid leakage.
/// </summary>
public static class ReferenceClassCriteriaFactory
{
    public static ReferenceClassCriteria FromTicket(Ticket ticket, int maxResults = 10)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        var similar = SimilarityCriteriaFactory.FromTicket(ticket, maxResults: maxResults);
        return new ReferenceClassCriteria
        {
            ProjectKey = similar.ProjectKey,
            Terms = similar.Terms,
            Labels = similar.Labels,
            Components = similar.Components,
            ExcludeKey = ticket.Key,
            MaxResults = maxResults,
        };
    }
}
