using NoEstimates.Core.Domain;
using NoEstimates.Core.Tests.TestDoubles;
using NoEstimates.Core.Ticketing;
using NoEstimates.Core.Ticketing.Excel;

namespace NoEstimates.Core.Tests.Ticketing.Excel;

public class ExcelBacklogPastWorkProviderTests
{
    private static ExcelBacklog Backlog(MutableClock? clock = null)
    {
        var table = FakeBacklogTableReader.Table(
            ["Issue key", "Summary", "Issue Type", "Status Category", "Labels", "Created", "Resolved"],
            ["PROJ-1", "Login flow", "Story", "Done", "backend", "2024-01-01", "2024-01-05"],
            ["PROJ-2", "Unrelated billing", "Story", "Done", "billing", "2024-01-01", "2024-01-09"],
            ["PROJ-3", "Login bugfix", "Bug", "Done", "backend", "2024-01-01", "2024-06-01"],
            ["PROJ-4", "Open login work", "Story", "In Progress", "backend", "2024-01-01", ""]);
        return new ExcelBacklog("b.xlsx", new FakeBacklogTableReader(table));
    }

    [Fact]
    public async Task Ranks_resolved_matches_by_similarity_and_computes_cycle_time()
    {
        var provider = new ExcelBacklogPastWorkProvider(Backlog());

        var samples = await provider.FindSimilarWorkAsync(
            new SimilarityCriteria { Terms = ["login"], Labels = ["backend"], MaxResults = 10 });

        // The unresolved row is excluded; both login/backend matches rank above the billing item,
        // and equal-scoring matches break ties by most-recently-resolved (PROJ-3 after PROJ-1).
        Assert.Equal(["PROJ-3", "PROJ-1", "PROJ-2"], samples.Select(s => s.Key.Value));
        Assert.True(samples[0].SimilarityScore > samples.Last().SimilarityScore);
        Assert.DoesNotContain(samples, s => s.Key.Value == "PROJ-4");

        var proj1 = samples.Single(s => s.Key.Value == "PROJ-1");
        Assert.Equal(TimeSpan.FromDays(4), proj1.CycleTime);
    }

    [Fact]
    public async Task Filters_by_issue_type()
    {
        var provider = new ExcelBacklogPastWorkProvider(Backlog());

        var samples = await provider.FindSimilarWorkAsync(
            new SimilarityCriteria { Terms = ["login"], IssueTypes = ["Bug"], MaxResults = 10 });

        var only = Assert.Single(samples);
        Assert.Equal("PROJ-3", only.Key.Value);
    }

    [Fact]
    public async Task Honors_since_days_window_using_the_clock()
    {
        var clock = new MutableClock(new DateTimeOffset(2024, 6, 10, 0, 0, 0, TimeSpan.Zero));
        var provider = new ExcelBacklogPastWorkProvider(Backlog(), clock);

        // 30-day window from 2024-06-10 excludes the January resolutions, keeps the June one.
        var samples = await provider.FindSimilarWorkAsync(
            new SimilarityCriteria { Terms = ["login"], SinceDays = 30, MaxResults = 10 });

        var only = Assert.Single(samples);
        Assert.Equal("PROJ-3", only.Key.Value);
    }

    [Fact]
    public async Task Respects_max_results()
    {
        var provider = new ExcelBacklogPastWorkProvider(Backlog());

        var samples = await provider.FindSimilarWorkAsync(
            new SimilarityCriteria { Terms = ["login"], MaxResults = 1 });

        Assert.Single(samples);
    }

    [Fact]
    public async Task Scopes_to_resolved_children_of_the_given_parent_key()
    {
        var table = FakeBacklogTableReader.Table(
            ["Issue key", "Summary", "Issue Type", "Status Category", "Resolved", "Parent"],
            ["PROJ-10", "Sibling under epic A", "Story", "Done", "2024-01-05", "PROJ-1"],
            ["PROJ-11", "Unrelated story elsewhere", "Story", "Done", "2024-01-05", "PROJ-2"],
            ["PROJ-12", "Another sibling under epic A", "Story", "Done", "2024-01-06", "PROJ-1"],
            ["PROJ-13", "Still-open sibling under epic A", "Story", "In Progress", "", "PROJ-1"]);
        var provider = new ExcelBacklogPastWorkProvider(new ExcelBacklog("b.xlsx", new FakeBacklogTableReader(table)));

        var samples = await provider.FindSimilarWorkAsync(
            new SimilarityCriteria { ParentKey = IssueKey.Parse("PROJ-1"), MaxResults = 10 });

        Assert.Equal(["PROJ-12", "PROJ-10"], samples.Select(s => s.Key.Value));
    }
}
