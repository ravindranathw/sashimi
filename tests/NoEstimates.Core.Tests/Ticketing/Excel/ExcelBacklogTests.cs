using NoEstimates.Core.Domain;
using NoEstimates.Core.Tests.TestDoubles;
using NoEstimates.Core.Ticketing.Excel;

namespace NoEstimates.Core.Tests.Ticketing.Excel;

public class ExcelBacklogTests
{
    [Fact]
    public void GetTicket_returns_the_epic_with_children_stitched_from_parent_links()
    {
        var table = FakeBacklogTableReader.Table(
            ["Issue key", "Summary", "Issue Type", "Parent"],
            ["PROJ-1", "Checkout epic", "Epic", ""],
            ["PROJ-2", "Cart page", "Story", "PROJ-1"],
            ["PROJ-3", "Payment", "Story", "PROJ-1 Checkout epic"]);
        var backlog = new ExcelBacklog("ignored.xlsx", new FakeBacklogTableReader(table));

        var epic = backlog.GetTicket(IssueKey.Parse("PROJ-1"));

        Assert.Equal("Checkout epic", epic.Summary);
        Assert.Equal(
            ["PROJ-2", "PROJ-3"],
            epic.Children.Select(c => c.Value));
        Assert.Null(epic.ParentKey);

        var cartPage = backlog.GetTicket(IssueKey.Parse("PROJ-2"));
        Assert.Equal("PROJ-1", cartPage.ParentKey?.Value);

        // "PROJ-1 Checkout epic" — a parent cell with a trailing summary — still resolves to the key.
        var payment = backlog.GetTicket(IssueKey.Parse("PROJ-3"));
        Assert.Equal("PROJ-1", payment.ParentKey?.Value);
    }

    [Fact]
    public void GetTicket_throws_a_clear_error_when_the_issue_is_absent()
    {
        var table = FakeBacklogTableReader.Table(["Issue key", "Summary"], ["PROJ-1", "Only one"]);
        var backlog = new ExcelBacklog("backlog.xlsx", new FakeBacklogTableReader(table));

        var ex = Assert.Throws<BacklogException>(() => backlog.GetTicket(IssueKey.Parse("PROJ-9")));
        Assert.Contains("PROJ-9", ex.Message, StringComparison.Ordinal);
        Assert.Contains("backlog.xlsx", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Throws_when_no_backlog_file_is_configured()
    {
        var backlog = new ExcelBacklog(null, new FakeBacklogTableReader(FakeBacklogTableReader.Table(["Issue key"])));

        var ex = Assert.Throws<BacklogException>(() => backlog.AllTickets);
        Assert.Contains("No backlog file configured", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IssueTracker_reads_a_ticket_from_the_backlog()
    {
        var table = FakeBacklogTableReader.Table(
            ["Issue key", "Summary", "Issue Type"], ["PROJ-7", "Add login", "Epic"]);
        var tracker = new ExcelBacklogIssueTracker(new ExcelBacklog("b.xlsx", new FakeBacklogTableReader(table)));

        var ticket = await tracker.GetTicketAsync(IssueKey.Parse("PROJ-7"));

        Assert.Equal("Add login", ticket.Summary);
    }
}
