using System.Text;

namespace NoEstimates.Core.Ticketing.Excel;

/// <summary>
/// Reads a <c>.csv</c> backlog export (e.g. Jira's "Export &gt; Export CSV") into a
/// <see cref="BacklogTable"/>. Follows RFC 4180 quoting: a field wrapped in double quotes may contain
/// commas, line breaks, and doubled quotes (<c>""</c>) meaning a literal quote. The first record is the
/// header row; each later record aligns to the header width (short rows padded, extra cells ignored).
/// </summary>
public sealed class CsvBacklogTableReader : IBacklogTableReader
{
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
            var records = ParseRecords(File.ReadAllText(filePath));
            if (records.Count == 0)
            {
                return new BacklogTable([], []);
            }

            var headers = records[0].Select(h => h.Trim()).ToList();
            var rows = new List<BacklogRow>();
            for (var i = 1; i < records.Count; i++)
            {
                var fields = records[i];
                var cells = new List<string>(headers.Count);
                for (var c = 0; c < headers.Count; c++)
                {
                    cells.Add(c < fields.Count ? fields[c].Trim() : string.Empty);
                }

                // Skip wholly blank rows (trailing padding lines are common in exports).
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

    /// <summary>Splits raw CSV text into records of fields, honouring RFC 4180 quoting.</summary>
    private static List<List<string>> ParseRecords(string text)
    {
        var records = new List<List<string>>();
        var current = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    // A doubled quote inside a quoted field is a literal quote; a lone quote ends it.
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(ch);
                }

                continue;
            }

            switch (ch)
            {
                case '"':
                    inQuotes = true;
                    break;
                case ',':
                    current.Add(field.ToString());
                    field.Clear();
                    break;
                case '\r':
                    break; // Line breaks are handled on '\n'; a bare '\r' is ignored.
                case '\n':
                    current.Add(field.ToString());
                    field.Clear();
                    records.Add(current);
                    current = [];
                    break;
                default:
                    field.Append(ch);
                    break;
            }
        }

        // Flush a final record when the file does not end with a newline.
        if (field.Length > 0 || current.Count > 0)
        {
            current.Add(field.ToString());
            records.Add(current);
        }

        return records;
    }
}
