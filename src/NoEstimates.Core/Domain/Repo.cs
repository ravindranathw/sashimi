namespace NoEstimates.Core.Domain;

/// <summary>
/// A code repository the host agent may search to answer open questions and to identify experts
/// from git history. Recorded by the developer when planning needs codebase grounding.
/// </summary>
public sealed record Repo
{
    public required string Name { get; init; }

    /// <summary>Local working-copy path, when available, so git history can be read.</summary>
    public string? Path { get; init; }

    public string? Url { get; init; }

    public string? Notes { get; init; }
}
