namespace NoEstimates.Core.Domain;

public enum AcceptanceStatus
{
    Draft = 0,
    Verified = 1,
    Rejected = 2,
}

/// <summary>A single, testable acceptance criterion for a story, verified during three-amigos review.</summary>
public sealed record AcceptanceCriterion
{
    public required string Id { get; init; }

    public required string Text { get; init; }

    public AcceptanceStatus Status { get; init; } = AcceptanceStatus.Draft;

    /// <summary>Who verified it (developer / PO / user), when verified.</summary>
    public string? VerifiedBy { get; init; }
}
