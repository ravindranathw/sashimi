namespace NoEstimates.Core.Rovo;

/// <summary>
/// Resolves the logical operations no-estimates needs (read a ticket, search tickets) to the actual
/// tool names the Rovo MCP server advertises. Names are discovered at runtime rather than hardcoded,
/// because Atlassian evolves them; resolution tolerates camelCase and snake_case variants.
/// </summary>
public sealed class RovoToolMap
{
    public string GetIssue { get; }

    public string SearchIssues { get; }

    private RovoToolMap(string getIssue, string searchIssues)
    {
        GetIssue = getIssue;
        SearchIssues = searchIssues;
    }

    public static RovoToolMap FromTools(IEnumerable<RovoToolInfo> tools)
    {
        ArgumentNullException.ThrowIfNull(tools);
        var names = tools.Select(t => t.Name).ToList();

        var getIssue = Resolve(
            names,
            operation: "get issue",
            preferred: ["getJiraIssue", "jira_get_issue", "get_issue"],
            predicate: n => Has(n, "get") && Has(n, "issue") &&
                            !HasAny(n, "search", "create", "edit", "update", "delete", "comment", "link", "transition", "list"));

        var searchIssues = Resolve(
            names,
            operation: "search issues",
            preferred: ["searchJiraIssuesUsingJql", "searchJiraIssues", "jira_search_issues", "search_issues"],
            predicate: n => Has(n, "search") && (Has(n, "jql") || Has(n, "issue")));

        return new RovoToolMap(getIssue, searchIssues);
    }

    private static string Resolve(
        IReadOnlyList<string> names,
        string operation,
        IReadOnlyList<string> preferred,
        Func<string, bool> predicate)
    {
        foreach (var candidate in preferred)
        {
            var exact = names.FirstOrDefault(n => Normalize(n) == Normalize(candidate));
            if (exact is not null)
            {
                return exact;
            }
        }

        var byPredicate = names.FirstOrDefault(n => predicate(Normalize(n)));
        if (byPredicate is not null)
        {
            return byPredicate;
        }

        throw new InvalidOperationException(
            $"Could not find a Rovo tool to '{operation}'. Available tools: {string.Join(", ", names)}.");
    }

    private static string Normalize(string name) =>
        new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private static bool Has(string normalized, string token) =>
        normalized.Contains(token, StringComparison.Ordinal);

    private static bool HasAny(string normalized, params string[] tokens) =>
        tokens.Any(t => normalized.Contains(t, StringComparison.Ordinal));
}
