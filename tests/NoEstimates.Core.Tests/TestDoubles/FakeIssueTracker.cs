using NoEstimates.Core.Domain;
using NoEstimates.Core.Ticketing;

namespace NoEstimates.Core.Tests.TestDoubles;

/// <summary>In-memory <see cref="IIssueTracker"/> that returns canned tickets and counts fetches.</summary>
public sealed class FakeIssueTracker : IIssueTracker
{
    private readonly Dictionary<string, Ticket> _tickets = new(StringComparer.Ordinal);

    public int FetchCount { get; private set; }

    public FakeIssueTracker With(Ticket ticket)
    {
        _tickets[ticket.Key.Value] = ticket;
        return this;
    }

    public static Ticket SampleTicket(string key, string summary = "Build a thing") => new()
    {
        Key = IssueKey.Parse(key),
        Summary = summary,
        IssueType = "Epic",
        Status = "To Do",
        StatusCategory = "To Do",
        Labels = ["backend"],
    };

    public Task<Ticket> GetTicketAsync(IssueKey key, CancellationToken cancellationToken = default)
    {
        FetchCount++;
        return _tickets.TryGetValue(key.Value, out var ticket)
            ? Task.FromResult(ticket)
            : throw new KeyNotFoundException($"No fake ticket configured for {key.Value}.");
    }
}
