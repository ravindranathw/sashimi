using NoEstimates.Core.Ticketing.Excel;

namespace NoEstimates.Core.Tests.TestDoubles;

/// <summary>An <see cref="IBacklogTableReader"/> that returns a pre-built table — no file involved.</summary>
public sealed class FakeBacklogTableReader : IBacklogTableReader
{
    private readonly BacklogTable _table;

    public FakeBacklogTableReader(BacklogTable table) => _table = table;

    public string? LastPath { get; private set; }

    public BacklogTable Read(string filePath)
    {
        LastPath = filePath;
        return _table;
    }

    /// <summary>Builds a table from a header row and a set of data rows (cells aligned to the header).</summary>
    public static BacklogTable Table(IReadOnlyList<string> headers, params string[][] rows)
    {
        var dataRows = rows.Select(cells => new BacklogRow(headers, cells)).ToList();
        return new BacklogTable(headers, dataRows);
    }
}
