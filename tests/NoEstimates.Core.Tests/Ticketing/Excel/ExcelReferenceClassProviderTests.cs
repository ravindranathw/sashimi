using NoEstimates.Core.Domain;
using NoEstimates.Core.Tests.TestDoubles;
using NoEstimates.Core.Ticketing;
using NoEstimates.Core.Ticketing.Excel;

namespace NoEstimates.Core.Tests.Ticketing.Excel;

public class ExcelReferenceClassProviderTests
{
    // Two fully-complete epics (PROJ-1 payments with 2 stories, PROJ-10 reporting with 1) and one
    // half-done epic (PROJ-20: one resolved child, one still open).
    private static ExcelBacklog Backlog()
    {
        var table = FakeBacklogTableReader.Table(
            ["Issue key", "Summary", "Issue Type", "Created", "Resolved", "Epic Link"],
            ["PROJ-1", "Payment processing overhaul", "Epic", "", "", ""],
            ["PROJ-2", "Card capture", "Story", "2024-01-01", "2024-01-11", "PROJ-1"],
            ["PROJ-3", "Refund flow", "Story", "2024-01-05", "2024-01-21", "PROJ-1"],
            ["PROJ-10", "Reporting dashboard", "Epic", "", "", ""],
            ["PROJ-11", "Chart widget", "Story", "2024-02-01", "2024-02-08", "PROJ-10"],
            ["PROJ-20", "Half-done epic", "Epic", "", "", ""],
            ["PROJ-21", "Done child", "Story", "2024-03-01", "2024-03-05", "PROJ-20"],
            ["PROJ-22", "Open child", "Story", "2024-03-01", "", "PROJ-20"]);
        return new ExcelBacklog("b.xlsx", new FakeBacklogTableReader(table));
    }

    [Fact]
    public async Task Counts_delivered_stories_and_drops_incomplete_epics()
    {
        var provider = new ExcelReferenceClassProvider(Backlog());

        var epics = await provider.FindComparableEpicsAsync(new ReferenceClassCriteria());

        // PROJ-20 is only half resolved, so it isn't part of the class by default.
        Assert.Equal(["PROJ-1", "PROJ-10"], epics.Select(e => e.Key.Value).OrderBy(v => v));
        Assert.Equal(2, epics.Single(e => e.Key.Value == "PROJ-1").StoryCount);
        Assert.Equal(1, epics.Single(e => e.Key.Value == "PROJ-10").StoryCount);
    }

    [Fact]
    public async Task Excludes_the_target_epic_to_avoid_leakage()
    {
        var provider = new ExcelReferenceClassProvider(Backlog());

        var epics = await provider.FindComparableEpicsAsync(
            new ReferenceClassCriteria { ExcludeKey = IssueKey.Parse("PROJ-1") });

        Assert.DoesNotContain(epics, e => e.Key.Value == "PROJ-1");
        Assert.Contains(epics, e => e.Key.Value == "PROJ-10");
    }

    [Fact]
    public async Task Ranks_by_similarity_to_the_target()
    {
        var provider = new ExcelReferenceClassProvider(Backlog());

        var epics = await provider.FindComparableEpicsAsync(
            new ReferenceClassCriteria { Terms = ["reporting"] });

        // The reporting epic matches the term and must rank ahead of the unrelated payments epic.
        Assert.Equal("PROJ-10", epics[0].Key.Value);
        Assert.True(epics[0].SimilarityScore > epics[1].SimilarityScore);
    }

    [Fact]
    public async Task Min_resolved_fraction_can_admit_partially_done_epics()
    {
        var provider = new ExcelReferenceClassProvider(Backlog());

        var epics = await provider.FindComparableEpicsAsync(
            new ReferenceClassCriteria { MinResolvedFraction = 0.5 });

        // Only the resolved child is counted as delivered scope, not the still-open one.
        Assert.Equal(1, epics.Single(e => e.Key.Value == "PROJ-20").StoryCount);
    }
}
