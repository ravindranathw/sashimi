using System.Globalization;
using System.Text;
using Sashimi.Core.Domain;
using Sashimi.Core.Ticketing;
using Sashimi.Core.Workflow;

namespace Sashimi.Core.Refinement;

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

        sb.Append(CsvCell.Escape(item.Key.Value)).Append(',')
            .Append(CsvCell.Escape(item.Summary)).Append(',')
            .Append(CsvCell.Escape(item.Description ?? "")).Append(',')
            .Append(CsvCell.Escape(item.IssueType)).Append(',')
            .Append(CsvCell.Escape(item.Status)).Append(',')
            .Append(CsvCell.Escape((item.Created ?? _clock.UtcNow).ToString("o", CultureInfo.InvariantCulture))).Append(',')
            .Append(CsvCell.Escape(string.Join("; ", item.Labels))).Append(',')
            .Append(CsvCell.Escape(string.Join("; ", item.Components))).Append(',')
            .Append(CsvCell.Escape(item.Parent?.Value ?? ""))
            .Append('\n');

        await File.AppendAllTextAsync(_filePath, sb.ToString(), cancellationToken).ConfigureAwait(false);
    }
}
