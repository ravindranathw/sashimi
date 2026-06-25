using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Ticketing.Jira;

/// <summary>The v1 <see cref="IIssueTracker"/>: reads Jira issues through Rovo (read-only).</summary>
public sealed class JiraRovoIssueTracker : IIssueTracker
{
    private readonly JiraRovoGateway _gateway;

    public JiraRovoIssueTracker(JiraRovoGateway gateway)
    {
        _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
    }

    public Task<Ticket> GetTicketAsync(IssueKey key, CancellationToken cancellationToken = default) =>
        _gateway.GetIssueAsync(key, cancellationToken);
}
