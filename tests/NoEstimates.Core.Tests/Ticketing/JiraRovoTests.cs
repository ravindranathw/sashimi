using NoEstimates.Core.Domain;
using NoEstimates.Core.Rovo;
using NoEstimates.Core.Tests.TestDoubles;
using NoEstimates.Core.Ticketing;
using NoEstimates.Core.Ticketing.Jira;

namespace NoEstimates.Core.Tests.Ticketing;

public class JiraRovoTests
{
    private static string Issue(string key, string summary, string labels, string? resolution) => $$"""
    {
      "key": "{{key}}",
      "fields": {
        "summary": "{{summary}}",
        "status": { "name": "Done", "statusCategory": { "name": "Done" } },
        "labels": [{{labels}}],
        "assignee": { "displayName": "Alice", "accountId": "a-1" },
        "reporter": { "displayName": "Bob", "accountId": "b-2" },
        "created": "2024-01-01T09:00:00.000+0000",
        "resolutiondate": {{(resolution is null ? "null" : $"\"{resolution}\"")}}
      }
    }
    """;

    [Fact]
    public async Task IssueTracker_reads_and_parses_a_ticket()
    {
        var client = new FakeRovoClient("getJiraIssue", "searchJiraIssuesUsingJql")
            .RespondsTo("getJiraIssue", Issue("PROJ-7", "Add login", "\"auth\"", "2024-01-04T09:00:00.000+0000"));
        var gateway = new JiraRovoGateway(client, new RovoConnectionOptions { CloudId = "cloud-1" });
        var tracker = new JiraRovoIssueTracker(gateway);

        var ticket = await tracker.GetTicketAsync(IssueKey.Parse("PROJ-7"));

        Assert.Equal("Add login", ticket.Summary);
        Assert.Null(ticket.ParentKey);
        var call = Assert.Single(client.Calls);
        Assert.Equal("getJiraIssue", call.Tool);
        Assert.Equal("PROJ-7", call.Args["issueIdOrKey"]);
        Assert.Equal("cloud-1", call.Args["cloudId"]);
    }

    [Fact]
    public async Task IssueTracker_reads_the_parent_epic_link_when_present()
    {
        var json = """
        {
          "key": "PROJ-7",
          "fields": {
            "summary": "Add login",
            "status": { "name": "Done", "statusCategory": { "name": "Done" } },
            "parent": { "key": "PROJ-1" }
          }
        }
        """;
        var client = new FakeRovoClient("getJiraIssue", "searchJiraIssuesUsingJql").RespondsTo("getJiraIssue", json);
        var tracker = new JiraRovoIssueTracker(new JiraRovoGateway(client, new RovoConnectionOptions()));

        var ticket = await tracker.GetTicketAsync(IssueKey.Parse("PROJ-7"));

        Assert.Equal("PROJ-1", ticket.ParentKey?.Value);
    }

    [Fact]
    public async Task IssueTracker_surfaces_rovo_errors()
    {
        var client = new FakeRovoClient("getJiraIssue", "searchJiraIssuesUsingJql")
            .RespondsTo("getJiraIssue", "permission denied", isError: true);
        var tracker = new JiraRovoIssueTracker(new JiraRovoGateway(client, new RovoConnectionOptions()));

        var ex = await Assert.ThrowsAsync<RovoException>(() => tracker.GetTicketAsync(IssueKey.Parse("PROJ-7")));
        Assert.Contains("permission denied", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PastWorkProvider_searches_with_built_jql_and_ranks_by_similarity()
    {
        var searchJson = $$"""
        { "issues": [
            {{Issue("PROJ-1", "Login flow", "\"backend\"", "2024-01-05T09:00:00.000+0000")}},
            {{Issue("PROJ-2", "Unrelated billing", "\"billing\"", "2024-01-09T09:00:00.000+0000")}}
        ] }
        """;
        var client = new FakeRovoClient("getJiraIssue", "searchJiraIssuesUsingJql")
            .RespondsTo("searchJiraIssuesUsingJql", searchJson);
        var provider = new JiraRovoPastWorkProvider(new JiraRovoGateway(client, new RovoConnectionOptions()));

        var criteria = new SimilarityCriteria { ProjectKey = "PROJ", Terms = ["login"], Labels = ["backend"], MaxResults = 10 };
        var samples = await provider.FindSimilarWorkAsync(criteria);

        // Both returned, but the login/backend match ranks first.
        Assert.Equal(2, samples.Count);
        Assert.Equal("PROJ-1", samples[0].Key.Value);
        Assert.True(samples[0].SimilarityScore > samples[1].SimilarityScore);

        // Cycle time computed from created→resolved (no changelog) = 4 days for PROJ-1.
        Assert.Equal(TimeSpan.FromDays(4), samples[0].CycleTime);

        // People surfaced for expert discovery.
        Assert.Contains(samples[0].People, p => p.DisplayName == "Alice");
        Assert.Contains(samples[0].People, p => p.DisplayName == "Bob");

        // The exact JQL we built was sent to Rovo.
        var call = Assert.Single(client.Calls);
        Assert.Equal(JiraJqlBuilder.Build(criteria), call.Args["jql"]);
        Assert.Equal(10, call.Args["maxResults"]);
    }

    [Fact]
    public async Task PastWorkProvider_respects_max_results()
    {
        var searchJson = $$"""
        { "issues": [
            {{Issue("PROJ-1", "Login a", "\"backend\"", "2024-01-05T09:00:00.000+0000")}},
            {{Issue("PROJ-2", "Login b", "\"backend\"", "2024-01-06T09:00:00.000+0000")}},
            {{Issue("PROJ-3", "Login c", "\"backend\"", "2024-01-07T09:00:00.000+0000")}}
        ] }
        """;
        var client = new FakeRovoClient("getJiraIssue", "searchJiraIssuesUsingJql")
            .RespondsTo("searchJiraIssuesUsingJql", searchJson);
        var provider = new JiraRovoPastWorkProvider(new JiraRovoGateway(client, new RovoConnectionOptions()));

        var samples = await provider.FindSimilarWorkAsync(
            new SimilarityCriteria { Terms = ["login"], MaxResults = 2 });

        Assert.Equal(2, samples.Count);
    }
}
