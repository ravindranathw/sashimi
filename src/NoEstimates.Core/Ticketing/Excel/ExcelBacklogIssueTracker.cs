using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Ticketing.Excel;

/// <summary>
/// An <see cref="IIssueTracker"/> backed by a downloaded Jira backlog export rather than a live Rovo
/// connection. Lets the tool run with no Atlassian token: export the backlog to Excel and point at it.
/// </summary>
public sealed class ExcelBacklogIssueTracker : IIssueTracker
{
    private readonly ExcelBacklog _backlog;

    public ExcelBacklogIssueTracker(ExcelBacklog backlog)
    {
        _backlog = backlog ?? throw new ArgumentNullException(nameof(backlog));
    }

    public Task<Ticket> GetTicketAsync(IssueKey key, CancellationToken cancellationToken = default) =>
        Task.FromResult(_backlog.GetTicket(key));
}
