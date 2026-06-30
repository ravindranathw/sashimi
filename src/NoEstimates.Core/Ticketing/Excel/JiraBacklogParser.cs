using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Ticketing.Excel;

/// <summary>A row mapped to a canonical <see cref="Ticket"/>, plus the raw parent/epic link it referenced.</summary>
public sealed record ParsedBacklogIssue(Ticket Ticket, string? ParentReference);

/// <summary>
/// Maps a <see cref="BacklogTable"/> exported from Jira into canonical <see cref="Ticket"/>s. Column
/// names are matched loosely (case-insensitive, common synonyms) because Jira lets users rename and
/// reorder export columns. Rows without a valid issue key are skipped rather than failing the whole file.
/// </summary>
public static class JiraBacklogParser
{
    private static readonly string[] KeyHeaders = ["Issue key", "Key", "Issue Key", "Issue id"];
    private static readonly string[] SummaryHeaders = ["Summary", "Title"];
    private static readonly string[] DescriptionHeaders = ["Description"];
    private static readonly string[] TypeHeaders = ["Issue Type", "Issue type", "Type"];
    private static readonly string[] StatusHeaders = ["Status"];
    private static readonly string[] StatusCategoryHeaders = ["Status Category", "Status category"];
    private static readonly string[] LabelHeaders = ["Labels", "Label"];
    private static readonly string[] ComponentHeaders = ["Component/s", "Components", "Component"];
    private static readonly string[] AssigneeHeaders = ["Assignee"];
    private static readonly string[] ReporterHeaders = ["Reporter", "Creator"];
    private static readonly string[] CreatedHeaders = ["Created"];
    private static readonly string[] ResolvedHeaders = ["Resolved", "Resolution date", "Resolutiondate"];
    private static readonly string[] StartedHeaders = ["Started", "In Progress", "Start date"];
    private static readonly string[] ParentHeaders =
        ["Parent", "Parent key", "Parent id", "Parent summary", "Epic Link", "Custom field (Epic Link)", "Epic"];
    private static readonly string[] ResolutionHeaders = ["Resolution"];

    /// <summary>
    /// Maps every parseable row to a <see cref="ParsedBacklogIssue"/>. Children are not yet attached;
    /// the caller stitches parent → child links across the whole set (see <see cref="ExcelBacklog"/>).
    /// </summary>
    public static IReadOnlyList<ParsedBacklogIssue> Parse(BacklogTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        if (!table.HasColumn(KeyHeaders))
        {
            throw new BacklogException(
                "The backlog file has no recognizable issue-key column (expected 'Issue key' or 'Key'). " +
                "Re-export from Jira including the Key column.");
        }

        var issues = new List<ParsedBacklogIssue>();
        foreach (var row in table.Rows)
        {
            var keyText = row.Value(KeyHeaders);
            if (keyText is null || !IssueKey.TryParse(keyText, out var key))
            {
                continue;
            }

            var ticket = new Ticket
            {
                Key = key,
                Summary = row.Value(SummaryHeaders) ?? key.Value,
                Description = row.Value(DescriptionHeaders),
                IssueType = row.Value(TypeHeaders) ?? "Unknown",
                Status = row.Value(StatusHeaders) ?? "Unknown",
                StatusCategory = ResolveStatusCategory(row),
                Labels = row.Values(LabelHeaders),
                Components = row.Values(ComponentHeaders),
                Assignee = ToPerson(row.Value(AssigneeHeaders)),
                Reporter = ToPerson(row.Value(ReporterHeaders)),
                Created = JiraExportDateParser.Parse(row.Value(CreatedHeaders)),
                Resolved = JiraExportDateParser.Parse(row.Value(ResolvedHeaders)),
                Started = JiraExportDateParser.Parse(row.Value(StartedHeaders)),
            };

            issues.Add(new ParsedBacklogIssue(ticket, NormalizeParent(row.Value(ParentHeaders))));
        }

        return issues;
    }

    /// <summary>
    /// Uses an explicit Status Category column when present; otherwise infers "Done" from a recorded
    /// resolution or a resolved date, so cycle-time and "resolved" detection still work on lean exports.
    /// </summary>
    private static string? ResolveStatusCategory(BacklogRow row)
    {
        var explicitCategory = row.Value(StatusCategoryHeaders);
        if (explicitCategory is not null)
        {
            return explicitCategory;
        }

        var resolution = row.Value(ResolutionHeaders);
        var hasResolution = resolution is not null && !string.Equals(resolution, "Unresolved", StringComparison.OrdinalIgnoreCase);
        if (hasResolution || row.Value(ResolvedHeaders) is not null)
        {
            return "Done";
        }

        return null;
    }

    private static Person? ToPerson(string? displayName) =>
        string.IsNullOrWhiteSpace(displayName) ? null : new Person(displayName.Trim());

    private static string? NormalizeParent(string? parent) =>
        string.IsNullOrWhiteSpace(parent) ? null : parent.Trim();
}
