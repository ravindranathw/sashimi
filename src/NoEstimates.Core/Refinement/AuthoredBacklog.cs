using System.Globalization;
using System.Text;
using NoEstimates.Core.Domain;
using NoEstimates.Core.Workflow;

namespace NoEstimates.Core.Refinement;

/// <summary>One finalized item to append to the authored backlog (a locally-owned CSV, never the source export).</summary>
public sealed record AuthoredItem
{
    public required IssueKey Key { get; init; }

    public required string Summary { get; init; }

    public string? Description { get; init; }

    public required string IssueType { get; init; }

    public string Status { get; init; } = "To Do";

    public DateTimeOffset? Created { get; init; }

    public IReadOnlyList<string> Labels { get; init; } = [];

    public IReadOnlyList<string> Components { get; init; } = [];

    public IssueKey? Parent { get; init; }
}

/// <summary>Appends finalized epics/stories to a locally-owned backlog file so authoring persists.</summary>
public interface IAuthoredBacklogWriter
{
    Task AppendAsync(AuthoredItem item, CancellationToken cancellationToken = default);
}

/// <summary>
/// Appends items to a local <c>authored-backlog.csv</c> (RFC 4180), writing the header on first use. This
/// is a <b>separate</b> file from the user's downloaded Jira export — that source is only ever read, never
/// written. Appends are serialized by a <see cref="FileMutex"/> so concurrent finalizes don't interleave.
/// The columns match what the backlog reader understands (Key, Summary, Description, Issue Type, Status,
/// Created, Labels, Components, Parent), so authored work can be read back for suggestions.
/// </summary>
public sealed class CsvAuthoredBacklogWriter : IAuthoredBacklogWriter
{
    private const string Header = "Key,Summary,Description,Issue Type,Status,Created,Labels,Components,Parent";

    private readonly string _filePath;
    private readonly IClock _clock;

    public CsvAuthoredBacklogWriter(string filePath, IClock? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = filePath;
        _clock = clock ?? SystemClock.Instance;
    }

    public async Task AppendAsync(AuthoredItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        await using var _ = await FileMutex
            .AcquireAsync(_filePath + ".lock", _clock, TimeSpan.FromMinutes(1), cancellationToken)
            .ConfigureAwait(false);

        var sb = new StringBuilder();
        if (!File.Exists(_filePath))
        {
            sb.AppendLine(Header);
        }

        sb.Append(Field(item.Key.Value)).Append(',')
            .Append(Field(item.Summary)).Append(',')
            .Append(Field(item.Description ?? "")).Append(',')
            .Append(Field(item.IssueType)).Append(',')
            .Append(Field(item.Status)).Append(',')
            .Append(Field((item.Created ?? _clock.UtcNow).ToString("o", CultureInfo.InvariantCulture))).Append(',')
            .Append(Field(string.Join("; ", item.Labels))).Append(',')
            .Append(Field(string.Join("; ", item.Components))).Append(',')
            .Append(Field(item.Parent?.Value ?? ""))
            .Append('\n');

        await File.AppendAllTextAsync(_filePath, sb.ToString(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Quotes a field per RFC 4180 when it contains a comma, quote, or line break.</summary>
    private static string Field(string value)
    {
        if (value.IndexOfAny([',', '"', '\r', '\n']) < 0)
        {
            return value;
        }

        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
