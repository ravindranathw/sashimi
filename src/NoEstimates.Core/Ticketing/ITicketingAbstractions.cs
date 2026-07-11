using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Ticketing;

/// <summary>
/// Pluggable ticketing backend. Jira-via-Rovo is the v1 implementation; Azure DevOps / GitHub Issues
/// can be added later without touching the rest of the Core.
/// </summary>
public interface IIssueTracker
{
    Task<Ticket> GetTicketAsync(IssueKey key, CancellationToken cancellationToken = default);
}

/// <summary>
/// Finds resolved, similar past work to ground planning and the empirical forecast. v1 = live JQL via
/// Rovo; a hybrid local index can be substituted later behind this same interface.
/// </summary>
public interface IPastWorkProvider
{
    Task<IReadOnlyList<FlowSample>> FindSimilarWorkAsync(
        SimilarityCriteria criteria,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Finds comparable completed epics to ground the outside-view (reference-class) forecast — the
/// distribution of how long epics <em>like this one</em> actually took, end to end. The counterpart to
/// <see cref="IPastWorkProvider"/>: same historical source, but aggregated to whole-epic durations rather
/// than per-issue flow. A backlog with no completed epics simply yields an empty class.
/// </summary>
public interface IReferenceClassProvider
{
    Task<IReadOnlyList<EpicOutcome>> FindComparableEpicsAsync(
        ReferenceClassCriteria criteria,
        CancellationToken cancellationToken = default);
}
