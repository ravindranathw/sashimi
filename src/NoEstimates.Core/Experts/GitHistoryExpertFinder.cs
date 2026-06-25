using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Experts;

/// <summary>
/// Ranks experts by how many recent commits each author made touching the relevant code, across the
/// recorded repositories. If git history is unavailable for a repo, that repo is skipped (graceful
/// degradation per the plan's risk on shallow clones / missing git).
/// </summary>
public sealed class GitHistoryExpertFinder : IExpertFinder
{
    private const int MaxCommitsPerRepo = 200;

    private readonly IGitLogReader _git;

    public GitHistoryExpertFinder(IGitLogReader git) => _git = git ?? throw new ArgumentNullException(nameof(git));

    public async Task<IReadOnlyList<Expert>> FindExpertsAsync(
        ExpertQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var tally = new Dictionary<string, Tally>(StringComparer.OrdinalIgnoreCase);

        foreach (var repo in query.Repos)
        {
            if (string.IsNullOrWhiteSpace(repo.Path))
            {
                continue;
            }

            IReadOnlyList<GitCommit> commits;
            try
            {
                commits = await _git
                    .ReadCommitsAsync(repo.Path, query.PathHints, MaxCommitsPerRepo, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (GitUnavailableException)
            {
                continue;
            }

            foreach (var commit in commits)
            {
                if (string.IsNullOrWhiteSpace(commit.AuthorName))
                {
                    continue;
                }

                var current = tally.TryGetValue(commit.AuthorName, out var value) ? value : new Tally();
                tally[commit.AuthorName] = current with
                {
                    Commits = current.Commits + 1,
                    Email = current.Email ?? commit.AuthorEmail,
                };
            }
        }

        if (tally.Count == 0)
        {
            return [];
        }

        var max = tally.Values.Max(t => t.Commits);
        return tally
            .Select(kv => new Expert
            {
                Name = kv.Key,
                Email = kv.Value.Email,
                Score = (double)kv.Value.Commits / max,
                Reason = $"Authored {kv.Value.Commits} recent commit(s) touching relevant code.",
                Source = "git",
            })
            .OrderByDescending(e => e.Score)
            .ThenBy(e => e.Name, StringComparer.Ordinal)
            .Take(query.MaxExperts)
            .ToList();
    }

    private readonly record struct Tally
    {
        public int Commits { get; init; }

        public string? Email { get; init; }
    }
}
