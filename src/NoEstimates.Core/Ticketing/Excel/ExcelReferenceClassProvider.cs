using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Ticketing.Excel;

/// <summary>
/// An <see cref="IReferenceClassProvider"/> that builds the outside-view class from the same downloaded
/// backlog the inside view uses. It groups each epic's stitched children and counts the stories it
/// actually delivered, ranking epics by the shared <see cref="SimilarityScorer"/> — so the two lenses are
/// drawn from one consistent source, no live tracker required. Faithful to #NoEstimates, the only fact it
/// extracts per epic is a story count; time never enters here.
/// </summary>
public sealed class ExcelReferenceClassProvider : IReferenceClassProvider
{
    private const string EpicIssueType = "Epic";

    private readonly ExcelBacklog _backlog;

    public ExcelReferenceClassProvider(ExcelBacklog backlog)
    {
        _backlog = backlog ?? throw new ArgumentNullException(nameof(backlog));
    }

    public Task<IReadOnlyList<EpicOutcome>> FindComparableEpicsAsync(
        ReferenceClassCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var byKey = _backlog.AllTickets.ToDictionary(t => t.Key);
        var scoring = new SimilarityCriteria
        {
            Terms = criteria.Terms,
            Labels = criteria.Labels,
            Components = criteria.Components,
        };

        var outcomes = _backlog.AllTickets
            .Where(t => IsEpic(t) && !IsExcluded(t, criteria) && InProject(t, criteria.ProjectKey))
            .Select(epic => TryBuildOutcome(epic, byKey, criteria, scoring))
            .Where(o => o is not null)
            .Select(o => o!)
            .OrderByDescending(o => o.SimilarityScore)
            .ThenByDescending(o => o.StoryCount)
            .Take(criteria.MaxResults)
            .ToList();

        return Task.FromResult<IReadOnlyList<EpicOutcome>>(outcomes);
    }

    private static bool IsEpic(Ticket ticket) =>
        string.Equals(ticket.IssueType, EpicIssueType, StringComparison.OrdinalIgnoreCase);

    private static bool IsExcluded(Ticket ticket, ReferenceClassCriteria criteria) =>
        criteria.ExcludeKey is { } ex && ticket.Key.Equals(ex);

    private static bool InProject(Ticket ticket, string? project) =>
        project is not { Length: > 0 } p ||
        string.Equals(ticket.Key.ProjectKey, p, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Turns an epic into a reference data point — its delivered story count — or null when it can't be a
    /// clean reference: no children, or too few resolved to treat as a completed epic. A reference class is
    /// only as honest as the completed epics in it, so anything still in flight is dropped rather than
    /// counted mid-stream.
    /// </summary>
    private static EpicOutcome? TryBuildOutcome(
        Ticket epic,
        IReadOnlyDictionary<IssueKey, Ticket> byKey,
        ReferenceClassCriteria criteria,
        SimilarityCriteria scoring)
    {
        var children = epic.Children
            .Select(k => byKey.TryGetValue(k, out var child) ? child : null)
            .Where(c => c is not null)
            .Select(c => c!)
            .ToList();

        if (children.Count == 0)
        {
            return null;
        }

        var resolvedCount = children.Count(c => c.Resolved is not null);
        if (resolvedCount == 0 ||
            (double)resolvedCount / children.Count < criteria.MinResolvedFraction)
        {
            return null;
        }

        return new EpicOutcome
        {
            Key = epic.Key,
            Summary = epic.Summary,
            StoryCount = resolvedCount,
            SimilarityScore = SimilarityScorer.Score(epic, scoring),
        };
    }
}
