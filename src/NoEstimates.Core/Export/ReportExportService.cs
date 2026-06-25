using NoEstimates.Core.Persistence;

namespace NoEstimates.Core.Export;

/// <summary>
/// Resolves the right <see cref="IReportExporter"/> for a format and writes a plan to disk. v1's
/// replacement for writing back to Jira.
/// </summary>
public sealed class ReportExportService
{
    private readonly IReadOnlyDictionary<ReportFormat, IReportExporter> _exporters;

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
}
