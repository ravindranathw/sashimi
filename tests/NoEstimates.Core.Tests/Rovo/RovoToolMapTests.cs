using NoEstimates.Core.Rovo;

namespace NoEstimates.Core.Tests.Rovo;

public class RovoToolMapTests
{
    private static IEnumerable<RovoToolInfo> Tools(params string[] names) =>
        names.Select(n => new RovoToolInfo(n));

    [Fact]
    public void Resolves_canonical_atlassian_tool_names()
    {
        var map = RovoToolMap.FromTools(Tools(
            "getJiraIssue",
            "searchJiraIssuesUsingJql",
            "createJiraIssue",
            "addCommentToJiraIssue",
            "getConfluencePage"));

        Assert.Equal("getJiraIssue", map.GetIssue);
        Assert.Equal("searchJiraIssuesUsingJql", map.SearchIssues);
    }

    [Fact]
    public void Resolves_snake_case_alternatives_by_predicate()
    {
        var map = RovoToolMap.FromTools(Tools("jira_get_issue", "jira_search_issues"));

        Assert.Equal("jira_get_issue", map.GetIssue);
        Assert.Equal("jira_search_issues", map.SearchIssues);
    }

    [Fact]
    public void Does_not_pick_write_tools_for_get_issue()
    {
        var map = RovoToolMap.FromTools(Tools("createJiraIssue", "editJiraIssue", "getJiraIssue", "searchJiraIssuesUsingJql"));

        Assert.Equal("getJiraIssue", map.GetIssue);
    }

    [Fact]
    public void Throws_with_available_tools_when_search_missing()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            RovoToolMap.FromTools(Tools("getJiraIssue", "getConfluencePage")));

        Assert.Contains("search", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("getConfluencePage", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Throws_when_get_issue_missing()
    {
        Assert.Throws<InvalidOperationException>(() =>
            RovoToolMap.FromTools(Tools("searchJiraIssuesUsingJql")));
    }
}
