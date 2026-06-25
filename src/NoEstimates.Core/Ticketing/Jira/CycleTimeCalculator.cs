using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Ticketing.Jira;

/// <summary>
/// Computes empirical cycle time for a resolved ticket: time from when work started (first transition
/// into an in-progress state) to resolution, falling back to created→resolved when the start is unknown.
/// Returns null when there is no usable interval — never a fabricated value.
/// </summary>
public static class CycleTimeCalculator
{
    public static TimeSpan? Compute(Ticket ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        if (ticket.Resolved is not { } resolved)
        {
            return null;
        }

        var start = ticket.Started ?? ticket.Created;
        if (start is not { } anchor)
        {
            return null;
        }

        var cycle = resolved - anchor;
        return cycle < TimeSpan.Zero ? null : cycle;
    }
}
