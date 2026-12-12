namespace Sashimi.Core.Ticketing;

/// <summary>One CSV field, safe to open in a spreadsheet.</summary>
public static class CsvCell
{
    public static string Escape(string? value)
    {
        value ??= "";

        // Ticket text is written by other people: stop a spreadsheet from running a cell as a formula.
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            value = "'" + value;
        }

        return value.AsSpan().IndexOfAny(",\"\r\n") >= 0
            ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : value;
    }
}
