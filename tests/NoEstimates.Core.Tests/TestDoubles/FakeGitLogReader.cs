using NoEstimates.Core.Experts;

namespace NoEstimates.Core.Tests.TestDoubles;

/// <summary>Hand-rolled <see cref="IGitLogReader"/>; unknown repos throw <see cref="GitUnavailableException"/>.</summary>
public sealed class FakeGitLogReader : IGitLogReader
{
    private readonly Dictionary<string, IReadOnlyList<GitCommit>> _byRepo = new(StringComparer.Ordinal);

    public FakeGitLogReader With(string repoPath, params GitCommit[] commits)
    {
        _byRepo[repoPath] = commits;
        return this;
    }

    public Task<IReadOnlyList<GitCommit>> ReadCommitsAsync(
        string repoPath, IReadOnlyList<string> pathHints, int maxCommits, CancellationToken cancellationToken = default)
    {
        return _byRepo.TryGetValue(repoPath, out var commits)
            ? Task.FromResult(commits)
            : throw new GitUnavailableException($"No git history for {repoPath}.");
    }
}
