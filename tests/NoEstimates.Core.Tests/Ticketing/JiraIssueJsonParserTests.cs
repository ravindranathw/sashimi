using NoEstimates.Core.Ticketing.Jira;

namespace NoEstimates.Core.Tests.Ticketing;

public class JiraIssueJsonParserTests
{
    private const string IssueJson = """
    {
      "key": "PROJ-123",
      "fields": {
        "summary": "Add OAuth login",
        "description": {
          "type": "doc",
          "content": [
            { "type": "paragraph", "content": [ { "type": "text", "text": "Support" }, { "type": "text", "text": "OAuth2" } ] }
          ]
        },
        "issuetype": { "name": "Story" },
        "status": { "name": "Done", "statusCategory": { "name": "Done", "key": "done" } },
        "labels": ["backend", "security"],
        "components": [ { "name": "auth" }, { "name": "api" } ],
        "assignee": { "displayName": "Alice", "accountId": "a-1", "emailAddress": "alice@x.com" },
        "reporter": { "displayName": "Bob", "accountId": "b-2" },
        "created": "2024-01-01T09:00:00.000+0000",
        "resolutiondate": "2024-01-06T17:00:00.000+0000",
        "subtasks": [ { "key": "PROJ-124" }, { "key": "PROJ-125" } ]
      },
      "changelog": {
        "histories": [
          { "created": "2024-01-02T10:00:00.000+0000", "items": [ { "field": "status", "toString": "In Progress" } ] },
          { "created": "2024-01-06T17:00:00.000+0000", "items": [ { "field": "status", "toString": "Done" } ] }
        ]
      }
    }
    """;

    [Fact]
    public void Parses_core_fields()
    {
        var t = JiraIssueJsonParser.ParseIssue(IssueJson);

        Assert.Equal("PROJ-123", t.Key.Value);
        Assert.Equal("Add OAuth login", t.Summary);
        Assert.Equal("Story", t.IssueType);
        Assert.Equal("Done", t.Status);
        Assert.Equal("Done", t.StatusCategory);
        Assert.Equal(["backend", "security"], t.Labels);
        Assert.Equal(["auth", "api"], t.Components);
        Assert.True(t.IsResolved);
    }

    [Fact]
    public void Extracts_people()
    {
        var t = JiraIssueJsonParser.ParseIssue(IssueJson);

        Assert.Equal("Alice", t.Assignee?.DisplayName);
        Assert.Equal("a-1", t.Assignee?.AccountId);
        Assert.Equal("Bob", t.Reporter?.DisplayName);
    }

    [Fact]
    public void Parses_dates_including_offset_without_colon()
    {
        var t = JiraIssueJsonParser.ParseIssue(IssueJson);

        Assert.Equal(new DateTimeOffset(2024, 1, 1, 9, 0, 0, TimeSpan.Zero), t.Created);
        Assert.Equal(new DateTimeOffset(2024, 1, 6, 17, 0, 0, TimeSpan.Zero), t.Resolved);
    }

    [Fact]
    public void Derives_started_from_first_in_progress_transition()
    {
        var t = JiraIssueJsonParser.ParseIssue(IssueJson);

        Assert.Equal(new DateTimeOffset(2024, 1, 2, 10, 0, 0, TimeSpan.Zero), t.Started);
    }

    [Fact]
    public void Extracts_adf_description_text()
    {
        var t = JiraIssueJsonParser.ParseIssue(IssueJson);

        Assert.NotNull(t.Description);
        Assert.Contains("Support", t.Description!);
        Assert.Contains("OAuth2", t.Description!);
    }

    [Fact]
    public void Parses_subtasks_as_children()
    {
        var t = JiraIssueJsonParser.ParseIssue(IssueJson);

        Assert.Equal(["PROJ-124", "PROJ-125"], t.Children.Select(c => c.Value));
    }

    [Fact]
    public void Parses_search_results_into_multiple_tickets()
    {
        var searchJson = $$"""
        { "issues": [ {{IssueJson}}, {{IssueJson}} ], "total": 2 }
        """;

        var tickets = JiraIssueJsonParser.ParseSearch(searchJson);

        Assert.Equal(2, tickets.Count);
        Assert.All(tickets, t => Assert.Equal("PROJ-123", t.Key.Value));
    }

    [Fact]
    public void Tolerates_missing_optional_fields()
    {
        var minimal = """
        { "key": "AB-1", "fields": { "summary": "tiny" } }
        """;

        var t = JiraIssueJsonParser.ParseIssue(minimal);

        Assert.Equal("AB-1", t.Key.Value);
        Assert.Equal("tiny", t.Summary);
        Assert.Null(t.Assignee);
        Assert.Empty(t.Labels);
        Assert.Null(t.Resolved);
        Assert.Null(t.Started);
    }
}
