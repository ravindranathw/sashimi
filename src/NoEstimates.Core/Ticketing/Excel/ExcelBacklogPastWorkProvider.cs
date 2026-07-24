using NoEstimates.Core.Domain;
using NoEstimates.Core.Ticketing.Jira;
using NoEstimates.Core.Workflow;

namespace NoEstimates.Core.Ticketing.Excel;

/// <summary>
/// An <see cref="IPastWorkProvider"/> that mines the same downloaded backlog for resolved, similar work.
/// Where the Rovo provider pushes filters into JQL, this filters and scores the loaded rows in memory —
/// reusing the identical <see cref="SimilarityScorer"/> and <see cref="CycleTimeCalculator"/> so forecasts
/// are consistent regardless of which ticket source produced them.
/// </summary>
public sealed class ExcelBacklogPastWorkProvider : IPastWorkProvider
{
    private const int ImplementationSummaryMaxLength = 280;

    private readonly ExcelBacklog _backlog;
    private readonly IClock _clock;

    public ExcelBacklogPastWorkProvider(ExcelBacklog backlog, IClock? clock = null)
    {
        _backlog = backlog ?? throw new ArgumentNullException(nameof(backlog));
        _clock = clock ?? SystemClock.Instance;
    }

    public Task<IReadOnlyList<FlowSample>> FindSimilarWorkAsync(
        SimilarityCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var cutoff = criteria.SinceDays is { } days ? _clock.UtcNow.AddDays(-days) : (DateTimeOffset?)null;

        var samples = _backlog.AllTickets
            .Where(t => Matches(t, criteria, cutoff))
            .Select(t => ToSample(t, criteria))
            .OrderByDescending(s => s.SimilarityScore)
            .ThenByDescending(s => s.Resolved ?? DateTimeOffset.MinValue)
            .Take(criteria.MaxResults)
            .ToList();

        return Task.FromResult<IReadOnlyList<FlowSample>>(samples);
    }

    private static bool Matches(Ticket ticket, SimilarityCriteria criteria, DateTimeOffset? cutoff)
    {
        if (criteria.OnlyResolved && !ticket.IsResolved)
        {
            return false;
        }

        if (criteria.ParentKey is { } parent && ticket.ParentKey != parent)
        {
            return false;
        }

        if (criteria.ProjectKey is { Length: > 0 } project &&
            !string.Equals(ticket.Key.ProjectKey, project, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (criteria.IssueTypes.Count > 0 &&
            !criteria.IssueTypes.Any(t => string.Equals(t, ticket.IssueType, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (cutoff is { } since && ticket.Resolved is { } resolved && resolved < since)
        {
            return false;
        }

        return true;
    }

    private static FlowSample ToSample(Ticket ticket, SimilarityCriteria criteria)
    {
        var people = new[] { ticket.Assignee, ticket.Reporter }
            .Where(p => p is not null)
            .Select(p => p!)
            .Distinct()
            .ToList();

        return new FlowSample
        {
            Key = ticket.Key,
            Summary = ticket.Summary,
            CycleTime = CycleTimeCalculator.Compute(ticket),
            Resolved = ticket.Resolved,
            SimilarityScore = SimilarityScorer.Score(ticket, criteria),
            People = people,
            ImplementationSummary = Truncate(ticket.Description),
        };
    }

    private static string? Truncate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return text.Length <= ImplementationSummaryMaxLength
            ? text
            : text[..ImplementationSummaryMaxLength] + "…";
    }
}
