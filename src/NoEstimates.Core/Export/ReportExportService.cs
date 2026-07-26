using NoEstimates.Core.Persistence;

namespace NoEstimates.Core.Export;

/// <summary>
/// Resolves the right <see cref="IReportExporter"/> for a format and writes a plan to disk. v1's
/// replacement for writing back to Jira.
/// </summary>
public sealed class ReportExportService
{
    private readonly Dictionary<ReportFormat, IReportExporter> _exporters;

    public ReportExportService(IEnumerable<IReportExporter> exporters)
    {
        ArgumentNullException.ThrowIfNull(exporters);
        _exporters = exporters.ToDictionary(e => e.Format);
    }

    /// <summary>A service wired with all four built-in exporters.</summary>
    public static ReportExportService CreateDefault() => new(
    [
        new MarkdownExporter(),
        new PlainTextExporter(),
        new WordExporter(),
        new ExcelExporter(),
    ]);

    public IReportExporter Resolve(ReportFormat format) =>
        _exporters.TryGetValue(format, out var exporter)
            ? exporter
            : throw new NotSupportedException($"No exporter registered for format {format}.");

    /// <summary>Renders the plan to <paramref name="path"/>, creating directories as needed.</summary>
    public async Task<string> ExportToFileAsync(
        EpicState state, ReportFormat format, string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var exporter = Resolve(format);
        var model = ReportModelBuilder.FromState(state);

        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        await using var stream = File.Create(path);
        await exporter.ExportAsync(model, stream, cancellationToken).ConfigureAwait(false);
        return path;
    }

    /// <summary>The default export path under an epic's state folder, e.g. <c>.../exports/plan.docx</c>.</summary>
    public string DefaultPath(string stateRoot, EpicState state, ReportFormat format)
    {
        var exporter = Resolve(format);
        return Path.Combine(stateRoot, "epics", state.EpicKey.Value, "exports", $"plan.{exporter.FileExtension}");
    }

    /// <summary>
    /// Resolves an export target for callers whose <paramref name="path"/> may not be trustworthy (e.g. an
    /// MCP tool argument that an agent could be steered into supplying via injected ticket content). Unlike
    /// <see cref="DefaultPath"/>, a caller-supplied path is always treated as relative to
    /// <paramref name="stateRoot"/> and rejected if it resolves outside it, so this can never be used to
    /// write to an arbitrary location on disk.
    /// </summary>
    public string ResolveConfinedPath(string stateRoot, string? path, EpicState state, ReportFormat format)
    {
        if (path is null)
        {
            return DefaultPath(stateRoot, state, format);
        }

        var root = Path.GetFullPath(stateRoot);
        var candidate = Path.GetFullPath(Path.Combine(root, path));
        var rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;

        if (!candidate.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"Export path '{path}' must resolve within the state root.", nameof(path));
        }

        return candidate;
    }
}
