namespace NoEstimates.Core.Domain;

/// <summary>
/// A person likely able to answer an open question, ranked from git history on relevant repos and/or
/// from past similar tickets. Surfaced only as a fallback, after trying to answer from data first.
/// </summary>
public sealed record Expert
{
    public required string Name { get; init; }

    /// <summary>Human-readable justification, e.g. "Authored 7 recent commits touching relevant code."</summary>
    public required string Reason { get; init; }

    /// <summary>Relative confidence in [0, 1+] (sums when a person is found via multiple signals).</summary>
    public double Score { get; init; }

    public string? Email { get; init; }

    /// <summary>"git", "tickets", or "git+tickets".</summary>
    public string? Source { get; init; }
}
