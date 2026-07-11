using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Slicing;

/// <summary>How much slicing context the ticket itself provides.</summary>
public enum ContextQuality
{
    /// <summary>Not yet evaluated (e.g. state persisted before this signal existed).</summary>
    Unknown = 0,

    /// <summary>Too thin to slice confidently — raise open questions to a human before proposing stories.</summary>
    Poor = 1,

    /// <summary>Enough written context to ground a slicing pass.</summary>
    Adequate = 2,
}

/// <summary>
/// Heuristic that flags tickets too thin to slice from. A slicer given only a title will confidently
/// invent scope (and miss unwritten scope), so a missing or trivial description is treated as
/// disqualifying: the right next step is human input via open questions, not slicing. Deterministic
/// and side-effect free, like <see cref="StoryHeuristics"/>.
/// </summary>
public static class TicketContextHeuristics
{
    /// <summary>Below this many characters a description cannot meaningfully scope an epic.</summary>
    public const int MinDescriptionLength = 120;

    /// <summary>Evaluates the slicing context a ticket provides, with human-readable gaps.</summary>
    public static (ContextQuality Quality, IReadOnlyList<string> Gaps) Evaluate(Ticket ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        var gaps = new List<string>();
        var description = ticket.Description?.Trim() ?? "";

        if (description.Length == 0)
        {
            gaps.Add("The ticket has no description — the title alone cannot define scope.");
        }
        else if (description.Length < MinDescriptionLength)
        {
            gaps.Add($"The description is only {description.Length} characters — too short to define scope.");
        }

        if (ticket.Components.Count == 0 && ticket.Labels.Count == 0)
        {
            gaps.Add("No components or labels hint at which part of the system the work touches.");
        }

        // The description is the load-bearing signal: without it every slice is a guess.
        var quality = description.Length >= MinDescriptionLength ? ContextQuality.Adequate : ContextQuality.Poor;
        return (quality, gaps);
    }
}
