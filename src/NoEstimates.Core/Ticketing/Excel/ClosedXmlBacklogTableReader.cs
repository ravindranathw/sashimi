using ClosedXML.Excel;

namespace NoEstimates.Core.Ticketing.Excel;

/// <summary>
/// Reads an <c>.xlsx</c> backlog export with ClosedXML. The first used row is treated as the header;
/// every subsequent used row becomes a <see cref="BacklogRow"/>, cells aligned to the header columns.
/// An optional sheet name selects a worksheet; otherwise the first is used.
/// </summary>
public sealed class ClosedXmlBacklogTableReader : IBacklogTableReader
{
    private readonly string? _worksheetName;

    public ClosedXmlBacklogTableReader(string? worksheetName = null)
    {
        _worksheetName = worksheetName;
    }

    public BacklogTable Read(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new BacklogException("No backlog file path was provided.");
        }

        if (!File.Exists(filePath))
        {
            throw new BacklogException($"Backlog file not found: '{filePath}'.");
        }

        try
        {
            using var workbook = new XLWorkbook(filePath);
            var worksheet = SelectWorksheet(workbook);
            var range = worksheet.RangeUsed();
            if (range is null)
            {
                return new BacklogTable([], []);
            }

            var columnCount = range.ColumnCount();
            var headerRow = range.FirstRow();
            var headers = new List<string>(columnCount);
            for (var c = 1; c <= columnCount; c++)
            {
                headers.Add(headerRow.Cell(c).GetString().Trim());
            }

            var rows = new List<BacklogRow>();
            var rowCount = range.RowCount();
            for (var r = 2; r <= rowCount; r++)
            {
                var dataRow = range.Row(r);
                var cells = new List<string>(columnCount);
                for (var c = 1; c <= columnCount; c++)
                {
                    cells.Add(dataRow.Cell(c).GetString().Trim());
                }

                // Skip wholly blank rows (trailing padding rows are common in exports).
                if (cells.Any(value => value.Length > 0))
                {
                    rows.Add(new BacklogRow(headers, cells));
                }
            }

            return new BacklogTable(headers, rows);
        }
        catch (Exception ex) when (ex is not BacklogException)
        {
            throw new BacklogException($"Could not read the backlog file '{filePath}': {ex.Message}", ex);
        }
    }

    private IXLWorksheet SelectWorksheet(XLWorkbook workbook)
    {
        if (_worksheetName is { Length: > 0 } name)
        {
            if (!workbook.TryGetWorksheet(name, out var named))
            {
                throw new BacklogException($"The backlog file has no worksheet named '{name}'.");
            }

            return named;
        }

        var first = workbook.Worksheets.FirstOrDefault()
            ?? throw new BacklogException("The backlog file has no worksheets.");
        return first;
    }
}
