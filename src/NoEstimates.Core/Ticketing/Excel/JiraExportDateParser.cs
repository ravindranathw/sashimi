using System.Globalization;

namespace NoEstimates.Core.Ticketing.Excel;

/// <summary>
/// Parses the date strings Jira writes into exports. Jira's format depends on the exporting user's
/// locale/profile, so several common shapes are tried (the "dd/MMM/yy h:mm tt" default, ISO 8601 with
/// offset, and plain yyyy-MM-dd) before giving up. Never fabricates a value: unparseable text returns null.
/// </summary>
public static class JiraExportDateParser
{
    private static readonly string[] Formats =
    [
        "dd/MMM/yy h:mm tt",
        "d/MMM/yy h:mm tt",
        "dd/MMM/yyyy h:mm tt",
        "d/MMM/yyyy h:mm tt",
        "dd/MMM/yy",
        "d/MMM/yy",
        "dd/MMM/yyyy",
        "d/MMM/yyyy",
        "yyyy-MM-dd HH:mm:ss",
        "yyyy-MM-dd HH:mm",
        "yyyy-MM-dd",
        "M/d/yyyy h:mm tt",
        "MM/dd/yyyy HH:mm",
        "MM/dd/yyyy",
    ];

    private const DateTimeStyles Styles = DateTimeStyles.AssumeUniversal | DateTimeStyles.AllowWhiteSpaces;

    public static DateTimeOffset? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var value = text.Trim();

        if (DateTimeOffset.TryParseExact(value, Formats, CultureInfo.InvariantCulture, Styles, out var exact))
        {
            return exact;
        }

        // ISO 8601 with an explicit offset (e.g. 2026-06-30T15:45:00.000+0000) and other invariant shapes.
        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, Styles, out var iso))
        {
            return iso;
        }

        return null;
    }
}
