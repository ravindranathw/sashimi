using Sashimi.Core.Domain;
using Sashimi.Core.Workflow;

namespace Sashimi.Core.Persistence;

/// <summary>Lightweight projection of an epic for listing without loading the full state.</summary>
public sealed record EpicSummary
{
    public required IssueKey Key { get; init; }

    public Phase Phase { get; init; }

    public string? Summary { get; init; }

    public bool EstimatesMode { get; init; }

    public DateTimeOffset UpdatedAt { get; init; }
}
