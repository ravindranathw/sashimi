using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using Sashimi.Core.Domain;

namespace Sashimi.Core.Ticketing.Jira;

/// <summary>
/// Maps Jira Cloud issue JSON (as returned through Rovo) into the tracker-agnostic <see cref="Ticket"/>.
/// Tolerant of missing optional fields; the single place to adjust if Rovo's response shape shifts.
/// </summary>
public static partial class JiraIssueJsonParser
{
    private static readonly string[] InProgressNames =
        ["in progress", "in development", "in review", "doing", "started"];

    public static Ticket ParseIssue(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return ParseIssue(doc.RootElement);
    }

    public static IReadOnlyList<Ticket> ParseSearch(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("issues", out var issues) || issues.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return issues.EnumerateArray().Select(ParseIssue).ToList();
    }

    public static string? ParseNextPageToken(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return GetString(doc.RootElement, "nextPageToken") is { Length: > 0 } token ? token : null;
    }

    public static Ticket ParseIssue(JsonElement root)
    {
        var key = IssueKey.Parse(GetString(root, "key") ?? throw new FormatException("Issue JSON is missing 'key'."));
        var fields = root.TryGetProperty("fields", out var f) ? f : default;

        return new Ticket
        {
            Key = key,
            Summary = GetString(fields, "summary") ?? string.Empty,
            Description = ExtractText(GetProperty(fields, "description")),
            IssueType = GetString(GetProperty(fields, "issuetype"), "name") ?? "Unknown",
            Status = GetString(GetProperty(fields, "status"), "name") ?? "Unknown",
            StatusCategory = GetString(GetProperty(GetProperty(fields, "status"), "statusCategory"), "name"),
            Labels = GetStringArray(fields, "labels"),
            Components = GetNamedArray(fields, "components"),
            Assignee = ParsePerson(GetProperty(fields, "assignee")),
            Reporter = ParsePerson(GetProperty(fields, "reporter")),
            Created = ParseDate(GetString(fields, "created")),
            Resolved = ParseDate(GetString(fields, "resolutiondate")),
            Started = FindStarted(root),
            Url = GetString(root, "self"),
            Children = GetKeyArray(fields, "subtasks"),
            ParentKey = GetString(GetProperty(fields, "parent"), "key") is { } parentKey && IssueKey.TryParse(parentKey, out var parsed)
                ? parsed
                : null,
        };
    }

    private static DateTimeOffset? FindStarted(JsonElement root)
    {
        if (!root.TryGetProperty("changelog", out var changelog) ||
            !changelog.TryGetProperty("histories", out var histories) ||
            histories.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        DateTimeOffset? earliest = null;
        foreach (var history in histories.EnumerateArray())
        {
            if (!history.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var isInProgress = items.EnumerateArray().Any(item =>
                string.Equals(GetString(item, "field"), "status", StringComparison.OrdinalIgnoreCase) &&
                GetString(item, "toString") is { } to &&
                InProgressNames.Contains(to.ToLowerInvariant()));

            if (!isInProgress)
            {
                continue;
            }

            var when = ParseDate(GetString(history, "created"));
            if (when is { } w && (earliest is null || w < earliest))
            {
                earliest = w;
            }
        }

        return earliest;
    }

    private static Person? ParsePerson(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var name = GetString(element, "displayName");
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        return new Person(name, GetString(element, "accountId"), GetString(element, "emailAddress"));
    }

    /// <summary>Pulls plain text out of an ADF document (or a plain string) for term matching.</summary>
    private static string? ExtractText(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                return element.GetString();
            case JsonValueKind.Object or JsonValueKind.Array:
                var sb = new StringBuilder();
                CollectText(element, sb);
                var text = sb.ToString().Trim();
                return text.Length == 0 ? null : text;
            default:
                return null;
        }
    }

    private static void CollectText(JsonElement element, StringBuilder sb)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in element.EnumerateObject())
            {
                if (prop.NameEquals("text") && prop.Value.ValueKind == JsonValueKind.String)
                {
                    if (sb.Length > 0)
                    {
                        sb.Append(' ');
                    }

                    sb.Append(prop.Value.GetString());
                }
                else
                {
                    CollectText(prop.Value, sb);
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                CollectText(item, sb);
            }
        }
    }

    private static JsonElement GetProperty(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

    private static string? GetString(JsonElement element, string name) =>
        GetProperty(element, name) is { ValueKind: JsonValueKind.String } s ? s.GetString() : null;

    private static IReadOnlyList<string> GetStringArray(JsonElement element, string name)
    {
        var array = GetProperty(element, name);
        if (array.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return array.EnumerateArray()
            .Where(e => e.ValueKind == JsonValueKind.String)
            .Select(e => e.GetString()!)
            .ToList();
    }

    private static IReadOnlyList<string> GetNamedArray(JsonElement element, string name)
    {
        var array = GetProperty(element, name);
        if (array.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return array.EnumerateArray()
            .Select(e => GetString(e, "name"))
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => n!)
            .ToList();
    }

    private static IReadOnlyList<IssueKey> GetKeyArray(JsonElement element, string name)
    {
        var array = GetProperty(element, name);
        if (array.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return array.EnumerateArray()
            .Select(e => GetString(e, "key"))
            .Where(k => k is not null && IssueKey.TryParse(k, out _))
            .Select(k => IssueKey.Parse(k!))
            .ToList();
    }

    internal static DateTimeOffset? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
        {
            return parsed;
        }

        // Jira emits offsets like "+0000" (no colon); normalize to "+00:00" and retry.
        var normalized = OffsetWithoutColon().Replace(value, "$1:$2");
        return DateTimeOffset.TryParse(normalized, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed)
            ? parsed
            : null;
    }

    [GeneratedRegex(@"([+-]\d{2})(\d{2})$")]
    private static partial Regex OffsetWithoutColon();
}
