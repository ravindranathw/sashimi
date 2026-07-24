using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Ticketing.Excel;

/// <summary>
/// An in-memory view over a Jira backlog export, loaded once (lazily) and shared by the Excel-backed
/// <see cref="IIssueTracker"/> and <see cref="IPastWorkProvider"/>. Reading the file is deferred to first
/// use so the host/server can start even before the file exists, mirroring the lazy Rovo connection.
/// </summary>
public sealed class ExcelBacklog
{
    private readonly string? _filePath;
    private readonly IBacklogTableReader _reader;
    private readonly Lazy<Dictionary<IssueKey, Ticket>> _byKey;

    public ExcelBacklog(string? filePath, IBacklogTableReader reader)
    {
        _filePath = filePath;
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _byKey = new Lazy<Dictionary<IssueKey, Ticket>>(Load);
    }

    public IReadOnlyCollection<Ticket> AllTickets => _byKey.Value.Values;

    public Ticket GetTicket(IssueKey key)
    {
        if (_byKey.Value.TryGetValue(key, out var ticket))
        {
            return ticket;
        }

        throw new BacklogException(
            $"Issue {key.Value} was not found in the backlog file '{_filePath}'. " +
            "Check the key, or re-export the backlog so it includes that issue.");
    }

    private Dictionary<IssueKey, Ticket> Load()
    {
        if (string.IsNullOrWhiteSpace(_filePath))
        {
            throw new BacklogException(
                "No backlog file configured. Set NOESTIMATES_BACKLOG_FILE (or pass --backlog <file>) " +
                "to the Excel backlog exported from Jira.");
        }

        var parsed = JiraBacklogParser.Parse(_reader.Read(_filePath));

        // Stitch parent → child links across the whole export, then attach them to each ticket.
        var childrenByParent = new Dictionary<IssueKey, List<IssueKey>>();
        var parentByChild = new Dictionary<IssueKey, IssueKey>();
        foreach (var issue in parsed)
        {
            if (issue.ParentReference is null || !TryExtractKey(issue.ParentReference, out var parentKey))
            {
                continue;
            }

            parentByChild[issue.Ticket.Key] = parentKey;

            if (!childrenByParent.TryGetValue(parentKey, out var list))
            {
                list = [];
                childrenByParent[parentKey] = list;
            }

            list.Add(issue.Ticket.Key);
        }

        var byKey = new Dictionary<IssueKey, Ticket>();
        foreach (var issue in parsed)
        {
            var children = childrenByParent.TryGetValue(issue.Ticket.Key, out var kids)
                ? (IReadOnlyList<IssueKey>)kids
                : [];
            var parent = parentByChild.TryGetValue(issue.Ticket.Key, out var p) ? p : (IssueKey?)null;

            // Later rows with the same key win, matching "last write" semantics of a flat export.
            byKey[issue.Ticket.Key] = issue.Ticket with { Children = children, ParentKey = parent };
        }

        return byKey;
    }

    /// <summary>Pulls an issue key out of a parent/epic-link cell that may be "PROJ-1" or "PROJ-1 Some summary".</summary>
    private static bool TryExtractKey(string reference, out IssueKey key)
    {
        if (IssueKey.TryParse(reference, out key))
        {
            return true;
        }

        foreach (var token in reference.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (IssueKey.TryParse(token, out key))
            {
                return true;
            }
        }

        key = default;
        return false;
    }
}
