using System.Globalization;
using System.Text;
using Sashimi.Core.Domain;

namespace Sashimi.Core.Ticketing.Jira;

/// <summary>What to download: a whole project (optionally only recently updated issues), or raw JQL.</summary>
public sealed record BacklogPullRequest(string? ProjectKey = null, int? Months = null, string? Jql = null)
{
    public string ToJql()
    {
        if (!string.IsNullOrWhiteSpace(Jql))
        {
            return Jql;
        }

        if (string.IsNullOrWhiteSpace(ProjectKey) || !ProjectKey.All(c => char.IsLetterOrDigit(c) || c == '_'))
        {
            throw new ArgumentException("a Jira project key (e.g. PROJ) or --jql is required.");
        }

        var recent = Months is > 0 ? $" AND updated >= -{Months * 31}d" : "";
        return $"project = \"{ProjectKey.ToUpperInvariant()}\"{recent} ORDER BY created ASC";
    }
}

/// <summary>Reads every issue matching a query from Jira (via Rovo, read-only), one page at a time.</summary>
public sealed class BacklogPuller(JiraRovoGateway gateway)
{
    public const int DefaultMaxIssues = 5000;

    public async Task<(IReadOnlyList<Ticket> Tickets, bool Truncated)> PullAsync(
        BacklogPullRequest request,
        int maxIssues = DefaultMaxIssues,
        CancellationToken cancellationToken = default)
    {
        var jql = request.ToJql();
        var tickets = new Dictionary<string, Ticket>(StringComparer.OrdinalIgnoreCase);
        string? pageToken = null;

        do
        {
            var page = await gateway.SearchPageAsync(jql, 100, pageToken, cancellationToken).ConfigureAwait(false);
            var before = tickets.Count;
            foreach (var ticket in page.Tickets)
            {
                tickets[ticket.Key.Value] = ticket;
            }

            // A page that adds nothing new means the server is not really advancing; stop rather than loop.
            pageToken = tickets.Count > before ? page.NextPageToken : null;
        }
        while (pageToken is not null && tickets.Count < maxIssues);

        return (tickets.Values.Take(maxIssues).ToList(), pageToken is not null || tickets.Count > maxIssues);
    }

    /// <summary>Renders tickets as a CSV that <see cref="Excel.JiraBacklogParser"/> reads back.</summary>
    public static string ToCsv(IReadOnlyList<Ticket> tickets)
    {
        var labelColumns = Math.Max(1, tickets.Count == 0 ? 0 : tickets.Max(t => t.Labels.Count));
        var componentColumns = Math.Max(1, tickets.Count == 0 ? 0 : tickets.Max(t => t.Components.Count));

        var headers = new List<string>
        {
            "Issue key", "Summary", "Issue Type", "Status", "Status Category", "Created", "Resolved",
            "Started", "Assignee", "Reporter", "Parent", "Description",
        };
        headers.AddRange(Enumerable.Repeat("Labels", labelColumns));
        headers.AddRange(Enumerable.Repeat("Component/s", componentColumns));

        var csv = new StringBuilder();
        AppendRow(csv, headers);
        foreach (var t in tickets)
        {
            var row = new List<string?>
            {
                t.Key.Value, t.Summary, t.IssueType, t.Status, t.StatusCategory, Date(t.Created),
                Date(t.Resolved), Date(t.Started), t.Assignee?.DisplayName, t.Reporter?.DisplayName,
                t.ParentKey?.Value, t.Description,
            };
            row.AddRange(Pad(t.Labels, labelColumns));
            row.AddRange(Pad(t.Components, componentColumns));
            AppendRow(csv, row);
        }

        return csv.ToString();
    }

    private static IEnumerable<string?> Pad(IReadOnlyList<string> values, int width) =>
        Enumerable.Range(0, width).Select(i => i < values.Count ? values[i] : null);

    private static string? Date(DateTimeOffset? value) => value?.ToString("o", CultureInfo.InvariantCulture);

    private static void AppendRow(StringBuilder csv, IEnumerable<string?> cells) =>
        csv.AppendJoin(',', cells.Select(Escape)).Append("\r\n");

    private static string Escape(string? value)
    {
        value ??= "";

        // Jira text is written by other people: stop a spreadsheet from running a cell as a formula.
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@')
        {
            value = "'" + value;
        }

        return value.AsSpan().IndexOfAny(",\"\r\n") >= 0
            ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : value;
    }
}
