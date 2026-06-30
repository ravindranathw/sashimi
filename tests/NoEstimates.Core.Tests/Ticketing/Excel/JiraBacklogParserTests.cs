using NoEstimates.Core.Tests.TestDoubles;
using NoEstimates.Core.Ticketing.Excel;

namespace NoEstimates.Core.Tests.Ticketing.Excel;

public class JiraBacklogParserTests
{
    [Fact]
    public void Maps_core_fields_from_a_row()
    {
        var table = FakeBacklogTableReader.Table(
            ["Issue key", "Summary", "Issue Type", "Status", "Status Category", "Assignee", "Created", "Resolved"],
            ["PROJ-1", "Build checkout", "Story", "Done", "Done", "Alice", "01/Jun/24 9:00 AM", "05/Jun/24 9:00 AM"]);

        var issue = Assert.Single(JiraBacklogParser.Parse(table));
        var ticket = issue.Ticket;

        Assert.Equal("PROJ-1", ticket.Key.Value);
        Assert.Equal("Build checkout", ticket.Summary);
        Assert.Equal("Story", ticket.IssueType);
        Assert.Equal("Alice", ticket.Assignee!.DisplayName);
        Assert.True(ticket.IsResolved);
        Assert.NotNull(ticket.Created);
        Assert.NotNull(ticket.Resolved);
    }

    [Fact]
    public void Aggregates_repeated_label_and_component_columns()
    {
        // Jira exports one column per label/component, all sharing the same header.
        var table = FakeBacklogTableReader.Table(
            ["Issue key", "Summary", "Labels", "Labels", "Component/s", "Component/s"],
            ["PROJ-2", "Thing", "backend", "auth", "API", "Billing"]);

        var ticket = JiraBacklogParser.Parse(table).Single().Ticket;

        Assert.Equal(["backend", "auth"], ticket.Labels);
        Assert.Equal(["API", "Billing"], ticket.Components);
    }

    [Fact]
    public void Infers_done_category_from_resolution_when_no_status_category_column()
    {
        var table = FakeBacklogTableReader.Table(
            ["Key", "Summary", "Resolution", "Resolved"],
            ["PROJ-3", "Closed item", "Fixed", "05/Jun/24 9:00 AM"],
            ["PROJ-4", "Open item", "Unresolved", ""]);

        var issues = JiraBacklogParser.Parse(table);

        Assert.True(issues[0].Ticket.IsResolved);
        Assert.False(issues[1].Ticket.IsResolved);
    }

    [Fact]
    public void Captures_parent_reference_for_epic_linkage()
    {
        var table = FakeBacklogTableReader.Table(
            ["Issue key", "Summary", "Parent"],
            ["PROJ-10", "Child story", "PROJ-1 Parent epic summary"]);

        var issue = Assert.Single(JiraBacklogParser.Parse(table));
        Assert.Equal("PROJ-1 Parent epic summary", issue.ParentReference);
    }

    [Fact]
    public void Skips_rows_without_a_valid_key()
    {
        var table = FakeBacklogTableReader.Table(
            ["Issue key", "Summary"],
            ["", "no key"],
            ["not-a-key!", "bad key"],
            ["PROJ-5", "good"]);

        var issue = Assert.Single(JiraBacklogParser.Parse(table));
        Assert.Equal("PROJ-5", issue.Ticket.Key.Value);
    }

    [Fact]
    public void Throws_when_there_is_no_key_column()
    {
        var table = FakeBacklogTableReader.Table(["Summary", "Status"], ["x", "Done"]);

        var ex = Assert.Throws<BacklogException>(() => JiraBacklogParser.Parse(table));
        Assert.Contains("issue-key column", ex.Message, StringComparison.Ordinal);
    }
}
