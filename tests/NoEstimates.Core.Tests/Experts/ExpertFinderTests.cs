using NoEstimates.Core.Domain;
using NoEstimates.Core.Experts;
using NoEstimates.Core.Tests.TestDoubles;

namespace NoEstimates.Core.Tests.Experts;

public class ExpertFinderTests
{
    private static Repo Repo(string name, string? path) => new() { Name = name, Path = path };

    private static GitCommit Commit(string author) => new(author, $"{author}@x.io", ["src/pay.cs"]);

    [Fact]
    public async Task Git_finder_ranks_authors_by_commit_count()
    {
        var git = new FakeGitLogReader().With(
            "/repo",
            Commit("Alice"), Commit("Alice"), Commit("Alice"), Commit("Bob"));
        var finder = new GitHistoryExpertFinder(git);

        var experts = await finder.FindExpertsAsync(new ExpertQuery { Repos = [Repo("r", "/repo")] });

        Assert.Equal("Alice", experts[0].Name);
        Assert.Equal(1.0, experts[0].Score); // top author normalized to 1
        Assert.Equal("Bob", experts[1].Name);
        Assert.Equal("git", experts[0].Source);
    }

    [Fact]
    public async Task Git_finder_skips_repos_without_path_or_history()
    {
        var git = new FakeGitLogReader(); // no repos registered → all unavailable
        var finder = new GitHistoryExpertFinder(git);

        var experts = await finder.FindExpertsAsync(new ExpertQuery
        {
            Repos = [Repo("no-path", null), Repo("missing", "/nope")],
        });

        Assert.Empty(experts);
    }

    [Fact]
    public async Task Ticket_finder_ranks_by_weighted_participation()
    {
        var samples = new[]
        {
            new FlowSample
            {
                Key = IssueKey.Parse("PROJ-1"), Summary = "a", SimilarityScore = 0.9,
                People = [new Person("Carol"), new Person("Dave")],
            },
            new FlowSample
            {
                Key = IssueKey.Parse("PROJ-2"), Summary = "b", SimilarityScore = 0.8,
                People = [new Person("Carol")],
            },
        };
        var finder = new TicketHistoryExpertFinder();

        var experts = await finder.FindExpertsAsync(new ExpertQuery { SimilarWork = samples });

        Assert.Equal("Carol", experts[0].Name); // in two tickets
        Assert.Equal("tickets", experts[0].Source);
    }

    [Fact]
    public async Task Recommender_merges_signals_so_dual_signal_person_ranks_first()
    {
        var git = new FakeGitLogReader().With("/repo", Commit("Alice"), Commit("Bob"));
        var samples = new[]
        {
            new FlowSample
            {
                Key = IssueKey.Parse("PROJ-1"), Summary = "a", SimilarityScore = 1.0,
                People = [new Person("Alice")],
            },
        };
        var recommender = new ExpertRecommender(
            new GitHistoryExpertFinder(git),
            new TicketHistoryExpertFinder());

        var experts = await recommender.FindExpertsAsync(new ExpertQuery
        {
            Repos = [Repo("r", "/repo")],
            SimilarWork = samples,
        });

        // Alice appears via both git and tickets, so her scores sum and she leads.
        Assert.Equal("Alice", experts[0].Name);
        Assert.Equal("git+tickets", experts[0].Source);
    }
}
