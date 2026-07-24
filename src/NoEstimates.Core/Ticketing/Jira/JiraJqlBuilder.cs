using System.Text;
using NoEstimates.Core.Ticketing;

namespace NoEstimates.Core.Ticketing.Jira;

/// <summary>
/// Translates tracker-agnostic <see cref="SimilarityCriteria"/> into a Jira JQL string.
/// Read-only by nature; the resulting query is handed to Rovo for a search.
/// </summary>
public static class JiraJqlBuilder
{
    public static string Build(SimilarityCriteria criteria)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var clauses = new List<string>();

        if (!string.IsNullOrWhiteSpace(criteria.ProjectKey))
        {
            clauses.Add($"project = {Quote(criteria.ProjectKey)}");
        }

        if (criteria.ParentKey is { } parent)
        {
            clauses.Add($"parent = {Quote(parent.Value)}");
        }

        if (criteria.OnlyResolved)
        {
            clauses.Add("statusCategory = Done");
        }

        if (criteria.IssueTypes.Count > 0)
        {
            clauses.Add($"issuetype in ({QuoteList(criteria.IssueTypes)})");
        }

        if (criteria.Terms.Count > 0)
        {
            var ors = string.Join(" OR ", criteria.Terms.Select(t => $"text ~ {Quote(t)}"));
            clauses.Add($"({ors})");
        }

        if (criteria.Labels.Count > 0)
        {
            clauses.Add($"labels in ({QuoteList(criteria.Labels)})");
        }

        if (criteria.Components.Count > 0)
        {
            clauses.Add($"component in ({QuoteList(criteria.Components)})");
        }

        if (criteria.OnlyResolved && criteria.SinceDays is { } days)
        {
            clauses.Add($"resolutiondate >= -{days}d");
        }

        var sb = new StringBuilder();
        sb.Append(string.Join(" AND ", clauses));
        if (clauses.Count > 0)
        {
            sb.Append(' ');
        }

        sb.Append("ORDER BY resolutiondate DESC");
        return sb.ToString();
    }

    private static string QuoteList(IEnumerable<string> values) =>
        string.Join(", ", values.Select(Quote));

    private static string Quote(string value)
    {
        var escaped = value.Replace("\\", "\\\\", StringComparison.Ordinal)
                           .Replace("\"", "\\\"", StringComparison.Ordinal);
        return $"\"{escaped}\"";
    }
}
