using NoEstimates.Core.Domain;
using NoEstimates.Core.Ticketing;
using NoEstimates.Core.Ticketing.Jira;

namespace NoEstimates.Core.Tests.Ticketing;

public class JiraJqlBuilderTests
{
    [Fact]
    public void Builds_full_query_with_all_clauses()
    {
        var criteria = new SimilarityCriteria
        {
            ProjectKey = "PROJ",
            Terms = ["login", "oauth"],
            Labels = ["backend", "security"],
            Components = ["auth"],
            IssueTypes = ["Story", "Task"],
            SinceDays = 180,
            OnlyResolved = true,
        };

        var jql = JiraJqlBuilder.Build(criteria);

        Assert.Equal(
            "project = \"PROJ\" AND statusCategory = Done AND issuetype in (\"Story\", \"Task\") " +
            "AND (text ~ \"login\" OR text ~ \"oauth\") AND labels in (\"backend\", \"security\") " +
            "AND component in (\"auth\") AND resolutiondate >= -180d " +
            "ORDER BY resolutiondate DESC",
            jql);
    }

    [Fact]
    public void Omits_clauses_for_empty_inputs()
    {
        var jql = JiraJqlBuilder.Build(new SimilarityCriteria { ProjectKey = "ABC", OnlyResolved = false });

        Assert.Equal("project = \"ABC\" ORDER BY resolutiondate DESC", jql);
    }

    [Fact]
    public void Resolution_window_only_applies_when_resolved_filter_is_on()
    {
        var jql = JiraJqlBuilder.Build(new SimilarityCriteria { SinceDays = 90, OnlyResolved = false });

        Assert.DoesNotContain("resolutiondate >=", jql);
    }

    [Fact]
    public void Escapes_quotes_and_backslashes_in_terms()
    {
        var jql = JiraJqlBuilder.Build(new SimilarityCriteria
        {
            OnlyResolved = false,
            Terms = ["say \"hi\"", @"a\b"],
        });

        Assert.Contains("text ~ \"say \\\"hi\\\"\"", jql);
        Assert.Contains(@"text ~ ""a\\b""", jql);
    }

    [Fact]
    public void Empty_criteria_still_orders_by_resolution_date()
    {
        var jql = JiraJqlBuilder.Build(new SimilarityCriteria { OnlyResolved = false });

        Assert.Equal("ORDER BY resolutiondate DESC", jql);
    }

    [Fact]
    public void Adds_parent_clause_when_parent_key_is_set()
    {
        var jql = JiraJqlBuilder.Build(new SimilarityCriteria
        {
            ParentKey = IssueKey.Parse("PROJ-1"),
            OnlyResolved = false,
        });

        Assert.Equal("parent = \"PROJ-1\" ORDER BY resolutiondate DESC", jql);
    }
}
