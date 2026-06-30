namespace NoEstimates.Core.Ticketing.Excel;

/// <summary>
/// A tracker-agnostic tabular snapshot of a backlog export: a header row plus data rows. Jira exports
/// frequently repeat a header (e.g. several "Labels" or "Component/s" columns), so lookups aggregate
/// across every column that carries a given header rather than assuming one column per field.
/// </summary>
public sealed class BacklogTable
{
    public BacklogTable(IReadOnlyList<string> headers, IReadOnlyList<BacklogRow> rows)
    {
        Headers = headers ?? throw new ArgumentNullException(nameof(headers));
        Rows = rows ?? throw new ArgumentNullException(nameof(rows));
    }

    public IReadOnlyList<string> Headers { get; }

    public IReadOnlyList<BacklogRow> Rows { get; }

    public bool IsEmpty => Rows.Count == 0;

    /// <summary>True if any column header matches one of the given names (case-insensitive, trimmed).</summary>
    public bool HasColumn(params string[] names)
    {
        foreach (var header in Headers)
        {
            foreach (var name in names)
            {
                if (HeaderMatches(header, name))
                {
                    return true;
                }
            }
        }

        return false;
    }

    internal static bool HeaderMatches(string header, string name) =>
        string.Equals(header.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase);
}

/// <summary>A single data row, addressable by (possibly repeated) header name.</summary>
public sealed class BacklogRow
{
    private readonly IReadOnlyList<string> _headers;
    private readonly IReadOnlyList<string> _cells;

    public BacklogRow(IReadOnlyList<string> headers, IReadOnlyList<string> cells)
    {
        _headers = headers ?? throw new ArgumentNullException(nameof(headers));
        _cells = cells ?? throw new ArgumentNullException(nameof(cells));
    }

    /// <summary>First non-empty cell under any of the given header names, or null.</summary>
    public string? Value(params string[] headerNames)
    {
        for (var i = 0; i < _headers.Count && i < _cells.Count; i++)
        {
            foreach (var name in headerNames)
            {
                if (BacklogTable.HeaderMatches(_headers[i], name) && !string.IsNullOrWhiteSpace(_cells[i]))
                {
                    return _cells[i].Trim();
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Every non-empty cell under any of the given header names. Aggregates Jira's repeated columns
    /// (e.g. one "Labels" column per label) and also splits comma/semicolon-separated single cells.
    /// </summary>
    public IReadOnlyList<string> Values(params string[] headerNames)
    {
        var result = new List<string>();
        for (var i = 0; i < _headers.Count && i < _cells.Count; i++)
        {
            foreach (var name in headerNames)
            {
                if (!BacklogTable.HeaderMatches(_headers[i], name) || string.IsNullOrWhiteSpace(_cells[i]))
                {
                    continue;
                }

                foreach (var part in _cells[i].Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    result.Add(part);
                }
            }
        }

        return result;
    }
}
