using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Refinement;

/// <summary>Thrown when an operation targets a refinement session that does not exist.</summary>
public sealed class RefinementNotFoundException : Exception
{
    public RefinementNotFoundException(IssueKey key)
        : base($"No refinement session for {key.Value}. Start one with the refine tool first.") =>
        Key = key;

    public IssueKey Key { get; }
}

/// <summary>Thrown when finalize is called on a draft that has not gathered enough context yet.</summary>
public sealed class RefinementNotReadyException : Exception
{
    public RefinementNotReadyException(IssueKey key, IReadOnlyList<string> gaps)
        : base($"{key.Value} is not ready to finalize: {string.Join("; ", gaps)}")
    {
        Key = key;
        Gaps = gaps;
    }

    public IssueKey Key { get; }

    public IReadOnlyList<string> Gaps { get; }
}
