using System.ComponentModel;

namespace NoEstimates.Mcp.Tools;

/// <summary>A repository the host agent may search and mine for git-history experts.</summary>
public sealed record RepoArg
{
    [Description("Short name for the repo.")]
    public required string Name { get; init; }

    [Description("Local working-copy path, so git history can be read for expert discovery.")]
    public string? Path { get; init; }

    public string? Url { get; init; }

    public string? Notes { get; init; }
}

/// <summary>A candidate story; sizing and split suggestions are computed by the tool.</summary>
public sealed record StoryArg
{
    [Description("The story title — keep it a single, ~1-3 day slice of work.")]
    public required string Title { get; init; }

    [Description("The user-value intent ('so that ...').")]
    public string? Intent { get; init; }

    [Description("What grounded this slice: 'description' (the ticket text), 'similar_work' (past " +
                 "tickets), or 'general_knowledge' (a domain guess that a human should verify).")]
    public string? GroundedIn { get; init; }
}
