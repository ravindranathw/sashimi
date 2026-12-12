using Sashimi.Core.Domain;
using Sashimi.Core.Ticketing.Excel;
using Sashimi.Core.Ticketing.Jira;

namespace Sashimi.Core.Tests.Ticketing;

public class BacklogPullerTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"sashimi-pull-{Guid.NewGuid():N}.csv");

    public void Dispose() => File.Delete(_file);

    [Fact]
    public void Pulled_csv_reads_back_through_the_backlog_parser()
    {
        var ticket = new Ticket
        {
            Key = IssueKey.Parse("PROJ-2"),
            Summary = "Add \"export\", please",
            Description = "line one\nline two",
            IssueType = "Story",
            Status = "Done",
            StatusCategory = "Done",
            Labels = ["api", "ui"],
            Components = ["shell"],
            Created = new DateTimeOffset(2026, 3, 1, 10, 0, 0, TimeSpan.Zero),
            Resolved = new DateTimeOffset(2026, 3, 4, 10, 0, 0, TimeSpan.Zero),
            ParentKey = IssueKey.Parse("PROJ-1"),
        };

        File.WriteAllText(_file, BacklogPuller.ToCsv([ticket]));
        var parsed = Assert.Single(JiraBacklogParser.Parse(new CsvBacklogTableReader().Read(_file)));

        Assert.Equal(ticket.Summary, parsed.Ticket.Summary);
        Assert.Equal(ticket.Labels, parsed.Ticket.Labels);
        Assert.Equal(ticket.Components, parsed.Ticket.Components);
        Assert.Equal(ticket.Created, parsed.Ticket.Created);
        Assert.Equal(ticket.Resolved, parsed.Ticket.Resolved);
        Assert.Equal("PROJ-1", parsed.ParentReference);
    }

    [Fact]
    public void Pulled_csv_does_not_let_a_cell_start_a_formula()
    {
        var ticket = new Ticket { Key = IssueKey.Parse("PROJ-3"), Summary = "=HYPERLINK(1)" };

        Assert.Contains("'=HYPERLINK(1)", BacklogPuller.ToCsv([ticket]), StringComparison.Ordinal);
    }

    [Fact]
    public void Jql_is_built_from_the_project_and_window()
    {
        Assert.Equal(
            "project = \"PROJ\" AND updated >= -186d ORDER BY created ASC",
            new BacklogPullRequest("proj", Months: 6).ToJql());
        Assert.Equal("filter = 1", new BacklogPullRequest(Jql: "filter = 1").ToJql());
        Assert.Throws<ArgumentException>(() => new BacklogPullRequest("PROJ\" OR 1").ToJql());
    }

    [Fact]
    public void Next_page_token_is_read_when_present()
    {
        Assert.Equal("t2", JiraIssueJsonParser.ParseNextPageToken("""{"issues":[],"nextPageToken":"t2"}"""));
        Assert.Null(JiraIssueJsonParser.ParseNextPageToken("""{"issues":[]}"""));
    }
}
