using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Experts;

/// <summary>Inputs for ranking likely experts for an open question.</summary>
public sealed record ExpertQuery
{
    /// <summary>Repositories to inspect via git history.</summary>
    public IReadOnlyList<Repo> Repos { get; init; } = [];

    /// <summary>Optional path globs/keywords to focus git history on relevant code.</summary>
    public IReadOnlyList<string> PathHints { get; init; } = [];

    /// <summary>Similar past work, whose participants are ticket-history expert candidates.</summary>
    public IReadOnlyList<FlowSample> SimilarWork { get; init; } = [];

    public int MaxExperts { get; init; } = 5;
}

/// <summary>Ranks people likely to answer an open question. Implementations degrade gracefully.</summary>
public interface IExpertFinder
{
    Task<IReadOnlyList<Expert>> FindExpertsAsync(ExpertQuery query, CancellationToken cancellationToken = default);
}

/// <summary>A single commit as seen by an <see cref="IGitLogReader"/>.</summary>
public sealed record GitCommit(string AuthorName, string? AuthorEmail, IReadOnlyList<string> Paths);

/// <summary>Reads commit history for a repository. Live impl shells out to <c>git log</c>.</summary>
public interface IGitLogReader
{
    Task<IReadOnlyList<GitCommit>> ReadCommitsAsync(
        string repoPath,
        IReadOnlyList<string> pathHints,
        int maxCommits,
        CancellationToken cancellationToken = default);
}

/// <summary>Thrown by a git reader when history is unavailable (git missing, not a repo, shallow clone).</summary>
public sealed class GitUnavailableException : Exception
{
    public GitUnavailableException(string message) : base(message)
    {
    }

    public GitUnavailableException(string message, Exception inner) : base(message, inner)
    {
    }
}
