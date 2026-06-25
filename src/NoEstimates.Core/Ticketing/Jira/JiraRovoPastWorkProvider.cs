using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Ticketing.Jira;

/// <summary>
/// The v1 <see cref="IPastWorkProvider"/>: live JQL search through Rovo. Maps resolved similar issues
/// into <see cref="FlowSample"/>s (cycle time, similarity, people) for forecasting and expert discovery.
/// </summary>
public sealed class JiraRovoPastWorkProvider : IPastWorkProvider
{
    private const int ImplementationSummaryMaxLength = 280;

    private readonly JiraRovoGateway _gateway;

    public JiraRovoPastWorkProvider(JiraRovoGateway gateway)
    {
        _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
    }

    public async Task<IReadOnlyList<FlowSample>> FindSimilarWorkAsync(
        SimilarityCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var jql = JiraJqlBuilder.Build(criteria);
        var tickets = await _gateway.SearchAsync(jql, criteria.MaxResults, cancellationToken).ConfigureAwait(false);

        return tickets
            .Select(t => ToSample(t, criteria))
            .OrderByDescending(s => s.SimilarityScore)
            .ThenByDescending(s => s.Resolved ?? DateTimeOffset.MinValue)
            .Take(criteria.MaxResults)
            .ToList();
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
